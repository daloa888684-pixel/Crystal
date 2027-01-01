
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Client.MirObjects;
using P = PatchConverter;

namespace GomImportCheck.Import;

internal sealed class ExportedArt
{
    internal const string FileName = "要导哪些图.html";
    internal sealed record Use(string Kind, string Number, ushort Encoded, Action<ushort> Apply);
    private readonly Dictionary<string, HashSet<int>> _needed = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, HashSet<int>> _written = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _maps = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _problems = [];
    private string _package = "";

    internal static ExportedArt Build(ImportResult result, IReadOnlyList<Use> uses, Action<string> progress)
    {
        var art = new ExportedArt();
        foreach (var use in uses.DistinctBy(u => (u.Kind, u.Number)))
            foreach (var part in Parts(use))
                art.Need(part.Library).UnionWith(part.Frames);
        foreach (var (map, path) in result.MapFiles)
            art.ReadMap(map, path);
        if (!result.Options.Trial && !string.IsNullOrWhiteSpace(result.Options.Pictures))
        {
            progress("对照实际使用的图号…");
            art.Convert(result, uses);
        }
        return art;
    }

    private HashSet<int> Need(string library)
    {
        if (!_needed.TryGetValue(library, out var numbers)) _needed.Add(library, numbers = []);
        return numbers;
    }

    private static IEnumerable<(string Library, IEnumerable<int> Frames)> Parts(Use use)
    {
        int n = ShandaLooks.ScriptNumber(use.Encoded);
        switch (use.Kind)
        {
            case LookBook.Icon:
                foreach (string lib in new[] { "Items", "StateItem", "DNItems" }) yield return (lib, new[] { n });
                break;
            case LookBook.Armour:
            case LookBook.Weapon:
                string part = use.Kind == LookBook.Armour ? "Hum" : "Weapon";
                yield return (ShandaLooks.PlayerLibrary(part, n), PlayerFrames(n));
                break;
            case LookBook.Monster:
                yield return (ShandaLooks.MonsterLibrary(use.Encoded), MonsterFrames(n));
                break;
        }
    }

    private static IEnumerable<int> PlayerFrames(int n)
    {
        foreach (MirGender gender in new[] { MirGender.Male, MirGender.Female })
            for (int frame = 0; ShandaPlayerFrames.TryMap(n % ShandaLooks.PlayerShapesPerVolume, gender, frame, out int index); frame++)
                yield return index;
    }

    private static IEnumerable<int> MonsterFrames(int n)
    {
        int start = n % ShandaLooks.MonsterImagesPerVolume * ShandaLooks.DefaultMonsterFrames;
        int stride = ShandaLooks.DefaultMonsterStride;
        foreach (var (at, length) in new[] { (0, 4), (8 * stride, 6), (16 * stride, 6),
                     (ShandaLooks.DefaultMonsterStruck, 2), (ShandaLooks.DefaultMonsterDie, 10) })
            for (int direction = 0; direction < 8; direction++)
                for (int frame = 0; frame < length; frame++)
                    yield return start + at + direction * (at == ShandaLooks.DefaultMonsterStruck ? length : stride) + frame;
    }

    // 只接 52 字节表头、每格 12 字节的明文地图。其他格式留给原工具处理。
    private void ReadMap(string map, string file)
    {
        if (map.Length == 0 || map is "." or ".." || map.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            map.Contains('/') || map.Contains('\\')) { Unknown(); return; }

        try
        {
            using var input = new BinaryReader(File.OpenRead(file));
            if (input.BaseStream.Length < 52) { Unknown(); return; }
            int width = input.ReadInt16(), height = input.ReadInt16();
            if (width <= 0 || height <= 0 || (long)width * height > 4_000_000 ||
                input.BaseStream.Length != 52 + (long)width * height * 12) { Unknown(); return; }

            input.BaseStream.Position = 52;
            for (int x = 0; x < width; x++)
                for (int y = 0; y < height; y++)
                {
                    int back = (input.ReadUInt16() & 0x7FFF) - 1;
                    int middle = input.ReadInt16() - 1;
                    int front = (input.ReadUInt16() & 0x7FFF) - 1;
                    int door = input.ReadByte() & 0x7F, distance = input.ReadByte();
                    int animation = Math.Max(1, input.ReadByte() & 0x7F);
                    _ = input.ReadByte();
                    int volume = input.ReadByte();
                    _ = input.ReadByte();
                    if (back >= 0 && x % 2 == 0 && y % 2 == 0) Need("Tiles").Add(back);
                    if (middle >= 0) Need("SmTiles").Add(middle);
                    if (front >= 0 && volume < 31)
                    {
                        var numbers = Need(volume == 0 ? "Objects" : $"Objects{volume + 1}");
                        numbers.UnionWith(Enumerable.Range(front, animation));
                        if (door > 0 && distance > 0) numbers.UnionWith(Enumerable.Range(front + distance, animation));
                    }
                }
            _maps[map] = file;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            _problems.Add($"地图 {map} 读不出来，需核对原文件。");
        }

        void Unknown() => _problems.Add($"地图 {map} 的格式未确认，跳过图号统计。");
    }

    private void Convert(ImportResult result, IReadOnlyList<Use> uses)
    {
        var options = new P.ConvertOptions
        {
            Black = P.BlackMode.Auto,
            RecordDir = Path.Combine(result.Options.Output, "图号转换记录")
        };
        P.ScanResult scanned;
        try { scanned = P.Scanner.Scan(result.Options.Pictures!, options); }
        catch (Exception e) when (e is P.UserException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            _problems.Add("导出的图片目录读不出来。" + e.Message);
            return;
        }
        var filtered = new P.ScanResult { Source = scanned.Source };
        foreach (var group in scanned.Libraries.Where(l => _needed.ContainsKey(l.Name)).GroupBy(l => l.Name, StringComparer.OrdinalIgnoreCase))
        {
            var chosen = new P.LibraryPlan { Name = group.Key, Folder = group.First().Folder };
            foreach (var images in group.SelectMany(l => l.Images).Where(i => _needed[group.Key].Contains(i.Index)).GroupBy(i => i.Index))
            {
                if (images.Count() != 1) { _problems.Add($"{group.Key}/{images.Key} 有多张同编号图片，已跳过。"); continue; }
                var img = images.Single();
                if (!Accept(group.Key, img, out string why)) { _problems.Add($"{group.Key}/{images.Key} {why}"); continue; }
                chosen.Images.Add(img);
            }
            if (chosen.Images.Count > 0) filtered.Libraries.Add(chosen);
        }
        foreach (var (file, reason) in scanned.BadImages)
        {
            string lib = P.NameRules.StripLibraryExtension(Path.GetFileName(Path.GetDirectoryName(file) ?? ""));
            if (_needed.TryGetValue(lib, out var numbers) && int.TryParse(Path.GetFileNameWithoutExtension(file), out int index) && numbers.Contains(index))
                _problems.Add($"{lib}/{index} {reason}");
        }
        if (filtered.Libraries.Count == 0) return;

        byte[] key = Encoding.UTF8.GetBytes(Path.GetFullPath(result.Options.Version).ToUpperInvariant());
        string id = "gom-" + System.Convert.ToHexString(SHA256.HashData(key))[..10].ToLowerInvariant();
        string relative = Path.Combine("客户端也要放的图", "补丁", id);
        string package = Path.Combine(result.Options.Output, relative);
        var converted = P.Converter.Convert(filtered, Path.Combine(package, "Data"), options);
        foreach (var lib in converted.Libraries)
        {
            if (lib.Status is P.LibraryStatus.Done or P.LibraryStatus.DoneWithWarnings)
                _written[lib.Name] = lib.Written.ToHashSet();
            if (lib.Error.Length > 0) _problems.Add($"{lib.Name} 写入失败。{lib.Error}");
            foreach (var fail in lib.Failed)
                _problems.Add($"{lib.Name}/{fail.Index} {fail.Reason}");
        }
        if (_written.Count == 0) return;
        foreach (var use in uses)
        {
            var main = Parts(use).First();
            if (!_written.TryGetValue(main.Library, out var numbers) || !main.Frames.Any(numbers.Contains)) continue;
            use.Apply(use.Encoded);
            result.Looks.MarkArtwork(use.Kind, use.Number, use.Encoded, main.Library);
        }

        bool mapArt = _written.Keys.Any(k => k.Equals("Tiles", StringComparison.OrdinalIgnoreCase) || k.Equals("SmTiles", StringComparison.OrdinalIgnoreCase) || k.StartsWith("Objects", StringComparison.OrdinalIgnoreCase));
        if (mapArt)
        {
            string mapFolder = Directory.CreateDirectory(Path.Combine(package, "Map")).FullName;
            foreach (var (map, path) in _maps)
                File.Copy(path, Path.Combine(mapFolder, map + ".map"));
        }
        string version = mapArt ? "盛大" : "引擎";
        File.WriteAllText(Path.Combine(package, "版本.ini"), $"[版本]\r\n名称=导入原编号图库\r\n地图={version}\r\n格子=48x32\r\n", new UTF8Encoding(false));
        _package = relative.Replace('\\', '/');
    }

    private static bool Accept(string library, P.ImageItem image, out string why)
    {
        why = "";
        if (!image.HasCoord && new[] { ".txt", ".ini", ".csv" }.Any(ext => File.Exists(Path.ChangeExtension(image.Path, ext))))
            why = "同编号坐标文件读不出，已跳过。";
        else if (library.Equals("Tiles", StringComparison.OrdinalIgnoreCase) && (image.Width != 96 || image.Height != 64))
            why = "大地砖应为 96×64，已跳过。";
        else if (library.Equals("SmTiles", StringComparison.OrdinalIgnoreCase) &&
            ((image.Width, image.Height) is not ((48, 32) or (96, 64))))
            why = "小地砖应为 48×32 或 96×64，已跳过。";
        else if ((library.StartsWith("Hum", StringComparison.OrdinalIgnoreCase) ||
            library.StartsWith("Weapon", StringComparison.OrdinalIgnoreCase) ||
            library.StartsWith("Mon", StringComparison.OrdinalIgnoreCase) ||
            library.StartsWith("Objects", StringComparison.OrdinalIgnoreCase)) && !image.HasCoord)
            why = "偏移坐标缺失或读不出，已跳过。";
        return why.Length == 0;
    }

    internal string Html()
    {
        var h = new StringBuilder("""
            <!doctype html><html lang="zh-CN"><meta charset="utf-8">
            <meta name="viewport" content="width=device-width,initial-scale=1">
            <title>要导哪些图</title><style>
            body{font:16px/1.55 system-ui,sans-serif;margin:auto;max-width:70rem;padding:1rem;color:#193743}
            table{width:100%;border-collapse:collapse}td,th{padding:.55rem;border-bottom:1px solid #d6e3e3;text-align:left;vertical-align:top;overflow-wrap:anywhere}
            th{background:#e8f2ef}
            </style><h1>要导哪些图</h1>
            <p>按原图库名分文件夹，用原图号命名 PNG 或 BMP。偏移坐标可用同编号的 TXT，或补丁转换工具支持的库级坐标表。未列出的图无需导出。</p>
            <table><tr><th>原图库</th><th>需要</th><th>已转换</th><th>用到的原图号</th><th>还缺的原图号</th></tr>
            """);
        foreach (var (library, need) in _needed.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase))
        {
            var present = _written.GetValueOrDefault(library);
            int[] missing = need.Where(i => present?.Contains(i) != true).Order().ToArray();
            h.Append($"<tr><td>{E(library)}</td><td>{need.Count}</td><td>{need.Count - missing.Length}</td><td>{Ranges(need.Order().ToArray())}</td><td>{Ranges(missing)}</td></tr>");
        }
        h.Append("</table>");
        if (_package.Length > 0)
            h.Append($"<p>成品在 {E(_package)}。把这一个补丁文件夹放入客户端的“补丁”，开启共用图库并选这份版本。盛大目录可以留空。</p>");
        foreach (string error in _problems.Distinct()) h.Append($"<p>{E(error)}</p>");
        return h.Append("</html>").ToString();

        static string E(string text) => WebUtility.HtmlEncode(text);
        static string Ranges(int[] numbers)
        {
            var ranges = new List<string>();
            for (int i = 0; i < numbers.Length;)
            {
                int start = numbers[i], end = start;
                while (++i < numbers.Length && numbers[i] == end + 1) end = numbers[i];
                ranges.Add(end == start ? start.ToString(CultureInfo.InvariantCulture) : $"{start}–{end}");
            }
            return string.Join("、", ranges);
        }
    }
}
