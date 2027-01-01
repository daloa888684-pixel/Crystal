using System.IO.Compression;
using System.Runtime.InteropServices;
using Client.MirObjects;

namespace Client.MirGraphics;

// 每个文件独立管理索引和句柄。只缓存图头，像素交给纹理后即可释放。
internal sealed class CrystalLibrary : IFrameSource
{
    private readonly BinaryReader _reader;
    private readonly int[] _offsets;
    private MImage[] _images;
    private readonly long _first, _end;
    private readonly bool _patch;
    private readonly Action<string> _log;
    private readonly string _file;
    private static readonly MImage Bad = new();
    private HashSet<int> _reported;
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
        if (version < 2 || (patch && version > 3)) throw new InvalidDataException($"不支持的图库版本 {version}");
        int count = reader.ReadInt32();
        Stream stream = reader.BaseStream;
        long actionsAt = version >= 3 ? reader.ReadInt32() : stream.Length;
        _end = patch ? actionsAt : stream.Length;
        _first = stream.Position + count * 4L;
        if (count is < 0 or > 2_000_000 || _first > _end || _end > stream.Length)
            throw new InvalidDataException("图数、索引或动作表位置不合理");

        _offsets = new int[count];
        stream.ReadExactly(MemoryMarshal.AsBytes(_offsets.AsSpan()));
        if (version == 2) return;
        try
        {
            Frames = ReadFrames(actionsAt);
        }
        catch (Exception error) when (!patch && FileError(error))
        {
            log($"图库报错｜{path}｜跳过无法读取的动作表，{error.Message}");
        }
    }

    private FrameSet ReadFrames(long position)
    {
        Stream stream = _reader.BaseStream;
        if (position < _first || position > stream.Length - 4)
            throw new InvalidDataException("动作表位置不合理");
        stream.Position = position;
        int actions = _reader.ReadInt32();
        if (actions is < 0 or > 256 || stream.Length - stream.Position < 35L * actions)
            throw new InvalidDataException("动作表长度不合理");
        if (actions == 0) return null;
        var frames = new FrameSet();
        for (int i = 0; i < actions; i++)
        {
            var action = (MirAction)_reader.ReadByte();
            var frame = new Frame(_reader);
            if (_patch && (!Enum.IsDefined(action) || frame.Start < 0 || frame.Count <= 0 ||
                frame.Skip < 0 || frame.Interval <= 0 || frame.EffectStart < 0 || frame.EffectCount < 0 ||
                frame.EffectSkip < 0 || frame.EffectInterval < 0 ||
                frame.Start + 8L * (frame.Count + (long)frame.Skip) > int.MaxValue))
            {
                _log($"图库报错｜{_file}｜动作号 {(int)action} 的帧或间隔无效，保留原动作");
                continue;
            }
            if (!frames.TryAdd(action, frame)) throw new InvalidDataException($"重复动作号 {(int)action}");
        }
        return frames;
    }

    public MImage Read(int index, bool pixels, out ImageData data)
    {
        data = default;
        if ((uint)index >= (uint)_offsets.Length) return null;
        // 只取动作表或查空号时，无须按整个图库大小分配图头缓存。
        if (_images == null) Interlocked.CompareExchange(ref _images, new MImage[_offsets.Length], null);
        MImage image = _images[index];
        if (image == Bad) return null;
        bool first = image == null;
        if (!first && (!pixels || image.TextureValid || image.PixelsFailed)) return image;

        try
        {
            long offset = _offsets[index];
            Stream stream = _reader.BaseStream;
            if (first)
            {
                long end = _end;
                if (_patch && index + 1 < _offsets.Length && _offsets[index + 1] > offset)
                    end = Math.Min(end, _offsets[index + 1]);
                if (offset < (_patch ? _first : 0) || offset + 17 > end)
                    throw new InvalidDataException("图头超出本图范围");
                stream.Position = offset;
                image = new MImage(_reader, end, _patch);
                if (!_patch && (image.Shadow & 128) != 0 && !image.HasMask && image.Width > 0 && image.Height > 0)
                    Report(index, "遮罩图头不完整，跳过遮罩");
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
                else image.RememberCoverage(body);
            }
            return _images[index] = image;
        }
        catch (Exception error) when (FileError(error))
        {
            Report(index, $"读取失败，{error.Message}");
            // 引擎老图库有些图只用来占位。像素损坏也不能让量过的尺寸和坐标消失。
            if (!_patch && image != null)
            {
                image.PixelsFailed = true;
                return _images[index] = image;
            }
            _images[index] = Bad;
            return null;
        }
    }

    private void Report(int index, string reason)
    {
        if ((_reported ??= new()).Add(index)) _log($"图库报错｜{_file}｜图号 {index}｜{reason}");
    }

    // 解码器读到输入末尾还要数据时，可能是查找下一个 gzip 成员，也可能是本段被截断。
    // 完整成员后面允许有填充，不能一律把整块的最后四字节当作像素数。
    private sealed class FrameInput(byte[] data) : MemoryStream(data, writable: false)
    {
        public bool ReachedEnd { get; private set; }

        public override int Read(byte[] buffer, int offset, int count)
        {
            int read = base.Read(buffer, offset, count);
            if (read == 0 && count > 0) ReachedEnd = true;
            return read;
        }

        public override int Read(Span<byte> buffer)
        {
            int read = base.Read(buffer);
            if (read == 0 && !buffer.IsEmpty) ReachedEnd = true;
            return read;
        }
    }

    private byte[] Unpack(int width, int height, int length)
    {
        int size = checked(width * height * 4);
        if (!_patch)
        {
            // 原库允许补行、尾部填充以及超出文件的标注长度，只取可见矩形。
            if (length < 0) throw new InvalidDataException("压缩数据长度为负数");
            if (length == 0) return new byte[size];
            var stream = _reader.BaseStream;
            length = (int)Math.Min(length, stream.Length - stream.Position);
            if (length <= 0) throw new InvalidDataException("没有压缩图数据");
        }

        byte[] stored = _reader.ReadBytes(length);
        if (stored.Length < 18 || stored.Length != length) throw new InvalidDataException("压缩图提前结束");
        int declared = BitConverter.ToInt32(stored, length - 4);
        bool exact = declared == size;
        if (_patch && !exact) throw new InvalidDataException("像素长度与图头不符");
        using var input = exact ? new MemoryStream(stored, false) : new FrameInput(stored);
        using var gzip = new GZipStream(input, CompressionMode.Decompress);
        // 图头和压缩尾一致时必须读满，直接写满整块。只有旧图补行才需要先填透明。
        byte[] buffer = exact ? GC.AllocateUninitializedArray<byte>(size) : new byte[size];
        int decoded = gzip.ReadAtLeast(buffer, size, throwOnEndOfStream: exact);
        // 原库只取可见区域。长度相符且整个压缩块已经交给解码器时，不额外探读下一段。
        if (exact && !_patch && input.Position == length) return buffer;
        if (decoded == size && gzip.ReadByte() != -1)
        {
            if (_patch) throw new InvalidDataException("像素数据过长");
            // 少量旧图比标注的行数多。只保留可见区域，但仍让解码器核对尾部。
            decoded++;
            var extra = new byte[4096];
            int n;
            while ((n = gzip.Read(extra)) > 0)
            {
                decoded += n;
                if (decoded > width * ClientGuards.MaxTexture * 4) throw new InvalidDataException("像素行数过多");
            }
        }
        if (input is FrameInput { ReachedEnd: true } && declared != decoded) throw new InvalidDataException("压缩图提前结束");
        return buffer;
    }

    private static bool FileError(Exception e) => e is IOException or UnauthorizedAccessException
        or InvalidDataException or ArgumentException or OverflowException or NotSupportedException;

    public void Dispose()
    {
        _reader.Dispose();
        if (_images == null) return;
        foreach (var image in _images)
            if (image?.TextureValid == true) image.DisposeTexture();
    }
}
