// SPDX-License-Identifier: GPL-3.0-only
using System.Text;
using System.Text.RegularExpressions;

namespace ScriptCheckup;

/// <summary>找到服务端里的脚本，抄一份到临时文件夹，让引擎读，再按引擎的规则分成页和段。</summary>
public sealed class Loader
{
    private readonly EngineHost _engine;
    private readonly string _server, _envir;
    /// <summary>抄进来的文件：相对 Envir 的路径（正斜杠）→ 原样的行。</summary>
    private readonly Dictionary<string, string[]> _files = new(StringComparer.OrdinalIgnoreCase);

    public List<Script> Scripts { get; } = [];
    public List<Finding> Findings { get; } = [];
    /// <summary>数据库里没有 NPC 指到、别的脚本也没有引用的文件。写得对不对都不影响游戏，没有往下查。</summary>
    public List<string> Unused { get; } = [];
    public IReadOnlyDictionary<string, string[]> Files => _files;
    public int LineCount { get; private set; }
    /// <summary>读不了、太大，没有看的文件。</summary>
    public List<string> Unread { get; } = [];
    public List<string> TooBig { get; } = [];
    /// <summary>编码混着或者认不准，不能自动改的文件。</summary>
    public HashSet<string> Untouchable { get; } = new(StringComparer.OrdinalIgnoreCase);

    public Loader(EngineHost engine, string server, string envir)
    {
        (_engine, _server, _envir) = (engine, server, envir);
    }

    /// <summary>拖进来的可能是服务端文件夹、Envir，也可能只是一个装着脚本的文件夹。</summary>
    public static (string Server, string Envir)? Locate(string path)
    {
        path = Path.GetFullPath(path.Trim().Trim('"'));
        if (File.Exists(path)) path = Path.GetDirectoryName(path)!;
        for (var at = new DirectoryInfo(path); at != null; at = at.Parent)
        {
            if (Child(at.FullName, "Envir") is { } envir && Child(envir, "NPCs") != null) return (at.FullName, envir);
            if (Child(at.FullName, "NPCs") != null) return (at.Name.Equals("Envir", StringComparison.OrdinalIgnoreCase) && at.Parent != null ? at.Parent.FullName : at.FullName, at.FullName);
        }
        // 解压出来常常多套一层，往下找两层
        if (Directory.Exists(path))
            foreach (string found in Directory.EnumerateDirectories(path, "NPCs", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 4, IgnoreInaccessible = true, MatchCasing = MatchCasing.CaseInsensitive }))
                if (Path.GetFileName(Path.GetDirectoryName(found)!).Equals("Envir", StringComparison.OrdinalIgnoreCase)) return Locate(Path.GetDirectoryName(found)!);
        return null;
    }

    private static string? Child(string folder, string name) => !Directory.Exists(folder) ? null :
        Directory.EnumerateDirectories(folder, name, new EnumerationOptions { MatchCasing = MatchCasing.CaseInsensitive, IgnoreInaccessible = true }).FirstOrDefault();

    /// <summary>这几个文件夹里没有脚本，有的很大。</summary>
    private static readonly string[] Skipped = ["Drops", "Goods", "Routes", "Recipe", "Previews", "Backup", "Backups"];

    public void Load(Action<string> progress)
    {
        progress("抄一份脚本出来…");
        CopyFiles();
        // 先由引擎把每个文件连引用一起读出来
        progress("读脚本…");
        var expanded = new Dictionary<string, List<SourceLine>>(StringComparer.OrdinalIgnoreCase);
        var referenced = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var called = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var scripts = _files.Keys.Where(f => f.StartsWith("NPCs/", StringComparison.OrdinalIgnoreCase)).ToList();
        foreach (string file in _files.Keys) FindReferences(file, referenced, called);
        var npcs = _engine.HasDatabase ? _engine.NpcFiles.Select(n => "NPCs/" + n.Replace('\\', '/') + ".txt").ToHashSet(StringComparer.OrdinalIgnoreCase) : null;
        // 又被别的脚本引用、自己也是 NPC 的，两边都要查
        bool Npc(string file) => npcs != null ? npcs.Contains(file) : _external.ContainsKey(file) && _files[file].Any(l => l.Trim().Equals("[@MAIN]", StringComparison.OrdinalIgnoreCase));
        var heads = scripts.Where(f => !referenced.Contains(f) || Npc(f)).ToList();
        AddCircles(heads, scripts);
        foreach (string file in heads)
        {
            var (lines, complaints) = _engine.Read(Path.Combine(".", "Envir", file.Replace('/', Path.DirectorySeparatorChar)));
            expanded[file] = lines.Select(l => l with { File = Shown(l.File) }).ToList();
            foreach (var complaint in complaints) ReferenceProblem(file, complaint);
        }
        CheckCallCycles();

        // 脚本都读进内存了。把临时文件夹里的换成空的：后面引擎碰到 CALL 会去载入那个文件，互相调用的会把它拖垮
        foreach (string file in scripts) File.WriteAllText(Path.Combine(_engine.Envir, file.Replace('/', Path.DirectorySeparatorChar)), "");
        // 别的文件夹里的也可能被 CALL 到，里面的路径同样不能指到外面去
        foreach (var (file, lines) in _files)
            if (!file.StartsWith("NPCs/", StringComparison.OrdinalIgnoreCase) && lines.Any(l => !ReferenceEquals(EngineHost.StayInside(l), l)))
                File.WriteAllLines(Path.Combine(_engine.Envir, file.Replace('/', Path.DirectorySeparatorChar)), lines.Select(EngineHost.StayInside));

        int done = 0;
        foreach (var (file, lines) in expanded)
        {
            if (++done % 100 == 0) progress($"核对命令…　{done} / {expanded.Count}");
            string name = Path.GetFileNameWithoutExtension(file);
            bool top = !file["NPCs/".Length..].Contains('/');
            var kind = top && name.Equals("00Default", StringComparison.OrdinalIgnoreCase) ? ScriptKind.Default
                : top && name.Equals("00Monster", StringComparison.OrdinalIgnoreCase) ? ScriptKind.Monster
                : top && name.Equals("00Robot", StringComparison.OrdinalIgnoreCase) ? ScriptKind.Robot
                : called.Contains(file) ? ScriptKind.Called : ScriptKind.Npc;
            if (npcs != null && kind == ScriptKind.Npc && !npcs.Contains(file))
            {
                if (_external.ContainsKey(file)) continue; // 有别的脚本用 CALLEX 叫它，放到后面一起查
                Unused.Add(Shown("Envir/" + file));
                continue;
            }
            Scripts.Add(Build(file, kind, lines, null, _external.GetValueOrDefault(file)));
        }
        OtherScripts(progress);
        CalledFromElsewhere();
        LineCount = Scripts.SelectMany(s => s.Lines).Select(l => (l.File, l.Number)).Distinct().Count();
    }

    /// <summary>几个文件用 #INSERT 绕成一圈的，每个都“被别人引用”，挑第一个当头，不然一个都查不到。</summary>
    private void AddCircles(List<string> heads, List<string> scripts)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Mark(string file) { if (seen.Add(file)) foreach (var to in _inserts[file]) Mark(to); }
        foreach (string file in heads) Mark(file);
        foreach (string file in _external.Keys) Mark(file);
        foreach (string file in scripts.Where(f => !seen.Contains(f)).Order(StringComparer.OrdinalIgnoreCase).ToList())
            if (!seen.Contains(file)) { heads.Add(file); Mark(file); }
    }

    internal const string RobotManage = "Robot_def/RobotManage.txt", QuestMission = "Market_Def/QMission-0.txt";

    /// <summary>脚本里用 CALLEX 叫到的文件，和叫的是哪几页。</summary>
    private readonly Dictionary<string, HashSet<string>> _external = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>不在 NPCs 文件夹里的脚本：M2 的机器人定时、任务脚本，还有 CALLEX 叫的公共文件。</summary>
    private void OtherScripts(Action<string> progress)
    {
        progress("读机器人和公共脚本…");
        if (_files.ContainsKey(RobotManage)) Scripts.Add(Build(RobotManage, ScriptKind.Robot, Rows(RobotManage), _engine.ReadRobotSchedules().Pages));
        if (_files.TryGetValue(QuestMission, out var mission))
            Scripts.Add(Build(QuestMission, ScriptKind.Npc, Rows(QuestMission), mission.Where(l => l.StartsWith(";!QMissionPages=", StringComparison.OrdinalIgnoreCase))
                .SelectMany(l => l[(l.IndexOf('=') + 1)..].Split([',', '，'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)).Append("Login").Select(n => $"[@{n}]")));
        foreach (var (file, pages) in _external)
        {
            // 用了 #DEFINE 的要先替换，照原文查会查错
            if (!_files.TryGetValue(file, out var lines) || Scripts.Any(s => s.File.Equals(Shown("Envir/" + file), StringComparison.OrdinalIgnoreCase)) || lines.Any(l => l.TrimStart().StartsWith("#DEFINE", StringComparison.OrdinalIgnoreCase))) continue;
            Scripts.Add(Build(file, ScriptKind.Called, Rows(file), pages));
        }

        List<SourceLine> Rows(string file) => _files[file].Select((l, i) => new SourceLine(l.Trim() is "{" or "}" ? "" : l, Shown("Envir/" + file), i + 1)).ToList();
    }

    /// <summary>引擎报的是 Envir\NPCs\a.txt，给用户看也用这个样子。</summary>
    private static string Shown(string file) => file.Replace('/', '\\');

    // ---------------- 抄文件 ----------------

    private void CopyFiles()
    {
        foreach (string path in Directory.EnumerateFiles(_envir, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint }))
        {
            string relative = Path.GetRelativePath(_envir, path).Replace('\\', '/');
            if (Skipped.Contains(relative.Split('/')[0], StringComparer.OrdinalIgnoreCase)) continue;
            if (!relative.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)) continue;
            bool script = IsScript(relative);
            if (new FileInfo(path).Length > 20_000_000) { TooBig.Add(Shown("Envir/" + relative)); continue; }
            if (TextFile.Bytes(path) is not { } bytes) { Unread.Add(Shown("Envir/" + relative)); continue; }
            var read = TextFile.Read(bytes);
            // 名单文件引擎会自己认老编码，只有脚本不行
            if (read.Coding != Coding.Fine && script) Findings.Add(WrongEncoding(relative, bytes, read));
            if (read.Coding is Coding.Mixed or Coding.Unsure) Untouchable.Add(Shown("Envir/" + relative));
            string target = Path.Combine(_engine.Envir, relative.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            string[] lines = Lines(read.Text);
            // 在 Linux 上跑测试时，引用路径里的反斜杠要换一下
            if (script && Path.DirectorySeparatorChar == '/') lines = lines.Select(l => l.StartsWith("#IN", StringComparison.OrdinalIgnoreCase) || l.StartsWith("CALL ", StringComparison.OrdinalIgnoreCase) ? l.Replace('\\', '/') : l).ToArray();
            bool keep = script || relative.StartsWith("NameLists/", StringComparison.OrdinalIgnoreCase) || lines.Length < 5000;
            File.WriteAllLines(target, keep ? lines : lines.Select(EngineHost.StayInside));
            if (keep) _files[relative] = lines;
        }
        CopyConfigs();
    }

    private static string[] Lines(string text)
    {
        using var reader = new StringReader(text);
        var lines = new List<string>();
        while (reader.ReadLine() is { } line) lines.Add(line);
        return lines.ToArray();
    }

    internal static bool IsScript(string relative) =>
        relative.StartsWith("NPCs/", StringComparison.OrdinalIgnoreCase) || relative.StartsWith("SystemScripts/", StringComparison.OrdinalIgnoreCase) ||
        relative.Equals(RobotManage, StringComparison.OrdinalIgnoreCase) || relative.Equals(QuestMission, StringComparison.OrdinalIgnoreCase);

    /// <summary>认得准的才说这个工具能改。</summary>
    internal const string EncodingFix = "用 Notepad++ 打开，菜单「编码」→「转为 UTF-8 编码」再保存。注意是「转为」，不是「使用」。这个工具的「改格式毛病…」也能改。";

    private static Finding WrongEncoding(string relative, byte[] bytes, TextFile read)
    {
        string file = Shown("Envir/" + relative);
        int line = read.OldLines.Count > 0 ? read.OldLines[0] : 1 + bytes.TakeWhile(b => b < 0x80).Count(b => b == '\n');
        return read.Coding switch
        {
            Coding.Mixed => new Finding(Severity.重要, "101", "文件编码不对，中文会变乱码", file, line, "", $"这个文件大部分是 UTF-8，{TextFile.Rows(read.OldLines)}是老编码（ANSI / GBK），多半是从别处粘过来的。这几行在游戏里是乱码，带中文的按钮点不动。",
                "整个文件不要转编码，转了别的行会变乱码。把这几行的中文重新打一遍再保存。这个工具不替你改这个文件。"),
            Coding.Unsure => new Finding(Severity.重要, "101", "文件编码不对，中文会变乱码", file, line, "", "引擎只按 UTF-8 读脚本，这个文件不是。可能是简体的老编码，也可能是繁体（BIG5）、别的语言，工具认不准。",
                "先另存一份。用 Notepad++ 打开，菜单「编码」→「字符集」里试简体、繁体，看哪一种中文是对的，再「转为 UTF-8 编码」保存。这个工具不替你改这个文件。"),
            _ => new Finding(Severity.重要, "101", "文件编码不对，中文会变乱码", file, line, "", "引擎只按 UTF-8 读脚本，这个文件是老编码（ANSI / GBK）。对话是乱码，带中文的按钮点不动，中文的物品名也找不到。", EncodingFix),
        };
    }

    /// <summary>只抄脚本认变量、认货币、认名字要用的几份，别的配置里可能有密码，不碰。</summary>
    private void CopyConfigs()
    {
        if (Child(_server, "Configs") is not { } configs) return;
        foreach (string path in Directory.EnumerateFiles(configs))
            if (Path.GetFileName(path).ToLowerInvariant() is "scriptvars.ini" or "scriptlang.ini" or "gomscript.ini" or "gmdatabasenamealiases.json" or "gomids.txt" or "gomsounds.txt")
                if (TextFile.Bytes(path) is { } bytes) File.WriteAllBytes(Path.Combine(_engine.Home, "Configs", Path.GetFileName(path)), bytes);
                else Unread.Add("Configs\\" + Path.GetFileName(path));
    }

    // ---------------- 谁引用谁 ----------------

    private static readonly Regex Reference = new(@"^#(?:INSERT|INCLUDE)\s+\[?\\?(?<path>[^\]]+)\]?", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly List<(string From, int Line, string Text, string To)> _calls = [];
    private readonly List<(string From, string To)> _insertions = [];
    private ILookup<string, string> _inserts => _insertLookup ??= _insertions.ToLookup(i => i.From, i => i.To, StringComparer.OrdinalIgnoreCase);
    private ILookup<string, string>? _insertLookup;

    private void FindReferences(string file, HashSet<string> referenced, HashSet<string> called)
    {
        if (!IsScript(file)) return;
        string[] lines = _files[file];
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i];
            if (line.Length == 0 || line[0] == ';') continue;
            if (Reference.Match(line) is { Success: true } m) { string to = Clean(m.Groups["path"].Value); referenced.Add(to); _insertions.Add((file, to)); }
            else if (line.AsSpan().TrimStart().StartsWith("CALL ", StringComparison.OrdinalIgnoreCase))
            {
                string[] parts = EngineHost.Tokens(line.Trim());
                if (parts.Length < 2) continue;
                string target = Clean("NPCs/" + parts[1].Trim('"')) + ".txt";
                called.Add(target);
                _calls.Add((file, i + 1, line.Trim(), target));
            }
            else if (line.Contains("CALLEX", StringComparison.OrdinalIgnoreCase) || line.Contains("LOADSCRIPT", StringComparison.OrdinalIgnoreCase))
                foreach (string part in EngineHost.Tokens(line.Trim()).Skip(1).Where(p => p.Trim('"', '[', ']').EndsWith(".txt", StringComparison.OrdinalIgnoreCase)))
                {
                    string target = Clean(part.Trim('"', '[', ']'));
                    referenced.Add(target);
                    if (!_external.TryGetValue(target, out var pages)) _external.Add(target, pages = new HashSet<string>(StringComparer.OrdinalIgnoreCase));
                    if (Regex.Match(line, @"\s(@[^\s(]+)") is { Success: true } page) pages.Add("[" + page.Groups[1].Value.Trim('"') + "]");
                }
        }
    }

    private static string Clean(string path)
    {
        var parts = new List<string>();
        foreach (string part in path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries))
            if (part == ".." && parts.Count > 0) parts.RemoveAt(parts.Count - 1);
            else if (part is not ("." or "..")) parts.Add(part.Trim());
        return string.Join('/', parts);
    }

    private void ReferenceProblem(string root, EngineHost.Complaint complaint)
    {
        string text = _files.TryGetValue(complaint.File.Replace("Envir/", "", StringComparison.OrdinalIgnoreCase), out var lines) && complaint.Number <= lines.Length ? lines[complaint.Number - 1].Trim() : "";
        bool include = text.StartsWith("#INCLUDE", StringComparison.OrdinalIgnoreCase), missing = complaint.Text.Contains("不存在"), circle = complaint.Text.Contains("循环引用");
        // 有这个文件，只是工具没能读它，不能说成没有
        if (missing && Unread.Concat(TooBig).Any(u => complaint.Text.Replace('/', '\\').Contains(u, StringComparison.OrdinalIgnoreCase))) return;
        string what = Regex.Replace(complaint.Text, @"\.[\\/]Envir[\\/]", "Envir\\") + "。" + (include && missing ? $"引擎读到这里就放弃，用它的 {Path.GetFileName(root)} 整个 NPC 所有页都是空的，点了没反应。" : "这一行引用的内容不会进来。");
        if (Findings.Any(f => f.File == Shown(complaint.File) && f.Line == complaint.Number && f.Id == "102")) return;
        Findings.Add(new Finding(include && missing ? Severity.重要 : Severity.一般, "102", "引用的文件有问题", Shown(complaint.File), complaint.Number, text, what,
            circle ? "几个文件绕了一圈又引用回来，把其中一行引用删掉。两边都要用的内容单独放一个文件。" : missing ? "核对文件名和文件夹，路径从 Envir 算起。文件还没做好就先把这一行删掉。" : "被 #INCLUDE 引用的页要用一对花括号包起来，{ 和 } 各占一行。"));
    }

    /// <summary>文件之间用 CALL 互相叫，引擎读的时候没有尽头。</summary>
    private void CheckCallCycles()
    {
        var next = _calls.ToLookup(c => c.From, StringComparer.OrdinalIgnoreCase);
        var reported = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var call in _calls)
        {
            var path = new List<string> { call.From };
            if (Reaches(call.To, call.From, path, []) && reported.Add(string.Join('|', path.Order(StringComparer.OrdinalIgnoreCase))))
                Findings.Add(new Finding(Behaviour.LoadsGuarded ? Severity.重要 : Severity.严重, "103", "两个脚本文件互相 CALL", Shown("Envir/" + call.From), call.Line, call.Text,
                    "绕了一圈又回到自己：" + string.Join(" → ", path.Append(call.From).Select(Path.GetFileNameWithoutExtension)) + (Behaviour.LoadsGuarded ? "。引擎读到绕回来的那一行会报错，那一行叫的内容不会进来。" : "。引擎读的时候没有尽头，服务端开不起来，也看不出是哪个文件。"),
                    "公共的内容单独放一个文件，只让别人 CALL 它，它自己不要再 CALL 回去。"));
        }

        bool Reaches(string from, string goal, List<string> path, HashSet<string> seen)
        {
            if (from.Equals(goal, StringComparison.OrdinalIgnoreCase)) return true;
            if (!seen.Add(from)) return false;
            path.Add(from);
            foreach (var c in next[from]) if (Reaches(c.To, goal, path, seen)) return true;
            path.RemoveAt(path.Count - 1);
            return false;
        }
    }

    // ---------------- 分页分段 ----------------

    /// <summary>引擎认页名的规则：[ 开头，] 结尾，后面多一个空格都不算。</summary>
    internal static bool IsHeader(string line) => line.StartsWith('[') && line.EndsWith(']');

    /// <summary>entries 是知道从哪几页进来的脚本；不写就由引擎说它自己会载入哪几页。called 是别的脚本用 CALLEX 叫的页。</summary>
    private Script Build(string file, ScriptKind kind, List<SourceLine> lines, IEnumerable<string>? entries = null, IEnumerable<string>? called = null)
    {
        var script = new Script { File = Shown("Envir/" + file), Kind = kind };
        // 引擎分页以前先丢掉空行
        script.Lines.AddRange(lines.Where(l => l.Text.Length > 0));

        Page? page = null;
        foreach (var line in script.Lines)
        {
            string text = line.Text;
            // “[@页] ” 后面多了空格的，引擎分不开，这里照页名算，毛病由规则去报
            if (IsHeader(text) || text[0] == '[' && IsHeader(text.TrimEnd()) && (text.StartsWith("[@") || EngineHost.Sections.Contains(text.TrimEnd())))
            {
                page = text.StartsWith("[@") ? new Page { Key = text.TrimEnd(), Header = line } : null;
                if (page != null) script.Pages.Add(page);
            }
            else page?.Lines.Add(line);
        }
        foreach (var each in script.Pages) Parse(each);
        MarkReachable(script, entries, called);
        if (entries == null && kind is ScriptKind.Npc or ScriptKind.Default && script.Pages.Count(p => p.Entry) > 1)
        {
            var copies = _engine.Copies(script.Lines.Select(l => l.Text.StartsWith('#') && _engine.BadSection(l.Text) != SectionFate.Fine ? ";" : l.Text), kind);
            foreach (var each in script.Pages) each.Copies = copies.GetValueOrDefault(each.Key);
        }
        return script;
    }

    private void Parse(Page page)
    {
        var slice = new List<string> { page.Key };
        slice.AddRange(page.Lines.Select(l => l.Text.StartsWith('#') && _engine.BadSection(l.Text) != SectionFate.Fine ? ";" : l.Text));
        var parsed = _engine.Parse(slice);
        page.Targets.UnionWith(parsed.Targets);
        // 物品框的放入、取出页没有按钮指过去；叫一群人跑的页，引擎是跑到了才去找。这两种单看一页看不出来
        foreach (var line in page.Lines.Where(l => l.Text[0] != ';'))
        {
            if (_engine.IsCommand("CHECKBOXITEMCOUNT", true))
                foreach (Match box in Regex.Matches(line.Text, @"<ITEMBOX:(\d+)", RegexOptions.IgnoreCase))
                    page.Targets.UnionWith([$"[@ItemIntoBox{box.Groups[1].Value}]", $"[@ItemOutBox{box.Groups[1].Value}]"]);
            if (Regex.Match(line.Text, @"^\s*(?:\S+\.)?(?:GOTOLABEL|GOTOLABELEX|HCALL|ETLOOPGOTO)\s.*?""?(@[^\s""]+)", RegexOptions.IgnoreCase) is { Success: true } call)
            {
                page.Targets.Add($"[{call.Groups[1].Value}]");
                _anywhere.Add($"[{call.Groups[1].Value}]");
            }
        }

        var segment = new Segment();
        page.Segments.Add(segment);
        string part = "SAY";
        for (int i = 0; i < page.Lines.Count; i++)
        {
            var line = page.Lines[i];
            string text = line.Text;
            // 开新段只认大写的 #IF 和 #OR（#OR 大小写都行）；页里第一行就是的不用再开
            if (i > 0 && (text.StartsWith("#IF") || text.ToUpper().StartsWith("#OR"))) page.Segments.Add(segment = new Segment());
            if (text[0] == ';') continue;
            if (text.StartsWith("#CALLEX ", StringComparison.OrdinalIgnoreCase)) { AddCommand(part.StartsWith("ELSE") ? segment.ElseActs : segment.Acts, text[1..], line, i, false); continue; }
            if (text[0] == '#')
            {
                string word = text[1..].ToUpper().Trim().Split(' ')[0];
                if (word is "SAY" or "ACT" or "ELSESAY" or "ELSEACT") part = word;
                else if (word is "IF" or "OR" or ['I', 'F', '(', ..])
                {
                    part = "IF";
                    segment.Head = line;
                    segment.StartsWithIf = word != "OR";
                    segment.Need = word == "OR" ? 1 : word.Length > 4 && int.TryParse(word[3..^1], out int need) ? Math.Max(0, need) : 0;
                }
                continue; // 引擎不认识的段落，由规则去报
            }
            switch (part)
            {
                case "SAY": segment.Say.Add(line); break;
                case "ELSESAY": segment.ElseSay.Add(line); break;
                case "ACT": AddCommand(segment.Acts, text, line, i, false); break;
                case "ELSEACT": AddCommand(segment.ElseActs, text, line, i, false); break;
                default: AddCommand(segment.Checks, text, line, i, true); break;
            }
        }

        void AddCommand(List<Command> list, string text, SourceLine line, int index, bool check)
        {
            string[] parts = EngineHost.Tokens(text.Trim());
            if (parts.Length == 0) return;
            bool not = check && parts[0].Equals("NOT", StringComparison.OrdinalIgnoreCase) && parts.Length > 1;
            if (not) parts = parts[1..];
            var command = new Command { Line = line, Name = parts[0].ToUpperInvariant(), Args = parts[1..], Not = not };
            if (parsed.Commands.TryGetValue(index + 1, out var taken)) command.Engine.AddRange(taken);
            parsed.Complaints.TryGetValue(index + 1, out string? said);
            // 有些命令报错时不带行号，单独再问一遍引擎
            if (said == null && (command.Engine.Count == 0 || parsed.Loose.Count > 0)) said = Ask(text, check).Message;
            command.Message = said ?? "";
            command.Verdict = command.Message.Length > 0 ? command.Engine.Count > 0 ? Verdict.Complained : Verdict.Refused
                : command.Engine.Count > 0 || Silent.Contains(command.Name) ? Verdict.Taken : Verdict.Dropped;
            list.Add(command);
        }
    }

    /// <summary>引擎认得、但是故意什么都不做的，不算被扔掉。</summary>
    private static readonly HashSet<string> Silent = ["SAVEVAR", "LOADVAR"];

    private readonly Dictionary<(string, bool), (bool Taken, string Message)> _asked = [];
    private (bool Taken, string Message) Ask(string line, bool check) =>
        _asked.TryGetValue((line, check), out var answer) ? answer : _asked[(line, check)] = _engine.Probe(line, check);

    /// <summary>别的脚本叫一群人来跑的页，在自己那边找不到时，引擎会到 00Default 里找。</summary>
    private readonly HashSet<string> _anywhere = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>爆率文件里“物品|@页面”问的页：哪个文件、第几行、原文、哪一页。</summary>
    public List<(string File, int Line, string Text, string Page)> DropPages { get; } = [];

    private void ReadDropPages()
    {
        if (Child(_envir, "Drops") is not { } folder) return;
        foreach (string path in Directory.EnumerateFiles(folder, "*.txt", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }))
        {
            if (new FileInfo(path).Length > 20_000_000 || TextFile.Bytes(path) is not { } bytes) continue;
            string text = TextFile.Read(bytes).Text;
            if (!text.Contains("|@")) continue;
            string[] lines = Lines(text);
            for (int i = 0; i < lines.Length; i++)
                if (lines[i].TrimStart() is [not ';', ..] && Regex.Match(lines[i], @"^\s*\d+/\d+\s+[^\s|]+\|(@[^\s|]+)") is { Success: true } m)
                    DropPages.Add((Shown("Envir/" + Path.GetRelativePath(_envir, path).Replace('\\', '/')), i + 1, lines[i].Trim(), $"[{m.Groups[1].Value}]"));
        }
    }

    private void CalledFromElsewhere()
    {
        ReadDropPages();
        if (Scripts.FirstOrDefault(s => s.Kind == ScriptKind.Default) is { } common) Walk(common, _anywhere.Concat(_engine.IsCommand("ALLOWDROP", false) ? DropPages.Select(d => d.Page) : []));
    }

    /// <summary>从引擎自己会载入的页开始，顺着按钮和跳转走一遍。走不到的页引擎根本不读。</summary>
    private void MarkReachable(Script script, IEnumerable<string>? entries, IEnumerable<string>? called)
    {
        IEnumerable<string> own = entries ?? (script.Kind is (ScriptKind.Npc or ScriptKind.Called) ? new[] { "[@Main]" } : []);
        var first = Walk(script, entries != null ? own : own.Concat(_engine.SelfLoaded(script.Pages.Select(p => p.Key).Distinct(StringComparer.OrdinalIgnoreCase), script.Kind).Where(k => !k.Equals("[@Main]", StringComparison.OrdinalIgnoreCase))), follow: false);
        foreach (var page in first) page.Entry = true;
        var doors = first.Concat(Walk(script, called ?? [], follow: false)).ToList();
        foreach (var page in doors) page.Door = true;
        Walk(script, doors.SelectMany(p => p.Targets));
    }

    /// <summary>这几页标成走得到，follow 再顺着往下走。返回这次新走到的。</summary>
    private static List<Page> Walk(Script script, IEnumerable<string> keys, bool follow = true)
    {
        var found = new List<Page>();
        var queue = new Queue<string>(keys);
        while (queue.TryDequeue(out string? key))
        {
            // <字/@页,1,2> 逗号后面是带过去的参数，页名只到第一个逗号
            if (key.Contains(',') && !key.Contains('(') && script.Find(key) == null) key = key.Split(',')[0].TrimEnd() + "]";
            var page = script.Find(key) ?? (key.Contains('(') ? script.Pages.FirstOrDefault(p => p.Key.StartsWith(key.Split('(')[0] + "(", StringComparison.OrdinalIgnoreCase)) ?? script.Find(key.Split('(')[0] + "]") : null);
            // 按钮写 @@InputInteger1，页名写 [@InputInteger1]
            if (page == null && key.StartsWith("[@@")) page = script.Find("[@" + key[3..]);
            if (page == null || page.Reachable) continue;
            page.Reachable = true;
            found.Add(page);
            if (follow) foreach (string target in page.Targets) queue.Enqueue(target);
        }
        return found;
    }
}
