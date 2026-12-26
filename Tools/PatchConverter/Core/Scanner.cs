namespace PatchConverter;

public enum CoordSource { None, SingleFile, Sheet, FileName }

public sealed class ImageItem
{
    public required string Path { get; init; }
    public required int Index { get; init; }
    public int Width { get; init; }
    public int Height { get; init; }
    public short X { get; set; }
    public short Y { get; set; }
    public CoordSource Coord { get; set; }
    public bool HasCoord => Coord != CoordSource.None;
}

/// <summary>准备做成一个 .Lib 的一批图。</summary>
public sealed class LibraryPlan
{
    /// <summary>库名，可以带子文件夹，例如 Monster\000。界面上可以改。</summary>
    public required string Name { get; set; }
    public bool Selected { get; set; } = true;
    public required string Folder { get; init; }
    public List<ImageItem> Images { get; } = [];
    public List<string> Notes { get; } = [];

    public int MinIndex => Images.Min(i => i.Index);
    public int MaxIndex => Images.Max(i => i.Index);
    public int NoCoord => Images.Count(i => !i.HasCoord);
    public int Tiny => Images.Count(i => i is { Width: 1, Height: 1 });
    /// <summary>0 到最大编号之间没有图的编号个数。</summary>
    public int Gaps => MaxIndex + 1 - Images.Select(i => i.Index).Distinct().Count();
}

public sealed class ScanResult
{
    public required string Source { get; init; }
    public List<LibraryPlan> Libraries { get; } = [];
    /// <summary>认不出编号的图片：路径、原因。</summary>
    public List<(string File, string Reason)> UnknownNames { get; } = [];
    /// <summary>打不开的图片：路径、原因。</summary>
    public List<(string File, string Reason)> BadImages { get; } = [];
    /// <summary>坐标文件的问题。</summary>
    public List<string> CoordProblems { get; } = [];
    /// <summary>有坐标、没有对应图片的文件数量，按文件夹记。</summary>
    public List<string> CoordWithoutImage { get; } = [];
    /// <summary>其他没用到的文件。</summary>
    public List<string> OtherFiles { get; } = [];
}

/// <summary>看一遍文件夹：有哪些库、编号是多少、坐标在哪。这一步不写任何文件。</summary>
public static class Scanner
{
    private static readonly string[] ImageExtensions = [".png", ".bmp"];
    private static readonly string[] CoordExtensions = [".txt", ".csv", ".ini"];
    private static readonly string[] UnsupportedCoordExtensions = [".json", ".xml", ".plist", ".xls", ".xlsx", ".dat"];

    public static ScanResult Scan(string source, ConvertOptions options, CancellationToken cancel = default)
    {
        source = Path.TrimEndingDirectorySeparator(Path.GetFullPath(source));
        if (!Directory.Exists(source)) throw new UserException($"找不到文件夹：{source}");
        if (options.NameTemplate.Trim().Length > 0) NameRules.Template(options.NameTemplate);
        if (options.CoordTemplate.Trim().Length > 0)
        {
            NameRules.Template(options.CoordTemplate);
            if (!options.CoordTemplate.Contains("{X}", StringComparison.OrdinalIgnoreCase)) throw new UserException("坐标模板里必须有 {X} 和 {Y}");
        }

        var result = new ScanResult { Source = source };
        var folders = new[] { source }.Concat(Directory.EnumerateDirectories(source, "*", SearchOption.AllDirectories))
            .Where(f => f == source || !Coordinates.IsCoordName(Path.GetFileName(f)))
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .Select(f => (Folder: f, Files: Directory.GetFiles(f)))
            .ToList();
        var imageFolders = folders.Where(f => f.Files.Any(IsImage)).Select(f => f.Folder).ToList();
        var usedTexts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (folder, files) in folders)
        {
            cancel.ThrowIfCancellationRequested();
            if (files.Any(IsImage)) ScanFolder(result, folder, files, imageFolders, options, usedTexts);
        }

        foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            if (IsImage(file) || usedTexts.Contains(file)) continue;
            string extension = Path.GetExtension(file).ToLowerInvariant();
            if (extension is ".jpg" or ".jpeg" or ".gif" or ".tga" or ".dds" or ".webp" or ".tif" or ".tiff")
                result.BadImages.Add((file, "这种图片格式不支持，请导出成 PNG"));
            else if (UnsupportedCoordExtensions.Contains(extension))
                result.CoordProblems.Add($"{Path.GetRelativePath(source, file)}：如果这是坐标文件，工具还不认识这种格式，把样例发给 Claude 加上");
            else result.OtherFiles.Add(file);
        }

        result.Libraries.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        return result;
    }

    private static bool IsImage(string file) => ImageExtensions.Contains(Path.GetExtension(file).ToLowerInvariant());
    private static bool IsCoordText(string file) => CoordExtensions.Contains(Path.GetExtension(file).ToLowerInvariant());

    /// <summary>用来当库名的文件夹：跳过“图片”“images”这种没意义的名字，往上找。</summary>
    private static string LibraryFolder(string folder, string source)
    {
        string current = folder;
        while (current != source && NameRules.IsGenericFolder(Path.GetFileName(current))) current = Path.GetDirectoryName(current)!;
        return current;
    }

    private static void ScanFolder(ScanResult result, string folder, string[] files, List<string> imageFolders, ConvertOptions options, HashSet<string> usedTexts)
    {
        string source = result.Source;
        string libraryFolder = LibraryFolder(folder, source);
        string folderName = NameRules.StripLibraryExtension(Path.GetFileName(libraryFolder));
        string Relative(string path) => path.StartsWith(source, StringComparison.OrdinalIgnoreCase) ? Path.GetRelativePath(source, path) : path;

        // ---- 1. 文件名 → 编号 ----
        var named = new List<(string Path, NameInfo Info)>();
        foreach (string file in files.Where(IsImage).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            string stem = Path.GetFileNameWithoutExtension(file);
            if (!NameRules.TryParse(stem, folderName, options.NameTemplate, out var info, out string reason))
                result.UnknownNames.Add((file, reason));
            else if (info.Index > options.MaxIndex)
                result.UnknownNames.Add((file, $"编号 {info.Index} 太大（上限 {options.MaxIndex}），多半不是图片编号"));
            else if (info.Library == null && folderName.Length == 0)
                result.UnknownNames.Add((file, "不知道是哪个库，请把图片放进用库名命名的文件夹，例如 Prguse"));
            else named.Add((file, info));
        }

        // ---- 2. 读图片大小 ----
        var sizes = new (int Width, int Height, string? Error)[named.Count];
        Parallel.For(0, named.Count, i =>
        {
            try
            {
                var (width, height) = ImageReader.ReadSize(named[i].Path);
                sizes[i] = (width, height, null);
            }
            catch (UserException ex) { sizes[i] = (0, 0, ex.Message); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { sizes[i] = (0, 0, "读不了这个文件：" + ex.Message); }
        });

        var plans = new Dictionary<string, LibraryPlan>(StringComparer.OrdinalIgnoreCase);
        var infos = new Dictionary<ImageItem, (NameInfo Info, string Library)>();
        for (int i = 0; i < named.Count; i++)
        {
            var (path, info) = named[i];
            if (sizes[i].Error is { } error)
            {
                result.BadImages.Add((path, error));
                continue;
            }

            string library = info.Library ?? folderName;
            string name = library;
            if (options.KeepFolders)
            {
                string parent = Path.GetRelativePath(source, info.Library == null && libraryFolder != source ? Path.GetDirectoryName(libraryFolder)! : libraryFolder);
                if (parent != "." && !parent.StartsWith("..")) name = parent.Replace('/', '\\') + "\\" + library;
            }

            if (!plans.TryGetValue(name, out var plan)) plans.Add(name, plan = new LibraryPlan { Name = name, Folder = folder });
            var item = new ImageItem { Path = path, Index = (int)info.Index, Width = sizes[i].Width, Height = sizes[i].Height };
            plan.Images.Add(item);
            infos.Add(item, (info, library));
        }
        result.Libraries.AddRange(plans.Values);

        // ---- 3. 找坐标 ----
        var byStem = infos.Keys.GroupBy(i => Path.GetFileNameWithoutExtension(i.Path), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);
        var singles = new Dictionary<ImageItem, (int X, int Y, string File)>();
        var sheets = new List<(string File, bool Shared)>();
        int orphan = 0;

        var texts = files.Where(IsCoordText).ToList();
        foreach (string sub in Directory.GetDirectories(folder).Where(d => Coordinates.IsCoordName(Path.GetFileName(d))))
            texts.AddRange(Directory.GetFiles(sub, "*", SearchOption.AllDirectories).Where(IsCoordText));

        foreach (string file in texts)
        {
            string stem = Path.GetFileNameWithoutExtension(file);
            List<ImageItem>? owners = byStem.GetValueOrDefault(stem);
            if (owners == null)
            {
                // 图片叫 000123.png、坐标叫 123.txt 也能对上
                if (!NameRules.TryParse(stem, folderName, "", out var info, out _))
                {
                    sheets.Add((file, false));
                    continue;
                }
                owners = infos.Where(p => p.Key.Index == info.Index && (info.Library == null || info.Library.Equals(p.Value.Library, StringComparison.OrdinalIgnoreCase)))
                    .Select(p => p.Key).ToList();
                if (owners.Count == 0)
                {
                    // 名字像“Hum1”的也可能是汇总表
                    if (new FileInfo(file).Length > 200) sheets.Add((file, false));
                    else
                    {
                        orphan++;
                        usedTexts.Add(file);
                    }
                    continue;
                }
            }

            usedTexts.Add(file);
            if (!TryReadText(result, file, Relative(file), out string text)) continue;
            if (!Coordinates.TryPair(text, out int x, out int y))
            {
                result.CoordProblems.Add($"{Relative(file)}：认不出里面的坐标，这张图按没有坐标处理");
                continue;
            }
            foreach (var owner in owners) singles[owner] = (x, y, file);
        }
        if (orphan > 0) result.CoordWithoutImage.Add($"{Relative(folder)}：{orphan} 个坐标文件没有对应的图片（空号，正常）");

        // 上一层里的“库名.txt”“坐标.txt”“坐标\库名.txt”
        string? above = Path.GetDirectoryName(libraryFolder);
        if (above != null)
        {
            bool inside = libraryFolder != source;
            string own = Path.GetFileName(libraryFolder);
            var candidates = SafeFiles(above).Select(f => (File: f, Direct: true)).ToList();
            if (inside)
                foreach (string sub in Directory.GetDirectories(above).Where(d => Coordinates.IsCoordName(Path.GetFileName(d))))
                    candidates.AddRange(SafeFiles(sub).Select(f => (File: f, Direct: false)));

            foreach (var (file, direct) in candidates.Where(c => IsCoordText(c.File)))
            {
                string stem = Path.GetFileNameWithoutExtension(file);
                if (stem.Equals(own, StringComparison.OrdinalIgnoreCase) || stem.Equals(folderName, StringComparison.OrdinalIgnoreCase)) sheets.Add((file, false));
                else if (inside && direct && Coordinates.IsCoordName(stem)) sheets.Add((file, true));
            }
        }

        var fromSheets = new Dictionary<ImageItem, (int X, int Y, string File)>();
        var clashes = new HashSet<ImageItem>();
        foreach (var (file, shared) in sheets.DistinctBy(s => s.File))
        {
            if (!TryReadText(result, file, Relative(file), out string text)) continue;
            var sheet = Coordinates.ReadSheet(text, folderName, options.NameTemplate, options.CoordTemplate, (library, index) =>
            {
                var hit = infos.FirstOrDefault(p => p.Key.Index == index && (library == null || library.Equals(p.Value.Library, StringComparison.OrdinalIgnoreCase))).Key;
                return hit == null ? null : (hit.Width, hit.Height);
            });

            string stem = Path.GetFileNameWithoutExtension(file);
            bool looksLikeCoord = shared || Coordinates.IsCoordName(stem) || stem.Equals(folderName, StringComparison.OrdinalIgnoreCase)
                || Path.GetExtension(file).ToLowerInvariant() != ".txt" || Coordinates.IsCoordName(Path.GetFileName(Path.GetDirectoryName(file)!)!);
            if (sheet.Failure.Length > 0)
            {
                // 普通的说明文字不算问题，留给“没用到的文件”去列
                if (!looksLikeCoord) continue;
                if (usedTexts.Add(file)) result.CoordProblems.Add($"{Relative(file)}：{sheet.Failure}");
                continue;
            }

            bool firstTime = usedTexts.Add(file);
            if (firstTime && sheet.BadLines.Count > 0)
                result.CoordProblems.Add($"{Relative(file)}：有 {sheet.BadLines.Count} 行认不出来，这些行没有用。{string.Join("；", sheet.BadLines.Take(20))}{(sheet.BadLines.Count > 20 ? "……" : "")}");

            // 几个库共用一张表、行里又没写库名，就分不清是谁的
            bool ambiguous = shared && imageFolders.Count(f => f.StartsWith(above! + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) > 1;
            if (ambiguous && sheet.Rows.Any(r => r.Library == null))
            {
                string message = $"{Relative(file)}：里面没写是哪个库，而这里有好几个库，分不清，没有用。请把它放进对应的库文件夹";
                if (!result.CoordProblems.Contains(message)) result.CoordProblems.Add(message);
            }

            var lookup = infos.ToLookup(p => (long)p.Key.Index);
            foreach (var row in sheet.Rows)
            {
                if (ambiguous && row.Library == null) continue;
                foreach (var (item, owner) in lookup[row.Index])
                {
                    if (row.Library != null && !row.Library.Equals(owner.Library, StringComparison.OrdinalIgnoreCase)) continue;
                    if (fromSheets.TryGetValue(item, out var old) && (old.X, old.Y) != (row.X, row.Y)) clashes.Add(item);
                    fromSheets[item] = (row.X, row.Y, file);
                }
            }
        }

        // ---- 4. 定下每张图的坐标：单独的坐标文件 > 汇总表 > 文件名 ----
        foreach (var plan in plans.Values)
        {
            var inName = plan.Images.Where(i => infos[i].Info.X != null).ToList();
            bool nameIsSize = inName.Count > 0 && inName.All(i => infos[i].Info.X == i.Width && infos[i].Info.Y == i.Height);
            if (nameIsSize) plan.Notes.Add("文件名里的两个数正好是图片宽高，不是坐标，没有当坐标用");

            var differ = new List<int>();
            var clashed = new List<int>();
            var outside = new List<int>();
            foreach (var item in plan.Images)
            {
                var info = infos[item].Info;
                var options3 = new List<(int X, int Y, CoordSource From)>();
                if (singles.TryGetValue(item, out var single)) options3.Add((single.X, single.Y, CoordSource.SingleFile));
                if (clashes.Contains(item)) clashed.Add(item.Index);
                else if (fromSheets.TryGetValue(item, out var row)) options3.Add((row.X, row.Y, CoordSource.Sheet));
                if (info.X is { } nx && info.Y is { } ny && !nameIsSize) options3.Add((nx, ny, CoordSource.FileName));
                if (options3.Count == 0) continue;

                var pick = options3[0];
                if (options3.Any(o => (o.X, o.Y) != (pick.X, pick.Y))) differ.Add(item.Index);
                if (pick.X is < short.MinValue or > short.MaxValue || pick.Y is < short.MinValue or > short.MaxValue)
                {
                    outside.Add(item.Index);
                    continue;
                }
                (item.X, item.Y, item.Coord) = ((short)pick.X, (short)pick.Y, pick.From);
            }

            if (differ.Count > 0) plan.Notes.Add($"这些编号有两份不一样的坐标，用了优先的那份（单独的坐标文件 > 汇总表 > 文件名）：{Ranges.Text(differ)}");
            if (clashed.Count > 0) plan.Notes.Add($"这些编号在汇总表里写了两次、数还不一样，汇总表的没有用：{Ranges.Text(clashed)}");
            if (outside.Count > 0) plan.Notes.Add($"这些编号的坐标数字太大，不像坐标，没有用：{Ranges.Text(outside)}");
        }
    }

    private static string[] SafeFiles(string folder)
    {
        try { return Directory.GetFiles(folder); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
    }

    private static bool TryReadText(ScanResult result, string file, string shown, out string text)
    {
        try
        {
            text = Coordinates.ReadText(file);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            result.CoordProblems.Add($"{shown}：读不了这个文件，{ex.Message}");
            text = "";
            return false;
        }
    }
}

/// <summary>把一串编号写成“0-12、15、20-31”。</summary>
public static class Ranges
{
    public static string Text(IEnumerable<int> numbers)
    {
        var parts = new List<string>();
        int start = -2, end = -2;
        foreach (int n in numbers.Distinct().Order())
        {
            if (n == end + 1) end = n;
            else
            {
                Close();
                start = end = n;
            }
        }
        Close();
        return string.Join("、", parts);

        void Close()
        {
            if (start >= 0) parts.Add(start == end ? $"{start}" : $"{start}-{end}");
        }
    }
}
