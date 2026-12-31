using System.Buffers.Binary;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Client.MirControls;
using SlimDX;

namespace Client.MirGraphics;

/// <summary>只替换有标记的界面控件的绘制。原库仍负责尺寸、锚点、点击和回退。</summary>
internal sealed class InterfaceImages : IDisposable
{
    internal static InterfaceImages Current { get; private set; }

    internal EntrySkin Entry { get; private init; }
    private readonly string _directory;
    private readonly Action<string> _log;
    // 一次选择期间连缺图也记住，不在每次绘制时打开文件。
    private readonly Dictionary<int, Frame> _frames = new();

    private InterfaceImages(string directory, Action<string> log)
    {
        _directory = directory;
        _log = log;
    }

    internal static void Configure(InIReader settings, string root, Action<string> log)
    {
        Current?.Dispose();
        Current = null;
        string name = settings.ReadString("Layout", "Skin", "");
        if (string.IsNullOrWhiteSpace(name)) return;
        if (!ValidName(name))
        {
            settings.ReportInvalid("Layout", "Skin", "界面套名只能是一个文件夹名，已使用自带图");
            return;
        }

        try
        {
            string directory = root;
            foreach (string part in new[] { "界面", name })
            {
                directory = Path.Combine(directory, part);
                if (!Directory.Exists(directory) || (File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
                {
                    settings.ReportInvalid("Layout", "Skin", $"找不到可用的界面目录「界面\\{name}\\图」，已使用自带图");
                    return;
                }
            }
            var entry = EntrySkin.Open(directory, log);
            string images = ResourcePaths.Resolve(directory, "图");
            if (!Directory.Exists(images))
            {
                if (entry == null || images == null)
                    settings.ReportInvalid("Layout", "Skin", $"找不到可用的界面目录「界面\\{name}\\图」，已使用自带图");
                images = null;
            }
            if (images != null || entry != null)
                Current = new InterfaceImages(images, log) { Entry = entry };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            settings.ReportInvalid("Layout", "Skin", "不能读取界面目录，已使用自带图");
        }
    }

    private static bool ValidName(string name)
    {
        if (name.Length > 255 || name != name.Trim() || name.EndsWith('.') ||
            name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return false;
        string device = name.Split('.')[0].TrimEnd().ToUpperInvariant();
        if (device is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$") return false;
        return !(device.Length == 4 && (device.StartsWith("COM") || device.StartsWith("LPT")) &&
            "123456789¹²³".Contains(device[3]));
    }

    internal sealed class Frame
    {
        internal MImage Texture;
        internal byte[] Pixels;
    }

    internal Frame Get(InterfaceImageId id)
    {
        if (id.Number == 0) return null;
        if (_frames.TryGetValue(id.Number, out var frame) &&
            (frame == null || frame.Texture.TextureValid || frame.Pixels != null)) return frame;

        // 设备重置或长时间没用后，旧纹理由 DXManager 释放，下次绘制再读。
        try
        {
            string file = _directory == null ? null : Path.Combine(_directory, id.Number + ".png");
            byte[] pixels;
            if (File.Exists(file))
            {
                if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("不使用链接文件");
                pixels = Decode(file, id.Canvas);
            }
            else
            {
                // 静态背景只补登录首帧，开门动画、按钮和后续帧仍按原编号取。
                pixels = id.Number == 39000 ? Entry?.Picture(EntrySkin.Background) : null;
                if (pixels == null) return _frames[id.Number] = null;
            }
            return _frames[id.Number] = new Frame
            {
                Texture = new MImage { Width = (short)id.Canvas.Width, Height = (short)id.Canvas.Height },
                Pixels = pixels
            };
        }
        catch (Exception ex)
        {
            Reject(id.Number, ex is InvalidDataException ? ex.Message : "读取图片失败");
            return null;
        }
    }

    private void Reject(int number, string reason)
    {
        _frames[number] = null;
        if (number == 39000 && Entry != null && (_directory == null || !File.Exists(Path.Combine(_directory, "39000.png"))))
            Entry.Reject(EntrySkin.Background, reason);
        else
            _log($"界面图片｜{Path.Combine(_directory, number + ".png")}｜{reason}，用自带图");
    }

    internal static byte[] Decode(string path, Size size)
    {
        using var file = File.OpenRead(path);
        // 先限制文件和画布，再交给解码器，不能按输入文件声明的任意尺寸分配。
        if (file.Length < 45 || file.Length > 4L * size.Width * size.Height + 1048576)
            throw new InvalidDataException("PNG 文件长度异常");
        Span<byte> header = stackalloc byte[24];
        file.ReadExactly(header);
        if (BinaryPrimitives.ReadUInt64BigEndian(header) != 0x89504E470D0A1A0A ||
            BinaryPrimitives.ReadUInt32BigEndian(header[8..]) != 13 ||
            !header[12..16].SequenceEqual("IHDR"u8))
            throw new InvalidDataException("不是 PNG 文件");
        if (BinaryPrimitives.ReadInt32BigEndian(header[16..]) != size.Width ||
            BinaryPrimitives.ReadInt32BigEndian(header[20..]) != size.Height)
            throw new InvalidDataException($"尺寸应为 {size.Width}×{size.Height}，包括透明边");
        file.Seek(-12, SeekOrigin.End);
        file.ReadExactly(header[..12]);
        if (BinaryPrimitives.ReadUInt32BigEndian(header) != 0 ||
            BinaryPrimitives.ReadUInt64BigEndian(header[4..]) != 0x49454E44AE426082)
            throw new InvalidDataException("PNG 结尾不完整");
        file.Position = 0;
        using var image = (Bitmap)Image.FromStream(file, false, true);
        if (image.Size != size) throw new InvalidDataException("图片尺寸和文件头不符");
        int stride = size.Width * 4;
        var pixels = new byte[stride * size.Height];
        var data = image.LockBits(new Rectangle(Point.Empty, size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (int y = 0; y < size.Height; y++)
                Marshal.Copy(data.Scan0 + y * data.Stride, pixels, y * stride, stride);
        }
        finally { image.UnlockBits(data); }
        return pixels;
    }

    private MImage Prepare(InterfaceImageId id)
    {
        var frame = Get(id);
        if (frame == null) return null;
        var texture = frame.Texture;
        if (!texture.TextureValid)
        {
            try
            {
                texture.CreateTexture(new ImageData(frame.Pixels, null));
                frame.Pixels = null;
            }
            catch
            {
                Reject(id.Number, "建立纹理失败");
                return null;
            }
        }
        texture.CleanTime = CMain.Time + Settings.CleanDelay;
        return texture;
    }

    private static InterfaceImageId Match(InterfacePanel panel, MLibrary library, int index,
        bool pressed = false, bool hovered = false, int slot = 0)
    {
        string source = library == Libraries.Prguse ? "Prguse" :
            library == Libraries.Prguse2 ? "Prguse2" : library == Libraries.Title ? "Title" :
            library == Libraries.UI_32bit ? "UI_32bit" : library == Libraries.ChrSel ? "ChrSel" : null;
        return InterfaceImageIds.Find(panel, source, index, pressed, hovered, slot);
    }

    internal static InterfaceImageId ForControl(MirImageControl control)
    {
        bool hovered = control.Enabled && MirControl.MouseControl == control;
        bool pressed = hovered && MirControl.ActiveControl == control;
        int index = control.Index;
        // 只切换 PNG 编号，不动原控件的尺寸、命中或自带图。
        if (control.SkinPanel == InterfacePanel.Chat && Settings.TransparentChat &&
            index is 2201 or 2204 or 2207 or 2221 or 2224 or 2227) index--;
        return Match(control.SkinPanel, control.Library, index, pressed, hovered, control.SkinSlot);
    }

    internal bool TryDraw(MirImageControl control)
    {
        var image = Prepare(ForControl(control));
        if (image == null) return false;
        Draw(image, control.DisplayLocation, control.ForeColour, control.Opacity, control.Blending, control.BlendingRate);
        return true;
    }

    // 直接绘制的技能条、人物叠光等仍使用各自原图的偏移与混合方式。
    internal bool TryDrawLayer(InterfacePanel panel, MLibrary library, int index, Point point,
        bool useOffset = false, float opacity = 1F, bool blend = false)
    {
        var image = Prepare(Match(panel, library, index));
        if (image == null) return false;
        if (useOffset) point.Offset(library.GetOffSet(index));
        Draw(image, point, Color.White, opacity, blend, 1F);
        return true;
    }

    private static void Draw(MImage image, Point point, Color colour, float opacity, bool blend, float rate)
    {
        var position = new Vector3(point.X, point.Y, 0);
        var bounds = new Rectangle(0, 0, image.Width, image.Height);
        if (blend)
        {
            bool old = DXManager.Blending;
            DXManager.SetBlend(true, rate);
            try { DXManager.Draw(image.Image, bounds, position, colour); }
            finally { DXManager.SetBlend(old); }
        }
        else DXManager.DrawOpaque(image.Image, bounds, position, colour, opacity);
    }

    internal static void DrawPart(InterfacePanel panel, MLibrary library, int index, Rectangle part, Point point)
    {
        var image = Current?.Prepare(Match(panel, library, index));
        if (image == null)
        {
            library.Draw(index, part, point, Color.White, false);
            return;
        }

        part.Intersect(new Rectangle(0, 0, image.Width, image.Height));
        if (part.Width > 0 && part.Height > 0)
            DXManager.Draw(image.Image, part, new Vector3(point.X, point.Y, 0), Color.White);
    }

    internal bool TryDrawPage(InterfaceImageId id, Point point)
    {
        var image = Prepare(id);
        if (image == null) return false;
        DXManager.Draw(image.Image, new Rectangle(Point.Empty, id.Canvas), new Vector3(point.X, point.Y, 0), Color.White);
        return true;
    }

    public void Dispose()
    {
        foreach (var frame in _frames.Values)
            if (frame?.Texture.TextureValid == true) frame.Texture.DisposeTexture();
        _frames.Clear();
    }
}
