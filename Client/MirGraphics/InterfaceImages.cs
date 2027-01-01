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

    private static string _root, _preview;
    private static Action<string> _report;
    private static bool _fromLogin;

    internal string LayoutDirectory { get; }
    internal EntrySkin Entry { get; private init; }
    /// <summary>这套界面自带的图库，没有就是空。</summary>
    internal VersionPictures Pictures { get; private init; }
    private ImageNumbers Numbers { get; init; }
    internal bool AnySize => Numbers?.AnySize == true;
    private readonly string _directory;
    private readonly Action<string> _log;
    // 一次选择期间连缺图也记住，不在每次绘制时打开文件。
    private readonly Dictionary<int, Frame> _frames = new();

    internal CombatAppearance Combat { get; }

    private InterfaceImages(string skin, string images, string layouts)
    {
        _directory = images;
        LayoutDirectory = layouts;
        _log = _report;
        Combat = new CombatAppearance(this, skin, _log);
    }

    internal static void Configure(InIReader settings, string root, Action<string> log)
    {
        _root = root;
        _report = log;
        _fromLogin = false;
        string name = settings.ReadString("Layout", "Skin", "");
        _preview = string.IsNullOrWhiteSpace(name) ? null : name;
        string error = Select(_preview);
        if (error == null) return;
        _preview = null;
        settings.ReportInvalid("Layout", "Skin", error);
    }

    internal static void SelectForLogin(string name)
    {
        if (name == null)
        {
            RestorePreview();
            return;
        }
        _fromLogin = true;
        if (Select(name) is { } error) _report?.Invoke("登录界面｜" + error);
    }

    internal static void RestorePreview()
    {
        if (!_fromLogin) return;
        _fromLogin = false;
        if (Select(_preview) is { } error) _report?.Invoke("界面预览｜" + error);
    }

    private static string Select(string name)
    {
        Current?.Dispose();
        Current = null;
        LayoutStore.Forget();
        if (name == null || name == InterfaceSetName.BuiltIn) return null;
        if (!InterfaceSetName.Valid(name)) return "界面套名只能是一个文件夹名，已使用自带界面";

        try
        {
            string root = ResourcePaths.Resolve(_root, Path.Combine("界面", name));
            string images = ResourcePaths.Resolve(root, "图");
            string layouts = ResourcePaths.Resolve(root, LayoutStore.DirectoryName);
            var entry = root == null ? null : EntrySkin.Open(root, _report);
            if (!Directory.Exists(images)) images = null;
            if (!Directory.Exists(layouts)) layouts = null;
            string pictures = ResourcePaths.Resolve(root, VersionPictures.DirectoryName), table = ResourcePaths.Resolve(root, ImageNumbers.FileName);
            if (!Directory.Exists(pictures)) pictures = null;
            if (images == null && layouts == null && pictures == null && entry == null)
                return $"找不到可用的界面目录「界面\\{name}」里的图、图库、布局或启动文件，已使用自带界面";
            var numbers = File.Exists(table) ? ImageNumbers.Load(table, (line, text) =>
                _report?.Invoke($"配置报错｜{table}｜{(line > 0 ? $"第 {line} 行｜" : "")}{text}")) : null;
            Current = new InterfaceImages(root, images, layouts)
            {
                Entry = entry,
                Numbers = numbers,
                Pictures = pictures == null ? null : new VersionPictures(pictures, numbers, _report)
            };
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return $"不能读取界面目录「界面\\{name}」，已使用自带界面";
        }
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
            var canvas = id.Canvas;
            byte[] pixels;
            if (File.Exists(file))
            {
                if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("不使用链接文件");
                if (Numbers?.AnySize == true)
                {
                    using var stream = File.OpenRead(file);
                    canvas = PictureFolder.Measure(stream);
                    if (canvas.Width > Settings.ScreenWidth || canvas.Height > Settings.ScreenHeight)
                        throw new InvalidDataException($"图有 {canvas.Width}×{canvas.Height}，比屏幕还大");
                    pixels = PictureFolder.Decode(stream, canvas, false);
                }
                else pixels = Decode(file, canvas);
            }
            else
            {
                // 静态背景只补登录首帧，开门动画、按钮和后续帧仍按原编号取。
                pixels = id.Number == 39000 ? Entry?.Picture(EntrySkin.Background) : null;
                if (pixels == null) return _frames[id.Number] = null;
            }
            return _frames[id.Number] = new Frame
            {
                Texture = new MImage { Width = (short)canvas.Width, Height = (short)canvas.Height },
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

    private readonly HashSet<int> _missing = new(), _tooBig = new();
    private readonly Dictionary<int, Size?> _sizes = new();

    /// <summary>「图」文件夹里这张图多大。只读文件头，不为了问个大小就解整张图。</summary>
    private Size? FolderSize(int number)
    {
        if (_sizes.TryGetValue(number, out var known)) return known;
        Size? size = null;
        string file = _directory == null ? null : Path.Combine(_directory, number + ".png");
        if (File.Exists(file))
            try
            {
                using var stream = File.OpenRead(file);
                size = PictureFolder.Measure(stream);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException) { }
        return _sizes[number] = size;
    }

    /// <summary>换上的图在这一点透不透明。没换就是空，按自带图算；「图」文件夹里的图整块都算。</summary>
    internal bool? VisiblePixel(MirImageControl control, Point point)
    {
        if (Numbers == null) return null;
        var id = ForControl(control);
        if (Mapped(id, out var library, out int index)) return library.VisiblePixel(index, point, true);
        return id.Number != 0 && Numbers.AnySize && FolderSize(id.Number) != null && Get(id) != null ? true : null;
    }

    /// <summary>换上的整张底图有多大。</summary>
    internal Size? SizeOf(InterfaceImageId id)
    {
        if (Numbers == null || id.Number == 0) return null;
        if (Mapped(id, out var library, out int index)) return library.GetSize(index);
        // 已经知道这张坏了的，照自带图的大小
        return Numbers.AnySize && !(_frames.TryGetValue(id.Number, out var frame) && frame == null) ? FolderSize(id.Number) : null;
    }

    /// <summary>「图号对照」里给这个界面编号指了哪张图。没指、或者那张图不在，就是假，照旧用「图」文件夹和自带图。</summary>
    private bool Mapped(InterfaceImageId id, out MLibrary library, out int index)
    {
        library = null;
        index = 0;
        if (id.Number == 0 || Numbers == null || !Numbers.Images.TryGetValue(id.Number, out var target) || _missing.Contains(id.Number)) return false;
        index = target.Index;
        library = Pictures?.Find(target.Library) ?? LayoutStore.BuiltInLibrary(target.Library);
        if (library?.GetSize(index) is { Width: > 0, Height: > 0 } size)
        {
            // 比屏幕大的控件整个不会画，还会挡住鼠标。换了分辨率可能又放得下，所以不记成缺图
            if (size.Width <= Settings.ScreenWidth && size.Height <= Settings.ScreenHeight) return true;
            if (_tooBig.Add(id.Number))
                _log($"界面图片｜{ImageNumbers.FileName}｜{id.Number} 指到的「{target.Library},{target.Index}」有 {size.Width}×{size.Height}，比屏幕 {Settings.ScreenWidth}×{Settings.ScreenHeight} 还大，用自带图");
            return false;
        }
        _missing.Add(id.Number);
        _log($"界面图片｜{ImageNumbers.FileName}｜{id.Number} 指到「{target.Library},{target.Index}」，{(library == null ? "没有这个图库" : "图库里没有这张图")}，用自带图");
        return false;
    }

    /// <summary>这个编号现在有没有换上的图。</summary>
    internal bool Has(InterfaceImageId id) => Mapped(id, out _, out _) || Get(id) != null;

    /// <summary>换上的图和自带的不一样大时，控件跟着新图走。没换、或者只按原尺寸换，返回空。</summary>
    internal Size? SizeFor(MirImageControl control)
    {
        return Numbers == null ? null : SizeOf(ForControl(control));
    }

    private MImage Prepare(InterfaceImageId id)
    {
        if (Mapped(id, out var library, out int index))
        {
            MImage picture;
            try { picture = library.Prepare(index); }
            catch (Exception error) when (error is SlimDX.SlimDXException or InvalidDataException or IOException or OutOfMemoryException)
            {
                _missing.Add(id.Number);
                _log($"界面图片｜{ImageNumbers.FileName}｜{id.Number} 的图建不出来，用自带图");
                return null;
            }
            if (picture != null) picture.CleanTime = CMain.Time + Settings.CleanDelay;
            return picture;
        }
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
        // 行会权限包会把公告编辑按钮的常态从 560 切到 85。两种状态共用编辑图。
        if (control.SkinPanel == InterfacePanel.Guild && control.Library == Libraries.Prguse && index == 85)
            index = 560;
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

    internal bool TryDrawFill(InterfaceImageId id, Point point, int width)
    {
        var image = Prepare(id);
        if (image == null) return false;
        width = Math.Clamp(width, 0, id.Canvas.Width);
        if (width > 0)
            DXManager.Draw(image.Image, new Rectangle(0, 0, width, id.Canvas.Height),
                new Vector3(point.X, point.Y, 0), Color.White);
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

    internal bool TryDrawPanel(InterfacePanel panel, MirControl window, int style = 0)
    {
        var image = Prepare(InterfaceImageIds.Find(panel, "画布", style));
        if (image == null) return false;
        Draw(image, window.DisplayLocation, Color.White, window.Opacity, false, 1F);
        return true;
    }

    internal bool TryDrawPage(InterfaceImageId id, Point point)
    {
        var image = Prepare(id);
        if (image == null) return false;
        DXManager.Draw(image.Image, new Rectangle(0, 0, image.Width, image.Height), new Vector3(point.X, point.Y, 0), Color.White);
        return true;
    }

    public void Dispose()
    {
        foreach (var frame in _frames.Values)
            if (frame?.Texture.TextureValid == true) frame.Texture.DisposeTexture();
        _frames.Clear();
        Pictures?.Dispose();
    }
}
