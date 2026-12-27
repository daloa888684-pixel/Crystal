// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace UiEditor.App;

/// <summary>照客户端 NPCDialog.Layout*.cs 的规矩画一页 NPC 对话。换算全用引擎自己的代码，字的粗细会有一点不同。</summary>
internal sealed class NpcPageRenderer(ImageStore images, Pictures pictures, string fontName = "Arial") : IDisposable
{
    private readonly Dictionary<string, Bitmap?> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly Font _small = new(fontName, 12, GraphicsUnit.Pixel);

    /// <summary>服务端物品库里的图标编号，没选物品库时返回 null。</summary>
    public Func<string, int?> ItemImage { get; set; } = _ => null;

    public Bitmap? Get(NpcImageRef? image)
    {
        if (image == null) return null;
        if (!image.IsFile) return pictures.Get(image.Library + "/" + image.Index);
        if (_files.TryGetValue(image.File, out var known)) return known;
        string relative = image.File.Replace('\\', Path.DirectorySeparatorChar);
        Bitmap? found = null;
        foreach (string folder in new[] { images.DataFolder.Length > 0 ? Path.Combine(images.DataFolder, "NpcUI") : "", images.PictureFolder }.Where(f => f.Length > 0))
            if (File.Exists(Path.Combine(folder, relative)))
                try { using var read = Image.FromFile(Path.Combine(folder, relative)); found = new Bitmap(read); break; }
                catch (Exception error) when (error is OutOfMemoryException or IOException or ArgumentException) { }
        return _files[image.File] = found;
    }

    public bool Exists(string reference) => Get(NpcImageRef.Parse(reference)) != null;
    public Size SizeOf(string reference) => Get(NpcImageRef.Parse(reference))?.Size ?? Size.Empty;

    private NpcImageRef? ImageOf(NpcElement element) => NpcImageRef.Parse(element.Tag.Get(element.Type == "BUTTON" ? element.Tag.Get("nimg") != null ? "nimg" : "img" : "img")) ??
        (element.Type == "IMG" && element.Tag.Get("item") is { Length: > 0 } item && ItemImage(item) is { } number ? new NpcImageRef { Library = "Items", Index = number } : null);

    /// <summary>写成变量的文字，预览时换成看得懂的字。</summary>
    private static string Shown(string? text) => text == null || !text.Contains("<$") ? text ?? "" :
        System.Text.RegularExpressions.Regex.Replace(text, @"<\$[^<>]*>", m => PropertyPane.VariableList.FirstOrDefault(v => v.Token.Equals(m.Value, StringComparison.OrdinalIgnoreCase)).Name ?? "变量");

    /// <summary>进度写的是变量时，预览按六成画。</summary>
    private static Rectangle PartOf(NpcLayoutTag tag, Size size)
    {
        if (tag.Get("value")?.Contains("<$") != true && tag.Get("max")?.Contains("<$") != true) return tag.BarPart(size);
        var sample = new NpcLayoutTag { Type = tag.Type, Attr = new(tag.Attr, StringComparer.OrdinalIgnoreCase) { ["value"] = "60", ["max"] = "100" } };
        return sample.BarPart(size);
    }

    private Font FontOf(NpcLayoutTag tag) => new(fontName, NpcLayout.FontPoints(tag.Get("size"), 9F) * 96 / 72,
        (tag.GetBool("bold") ? FontStyle.Bold : 0) | (tag.GetBool("underline") ? FontStyle.Underline : 0), GraphicsUnit.Pixel);

    /// <summary>每个标签占窗口里的哪一块（没有滚动时）。</summary>
    public Rectangle Bounds(NpcElement element, IReadOnlyList<NpcElement> all)
    {
        var tag = element.Tag;
        if (element.IsWindow) return new Rectangle(Point.Empty, NpcPage.WindowSize(all, SizeOf));
        Size size;
        if (element.Type == "TEXT")
        {
            using var font = FontOf(tag);
            int width = tag.GetInt("width");
            size = TextRenderer.MeasureText(Shown(tag.Get("text")), font, width > 0 ? new Size(width, int.MaxValue) : Size.Empty, width > 0 ? TextFormatFlags.WordBreak : TextFormatFlags.Default);
            if (width > 0) size = new Size(width, tag.GetInt("height", size.Height + 2));
        }
        else if (element.Type == "LAYOUT") size = element.IsList ? new Size(tag.GetInt("width", 200), tag.GetInt("height", 120)) : new Size(tag.GetInt("width", 50), tag.GetInt("height", 20));
        else
        {
            size = Get(ImageOf(element))?.Size ?? Size.Empty;
            if (size.IsEmpty && element.Type == "BUTTON")
            {
                using var font = FontOf(tag);
                var text = TextRenderer.MeasureText(Shown(tag.Get("text")), font);
                size = new Size(Math.Max(60, text.Width + 16), Math.Max(22, text.Height + 8));
            }
            else if (size.IsEmpty) size = new Size(40, 40);
            size = new Size(tag.GetInt("width", size.Width), tag.GetInt("height", size.Height));
        }
        var at = NpcPage.Place(element);
        if (NpcPage.ListOf(element, all) is { } list) at.Offset(NpcPage.Place(list));
        return new Rectangle(at.X, at.Y, Math.Clamp(size.Width, 1, 2000), Math.Clamp(size.Height, 1, 2000));
    }

    public Bitmap Render(IReadOnlyList<string> lines, NpcSay say, long time = 0, IReadOnlyDictionary<string, int>? scroll = null)
    {
        var elements = NpcPage.Elements(lines, say);
        var size = NpcPage.WindowSize(elements, SizeOf);
        var bitmap = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppRgb);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
        graphics.PixelOffsetMode = PixelOffsetMode.Half;
        graphics.Clear(Color.FromArgb(30, 24, 18));
        bool custom = NpcPage.OwnWindow(elements, SizeOf) != null;
        if (!custom) Frame(graphics, new Rectangle(0, 0, size.Width, size.Height), Color.FromArgb(120, 95, 60));
        foreach (var element in elements.Where(e => e.IsWindow)) Draw(graphics, element, elements, time, 0);

        if (!custom)
            using (var bold = new Font(fontName, 10F * 96 / 72, FontStyle.Bold, GraphicsUnit.Pixel))
                TextRenderer.DrawText(graphics, "NPC 名字", bold, new Point(30, 6), Color.BurlyWood, TextFormatFlags.NoPrefix);

        using (var font = new Font(fontName, 9F * 96 / 72, GraphicsUnit.Pixel))
        {
            int row = 0;
            foreach (string line in NpcPage.PlainLines(lines, say).Take(custom ? Math.Max(1, (size.Height - 44) / 18) : 8))
                TextRenderer.DrawText(graphics, Shown(line), font, new Point(8, 34 + row++ * 18), Color.White, TextFormatFlags.NoPrefix);
        }
        foreach (var element in elements.Where(e => !e.IsWindow))
        {
            var list = NpcPage.ListOf(element, elements);
            var state = graphics.Save();
            if (list != null) graphics.SetClip(Bounds(list, elements));
            Draw(graphics, element, elements, time, list != null && scroll?.TryGetValue(list.Tag.ListName()!, out int down) == true ? down : 0);
            graphics.Restore(state);
        }
        foreach (var list in elements.Where(e => e.IsList && e.Tag.GetBool("bar", true)))
        {
            var box = Bounds(list, elements);
            int view = box.Height, content = Content(list, elements);
            if (content <= view) continue;
            var (start, length) = NpcLayoutExtras.Thumb(view, view, content, scroll?.GetValueOrDefault(list.Tag.ListName()!) ?? 0);
            Fill(graphics, new Rectangle(box.Right - 8, box.Y, 8, view), Color.FromArgb(20, 14, 8));
            Fill(graphics, new Rectangle(box.Right - 8, box.Y + start, 8, length), Color.FromArgb(200, 160, 100));
        }
        var window = elements.LastOrDefault(e => e.IsWindow)?.Tag;
        var close = window?.CloseButton(size) ?? (true, null);
        if (close.Shown)
        {
            var at = close.At ?? new Point(size.Width - 27, 3);
            Fill(graphics, new Rectangle(at.X, at.Y, 22, 22), Color.FromArgb(120, 30, 20));
            TextRenderer.DrawText(graphics, "×", _small, new Rectangle(at.X, at.Y, 22, 22), Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
        return bitmap;
    }

    public int Content(NpcElement list, IReadOnlyList<NpcElement> all)
    {
        int top = NpcPage.Place(list).Y;
        return all.Where(e => e != list && NpcPage.ListOf(e, all) == list).Select(e => Bounds(e, all).Bottom - top).DefaultIfEmpty(0).Max();
    }

    private void Draw(Graphics graphics, NpcElement element, IReadOnlyList<NpcElement> all, long time, int scroll)
    {
        var tag = element.Tag;
        var box = Bounds(element, all);
        box.Y -= scroll;
        if (element.Type == "PANEL")
        {
            Fill(graphics, box, NpcLayout.ParseColour(tag.Get("color")) ?? Color.FromArgb(22, 16, 10));
            Frame(graphics, box, NpcLayout.ParseColour(tag.Get("bcolor")) ?? Color.FromArgb(200, 160, 100));
            return;
        }
        if (element.Type == "LAYOUT") return;
        if (element.Type == "TEXT")
        {
            Write(graphics, tag, box, NpcLayout.ParseColour(tag.Get("color")) ?? (tag.Link != null ? Color.Yellow : Color.White), tag.GetInt("width") > 0 ? TextFormatFlags.WordBreak : TextFormatFlags.Default);
            return;
        }

        var image = ImageOf(element);
        var bitmap = Get(image?.Next(tag.FrameAt(time)));
        if (bitmap == null)
        {
            if (element.Type == "BUTTON") { Fill(graphics, box, Color.FromArgb(48, 32, 16)); Frame(graphics, box, Color.FromArgb(200, 160, 100)); }
            else
            {
                using var brush = new HatchBrush(HatchStyle.WideUpwardDiagonal, Color.FromArgb(90, 120, 150, 180), Color.FromArgb(40, 60, 80, 100));
                graphics.FillRectangle(brush, box);
                TextRenderer.DrawText(graphics, tag.Get("img") ?? tag.Get("item") ?? "", _small, box, Color.LightSteelBlue, TextFormatFlags.EndEllipsis | TextFormatFlags.PreserveGraphicsClipping);
            }
        }
        else if (NpcGrid.Parse(tag.Get("grid")) is { } grid)
        {
            var part = tag.IsBar() ? PartOf(tag, box.Size) : new Rectangle(Point.Empty, box.Size);
            foreach (var (from, to) in grid.Pieces(bitmap.Size, part.Size)) Paint(from, new Rectangle(box.X + part.X + to.X, box.Y + part.Y + to.Y, to.Width, to.Height));
        }
        else
        {
            var part = tag.IsBar() ? PartOf(tag, bitmap.Size) : new Rectangle(Point.Empty, bitmap.Size);
            if (part is { Width: > 0, Height: > 0 }) Paint(part, new Rectangle(box.X + part.X, box.Y + part.Y, part.Width, part.Height));
        }
        if (element.Type == "BUTTON" && tag.Get("text") is { Length: > 0 })
            Write(graphics, tag, box, NpcLayout.ParseColour(tag.Get("color")) ?? Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);

        void Paint(Rectangle from, Rectangle to)
        {
            using var attributes = new ImageAttributes();
            // 发光：亮度当透明度用，黑的就看不见，和游戏里加亮的效果接近
            if (tag.GetBool("blend")) attributes.SetColorMatrix(new ColorMatrix([[1, 0, 0, .34F, 0], [0, 1, 0, .34F, 0], [0, 0, 1, .34F, 0], [0, 0, 0, 0, 0], [0, 0, 0, 0, 1]]));
            graphics.DrawImage(bitmap, to, from.X, from.Y, from.Width, from.Height, GraphicsUnit.Pixel, attributes);
        }
    }

    private void Write(Graphics graphics, NpcLayoutTag tag, Rectangle box, Color colour, TextFormatFlags flags)
    {
        using var font = FontOf(tag);
        flags |= TextFormatFlags.NoPrefix | TextFormatFlags.PreserveGraphicsClipping;
        string text = Shown(tag.Get("text"));
        if (tag.Type == "BUTTON" || tag.GetBool("outline", true))
            foreach (var (x, y) in new[] { (-1, 0), (1, 0), (0, -1), (0, 1) }) TextRenderer.DrawText(graphics, text, font, new Rectangle(box.X + x, box.Y + y, box.Width, box.Height), Color.Black, flags);
        TextRenderer.DrawText(graphics, text, font, box, colour, flags);
    }

    private static void Fill(Graphics graphics, Rectangle box, Color colour)
    {
        using var brush = new SolidBrush(colour);
        graphics.FillRectangle(brush, box);
    }

    private static void Frame(Graphics graphics, Rectangle box, Color colour)
    {
        Fill(graphics, box with { Height = 1 }, colour);
        Fill(graphics, box with { Width = 1 }, colour);
        Fill(graphics, new Rectangle(box.X, box.Bottom - 1, box.Width, 1), colour);
        Fill(graphics, new Rectangle(box.Right - 1, box.Y, 1, box.Height), colour);
    }

    public void Clear()
    {
        foreach (var bitmap in _files.Values) bitmap?.Dispose();
        _files.Clear();
    }

    public void Dispose()
    {
        Clear();
        _small.Dispose();
    }
}
