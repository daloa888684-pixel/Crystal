using Client.MirGraphics.Shanda;
using Client.MirObjects;
using System.Globalization;
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("ResourceLayers.Tests")]

namespace Client.MirGraphics;

internal readonly record struct ImageData(byte[] Pixels, byte[] Mask);

// 各路径由客户端指定。只有明确提供了原版库的绑定才会使用原版图号。
// 换算返回负数表示该图不在绑定范围内。没有换算时两库同号。
internal sealed record ResourceRoute(string EnginePatch = null, string OriginalPatch = null,
    string Original = null, Func<int, int> OriginalIndex = null);

/// <summary>同一图号的测量、命中与各绘制入口共用一个选择次序。</summary>
internal sealed class ResourceLayers : IDisposable
{
    private readonly CrystalLibrary _patch, _originalPatch, _engine;
    private readonly ShandaLibrary _original;
    private readonly Func<int, int> _map;
    private readonly Dictionary<int, MImage> _originalImages;
    public FrameSet Frames { get; }
    internal bool HasOriginal => _originalPatch != null || _original != null;

    public ResourceLayers(string engine, ResourceRoute route, Action<string> log)
    {
        _engine = CrystalLibrary.Open(engine, false, log);
        Frames = _engine?.Frames;
        if (route == null) return;
        _patch = CrystalLibrary.Open(route.EnginePatch, true, log);
        if (!string.Equals(route.EnginePatch, route.OriginalPatch, StringComparison.OrdinalIgnoreCase))
            _originalPatch = CrystalLibrary.Open(route.OriginalPatch, true, log);
        _map = route.OriginalIndex;
        if (File.Exists(route.Original))
        {
            _original = ShandaLibrary.Open(route.Original, log);
            if (_original != null) _originalImages = new();
        }

        // 只接收本引擎分库的动作。没有指定归属的原版合图库不能替换动作表。
        if (_patch?.Frames is { Count: > 0 })
        {
            Frames ??= new FrameSet();
            foreach (var (action, frame) in _patch.Frames)
                Frames[action] = frame;
        }
    }

    public MImage Resolve(int index, bool pixels, out ImageData data)
    {
        data = default;
        if (index < 0) return null;
        if (_patch?.Read(index, pixels, out data) is { } patch) return patch;
        if (HasOriginal)
        {
            int number = _map?.Invoke(index) ?? index;
            if (_originalPatch?.Read(number, pixels, out data) is { } originalPatch) return originalPatch;
            if (_original != null && (uint)number < (uint)_original.Count &&
                ReadOriginal(number, pixels, out data) is { } image) return image;
        }
        return _engine?.Read(index, pixels, out data);
    }

    private MImage ReadOriginal(int number, bool pixels, out ImageData data)
    {
        data = default;
        if (_originalImages.TryGetValue(number, out var image) &&
            (image == null || !pixels || image.TextureValid)) return image;

        var frame = _original.Read(number);
        if (frame == null) return _originalImages[number] = null;
        image ??= new MImage
        {
            Width = (short)frame.Width, Height = (short)frame.Height,
            X = (short)frame.OffsetX, Y = (short)frame.OffsetY
        };
        if (pixels) data = new ImageData(frame.Bgra, null);
        return _originalImages[number] = image;
    }

    // 只认文件主名，目录名中的数字及其他分卷的后缀均不参与编号。
    public static int VolumeCount(string directory, string format, string suffix)
    {
        int last = 0;
        if (!Directory.Exists(directory)) return 1;
        foreach (string path in Directory.EnumerateFiles(directory, "*" + MLibrary.Extention))
        {
            string name = Path.GetFileNameWithoutExtension(path);
            if (!name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) continue;
            string digits = name[..(name.Length - suffix.Length)];
            if (ushort.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out ushort number) &&
                number.ToString(format, CultureInfo.InvariantCulture) == digits)
                last = Math.Max(last, (int)number);
        }
        return last + 1;
    }

    public void Dispose()
    {
        _patch?.Dispose();
        _originalPatch?.Dispose();
        _original?.Dispose();
        _engine?.Dispose();
        if (_originalImages != null)
            foreach (var image in _originalImages.Values)
                if (image?.TextureValid == true) image.DisposeTexture();
    }
}
