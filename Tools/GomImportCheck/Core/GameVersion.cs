namespace GomImportCheck;

/// <summary>给用户看的错误，不带程序细节。</summary>
public sealed class UserException(string message) : Exception(message);

/// <summary>找到一个 GOM 版本里各种文件在哪。不分大小写，全程只读。</summary>
public sealed class GameVersion
{
    public string Root { get; }
    public string Envir { get; }
    /// <summary>所有的 Envir 都列出来，多于一个时报告里提醒。</summary>
    public List<string> OtherEnvirs { get; } = [];
    public List<string> DatabaseFiles { get; } = [];
    public List<string> Problems { get; } = [];
    private readonly Dictionary<string, string> _files = new(StringComparer.OrdinalIgnoreCase);

    private static readonly EnumerationOptions Quiet = new() { IgnoreInaccessible = true, RecurseSubdirectories = false, AttributesToSkip = FileAttributes.ReparsePoint };
    private static readonly string[] Marks = ["Market_Def", "Npc_def", "MonItems", "QuestDiary", "MapQuest_def", "Robot_def", "MapInfo.txt", "MonGen.txt", "Merchant.txt"];

    public GameVersion(string path)
    {
        path = path.Trim().Trim('"');
        if (File.Exists(path))
            throw new UserException(Path.GetExtension(path).ToLowerInvariant() is ".zip" or ".rar" or ".7z"
                ? "这是压缩包，先解压，再把解压出来的文件夹拖进来。" : "要拖的是版本的文件夹，不是单个文件。");
        if (!Directory.Exists(path)) throw new UserException("找不到这个文件夹：" + path);
        Root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

        var found = new List<(string Path, int Score)>();
        Search(Root, 0, found);
        if (found.Count == 0)
            throw new UserException("这个文件夹里没找到 Envir（里面应该有 Market_Def、MonItems、MapInfo.txt 这些）。把版本的服务端文件夹拖进来，一般叫 Mir200 或者 MirServer。");
        // 备份文件夹里常有旧的 Envir：先看东西齐不齐，再看层数浅不浅
        found = found.OrderByDescending(f => f.Score).ThenBy(f => f.Path.Count(c => c == Path.DirectorySeparatorChar)).ToList();
        Envir = found[0].Path;
        OtherEnvirs.AddRange(found.Skip(1).Select(f => Path.GetRelativePath(Root, f.Path)));

        IndexFiles(Envir);
        FindDatabases();
    }

    /// <summary>这个工具写结果时放在文件夹里的标记。扫描时见到就跳过，不然上次的结果会被当成版本的数据再读一遍。</summary>
    public const string ResultMark = "这是工具的结果.txt";

    public static void Mark(string folder)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, ResultMark), "这个文件夹是“GOM版本导入检查”写出来的结果。别删这个文件，工具靠它认出来，下次扫描会跳过。\r\n", new System.Text.UTF8Encoding(true));
    }

    /// <summary>有标记的，或者以前没有标记的结果文件夹。</summary>
    private static bool IsResult(string folder) => File.Exists(Path.Combine(folder, ResultMark)) || File.Exists(Path.Combine(folder, "搬入报告.html")) && Directory.Exists(Path.Combine(folder, "对照表"))
        || File.Exists(Path.Combine(folder, "报告.html")) && Directory.Exists(Path.Combine(folder, "改好的"));

    /// <summary>拖进来的是 Mir200 或 Envir 时，往上找到整个版本的文件夹，结果放在它旁边，不会落进版本里面。</summary>
    public static string Whole(string path)
    {
        path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path.Trim().Trim('"')));
        while (Path.GetFileName(path).ToLowerInvariant() is "envir" or "mir200" && Path.GetDirectoryName(path) is { } up && Path.GetDirectoryName(up) != null) path = up;
        return path;
    }

    private static int Score(string folder)
    {
        int score = 0;
        foreach (string entry in Directory.EnumerateFileSystemEntries(folder, "*", Quiet))
            if (Marks.Contains(Path.GetFileName(entry), StringComparer.OrdinalIgnoreCase)) score++;
        return score;
    }

    private static void Search(string folder, int depth, List<(string, int)> found)
    {
        int score = Score(folder);
        bool named = Path.GetFileName(folder).Equals("Envir", StringComparison.OrdinalIgnoreCase);
        if (score >= (named ? 1 : 3)) { found.Add((folder, score)); return; }
        if (depth >= 6) return;
        foreach (string child in Directory.EnumerateDirectories(folder, "*", Quiet)) if (!IsResult(child)) Search(child, depth + 1, found);
    }

    private void IndexFiles(string folder)
    {
        try
        {
            foreach (string file in Directory.EnumerateFiles(folder, "*", new EnumerationOptions { IgnoreInaccessible = false, AttributesToSkip = FileAttributes.ReparsePoint }))
                _files[Path.GetRelativePath(Envir, file).Replace('\\', '/')] = file;
            foreach (string child in Directory.EnumerateDirectories(folder, "*", Quiet)) IndexFiles(child);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Problems.Add($"文件夹打不开：{Path.GetRelativePath(Root, folder)}（{error.Message}）");
        }
    }

    /// <summary>数据库一般在 Mud2\DB，和 Mir200 并排；用户只拖了 Mir200 或 Envir 时，也往上看两层的 Mud2。</summary>
    private void FindDatabases()
    {
        var folders = new List<string> { Root };
        string? up = Path.GetDirectoryName(Root);
        for (int i = 0; i < 2 && up != null; i++, up = Path.GetDirectoryName(up))
            foreach (string name in new[] { "Mud2", "DB" })
                if (Directory.Exists(Path.Combine(up, name))) folders.Add(Path.Combine(up, name));
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var results = new Dictionary<string, bool>();
        var deep = new EnumerationOptions { IgnoreInaccessible = true, RecurseSubdirectories = true, MaxRecursionDepth = 6, AttributesToSkip = FileAttributes.ReparsePoint };
        foreach (string folder in folders)
            foreach (string file in Directory.EnumerateFiles(folder, "*", deep))
            {
                string parent = Path.GetDirectoryName(file)!;
                if (InResult(parent)) continue;
                string ext = Path.GetExtension(file).ToLowerInvariant();
                string name = Path.GetFileNameWithoutExtension(file).ToLowerInvariant();
                bool table = name.Contains("stditem") || name.Contains("monster") || name is "magic" or "magics" || name.Contains("物品") || name.Contains("怪物") || name.Contains("技能");
                bool wanted = ext is ".mdb" or ".accdb" || ext == ".db" && table || ext is ".csv" or ".xls" or ".xlsx" or ".sqlite" or ".db3" && table ||
                              ext == ".txt" && name is "stditems" or "stditem" or "monster" or "magic";
                if (wanted && !file.StartsWith(Envir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) | ext is ".db" or ".mdb" && seen.Add(file))
                    DatabaseFiles.Add(file);
            }

        bool InResult(string folder)
        {
            if (results.TryGetValue(folder, out bool known)) return known;
            return results[folder] = folder.Length > Root.Length && (IsResult(folder) || Path.GetDirectoryName(folder) is { } above && InResult(above));
        }
    }

    public IEnumerable<(string Name, string Path)> Files => _files.Select(f => (f.Key, f.Value)).OrderBy(f => f.Key, StringComparer.OrdinalIgnoreCase);

    /// <summary>某个目录下（含子目录）的文本文件。</summary>
    public IEnumerable<(string Name, string Path)> TextsIn(string folder) =>
        Files.Where(f => f.Name.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase) && f.Name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase));

    /// <summary>把脚本里写的路径（相对 Envir，可以带 ..\ 和开头的 \）变成统一写法。</summary>
    public static string Normalize(string path, string start = "")
    {
        var parts = new List<string>(start.Split('/', StringSplitOptions.RemoveEmptyEntries));
        foreach (string part in path.Trim().Trim('"').Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries))
            if (part == "..") { if (parts.Count > 0) parts.RemoveAt(parts.Count - 1); }
            else if (part != ".") parts.Add(part.Trim());
        if (parts.Count > 0 && parts[0].Equals("Envir", StringComparison.OrdinalIgnoreCase)) parts.RemoveAt(0);
        return string.Join('/', parts);
    }

    public string? Find(string name) => _files.GetValueOrDefault(name);
    /// <summary>文件在硬盘上的真实写法（大小写）。</summary>
    public string? RealName(string name) => _files.Keys.FirstOrDefault(k => k.Equals(name, StringComparison.OrdinalIgnoreCase));
}
