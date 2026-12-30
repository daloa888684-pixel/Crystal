// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing;
using PatchConverter;

namespace UiEditor;

public enum PictureGroup { Bottom, Bag, Chat, MiniMap }
public sealed record PanelPicture(PictureGroup Group, int Number, Size Size, string Library, int Index)
{
    public string FileName => $"{Number}.png";
    public string Reference => $"{Library}/{Index}";
    public string Description => $"{FileName}   {Size.Width}×{Size.Height}   {Reference}";
}

/// <summary>编号图是预览的外观，写布局仍用客户端能找到的原图库和图号。</summary>
public sealed class BuiltInPictures
{
    private static readonly Dictionary<(PictureGroup, string, int), PanelPicture> BySource = [];
    public static IReadOnlyList<PanelPicture> All { get; }
    public static PanelPicture? Find(PictureGroup group, string library, int index) =>
        BySource.GetValueOrDefault((group, library.ToUpperInvariant(), index));

    private readonly Dictionary<int, Image32> _images = [];
    public string Folder { get; }
    public IReadOnlyDictionary<int, string> Problems { get; }
    public Image32? Get(int number) => _images.GetValueOrDefault(number);

    /// <summary>与客户端 GetTrueSize 一致。检查文件用整张画布，自动大小用非透明区域。</summary>
    public static Size VisibleSize(Image32 image)
    {
        int left = image.Width, top = image.Height, right = -1, bottom = -1;
        for (int y = 0; y < image.Height; y++)
            for (int x = 0; x < image.Width; x++)
                if (image.Pixels[(y * image.Width + x) * 4 + 3] != 0)
                {
                    left = Math.Min(left, x);
                    top = Math.Min(top, y);
                    right = Math.Max(right, x);
                    bottom = Math.Max(bottom, y);
                }
        return right < 0 ? new(image.Width, image.Height) : new(right - left + 1, bottom - top + 1);
    }

    public BuiltInPictures(string folder)
    {
        Folder = Path.GetFullPath(folder);
        var issues = new Dictionary<int, string>();
        Problems = issues;
        foreach (var entry in All)
        {
            string path = Path.Combine(Folder, entry.FileName);
            if (!File.Exists(path)) { issues[entry.Number] = "缺图"; continue; }
            try
            {
                // 先核对原画布，再解码。透明边也占尺寸，坏图不影响其他编号。
                using var stream = File.OpenRead(path);
                ReadPicture(entry, stream, path, issues);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or UserException or InvalidDataException or OverflowException)
            {
                issues[entry.Number] = $"读不出这张图，{e.Message}";
            }
        }
    }

    private void ReadPicture(PanelPicture entry, Stream stream, string path, Dictionary<int, string> issues)
    {
        Span<byte> magic = stackalloc byte[8];
        if (stream.ReadAtLeast(magic, 8, false) != 8 || !magic.SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }))
        {
            issues[entry.Number] = "不是 PNG 或文件已损坏";
            return;
        }
        var (width, height) = ImageReader.ReadSize(path);
        if (entry.Size != new Size(width, height))
        {
            issues[entry.Number] = $"尺寸不对，实际 {width}×{height}，应为 {entry.Size.Width}×{entry.Size.Height}";
            return;
        }
        _images.Add(entry.Number, ImageReader.Read(path));
    }

    // 以图库、原图号和所属窗口共同定位，同一关闭图在背包和聊天设置有各自的编号。
    static BuiltInPictures()
    {
        const string p = "Prguse", p2 = "Prguse2", title = "Title", ui = "UI_32bit";
        var group = PictureGroup.Bottom;
        void Add(int number, int width, int height, string library, int source, int frames = 1)
        {
            for (int i = 0; i < frames; i++)
                BySource.Add((group, library.ToUpperInvariant(), source + i),
                    new(group, number + i, new Size(width, height), library, source + i));
        }

        Add(30000, 1024, 152, p, 1);
        for (int i = 0; i < 5; i++)
            Add(30001 + 4 * i, 20, 20, p, 1900 + 3 * i, 3);
        Add(30021, 40, 38, p, 826, 3);
        Add(30025, 40, 40, p, 1960, 3);
        Add(30601, 1024, 152, p, 2);
        Add(30602, 68, 96, p, 12);
        Add(30603, 72, 104, p, 13);
        Add(30604, 104, 80, p, 4);
        Add(30605, 104, 80, p, 6);
        Add(30606, 1004, 8, p, 8);
        Add(30607, 76, 12, p, 76);
        Add(30608, 76, 12, ui, 473);
        Add(30609, 76, 12, ui, 472);

        group = PictureGroup.Bag;
        Add(31000, 316, 236, title, 196);
        Add(31001, 72, 24, title, 737);
        Add(31005, 72, 24, title, 738);
        Add(31008, 72, 24, title, 169);
        Add(31009, 72, 24, title, 739);
        Add(31013, 48, 25, title, 483, 3);
        Add(31017, 24, 21, p2, 360, 3);
        Add(31021, 16, 15, p2, 366, 3);
        Add(31601, 72, 24, title, 197);
        Add(31602, 72, 24, title, 168);
        Add(31604, 72, 24, title, 198);
        Add(31605, 84, 6, p, 24);
        Add(31606, 84, 6, ui, 471);
        Add(31607, 84, 6, ui, 470);
        Add(31608, 148, 32, p2, 307);
        foreach (var layout in new[] { BagLayoutKind.Tall, BagLayoutKind.Square, BagLayoutKind.Wide })
            Add(31608 + (int)layout, BagLayouts.Shape(layout).Size.Width, BagLayouts.Shape(layout).Size.Height, "单页", (int)layout);
        // 格子动画每一帧的画布不同。
        Size[] frames = [new(8, 7), new(16, 15), new(24, 22), new(28, 28), new(32, 30),
            new(24, 25), new(24, 21), new(16, 15), new(8, 7)];
        for (int i = 0; i < frames.Length; i++)
            Add(31612 + i, frames[i].Width, frames[i].Height, p, 410 + i);

        group = PictureGroup.Chat;
        Add(34000, 632, 68, p, 2221);
        Add(34001, 12, 8, p, 2018, 3);
        Add(34005, 12, 6, p, 2021, 3);
        Add(34009, 12, 6, p, 2024, 3);
        Add(34013, 12, 8, p, 2027, 3);
        Add(34017, 8, 14, p, 2015, 3);
        Add(34021, 24, 13, p, 2036, 3);
        Add(34025, 24, 13, p, 2039, 3);
        Add(34029, 24, 13, p, 2042, 3);
        Add(34033, 24, 13, p, 2045, 3);
        Add(34041, 24, 13, p, 2051, 3);
        Add(34045, 24, 13, p, 2054, 3);
        Add(34049, 24, 13, p, 2004, 3);
        Add(34053, 24, 13, p, 2063, 3);
        Add(34057, 24, 13, p, 2057, 3);
        Add(34061, 24, 13, p, 2060, 3);
        Add(34065, 72, 24, title, 463);
        Add(34067, 72, 24, title, 462);
        Add(34069, 72, 24, title, 464);
        Add(34071, 72, 24, title, 465);
        Add(34073, 24, 21, p2, 360, 3);
        Add(34077, 60, 25, title, 471, 2);
        Add(34079, 60, 25, title, 470);
        Add(34081, 60, 25, title, 474, 2);
        Add(34083, 60, 25, title, 473);
        Add(34085, 16, 12, p, 2087);
        Add(34089, 16, 13, p, 2071);
        Add(34093, 16, 13, p, 2075);
        Add(34097, 16, 13, p, 2073);
        Add(34101, 16, 13, p, 2085);
        Add(34105, 16, 13, p, 2077);
        Add(34113, 16, 13, p, 2081);
        Add(34117, 16, 13, p, 2083);
        Add(34601, 632, 68, p, 2220);
        Add(34602, 632, 116, p, 2224);
        Add(34603, 632, 116, p, 2223);
        Add(34604, 632, 164, p, 2227);
        Add(34605, 632, 164, p, 2226);
        Add(34606, 408, 67, p, 2201);
        Add(34607, 408, 67, p, 2200);
        Add(34608, 408, 115, p, 2204);
        Add(34609, 408, 115, p, 2203);
        Add(34610, 408, 163, p, 2207);
        Add(34611, 408, 163, p, 2206);
        Add(34612, 4, 21, p, 2012);
        Add(34613, 4, 69, p, 2013);
        Add(34614, 4, 116, p, 2014);
        Add(34615, 632, 16, p, 2034);
        Add(34616, 408, 16, p, 2035);
        Add(34617, 224, 180, title, 466, 2);
        Add(34621, 16, 13, p, 2086);
        Add(34622, 16, 13, p, 2070);
        Add(34623, 16, 13, p, 2074);
        Add(34624, 16, 13, p, 2072);
        Add(34625, 16, 13, p, 2084);
        Add(34626, 16, 13, p, 2076);
        Add(34628, 16, 13, p, 2080);
        Add(34629, 16, 13, p, 2082);

        group = PictureGroup.MiniMap;
        Add(35000, 128, 154, p, 2090);
        Add(35001, 20, 20, p, 2099, 3);
        Add(35005, 20, 20, p, 2096, 3);
        Add(35009, 16, 15, p, 2102, 3);
        Add(35601, 128, 45, p, 2091);
        Add(35602, 20, 18, p, 544);
        Add(35603, 20, 20, p, 2093);
        Add(35604, 20, 20, p, 2095);
        Add(35605, 20, 20, p, 2094);
        Add(35606, 20, 20, p, 2092);
        All = BySource.Values.OrderBy(x => x.Number).ToArray();
    }
}
