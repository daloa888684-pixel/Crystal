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
internal sealed class ServerWriter(ImportResult result, Action<string> progress, bool isolated = false)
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
        // 一键转只写转换结果，不带底板文件、程序、配置或账号，也不再写第二份地图。
        var files = isolated ? [] : Directory.EnumerateFiles(_server, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = false, AttributesToSkip = FileAttributes.ReparsePoint })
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
            if (isolated) ImportPlainTitles(building);
            SwitchOff(building);
            GameVersion.Mark(building);
            Directory.Move(building, _target);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { throw new UserException($"测试服没写完：{error.Message}。写了一半的在 {building}，可以删掉。正式服没有动。"); }
    }

    /// <summary>测试服不能替正式服收充值，也不能占着跨服的共享文件夹。</summary>
    private void SwitchOff(string root)
    {
        foreach (var (name, what) in new[] { ("Recharge.ini", "充值接口"), ("CrossSiege.ini", "跨服沙城") })
        {
            string path = Path.Combine(root, "Configs", name);
            if (!File.Exists(path)) continue;
            byte[] data = File.ReadAllBytes(path);
            // 只动等号后面的字，用单字节读写，别的字节（不管什么编码）都不变
            var encoding = data.Length > 1 && data[0] == 0xFF && data[1] == 0xFE ? Encoding.Unicode : Encoding.Latin1;
            string text = encoding.GetString(data), off = Regex.Replace(text, @"(?im)^(\s*Enabled\s*=)[ \t]*(true|1|yes)\b", "$1False");
            if (off == text) continue;
            File.WriteAllBytes(path, encoding.GetBytes(off));
            result.Remarks.Add(new("设置", name, $"测试服里关掉了{what}，免得和正式服抢。真要在测试服里试，把 Enabled 改回 True", false));
        }
    }


    private void ImportPlainTitles(string root)
    {
        const string file = "Titles.txt";
        string? source = result.Scan.Version.Find(file);
        if (source == null && !result.Scan.Findings.Any(f => f.Name is "CONFERTITLE" or "GIVETITLE" or "CHECKTITLE" or "WEARTITLE"))
            return;
        if (source == null)
        {
            Missing("缺少可读称号表。请核对 NPC 用的称号编号，或把无属性的称号按“编号|名称”放到 Envir/Titles.txt。");
            return;
        }

        TextFile text = TextFile.Read(source, file);
        if (text.State != FileState.Normal)
        {
            Missing("Envir/Titles.txt 读不出来。请提供文本格式的称号表。");
            return;
        }
        var rows = new List<string>();
        var ids = new HashSet<short>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < text.Lines.Length; i++)
        {
            string line = text.Lines[i].Trim();
            if (line.Length == 0 || line[0] is ';' or '#' || line.StartsWith("//")) continue;
            string[] cells = line.Split('|', StringSplitOptions.TrimEntries);
            if (cells is not [var number, var name] || !short.TryParse(number, out short id) || id <= 0 ||
                name.Length is < 1 or > 64 || name.Any(char.IsControl) || name.Contains('<') || name.Contains('>') ||
                !ids.Add(id) || !names.Add(name))
            {
                Missing($"Envir/Titles.txt 第 {i + 1} 行需用唯一的正编号和称号名。带属性的旧表请核对后补到测试服 Configs/Titles.txt。");
                return;
            }
            rows.Add($"{id}|{name}");
        }

        if (rows.Count == 0) { Missing("Envir/Titles.txt 没有可用称号。请补编号和名称。"); return; }
        Put(Path.Combine(root, "Configs", file), string.Join("\r\n", rows) + "\r\n");
        progress($"已带入 {rows.Count} 条文本称号定义。");

        void Missing(string text) => result.Remarks.Add(new("称号", file, text, true));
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

    /// <summary>脚本里记的“最多转几次”，跟着这个服务端自己的设置。</summary>
    internal static string Rebirths(string root, string text)
    {
        string line = $"MOV {Rewriter.RebirthLimit} ", path = Path.Combine(root, "Configs", "RebirthTitle.ini");
        if (!text.Contains(line) || !File.Exists(path)) return text;
        var set = Regex.Match(File.ReadAllText(path), @"^\s*MaxRebirth\s*=\s*(\d{1,4})", RegexOptions.IgnoreCase | RegexOptions.Multiline);
        return set.Success ? text.Replace(line + Rewriter.DefaultRebirths, line + Math.Min(250, int.Parse(set.Groups[1].Value))) : text;
    }

    private void Scripts(string root)
    {
        var skipped = result.SameNames.Where(s => s.Kind == "怪物" && !s.UseGom).Select(s => s.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, converted) in result.Scan.Output)
        {
            string text = name.StartsWith("Envir/NPCs/", StringComparison.OrdinalIgnoreCase) ? Craft(name, Rebirths(root, converted)) : converted;
            if (!name.StartsWith("Envir/", StringComparison.Ordinal)) continue;
            string path = Path.GetFullPath(Path.Combine(root, name.Replace('/', Path.DirectorySeparatorChar)));
            if (!FolderTools.Inside(path, root)) continue;
            if (!File.Exists(path)) { Put(path, text); continue; }
            bool drop = name.StartsWith("Envir/Drops/", StringComparison.OrdinalIgnoreCase);
            if (name.Equals("Envir/NPCs/00Default.txt", StringComparison.OrdinalIgnoreCase) || name.Equals("Envir/Robot_def/RobotManage.txt", StringComparison.OrdinalIgnoreCase))
            {
                var file = TextFile.Read(path, name);
                if (file.State != FileState.Normal) { Skip("引擎原来的这个文件读不出来，没有合并"); continue; }
                Put(path, MergeAll(root, string.Join("\r\n", file.Lines), text));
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

    internal static List<(string Path, string Text)> Insertions(string root, string engine)
    {
        var inserted = new List<(string Path, string Text)>();
        var queue = new Queue<string>([engine]);
        while (queue.TryDequeue(out string? text))
            foreach (Match m in Regex.Matches(text, @"(?im)^\s*#INSERT\s+\[([^\]\r\n]+)\]"))
            {
                string file = Path.GetFullPath(Path.Combine(root, "Envir", m.Groups[1].Value.Replace('\\', Path.DirectorySeparatorChar)));
                if (!FolderTools.Inside(file, root) || !File.Exists(file) || inserted.Any(i => i.Path.Equals(file, StringComparison.OrdinalIgnoreCase))) continue;
                if (TextFile.Read(file, Path.GetFileName(file)) is not { State: FileState.Normal } read) continue;
                inserted.Add((file, string.Join("\r\n", read.Lines)));
                queue.Enqueue(inserted[^1].Text);
            }
        return inserted;
    }

    /// <summary>
    /// 引擎的 00Default 可以只写几行 #INSERT，页面都在别的文件里。同名页面在哪个文件，就接到哪个文件里，
    /// 顺序和引擎读的一样：先是本文件，再是引用的，引用里还有引用的接在最后。
    /// </summary>
    private string MergeAll(string root, string engine, string gom)
    {
        var inserted = Insertions(root, engine);
        var own = Pages(engine).Pages.Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var (head, extras) = Pages(gom);
        foreach (var (file, text) in inserted)
        {
            var there = Pages(text).Pages.Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var here = extras.Where(e => there.Contains(e.Name) && !own.Contains(e.Name)).ToList();
            if (here.Count == 0) continue;
            extras.RemoveAll(here.Contains);
            string mine = string.Join("\r\n", here.SelectMany(p => p.Lines.Prepend(p.Name)));
            Put(file, Merge(text, mine, result.SharedPages));
        }
        return Merge(engine, string.Join("\r\n", head.Concat(extras.SelectMany(p => p.Lines.Prepend(p.Name)))), result.SharedPages);
    }

    /// <summary>两边都有的触发页面：引擎原来的先执行，GOM 的接在后面；只有一边有的直接放进去。</summary>
    public static string Merge(string engine, string gom, List<string> shared)
    {
        var (head, pages) = Pages(engine);
        var (extraHead, extras) = Pages(gom);
        var extraPages = new List<(string, List<string>)>();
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
            if (old.Any(l => l.Trim().Equals("BREAK", StringComparison.OrdinalIgnoreCase)))
            {
                // 引擎那一页有 BREAK，接在后面会被它挡住。另放一页，最先跑它，两边谁停都不碍着谁
                string apart = name.TrimEnd(']') + "_版本]";
                pages[at].Lines.InsertRange(0, ["; ---- 从 GOM 版本搬进来的，内容在后面那一页 ----", "#IF", "#ACT", $"LOOPGOTO {apart.Trim('[', ']')} 1", .. old.FirstOrDefault(l => l.Trim().Length > 0 && !l.Trim().StartsWith(';')) is { } next && next.Trim().StartsWith('#') ? Array.Empty<string>() : ["#IF", "#SAY"]]);
                extraPages.Add((apart, [.. body, ""]));
                continue;
            }
            while (old.Count > 0 && old[^1].Trim().Length == 0) old.RemoveAt(old.Count - 1);
            old.Add("; ---- 下面是从 GOM 版本搬进来的 ----");
            // 没有 #IF 开头的话会接到上一段的条件里去
            if (!body.Any(l => l.Trim().StartsWith('#')) || !body.First(l => l.Trim().StartsWith('#')).Trim().Equals("#IF", StringComparison.OrdinalIgnoreCase)) old.Add("#IF");
            old.AddRange(body);
            old.Add("");
        }
        pages.AddRange(extraPages);
        return string.Join("\r\n", head.Concat(pages.SelectMany(p => p.Lines.Prepend(p.Name))));
    }

    internal static (List<string> Head, List<(string Name, List<string> Lines)> Pages) Pages(string text)
    {
        var head = new List<string>();
        var pages = new List<(string, List<string>)>();
        foreach (string line in text.Replace("\r\n", "\n").Split('\n'))
            if (Regex.IsMatch(line, @"^\s*\[.+\]\s*$")) pages.Add((line.Trim(), []));
            else if (pages.Count == 0) head.Add(line);
            else pages[^1].Item2.Add(line);
        return (head, pages);
    }

    private void Maps(string root)
    {
        string client = Path.Combine(result.Options.Output, "客户端也要放的地图");
        var maps = result.SameNames.Where(s => s.Kind == "地图" && !s.UseGom).Select(s => s.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var (map, file) in result.MapFiles)
        {
            if (isolated && (map.Length == 0 || map is "." or ".." || map.IndexOfAny(['/', '\\', ':']) >= 0 ||
                map.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0))
                throw new UserException($"地图编号“{map}”不能用作文件名。请核对 MapInfo.txt。");
            string path = Path.Combine(root, "Maps", map + ".map");
            if (File.Exists(path))
            {
                if (File.ReadAllBytes(path).AsSpan().SequenceEqual(File.ReadAllBytes(file))) continue;
                if (maps.Contains(map)) { result.Remarks.Add(new("地图文件", map, "两边的 .map 不一样，这张地图跳过了，用引擎原来的", true)); continue; }
                File.Delete(path);
                result.Remarks.Add(new("地图文件", map, "两边的 .map 不一样，测试服里换成了版本的，客户端也要换", false));
            }
            Copy(file, path);
            if (isolated) continue;
            string copy = Path.Combine(client, map + ".map");
            if (File.Exists(copy) && File.ReadAllBytes(copy).AsSpan().SequenceEqual(File.ReadAllBytes(file))) continue;
            // 上次的旧图、写了一半的图：先写成临时名，写完再换
            string half = copy + ".没写完";
            if (File.Exists(half)) File.Delete(half);
            Copy(file, half);
            File.Move(half, copy, true);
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
