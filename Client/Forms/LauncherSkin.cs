using Client;
using Client.MirGraphics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;

namespace Launcher;

public partial class AMain
{
    private sealed record ButtonImages(Bitmap Normal, Bitmap Hover, Bitmap Pressed);
    private ButtonImages _launchArt, _configArt, _closeArt;

    // 只在创建登录器时读一次。网页、更新和按钮的动作继续由原窗体负责。
    private void ApplyAppearance()
    {
        string root = ResourcePaths.Resolve(Settings.P_Client, "登录器");
        if (root == null)
        {
            SaveError($"登录器外观｜{Path.Combine(Settings.P_Client, "登录器")}｜不能使用链接目录，沿用自带外观");
            return;
        }
        if (!Directory.Exists(root)) return;

        var owned = new List<IDisposable>();
        Disposed += (_, _) => { foreach (var resource in owned) resource.Dispose(); };

        void Read(string name, Action<string> apply)
        {
            try
            {
                string path = ResourcePaths.Resolve(root, name);
                if (path == null) throw new InvalidDataException("不能使用链接");
                if (File.Exists(path)) apply(path);
            }
            catch (Exception error)
            {
                string reason = error is InvalidDataException ? error.Message : "文件损坏、被占用或无法读取";
                SaveError($"登录器外观｜{Path.Combine(root, name)}｜{reason}，沿用自带设置");
            }
        }

        Bitmap DecodeBitmap(string file, Size size)
        {
            byte[] pixels = InterfaceImages.Decode(file, size);
            var image = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppArgb);
            owned.Add(image);
            var data = image.LockBits(new Rectangle(Point.Empty, size), ImageLockMode.WriteOnly, image.PixelFormat);
            try { Marshal.Copy(pixels, 0, data.Scan0, pixels.Length); }
            finally { image.UnlockBits(data); }
            return image;
        }

        Bitmap LoadImage(string name, Size size)
        {
            Bitmap result = null;
            Read(name + ".png", file => result = DecodeBitmap(file, size));
            return result;
        }

        ButtonImages Button(PictureBox target, string stem, Size size)
        {
            var art = new ButtonImages(LoadImage(stem + "_普通", size), LoadImage(stem + "_悬停", size), LoadImage(stem + "_按下", size));
            if (art.Normal == null && art.Hover == null && art.Pressed == null) return null;
            target.SizeMode = PictureBoxSizeMode.StretchImage;
            if (art.Normal != null) target.Image = art.Normal;
            return art;
        }

        if (LoadImage("背景", new Size(804, 558)) is { } background)
        {
            BackgroundImageLayout = ImageLayout.Stretch;
            BackgroundImage = background;
        }
        _launchArt = Button(Launch_pb, "开始游戏", new Size(131, 56));
        _configArt = Button(Config_pb, "设置", new Size(22, 23));
        _closeArt = Button(Close_pb, "关闭", new Size(22, 23));

        Read("图标.png", file =>
        {
            var image = DecodeBitmap(file, new Size(32, 32));
            IntPtr handle = image.GetHicon();
            try
            {
                using var borrowed = System.Drawing.Icon.FromHandle(handle);
                var icon = (Icon)borrowed.Clone();
                owned.Add(icon);
                Icon = icon;
            }
            finally { DestroyIcon(handle); }
        });
        Read("标题.txt", ApplyTitle);
        Read("公告布局.txt", ApplyNoticeBounds);
    }

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr handle);

    private static string[] ReadLines(string path, int maximumBytes)
    {
        using var input = File.OpenRead(path);
        if (input.Length > maximumBytes) throw new InvalidDataException($"文件超过 {maximumBytes} 字节");
        byte[] bytes = new byte[(int)input.Length];
        input.ReadExactly(bytes);
        try
        {
            string text = new UTF8Encoding(false, true).GetString(bytes);
            return text.TrimStart('\uFEFF').TrimEnd('\r', '\n').ReplaceLineEndings("\n").Split('\n');
        }
        catch (DecoderFallbackException error)
        {
            int line = 1 + bytes.Take(Math.Max(0, error.Index)).Count(b => b == '\n');
            throw new InvalidDataException($"第 {line} 行｜请将文字保存为 UTF-8");
        }
    }

    private void ApplyTitle(string path)
    {
        string[] lines = ReadLines(path, 1024);
        if (lines.Length != 1) throw new InvalidDataException("第 2 行｜标题只能写一行");
        string title = lines[0];
        if (string.IsNullOrWhiteSpace(title) || title.Length > 32 || title.Any(char.IsControl))
            throw new InvalidDataException("第 1 行｜标题请写 1 到 32 个字，不要用控制字符");

        Text = title;
        // 无边框窗口没有系统标题栏。只画字，不增加会挡住拖动或区服名的控件。
        Movement_panel.Paint += (_, e) =>
        {
            var rect = new Rectangle(5, 0, Math.Max(1, Name_label.Left - 10), Movement_panel.Height);
            TextRenderer.DrawText(e.Graphics, title, Movement_panel.Font, rect, Color.White,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        };
    }

    private void ApplyNoticeBounds(string path)
    {
        string[] lines = ReadLines(path, LayoutFile.MaximumBytes);
        for (int i = 0; i < lines.Length; i++)
        {
            string row = lines[i].Split([';', '；'], 2)[0].Trim();
            if (row.Length == 0 || row.StartsWith('[')) continue;
            int equal = row.IndexOfAny(['=', '＝']);
            if (equal < 1 || row[..equal].Trim() is not ("位置" or "大小") ||
                row[(equal + 1)..].Trim() == "随图")
                throw new InvalidDataException($"第 {i + 1} 行｜公告区只能写位置或大小，请填两个整数");
        }
        var layout = LayoutFile.Parse(lines,
            (line, reason) => throw new InvalidDataException($"第 {line} 行｜{reason}"));
        var panel = layout.Find("公告");
        foreach (var (name, section) in layout.Sections)
            if (name != "公告") throw new InvalidDataException($"第 {section.Line} 行｜公告布局只识别 [公告] 段");
        if (panel == null || panel.Location == null && panel.Size == null)
            throw new InvalidDataException($"第 {panel?.Line ?? 1} 行｜请在 [公告] 下写位置或大小");
        Point origin = panel.Location ?? new Point(11, 53);
        Size size = panel.Size ?? new Size(782, 403);
        if (origin.X < 0 || origin.Y < 49 || origin.X >= 804 || origin.Y >= 470)
            throw new InvalidDataException($"第 {panel.LocationLine} 行｜公告位置不能超出窗口或盖住上方按钮和下方进度");
        if (origin.X + size.Width > 804 || origin.Y + size.Height > 470)
            throw new InvalidDataException($"第 {(panel.SizeLine > 0 ? panel.SizeLine : panel.LocationLine)} 行｜公告区超出可用范围");

        int X(int value) => (int)Math.Round(value * ClientSize.Width / 804d);
        int Y(int value) => (int)Math.Round(value * ClientSize.Height / 558d);
        var area = Rectangle.FromLTRB(X(origin.X), Y(origin.Y), X(origin.X + size.Width), Y(origin.Y + size.Height));
        Main_browser.MaximumSize = area.Size;
        Main_browser.Bounds = area;
    }
}
