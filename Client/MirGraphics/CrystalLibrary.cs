using System.IO.Compression;
using System.Runtime.InteropServices;
using Client.MirObjects;

namespace Client.MirGraphics;

// 每个文件独立管理索引和句柄。只缓存图头，像素交给纹理后即可释放。
internal sealed class CrystalLibrary : IDisposable
{
    private readonly BinaryReader _reader;
    private readonly int[] _offsets;
    private readonly MImage[] _images;
    private readonly long _first, _end;
    private readonly bool _patch, _legacy;
    private readonly Action<string> _log;
    private readonly string _file;
    private static readonly MImage Bad = new();
    public FrameSet Frames { get; }

    public static CrystalLibrary Open(string path, bool patch, Action<string> log)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
        BinaryReader reader = null;
        try
        {
            reader = new BinaryReader(File.OpenRead(path));
            return new CrystalLibrary(path, reader, patch, log);
        }
        catch (Exception error) when (FileError(error))
        {
            reader?.Dispose();
            log($"图库报错｜{path}｜打开失败，{error.Message}");
            return null;
        }
    }

    private CrystalLibrary(string path, BinaryReader reader, bool patch, Action<string> log)
    {
        _file = path;
        _reader = reader;
        _log = log;
        _patch = patch;
        int version = reader.ReadInt32();
        if (version is not (2 or 3)) throw new InvalidDataException($"不支持的图库版本 {version}");
        _legacy = version == 2 && !patch;
        int count = reader.ReadInt32();
        Stream stream = reader.BaseStream;
        _end = version == 3 ? reader.ReadInt32() : stream.Length;
        _first = stream.Position + count * 4L;
        if (count is < 0 or > 2_000_000 || _first > _end || _end > stream.Length)
            throw new InvalidDataException("图数、索引或动作表位置不合理");

        _offsets = new int[count];
        stream.ReadExactly(MemoryMarshal.AsBytes(_offsets.AsSpan()));
        _images = new MImage[count];
        if (version == 2) return;
        stream.Position = _end;
        int actions = reader.ReadInt32();
        if (actions is < 0 or > 256 || stream.Length - stream.Position < 35L * actions)
            throw new InvalidDataException("动作表长度不合理");
        if (actions == 0) return;
        Frames = new FrameSet();
        for (int i = 0; i < actions; i++)
        {
            var action = (MirAction)reader.ReadByte();
            var frame = new Frame(reader);
            if (patch && (!Enum.IsDefined(action) || frame.Start < 0 || frame.Count <= 0 ||
                frame.Skip < 0 || frame.Interval <= 0 || frame.EffectStart < 0 || frame.EffectCount < 0 ||
                frame.EffectSkip < 0 || frame.EffectInterval < 0 ||
                frame.Start + 8L * (frame.Count + (long)frame.Skip) > int.MaxValue))
            {
                log($"图库报错｜{path}｜动作号 {(int)action} 的帧或间隔无效，保留原动作");
                continue;
            }
            if (!Frames.TryAdd(action, frame)) throw new InvalidDataException($"重复动作号 {(int)action}");
        }
    }

    public MImage Read(int index, bool pixels, out ImageData data)
    {
        data = default;
        if ((uint)index >= (uint)_images.Length) return null;
        MImage image = _images[index];
        if (image == Bad) return null;
        bool first = image == null;
        if (!first && (!pixels || image.TextureValid)) return image;

        try
        {
            long offset = _offsets[index];
            Stream stream = _reader.BaseStream;
            if (first)
            {
                long end = _end;
                if (index + 1 < _offsets.Length && _offsets[index + 1] > offset)
                    end = Math.Min(end, _offsets[index + 1]);
                if (offset < _first || offset + 17 > end)
                    throw new InvalidDataException("图头超出本图范围");
                stream.Position = offset;
                image = new MImage(_reader, end);
                if (image.Width == 0 || image.Height == 0)
                {
                    // 部分老库的空图仍有偏移。只有补丁空号需要继续向下查。
                    _images[index] = _patch ? Bad : image;
                    return _patch ? null : image;
                }
            }

            // 高优先级的图先验证完整数据，不能量到补丁的尺寸却画出底图。
            if ((pixels || _patch) && image.Width > 0 && image.Height > 0)
            {
                stream.Position = offset + 17;
                var body = Unpack(image.Width, image.Height, image.Length);
                byte[] mask = null;
                if (image.HasMask)
                {
                    stream.Position += 12;
                    mask = Unpack(image.MaskWidth, image.MaskHeight, image.MaskLength);
                }
                if (pixels) data = new ImageData(body, mask);
            }
            return _images[index] = image;
        }
        catch (Exception error) when (FileError(error))
        {
            _images[index] = Bad;
            _log($"图库报错｜{_file}｜图号 {index}｜读取失败，{error.Message}");
            return null;
        }
    }

    private byte[] Unpack(int width, int height, int length)
    {
        byte[] stored = _reader.ReadBytes(length);
        if (stored.Length != length) throw new InvalidDataException("压缩图提前结束");
        int size = checked(width * height * 4);
        int actual = BitConverter.ToInt32(stored, length - 4);
        // 旧版小地砖可能在末尾补齐到四行，只有图头指定的像素属于画面。
        if (actual != size && !(_legacy && actual == width * ((height + 3) & ~3) * 4))
            throw new InvalidDataException("像素长度与图头不符");
        using var gzip = new GZipStream(new MemoryStream(stored, false), CompressionMode.Decompress);
        byte[] buffer = new byte[actual];
        gzip.ReadExactly(buffer);
        if (gzip.ReadByte() != -1) throw new InvalidDataException("像素数据过长");
        if (actual != size) Array.Resize(ref buffer, size);
        return buffer;
    }

    private static bool FileError(Exception e) => e is IOException or UnauthorizedAccessException
        or InvalidDataException or ArgumentException or OverflowException or NotSupportedException;

    public void Dispose()
    {
        _reader.Dispose();
        foreach (var image in _images)
            if (image?.TextureValid == true) image.DisposeTexture();
    }
}
