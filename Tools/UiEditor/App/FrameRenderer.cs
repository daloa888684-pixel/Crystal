// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using PatchConverter;

namespace UiEditor.App;

/// <summary>把图库里的图变成能画的 Bitmap，用过的留着。</summary>
internal sealed class Pictures(ImageStore store) : IDisposable
{
    private readonly Dictionary<string, Bitmap?> _bitmaps = new(StringComparer.OrdinalIgnoreCase);
    private long _bytes;

    public Bitmap? Get(string reference)
    {
        if (_bitmaps.TryGetValue(reference, out var known)) return known;
        var image = store.Get(reference);
        if (_bytes > 200_000_000) Clear();
        var bitmap = image == null ? null : Convert(image);
        _bytes += image?.Pixels.Length ?? 0;
        return _bitmaps[reference] = bitmap;
    }

    public static Bitmap Convert(Image32 image)
    {
        var bitmap = new Bitmap(image.Width, image.Height, PixelFormat.Format32bppArgb);
        var data = bitmap.LockBits(new Rectangle(0, 0, image.Width, image.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        for (int y = 0; y < image.Height; y++) Marshal.Copy(image.Pixels, y * image.Width * 4, data.Scan0 + y * data.Stride, image.Width * 4);
        bitmap.UnlockBits(data);
        return bitmap;
    }

    public void Clear()
    {
        foreach (var bitmap in _bitmaps.Values) bitmap?.Dispose();
        _bitmaps.Clear();
        _bytes = 0;
    }

    public void Dispose() => Clear();
}

/// <summary>
/// 照客户端 GameScene.ScriptUi*.cs 的画法画一个窗口：同样的摆放算法、颜色、描边、字号。
/// 客户端用显卡画，工具用 GDI+ 画，字的粗细会有一点不同，位置一样。
/// </summary>
internal sealed class FrameRenderer(Pictures pictures, string fontName = "Arial") : IDisposable
{
    private const TextFormatFlags Wrap = TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak;
    private const TextFormatFlags Center = Wrap | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter;
    private readonly Font _label = new(fontName, 8F * 96 / 72, GraphicsUnit.Pixel), _input = new(fontName, 10F * 96 / 72, GraphicsUnit.Pixel);

    /// <summary>窗口在屏幕上的位置和缩放，算法同客户端 Arrange。</summary>
    public static (Rectangle Bounds, float Scale) Place(UiWindow window, Size screen)
    {
        float scale = Math.Min(1F, Math.Min((screen.Width - 12F) / window.Width, (screen.Height - 12F) / window.Height));
        int Px(int units) => (int)Math.Round(units * scale);
        var size = new Size(Px(window.Width), Px(window.Height));
        int column = (int)window.Anchor % 3, row = (int)window.Anchor / 3;
        return (new Rectangle(
            Math.Clamp((screen.Width - size.Width) * column / 2 + Px(window.X), 0, screen.Width - size.Width),
            Math.Clamp((screen.Height - size.Height) * row / 2 + Px(window.Y), 0, screen.Height - size.Height),
            size.Width, size.Height), scale);
    }

    public static Rectangle Scale(Rectangle box, float scale, Point origin)
    {
        int Px(int units) => (int)Math.Round(units * scale);
        return new Rectangle(origin.X + Px(box.X), origin.Y + Px(box.Y), Math.Max(1, Px(box.Width)), Math.Max(1, Px(box.Height)));
    }

    public Bitmap RenderAlone(UiWindow window)
    {
        var bitmap = new Bitmap(window.Width + 2, window.Height + 2, PixelFormat.Format32bppRgb);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(Color.FromArgb(58, 66, 52));
        Draw(graphics, window, new Rectangle(1, 1, window.Width, window.Height), 1, _ => true);
        return bitmap;
    }

    public void Draw(Graphics graphics, UiWindow window, Rectangle bounds, float scale, Func<UiControl, bool> visible)
    {
        graphics.InterpolationMode = scale < 1 ? InterpolationMode.Bilinear : InterpolationMode.NearestNeighbor;
        graphics.PixelOffsetMode = PixelOffsetMode.Half;
        graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        Rectangle At(int x, int y, int width, int height) => Scale(new Rectangle(x, y, width, height), scale, bounds.Location);

        if (!window.Hud)
        {
            Fill(graphics, bounds, Color.FromArgb(245, 31, 28, 34));
            Frame(graphics, bounds, Color.FromArgb(195, 164, 109));
            Write(graphics, window.Title, At(20, 4, window.Width - 56, 24), Color.FromArgb(250, 222, 163), Center);
            Button(graphics, "×", At(window.Width - 28, 4, 22, 22));
        }
        foreach (var control in window.Controls.Where(visible)) Draw(graphics, control, Scale(control.Bounds, scale, bounds.Location));
    }

    private void Draw(Graphics graphics, UiControl control, Rectangle box)
    {
        string[] parts = control.Shown.Split('|', 2);
        string second = parts.Length > 1 ? parts[1] : "";
        switch (control.Command)
        {
            case "UITEXT": Write(graphics, control.Shown, box, Color.Gainsboro, Wrap); break;
            case "UIBUTTON": Button(graphics, control.Shown, box); break;
            case "UIIMAGE" or "UIICON": Picture(graphics, control.Shown, box, control.Shown); break;
            case "UIITEM":
                Fill(graphics, box, Color.FromArgb(44, 35, 28));
                Frame(graphics, box, Color.FromArgb(185, 145, 85));
                var inner = new Rectangle(box.X + 4, box.Y + 4, Math.Max(1, box.Width - 8), Math.Max(1, box.Height - 8));
                if (parts[0].Length > 0 && pictures.Get("Items/" + parts[0]) is { } item) graphics.DrawImage(item, inner);
                else Hint(graphics, inner, second);
                break;
            case "UIPROGRESS":
                string[] terms = control.Shown.Split('/');
                double part = terms.Length == 2 && double.TryParse(terms[0], out double value) && double.TryParse(terms[1], out double limit) && limit > 0 ? Math.Clamp(value / limit, 0, 1) : 0;
                Fill(graphics, box, Color.FromArgb(25, 29, 32));
                Fill(graphics, box with { Width = (int)(box.Width * part) }, Color.FromArgb(31, 102, 79));
                Frame(graphics, box, Color.FromArgb(107, 139, 119));
                Write(graphics, control.Shown.Replace("/", " / "), box, Color.Gainsboro, Center);
                break;
            case "UIINPUT":
                Fill(graphics, box, Color.FromArgb(26, 23, 25));
                Frame(graphics, box, Color.FromArgb(173, 146, 105));
                TextRenderer.DrawText(graphics, second, _input, box, Color.White, TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                break;
            case "UICHECK":
                Fill(graphics, box, Color.FromArgb(60, 48, 38));
                Frame(graphics, box, Color.FromArgb(140, 113, 76));
                Write(graphics, (parts[0] == "1" ? "[√] " : "[  ] ") + second, new Rectangle(box.X + 5, box.Y + 4, Math.Max(1, box.Width - 8), Math.Max(1, box.Height - 5)), Color.Gainsboro, Wrap);
                break;
            case "UILIST":
                Fill(graphics, box, Color.FromArgb(28, 34, 39));
                Frame(graphics, box, Color.FromArgb(127, 140, 144));
                string rows = string.Join(Environment.NewLine, control.Shown.Split('|').Take(Math.Max(1, (box.Height - 6) / 17)));
                Write(graphics, rows, new Rectangle(box.X + 5, box.Y + 3, Math.Max(1, box.Width - 10), Math.Max(1, box.Height - 6)), Color.Gainsboro, Wrap);
                break;
        }
    }

    private void Picture(Graphics graphics, string reference, Rectangle box, string caption)
    {
        if (pictures.Get(reference) is { } bitmap) graphics.DrawImage(bitmap, box);
        else Hint(graphics, box, caption);
    }

    /// <summary>找不到图时画个虚线框写上编号，免得看起来什么都没有。</summary>
    private void Hint(Graphics graphics, Rectangle box, string caption)
    {
        using var brush = new HatchBrush(HatchStyle.WideUpwardDiagonal, Color.FromArgb(70, 120, 150, 180), Color.FromArgb(40, 60, 80, 100));
        using var pen = new Pen(Color.FromArgb(150, 130, 160, 190)) { DashStyle = DashStyle.Dash };
        graphics.FillRectangle(brush, box);
        graphics.DrawRectangle(pen, box.X, box.Y, Math.Max(1, box.Width - 1), Math.Max(1, box.Height - 1));
        if (box.Width >= 24 && box.Height >= 12) TextRenderer.DrawText(graphics, caption, _label, box, Color.LightSteelBlue, Center | TextFormatFlags.EndEllipsis);
    }

    private void Button(Graphics graphics, string text, Rectangle box)
    {
        Fill(graphics, box, Color.FromArgb(65, 49, 37));
        Frame(graphics, box, Color.FromArgb(186, 150, 96));
        Write(graphics, text, box, Color.Gainsboro, Center);
    }

    private static void Fill(Graphics graphics, Rectangle box, Color color)
    {
        using var brush = new SolidBrush(color);
        graphics.FillRectangle(brush, box);
    }

    /// <summary>客户端的边线画在框外面一圈。</summary>
    private static void Frame(Graphics graphics, Rectangle box, Color color)
    {
        using var brush = new SolidBrush(color);
        graphics.FillRectangle(brush, box.X - 1, box.Y - 1, box.Width + 2, 1);
        graphics.FillRectangle(brush, box.X - 1, box.Bottom, box.Width + 2, 1);
        graphics.FillRectangle(brush, box.X - 1, box.Y - 1, 1, box.Height + 2);
        graphics.FillRectangle(brush, box.Right, box.Y - 1, 1, box.Height + 2);
    }

    /// <summary>客户端的字带一圈黑边，超出框的部分看不见。</summary>
    private void Write(Graphics graphics, string text, Rectangle box, Color color, TextFormatFlags flags)
    {
        if (text.Length == 0) return;
        var state = graphics.Save();
        graphics.SetClip(box, CombineMode.Intersect);
        flags |= TextFormatFlags.PreserveGraphicsClipping;
        foreach (var (x, y) in new[] { (1, 0), (0, 1), (2, 1), (1, 2) }) TextRenderer.DrawText(graphics, text, _label, Shift(x, y), Color.Black, flags);
        TextRenderer.DrawText(graphics, text, _label, Shift(1, 1), color, flags);
        graphics.Restore(state);

        Rectangle Shift(int x, int y) => new(box.X + x, box.Y + y, box.Width, box.Height);
    }

    /// <summary>字在这个框里放不放得下。放不下时返回大概需要的高度。</summary>
    public int? NeedsHeight(UiControl control)
    {
        if (control.Command is not ("UITEXT" or "UIBUTTON") || control.Shown.Length == 0) return null;
        var need = TextRenderer.MeasureText(control.Shown, _label, new Size(control.Bounds.Width, int.MaxValue), Wrap);
        return need.Height + 1 > control.Bounds.Height ? need.Height + 2 : null;
    }

    public void Dispose()
    {
        _label.Dispose();
        _input.Dispose();
    }
}
