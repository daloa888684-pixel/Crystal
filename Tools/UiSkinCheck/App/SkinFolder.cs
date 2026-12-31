using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Windows.Media.Imaging;
using Client.MirGraphics;

namespace UiSkinCheck;

internal enum State { Ok, Missing, Size, Unused }

internal sealed record Picture(int Panel, string Name, State State, Size Expected, Size Actual, string Detail, string? Thumb);

internal sealed record SkinFolder(string Folder, List<Picture> Pictures)
{
    // 分组只负责窗口名称。可用的编号、预留的空号和每一帧的画布都以引擎为准。
    private static readonly string[] Panels = ["底栏", "背包", "人物", "NPC 对话", "聊天框", "小地图", "技能", "商店",
        "仓库", "登录", "选人", "组队", "行会", "交易", "回收", "内挂", "商城", "排行", "邮件", "摆摊"];

    public static string Title(int panel) => panel switch
    {
        int n when n >= 30 && n - 30 < Panels.Length => Panels[n - 30],
        int.MaxValue => "其他文件",
        _ => $"{panel} 号段"
    };

    public static SkinFolder Read(string root)
    {
        var parent = new DirectoryInfo(root);
        RequireDirectory(parent);
        var client = new DirectoryInfo(Path.Combine(root, "客户端"));
        if (!client.Exists) client = parent;
        RequireDirectory(client);
        var ui = new DirectoryInfo(Path.Combine(client.FullName, "界面"));
        RequireDirectory(ui);
        var skin = new DirectoryInfo(Path.Combine(ui.FullName, "我的界面"));
        RequireDirectory(skin);
        var folder = new DirectoryInfo(Path.Combine(skin.FullName, "图"));
        RequireDirectory(folder);

        var table = InterfaceImageIds.All.ToDictionary(id => id.Number);
        var panels = table.Keys.Select(n => n / 1000).ToHashSet();
        var found = new HashSet<int>();
        var results = new List<Picture>();

        void Inspect(FileSystemInfo entry, bool inPlace)
        {
            string name = entry.Name;
            string stem = Path.GetFileNameWithoutExtension(name);
            int.TryParse(stem, NumberStyles.None, CultureInfo.InvariantCulture, out int number);
            int panel = panels.Contains(number / 1000) ? number / 1000 : int.MaxValue;
            bool known = table.TryGetValue(number, out var slot);
            bool canonical = known && name.Equals(number + ".png", StringComparison.OrdinalIgnoreCase);
            bool matched = inPlace && canonical && found.Add(number);
            string note = !inPlace ? $"放错目录，当前在 {Path.GetRelativePath(skin.FullName, entry.FullName)}" :
                !known ? "对照表里没有这个编号" : !canonical ? $"文件名应为 {number}.png" :
                !matched ? "同一个编号已放过" : "";
            if ((entry.Attributes & FileAttributes.ReparsePoint) != 0 || entry is DirectoryInfo)
            {
                results.Add(new(panel, name, State.Unused, slot.Canvas, default, "不读取链接或文件夹", null));
                return;
            }
            results.Add(Check(entry.FullName, panel, slot.Canvas, note));
        }

        if (skin.Exists)
            foreach (var file in skin.EnumerateFiles().Where(f => ImageFile(f.Extension)))
                Inspect(file, false);
        if (folder.Exists)
        {
            foreach (var item in folder.EnumerateFileSystemInfos())
            {
                if (item is DirectoryInfo child && (child.Attributes & FileAttributes.ReparsePoint) == 0)
                {
                    // 客户端不搜索子目录。只检查错放一层的素材，不跟随链接或遍历整份补丁。
                    foreach (var file in child.EnumerateFiles().Where(f => ImageFile(f.Extension)))
                        Inspect(file, false);
                    results.Add(new(int.MaxValue, child.Name, State.Unused, default, default, "客户端不读子文件夹，请把图直接放到「图」下", null));
                }
                else Inspect(item, true);
            }
        }
        foreach (var id in table.Values)
            if (!found.Contains(id.Number))
                results.Add(new(id.Number / 1000, id.Number + ".png", State.Missing, id.Canvas, default, "留空时使用自带图", null));

        return new(folder.FullName, results);
    }

    private static void RequireDirectory(DirectoryInfo directory)
    {
        if (directory.LinkTarget != null ||
            directory.Exists && (directory.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new IOException($"不读取链接目录「{directory.Name}」。");
    }

    private static bool ImageFile(string ext) => ext.ToLowerInvariant() is ".png" or ".bmp" or ".jpg" or ".jpeg" or ".gif";

    private static Picture Check(string path, int panel, Size expected, string issue)
    {
        string name = Path.GetFileName(path);
        Size actual = default;
        Picture Unused(string reason, string? preview = null) =>
            new(panel, name, State.Unused, expected, actual, issue.Length == 0 ? reason : $"{issue}。{reason}", preview);

        if (!ImageFile(Path.GetExtension(path))) return Unused("只读按编号命名的 PNG");
        try
        {
            using var file = File.OpenRead(path);
            if (file.Length > 17 * 1024 * 1024) return Unused("文件过大，未生成预览");
            bool png = true;
            try { actual = InterfacePng.Canvas(file); }
            catch (InvalidDataException)
            {
                // 只为常见的误放图片提供预览。它们不能作为客户端的编号图。
                file.Position = 0;
                var frame = BitmapFrame.Create(file, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
                actual = new Size(frame.PixelWidth, frame.PixelHeight);
                png = false;
            }
            bool wrongSize = png && issue.Length == 0 && actual != expected;
            if (actual.Width <= 0 || actual.Height <= 0) return Unused("图片画布无效");
            if (actual.Width > 4096 || actual.Height > 4096 || (long)actual.Width * actual.Height > 4194304)
                return wrongSize ? new(panel, name, State.Size, expected, actual, "画布过大，未生成预览", null) :
                    Unused("画布过大，未生成预览");
            file.Position = 0;
            using var image = png ? InterfacePng.Open(file, actual) : Image.FromStream(file, false, true);
            string thumbnail = Preview(image);
            if (!png) return Unused("实际格式不是 PNG，需要重新导出", thumbnail);
            if (issue.Length > 0) return new(panel, name, State.Unused, expected, actual, issue, thumbnail);
            return wrongSize ? new(panel, name, State.Size, expected, actual, "请按整张画布导出，保留透明边", thumbnail) :
                new(panel, name, State.Ok, expected, actual, "画布和编号都符合", thumbnail);
        }
        catch (InvalidDataException e) { return Unused(e.Message); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or
            NotSupportedException or FormatException or InvalidOperationException or OutOfMemoryException or
            System.Runtime.InteropServices.ExternalException or OverflowException)
        {
            return Unused("图片损坏或暂时无法读取");
        }
    }

    private static string Preview(Image source)
    {
        double scale = Math.Min(1, Math.Min(144.0 / source.Width, 100.0 / source.Height));
        using var small = new Bitmap(Math.Max(1, (int)Math.Round(source.Width * scale)),
            Math.Max(1, (int)Math.Round(source.Height * scale)), PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(small))
        {
            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            graphics.DrawImage(source, new Rectangle(Point.Empty, small.Size));
        }
        using var output = new MemoryStream();
        small.Save(output, ImageFormat.Png);
        return Convert.ToBase64String(output.GetBuffer(), 0, (int)output.Length);
    }
}
