using System.Text;
using System.Text.RegularExpressions;

namespace GomImportCheck.Import;

internal static class FolderTools
{
    public static bool Inside(string path, string folder) =>
        path.Equals(folder, StringComparison.OrdinalIgnoreCase) || path.StartsWith(Path.TrimEndingDirectorySeparator(folder) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    /// <summary>已经有了就加编号，绝不盖旧的。</summary>
    public static string Fresh(string folder)
    {
        for (int i = 1; ; i++)
        {
            string path = i == 1 ? folder : $"{folder}_{i}";
            if (!Directory.Exists(path) && !File.Exists(path)) return path;
        }
    }
}

/// <summary>写出一个能直接开的测试服：复制正式服（不带账号、角色、行会、日志），换上搬好的数据库、脚本、爆率和地图文件。</summary>
internal sealed class ServerWriter(ImportResult result, Action<string> progress)
{
    // 玩家数据和日志不带过去：测试服从零开始，也免得两份账号混在一起
    private static readonly string[] SkipFolders = ["Back Up", "Archive", "Logs", "Guilds", "Conquests", "Exports", "Recharge", "Error", "Crash"];
    private readonly string _server = result.Options.Server, _target = result.TestServer;

    private static bool Wanted(string relative)
    {
        string first = relative.Split(Path.DirectorySeparatorChar)[0];
        if (SkipFolders.Contains(first, StringComparer.OrdinalIgnoreCase)) return false;
        // Server.MirADB 是账号；Server.Mir*.json 是角色、行会这些的附加数据
        return !(first.StartsWith("Server.Mir", StringComparison.OrdinalIgnoreCase) && relative == first && Path.GetExtension(first).ToLowerInvariant() is not (".exe" or ".dll" or ".config"))
            && !(relative == first && Path.GetExtension(first).Equals(".log", StringComparison.OrdinalIgnoreCase));
    }

    public void Write(string database)
    {
        var files = Directory.EnumerateFiles(_server, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = false, AttributesToSkip = FileAttributes.ReparsePoint })
            .Select(f => (Path: f, Relative: Path.GetRelativePath(_server, f))).Where(f => Wanted(f.Relative)).ToList();
        long size = files.Sum(f => new FileInfo(f.Path).Length) + result.MapFiles.Values.Sum(f => new FileInfo(f).Length);
        try
        {
            if (new DriveInfo(Path.GetPathRoot(_target)!).AvailableFreeSpace < size + (200L << 20)) throw new UserException($"硬盘空间不够，测试服要 {size / 1048576.0:N0} MB，换一个盘放结果。");
        }
        catch (Exception error) when (error is ArgumentException or IOException) { /* 网络盘查不到剩余空间，直接写，写不下会报错 */ }

        // 先写进临时名字，全部成功才改成“测试服”，中途断了不会留下半个看起来能用的服
        string building = _target + "_没写完";
        building = FolderTools.Fresh(building);
        try
        {
            int done = 0;
            foreach (var (path, relative) in files)
            {
                if (done++ % 200 == 0) progress($"复制服务端… {done:N0} / {files.Count:N0}");
                Copy(path, Path.Combine(building, relative));
            }
            progress("放进搬好的数据库、脚本、爆率…");
            Copy(database, Path.Combine(building, "Server.MirDB"));
            Scripts(building);
            Edits(building);
            Maps(building);
            MapTitles(building);
            Directory.Move(building, _target);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { throw new UserException($"测试服没写完：{error.Message}。写了一半的在 {building}，可以删掉。正式服没有动。"); }
    }

    private static void Copy(string from, string to)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        using var source = new FileStream(from, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var target = new FileStream(to, FileMode.CreateNew, FileAccess.Write);
        source.CopyTo(target);
    }

    private static void Put(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text, new UTF8Encoding(false));
    }

    private void Scripts(string root)
    {
        var skipped = result.SameNames.Where(s => s.Kind == "怪物" && !s.UseGom).Select(s => s.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, converted) in result.Scan.Output)
        {
            string text = name.StartsWith("Envir/NPCs/", StringComparison.OrdinalIgnoreCase) ? Craft(name, converted) : converted;
            if (!name.StartsWith("Envir/", StringComparison.Ordinal)) continue;
            string path = Path.GetFullPath(Path.Combine(root, name.Replace('/', Path.DirectorySeparatorChar)));
            if (!FolderTools.Inside(path, root)) continue;
            if (!File.Exists(path)) { Put(path, text); continue; }
            bool drop = name.StartsWith("Envir/Drops/", StringComparison.OrdinalIgnoreCase);
            if (name.Equals("Envir/NPCs/00Default.txt", StringComparison.OrdinalIgnoreCase) || name.Equals("Envir/Robot_def/RobotManage.txt", StringComparison.OrdinalIgnoreCase))
            {
                var file = TextFile.Read(path, name);
                if (file.State != FileState.Normal) { Skip("引擎原来的这个文件读不出来，没有合并"); continue; }
                Put(path, Merge(string.Join("\r\n", file.Lines), text, result.SharedPages));
                continue;
            }
            // 怪物用引擎原来的，爆率也就用引擎原来的
            if (drop ? skipped.Contains(Path.GetFileNameWithoutExtension(name)) : result.Options.KeepWorld) { Skip(drop ? "怪物同名跳过了，爆率也用引擎原来的" : "引擎里已经有同名文件，没有盖掉"); continue; }
            Put(path, text);
            result.Remarks.Add(new(drop ? "爆率" : "脚本", name["Envir/".Length..], "引擎里也有这个文件，测试服里换成了版本的", false));

            void Skip(string why) => result.Remarks.Add(new(drop ? "爆率" : "脚本", name["Envir/".Length..], why, true));
        }
    }

    /// <summary>有打造功能的 NPC：GOM 按 [goods] 里的物品列配方，引擎要单独写一段 [RECIPE]。</summary>
    private string Craft(string name, string text)
    {
        if (result.Recipes.Count == 0 || !text.Contains("[@CRAFT", StringComparison.OrdinalIgnoreCase) && !text.Contains("/@CRAFT", StringComparison.OrdinalIgnoreCase)) return text;
        var lines = text.Replace("\r\n", "\n").Split('\n');
        var made = lines.SkipWhile(l => !l.Trim().Equals("[TRADE]", StringComparison.OrdinalIgnoreCase)).Skip(1).TakeWhile(l => !l.TrimStart().StartsWith('[')).Select(l => l.Trim().Split([' ', '\t'])[0]).Where(result.Recipes.Contains).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (made.Count > 0) return text.TrimEnd() + "\r\n\r\n[RECIPE]\r\n" + string.Join("\r\n", made) + "\r\n";
        result.Remarks.Add(new("打造", name["Envir/".Length..], "这个 NPC 有打造功能，但它的 [goods] 里没有一件有配方，打造窗口会是空的", false));
        return text;
    }

    private void Edits(string root)
    {
        foreach (var edit in result.Edits)
        {
            string path = Path.GetFullPath(Path.Combine(root, edit.Path.Replace('/', Path.DirectorySeparatorChar)));
            if (!FolderTools.Inside(path, root)) continue;
            string old = "";
            if (File.Exists(path))
            {
                var file = TextFile.Read(path, edit.Path);
                if (file.State != FileState.Normal) { result.Remarks.Add(new("配置", edit.Path, "引擎原来的这个文件读不出来，没有改", true)); continue; }
                old = string.Join("\r\n", file.Lines);
            }
            Put(path, edit.Change(old));
        }
    }

    /// <summary>两边都有的触发页面：引擎原来的先执行，GOM 的接在后面；只有一边有的直接放进去。</summary>
    public static string Merge(string engine, string gom, List<string> shared)
    {
        var (head, pages) = Pages(engine);
        var (extraHead, extras) = Pages(gom);
        foreach (string line in extraHead)
            if (!line.StartsWith(';') && line.Trim().Length > 0 && !head.Contains(line)) head.Add(line);
        foreach (var (name, lines) in extras)
        {
            var body = lines;
            while (body.Count > 0 && body[^1].Trim().Length == 0) body.RemoveAt(body.Count - 1);
            int at = pages.FindIndex(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (at < 0) { pages.Add((name, [.. body, ""])); continue; }
            if (name.Equals("[@Main]", StringComparison.OrdinalIgnoreCase)) continue;
            shared.Add(name);
            var old = pages[at].Lines;
            while (old.Count > 0 && old[^1].Trim().Length == 0) old.RemoveAt(old.Count - 1);
            old.Add("; ---- 下面是从 GOM 版本搬进来的 ----");
            // 没有 #IF 开头的话会接到上一段的条件里去
            if (!body.Any(l => l.Trim().StartsWith('#')) || !body.First(l => l.Trim().StartsWith('#')).Trim().Equals("#IF", StringComparison.OrdinalIgnoreCase)) old.Add("#IF");
            old.AddRange(body);
            old.Add("");
        }
        return string.Join("\r\n", head.Concat(pages.SelectMany(p => p.Lines.Prepend(p.Name))));

        static (List<string> Head, List<(string Name, List<string> Lines)> Pages) Pages(string text)
        {
            var head = new List<string>();
            var pages = new List<(string, List<string>)>();
            foreach (string line in text.Replace("\r\n", "\n").Split('\n'))
                if (Regex.IsMatch(line, @"^\s*\[.+\]\s*$")) pages.Add((line.Trim(), []));
                else if (pages.Count == 0) head.Add(line);
                else pages[^1].Item2.Add(line);
            return (head, pages);
        }
    }

    private void Maps(string root)
    {
        string client = Path.Combine(result.Options.Output, "客户端也要放的地图");
        var maps = result.SameNames.Where(s => s.Kind == "地图" && !s.UseGom).Select(s => s.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var (map, file) in result.MapFiles)
        {
            string path = Path.Combine(root, "Maps", map + ".map");
            if (File.Exists(path))
            {
                if (File.ReadAllBytes(path).AsSpan().SequenceEqual(File.ReadAllBytes(file))) continue;
                if (maps.Contains(map)) { result.Remarks.Add(new("地图文件", map, "两边的 .map 不一样，这张地图跳过了，用引擎原来的", true)); continue; }
                File.Delete(path);
                result.Remarks.Add(new("地图文件", map, "两边的 .map 不一样，测试服里换成了版本的，客户端也要换", false));
            }
            Copy(file, path);
            string copy = Path.Combine(client, map + ".map");
            if (!File.Exists(copy)) Copy(file, copy);
        }
    }

    /// <summary>引擎的汉化表按地图编号给名字，会把版本自己起的地图名盖掉，所以在表的最后补上版本的名字（后面的优先）。</summary>
    private void MapTitles(string root)
    {
        string path = Path.Combine(root, "Localization", "Chinese", "Maps.txt");
        if (!File.Exists(path)) return;
        string text = File.ReadAllText(path);
        var known = text.Split('\n').Where(l => !l.StartsWith('#') && l.Contains('\t')).Select(l => l.TrimEnd('\r').Split('\t')).GroupBy(p => p[0]).ToDictionary(g => g.Key, g => g.Last()[1], StringComparer.Ordinal);
        var skipped = result.SameNames.Where(s => s.Kind == "地图" && !s.UseGom).Select(s => s.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var extra = new StringBuilder();
        foreach (string line in result.Scan.Output.GetValueOrDefault("导入用/MapInfo.txt", "").Split("\r\n"))
            if (Regex.Match(line, @"^\[(\S+) (\S+)\]") is { Success: true } m && !skipped.Contains(m.Groups[1].Value)
                && known.TryGetValue(m.Groups[1].Value, out string? shown) && m.Groups[2].Value.Replace('*', ' ') is var title && shown != title) extra.Append($"{m.Groups[1].Value}\t{title}\r\n");
        if (extra.Length > 0) File.WriteAllText(path, text.TrimEnd() + "\r\n# 从 GOM 版本搬进来的地图名\r\n" + extra, new UTF8Encoding(false));
    }
}
