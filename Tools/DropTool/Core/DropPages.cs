// SPDX-License-Identifier: GPL-3.0-only
using System.Globalization;
using System.Text.RegularExpressions;
using Server.MirEnvir;

namespace DropTool;

/// <summary>爆率里「物品|@页面」的那一页，中了几率以后说什么。</summary>
public enum Gate { 没有这一页, 从不放行, 总是放行, 限量, 看脚本 }

/// <summary>Most 是限量几件，Var 是记件数的变量（几页用同一个变量，名额就是一起算的），Elsewhere 是别处的脚本也会改这个变量。Why 是给检查用的话。</summary>
public sealed record PageRule(string Page, Gate Gate, int Most = 0, string Var = "", bool EachPlayer = false, string Why = "", bool Elsewhere = false)
{
    /// <summary>写在这里的东西肯定掉不出来。</summary>
    public bool Shut => Gate is Gate.没有这一页 or Gate.从不放行;

    /// <summary>接在几率后面的半句话。</summary>
    public string Words => Gate switch
    {
        Gate.限量 => $"，{(EachPlayer ? "每人" : "全服")}最多 {Most:N0} 件{(Elsewhere ? "，别处会改" : "")}",
        Gate.看脚本 => "，还要看脚本",
        _ => "",
    };
}

/// <summary>
/// 00Default.txt 里的爆率页。只认三种看得准的写法：无条件放行、从不放行、用一个变量数着限量。
/// 别的（看等级、看几率、跳到别的页……）都算「看脚本」，工具不猜。
/// </summary>
public sealed partial class DropPages
{
    private readonly List<string> _lines = [];
    private readonly Dictionary<string, PageRule> _rules = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>有 #INCLUDE 或者打不开的引用，找不到的页也许在那里面。</summary>
    private readonly bool _more;
    private readonly string _envir = "";
    private readonly ISet<string> _skipped = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    /// <summary>_lines 里每一行是哪个文件的第几行。</summary>
    private readonly List<(string File, int Line)> _from = [];
    private Dictionary<string, List<(string File, int Line)>>? _changes;
    private readonly List<(char Letter, int First, int Count, string File, int Line)> _clears = [];

    [GeneratedRegex(@"^<\$STR\(([^()<>]+)\)>$", RegexOptions.IgnoreCase)] private static partial Regex Shown();
    // 会跳到别的页、或者停在半路的命令。用了这些就不能只看这一页
    [GeneratedRegex(@"GOTO|CALL|WHILE|BREAK|EXEC|STOPOP|TIMER|DELAY", RegexOptions.IgnoreCase)] private static partial Regex Jumps();

    public DropPages() { }

    /// <summary>读 00Default.txt，引用的文件照引擎的规矩接在后面。</summary>
    public DropPages(string envir, ISet<string>? skipped = null)
    {
        if (skipped != null) _skipped = skipped;
        string file = Path.Combine(envir, "NPCs", Server.Settings.DefaultNPCFilename + ".txt");
        if (!File.Exists(file)) return;
        _envir = envir;
        if (!Add(file)) _more = true;
        var asked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < _lines.Count; i++)
        {
            if (_lines[i].StartsWith("#INCLUDE", StringComparison.OrdinalIgnoreCase)) _more = true;
            if (!_lines[i].StartsWith("#INSERT", StringComparison.OrdinalIgnoreCase)) continue;
            string path = _lines[i].Split(' ', StringSplitOptions.RemoveEmptyEntries) is [_, { Length: > 2 } name, ..] ? Path.Combine(envir, name[1..^1].Replace('\\', Path.DirectorySeparatorChar)) : "";
            if (!File.Exists(path)) _more = true;
            else if (asked.Add(path) && !Add(path)) _more = true;
        }

        bool Add(string path)
        {
            path = Path.GetFullPath(path); // 引用里斜杠怎么写都行，和下面翻出来的才对得上
            if (World.ReadInput(path, File.ReadAllLines, _skipped) is not { } lines) return false;
            for (int i = 0; i < lines.Length; i++) { _from.Add((path, i)); _lines.Add(lines[i]); }
            return true;
        }
    }

    /// <summary>整个 Envir 的脚本里，哪些行会改这个变量。只拿来问的行（SMALL、EQUAL 这些）不算。</summary>
    private IEnumerable<(string File, int Line)> Changes(string key)
    {
        if (_changes == null)
        {
            _changes = new(StringComparer.OrdinalIgnoreCase);
            foreach (string file in Directory.EnumerateFiles(Path.GetFullPath(_envir), "*.txt", SearchOption.AllDirectories))
            {
                if (Path.GetRelativePath(Path.GetFullPath(_envir), file).Replace('\\', '/').StartsWith("Drops/", StringComparison.OrdinalIgnoreCase)) continue;
                int number = -1;
                foreach (string line in World.ReadInput(file, File.ReadAllLines, _skipped) ?? [])
                {
                    number++;
                    var words = line.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
                    if (words.Length < 2 || words[0][0] is ';' or '#' or '[') continue;
                    string command = words[0].ToUpperInvariant();
                    if (command is "NOT" or "SMALL" or "LARGE" or "EQUAL" or "CHKVAR" or "CHECKVAR") continue;
                    // CLEARVAR 最多清 1000 个。只记区间，查询限量页时再对照编号。
                    if (command == "CLEARVAR" && words.Length >= 3 && !words[2].StartsWith(';'))
                    {
                        if (!int.TryParse(words[2], out int count) || count is < 1 or > 1000) continue;
                        if (count > 1)
                        {
                            if (ScriptVars.TryParseVar(words[1], out var start) && !start.IsString && start.Key[0] != '@')
                                _clears.Add((start.Key[0], int.Parse(start.Key.AsSpan(1), CultureInfo.InvariantCulture), count, file, number));
                            continue;
                        }
                    }
                    foreach (string word in words.Skip(1))
                        if (word.Length is > 1 and < 8 && ScriptVars.TryParseVar(word, out var var) && !var.IsString)
                        {
                            if (!_changes.TryGetValue(var.Key, out var list)) _changes[var.Key] = list = [];
                            list.Add((file, number));
                        }
                }
            }
        }
        if (_changes.TryGetValue(key, out var direct))
            foreach (var place in direct) yield return place;
        if (key[0] == '@') yield break;
        int index = int.Parse(key.AsSpan(1), CultureInfo.InvariantCulture);
        foreach (var clear in _clears)
            if (key[0] == clear.Letter && index >= clear.First && index < clear.First + clear.Count)
                yield return (clear.File, clear.Line);
    }

    public PageRule Rule(string page) => _rules.TryGetValue(page, out var rule) ? rule : _rules[page] = Read(page);

    private PageRule Read(string page)
    {
        if (page.IndexOfAny([';', '；']) > 0) return new(page, Gate.没有这一页, Why: "页名后面粘了注释，引擎连注释一起当成页名，这件东西永远不掉。注释前面要空一格");
        if (!EngineHost.IsLabel(page)) return new(page, Gate.没有这一页, Why: $"页名「{page}」引擎不认，这件东西永远不掉。@ 后面只能是中文、字母、数字和下划线，最多 25 个字");
        int at = _lines.FindIndex(l => l.TrimEnd().Equals($"[{page}]", StringComparison.OrdinalIgnoreCase));
        if (at < 0)
            return _more ? new(page, Gate.看脚本, Why: $"00Default.txt 里没有直接看到 [{page}] 这一页，脚本没有读全或另有引用，自己看一眼。真没有的话这件东西永远不掉")
                : new(page, Gate.没有这一页, Why: $"00Default.txt 里没有 [{page}] 这一页，这件东西永远不掉");

        var parts = new List<(List<string[]> If, List<string[]> Act, List<string[]> Else)>();
        bool hard = false;
        string part = "";
        int end = at + 1;
        for (int i = at + 1; i < _lines.Count; i++, end = i)
        {
            string raw = _lines[i], line = raw.Trim();
            if (raw.StartsWith('[') && raw.EndsWith(']')) break;
            if (line.Length == 0 || line[0] == ';' || raw.StartsWith("#INSERT", StringComparison.OrdinalIgnoreCase)) continue;
            // 有 Tab、标记没顶格写的，引擎和人看到的可能不一样，不猜
            if (raw.Contains('\t') || line[0] is '#' or '[' && raw[0] != line[0]) hard = true;
            if (line[0] == '#')
            {
                part = line.Split(' ')[0].ToUpperInvariant();
                if (part == "#IF" || parts.Count == 0) parts.Add(([], [], []));
                if (part is not ("#IF" or "#ACT" or "#SAY" or "#ELSEACT" or "#ELSESAY")) hard = true;
                continue;
            }
            if (parts.Count == 0) continue;
            var words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (part == "#IF") parts[^1].If.Add(words);
            else if (part == "#ACT") parts[^1].Act.Add(words);
            else if (part == "#ELSEACT") parts[^1].Else.Add(words);
        }

        var script = new PageRule(page, Gate.看脚本);
        var acts = parts.SelectMany(p => p.Act.Concat(p.Else)).ToList();
        if (hard || acts.Any(a => Jumps().IsMatch(a[0]))) return script;
        var says = acts.Where(IsAllow).ToList();
        if (says.Any(a => a is not ([_] or [_, "0" or "1"]))) return script; // 不写数字，引擎当成 0
        if (!says.Any(IsYes)) return new(page, Gate.从不放行, Why: $"[{page}] 这一页里没有 ALLOWDROP 1，这件东西永远不掉");
        if (parts is not [var only] || only.Act.Where(IsAllow).ToList() is not [var yes] || !IsYes(yes) || only.Else.Any(IsYes)) return script;
        if (only.If.Count == 0) return new(page, Gate.总是放行);

        // SMALL <$STR(G61)> 3 / INC G61 1 / ALLOWDROP 1：数到 3 为止
        if (only.If is not [[var command, var counted, var most]] || !command.Equals("SMALL", StringComparison.OrdinalIgnoreCase) || !int.TryParse(most, out int limit)) return script;
        string name = Shown().Match(counted) is { Success: true } shown ? shown.Groups[1].Value : counted;
        if (!ScriptVars.TryParseVar(name, out var var) || var.IsString) return script;
        var touched = acts.Where(a => a.Skip(1).Any(w => ScriptVars.TryParseVar(w, out var other) && other.Key == var.Key || w.Contains(var.Key, StringComparison.OrdinalIgnoreCase) && !w.Contains($"<$STR({var.Key})>", StringComparison.OrdinalIgnoreCase))).ToList();
        if (touched is not [([_, _] or [_, _, "1"]) and var add] || !add[0].Equals("INC", StringComparison.OrdinalIgnoreCase) || !only.Act.Contains(add)) return script;
        if (limit <= 0) return new(page, Gate.从不放行, Why: $"[{page}] 这一页限量写的是 {limit}，这件东西永远不掉");
        // 每天清零、别处也给它加数，都会让实际件数不是这么多
        var own = _from.GetRange(at, Math.Min(end, _from.Count) - at).Select(f => (f.File.ToLowerInvariant(), f.Line)).ToHashSet();
        var other = Changes(var.Key).Where(c => !own.Contains((c.File.ToLowerInvariant(), c.Line))).ToList();
        string why = other.Count == 0 ? "" : $"[{page}] 数到 {limit:N0} 件为止，可是别处的脚本也会改 {var.Key}（{Path.GetRelativePath(Path.GetFullPath(_envir), other[0].File).Replace('\\', '/')} 第 {other[0].Line + 1} 行{(other.Count > 1 ? $"等 {other.Count} 处" : "")}），实际不一定是这么多件。比如每天清零，就是每天 {limit:N0} 件。自己看一眼";
        return new(page, Gate.限量, limit, var.Key, var.Scope == ScriptVars.VarScope.Player, why, other.Count > 0);

        static bool IsAllow(string[] words) => words[0].Equals("ALLOWDROP", StringComparison.OrdinalIgnoreCase);
        static bool IsYes(string[] words) => IsAllow(words) && words is [_, "1"];
    }
}
