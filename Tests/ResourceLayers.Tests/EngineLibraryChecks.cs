using Client.MirGraphics;
using static SampleLibrary;

static class EngineLibraryChecks
{
    public static void Run(string root)
    {
        int passed = 0;
        var log = new List<string>();
        void Check(bool condition, string step)
        {
            if (!condition) throw new Exception($"{step}，最近日志 {log.LastOrDefault()}");
            passed++;
        }

        byte[] first = Record(3, 2, 19);
        int length = first.Length - 17;
        byte[] Change(byte[] input, int at, int value)
        {
            var result = input.ToArray();
            BitConverter.TryWriteBytes(result.AsSpan(at), value);
            return result;
        }
        string engine = Lib(root, "默认库", 1, new() { [0] = Record(1, 2, 2) });
        void Compare(string name, byte[] entry, int height = 2, Action<BinaryWriter> edit = null, bool empty = false)
        {
            log.Clear();
            string path = Lib(root, name, 2, new() { [0] = entry, [1] = Record(2, 2, 7) });
            if (edit != null)
            {
                using var writer = new BinaryWriter(File.OpenWrite(path));
                edit(writer);
            }
            using (var library = new MLibrary(path, null, log.Add))
            {
                Check(library.GetSize(0) == new Size(3, height), name + " 保留引擎图头");
                Check(library.GetOffSet(0) == new Point(-19, 19), name + " 保留坐标");
                var image = library.Resolve(0, true, out var data);
                Check(image != null && data.Pixels?.Length == 3 * height * 4 &&
                    data.Pixels[0] == (empty ? 0 : 19) && data.Pixels.AsSpan(4).IndexOfAnyExcept((byte)0) < 0,
                    name + " 引擎像素");
                Check(library.VisiblePixel(0, Point.Empty, true) == !empty &&
                    !library.VisiblePixel(0, new Point(2, height - 1), true), name + " 透明范围");
                if (name == "动作表不可用")
                    Check(library.Frames == null && log.Count == 1 && log[0].Contains("动作"), "动作表单独报错");
            }
            log.Clear();
            using var patch = new MLibrary(engine, new ResourceRoute(path), log.Add);
            Check(patch.GetSize(0) == new Size(1, 2) && log.Count == 1, name + " 仍严格检查补丁");
        }

        Compare("少一行", Change(first, 0, (3 << 16) | 3), 3);
        Compare("多一行", Change(first, 0, (1 << 16) | 3), 1);
        Compare("块后有填充", Change([.. first, 0, 0, 0], 13, length + 3));
        Compare("长度有余量", Change(first, 13, length + 4));
        Compare("读至文件末尾", Change(first, 13, int.MaxValue));
        Compare("下一项位置不规整", first, edit: output =>
        {
            output.BaseStream.Position = 16;
            output.Write(20 + 19);
        });
        Compare("保留占位尺寸", Change(first[..17], 13, 0), empty: true);
        Compare("动作表不可用", first, edit: output =>
        {
            output.BaseStream.Position = 8;
            output.Write(0);
        });
        Compare("后续库版本", first, edit: output => output.Write(4));
        Compare("图在动作表之后", first, edit: output =>
        {
            output.BaseStream.Position = 8;
            output.Write((int)output.BaseStream.Length - 4);
            output.Write((int)output.BaseStream.Length);
            output.BaseStream.Position = output.BaseStream.Length;
            output.Write(first);
        });

        log.Clear();
        string damaged = Lib(root, "图头有效", 1, new() { [0] = Record(3, 2, 19, damaged: true) });
        using (var library = new MLibrary(damaged, null, log.Add))
        {
            Check(library.GetSize(0) == new Size(3, 2), "绘制前有尺寸");
            for (int i = 0; i < 3; i++)
            {
                library.Resolve(0, true, out var data);
                Check(data.Pixels == null && !library.VisiblePixel(0, Point.Empty, true), "坏像素不绘制");
                Check(library.GetSize(0) == new Size(3, 2) && library.GetOffSet(0) == new Point(-19, 19),
                    "绘制后原坐标和尺寸不变");
            }
            Check(log.Count == 1 && log[0].Contains("图号 0"), "坏像素只报一次");
        }

        log.Clear();
        using (var library = new MLibrary(engine, null, log.Add))
        {
            Check(library.VisiblePixel(0, Point.Empty, true), "无纹理时能判断命中");
            var image = library.Resolve(0, false, out _);
            Check(!image.TextureValid && image.VisiblePixel(Point.Empty) && !image.VisiblePixel(new Point(0, 1)),
                "首次命中已在图上留透明标记");
            for (int i = 0; i < 12; i++) Check(library.VisiblePixel(0, Point.Empty, true), "重复命中");
            Check(log.Count == 0, "命中检查无错误");
        }

        Console.WriteLine($"旧图库、严格补丁和命中缓存检查通过 {passed} 项");
    }
}