// SPDX-License-Identifier: GPL-3.0-only
using System.Globalization;
using System.Text.RegularExpressions;

namespace ScriptCheckup;

/// <summary>
/// 写好了、还没合进这一版引擎的命令，见 等合并的命令.txt。
/// 认不认得还是由引擎自己说；引擎不认的时候，才到这张表里看是不是等合并就行。
/// </summary>
public sealed class Upcoming
{
    public enum Kind { 判断, 动作, 变量, 触发页, 新写法 }

    /// <param name="Pr">PR 号。</param>
    /// <param name="Round">第几批。</param>
    public sealed record Batch(string Pr, string Round, string Name)
    {
        public override string ToString() => $"{Round}里的「老 GOM：{Name}」（PR #{Pr}）";
    }

    private readonly Dictionary<(Kind, string), Batch> _table = [];
    /// <summary>「新写法」的每条命令，后面几段该怎么写。</summary>
    private readonly Dictionary<string, List<string[]>> _forms = [];
    public IReadOnlyDictionary<string, List<string[]>> Forms => _forms;
    /// <summary>这次检查里碰到了哪几批，各有几处。</summary>
    public Dictionary<Batch, int> Met { get; } = [];
    public IEnumerable<(Kind Kind, string Word, Batch Batch)> All => _table.Select(p => (p.Key.Item1, p.Key.Item2, p.Value));

    public Upcoming()
    {
        Batch? batch = null;
        foreach (string line in EngineHost.Source("等合并的命令.txt").Split('\n').Select(l => l.TrimEnd('\r')))
        {
            string[] parts = line.Split('\t');
            if (parts.Length == 3 && line[0] == '#') batch = new Batch(parts[0][1..], parts[1], parts[2]);
            else if (parts.Length == 2 && batch != null && Enum.TryParse<Kind>(parts[0], out var kind))
                foreach (string word in parts[1].Split(' ')) _table.TryAdd((kind, word.ToUpperInvariant()), batch);
            else if (parts is ["样子", var words, var form] && batch != null)
                foreach (string word in words.Split(' '))
                {
                    if (!_table.ContainsKey((Kind.判断, word)) && !_table.ContainsKey((Kind.动作, word))) _table.TryAdd((Kind.新写法, word), batch);
                    if (!_forms.TryGetValue(word, out var list)) _forms.Add(word, list = []);
                    list.Add(form.Split(' ', StringSplitOptions.RemoveEmptyEntries));
                }
        }
    }

    private Batch? Find(Kind kind, string word)
    {
        word = word.ToUpperInvariant();
        return _table.GetValueOrDefault((kind, word)) ?? _table.GetValueOrDefault((kind, Regex.Replace(word, @"\d+$", "")));
    }

    /// <summary>这一批是不是已经在这一版引擎里了：它带来的命令，引擎有一条认得，就算合了。</summary>
    public Func<string, bool, bool> Known { get; init; } = (_, _) => false;
    private readonly Dictionary<Batch, bool> _merged = [];
    /// <summary>有没有这张地图。没有数据库的时候都算有。</summary>
    public Func<string, bool> HasMap { get; init; } = _ => true;
    internal bool Merged(Batch batch) => _merged.TryGetValue(batch, out bool known) ? known
        : _merged[batch] = _table.Where(p => p.Value == batch && p.Key.Item1 is Kind.判断 or Kind.动作).Take(3).Any(p => Known(p.Key.Item2, p.Key.Item1 == Kind.判断));

    private Batch? Met_(Batch? batch)
    {
        if (batch != null && Merged(batch)) return null;
        if (batch != null) Met[batch] = Met.GetValueOrDefault(batch) + 1;
        return batch;
    }

    /// <summary>引擎没有这条命令时问：等哪一批。表里写了样子、又对不上的，合进来还是错，不叫人等。</summary>
    public Batch? Command(string name, bool check, string[]? args = null) => args != null && _forms.ContainsKey(name) && !Fits(name, args) ? null : Met_(Find(check ? Kind.判断 : Kind.动作, name) ?? Prefixed(name));

    /// <summary>P. 和 S1. 开头的，是对着别人跑一条命令。</summary>
    private Batch? Prefixed(string name) => Regex.IsMatch(name, @"^(P|S\d+|<\$STR\(S\d+\)>)\.[A-Z]") ? Find(Kind.动作, "MOVEX") : null;

    /// <summary>命令早就有，但是不收这种写法时问：是不是哪一批给它加的新写法。照新写法也不对的，合进来还是错，不叫人等。</summary>
    public Batch? Form(string name, string[] args) => Fits(name, args) ? Met_(Find(Kind.新写法, name)) : null;

    // ---------------- 新写法长什么样 ----------------

    internal bool Fits(string name, string[] args)
    {
        if (!_forms.TryGetValue(name, out var forms)) return false;
        int note = Array.FindIndex(args, a => a.StartsWith(';'));
        if (note >= 0) args = args[..note];
        return forms.Any(f => Fits(f, args));
    }

    private bool Fits(string[] form, string[] args)
    {
        int at = 0;
        bool optional = false;
        foreach (string want in form)
        {
            if (want == "[") { optional = true; continue; }
            if (want == "…") return true;
            if (at >= args.Length) return optional;
            string arg = args[at++].Trim('"');
            // “+30” 这种符号和数连着写的，拆成两段
            if (want == "±" && arg.Length > 1 && arg[0] is '+' or '-' or '=')
            {
                args = [.. args[..at], arg[1..], .. args[at..]];
                arg = arg[..1];
            }
            if (!Fits(want, arg)) return false;
        }
        return at == args.Length;
    }

    private static readonly Regex Temporary = new(@"^(?:[A-Za-z]\d|[NSPDMIJ]\d{2,4})$", RegexOptions.IgnoreCase), Wrapped = new(@"^<\$C?STR\(\s*[^()<>]+?\s*\)>$", RegexOptions.IgnoreCase),
        Range = new(@"^(-?\d+)~(\d*)$"), Pieces = new(@"^\d{1,9}(-\d{1,9})?(\|\d{1,9}(-\d{1,9})?)*$");
    private static bool Listed(string arg, long max) => Pieces.IsMatch(arg) && arg.Split('|').Select(p => p.Split('-')).All(p => long.Parse(p[0]) <= long.Parse(p[^1]) && long.Parse(p[^1]) <= max);
    private static bool Lasting(string arg) => Server.MirEnvir.ScriptVars.TryParseVar(arg, out _);
    private static bool Unknown(string arg) => arg.Contains("<$") || arg.Contains('%') || Lasting(arg) || Temporary.IsMatch(arg);

    /// <summary>一段对不对。有哪几种，写在 等合并的命令.txt 开头。</summary>
    internal bool Fits(string want, string arg) => want switch
    {
        "词" => arg.Length > 0,
        "数" => Unknown(arg) || decimal.TryParse(arg, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out _),
        "量" => Temporary.IsMatch(arg) && !Lasting(arg) || arg.Contains("<$") || arg.Contains('%'),
        "号" => Regex.IsMatch(arg, @"^\d{1,3}$"),
        "引" => arg.Contains("<$"),
        "收" => Regex.Replace(arg, @"^<\$STR\((.+)\)>$", "$1", RegexOptions.IgnoreCase).Trim() is var to && (Lasting(to) || Temporary.IsMatch(to)),
        "临数" => Temporary.IsMatch(arg) && !Lasting(arg) && char.ToUpperInvariant(arg[0]) != 'S',
        "临字" => Temporary.IsMatch(arg) && !Lasting(arg) && char.ToUpperInvariant(arg[0]) == 'S',
        "壳" => Wrapped.IsMatch(arg),
        "常" => arg.Contains("<$CONST(", StringComparison.OrdinalIgnoreCase),
        "±" => arg is "+" or "-" or "=",
        "页" => arg.StartsWith('@'),
        "图" => !Regex.IsMatch(arg, "^[<>=!]+$") && arg.Length > 0 && (Unknown(arg) || HasMap(arg)),
        "性" => arg.ToUpperInvariant() is "NAME" or "DISPLAYNAME" or "INDEX" or "LEVEL" or "EXPERIENCE" or "EXP" or "AI" or "VIEWRANGE" or "ATTACKSPEED" or "MOVESPEED" or "ISBOSS" || !int.TryParse(arg, out _) && Enum.TryParse<Stat>(arg, true, out var stat) && stat != Stat.Unknown,
        "编" => Listed(arg, int.MaxValue),
        "标" => arg.Contains("<$") || arg is "" or "0" or "*" || Regex.IsMatch(arg, @"^\d+\|[01]$"),
        "色" => arg.Contains("<$") || arg.TrimStart('*') is "" or "0" || Listed(arg.TrimStart('*'), 255),
        _ when Range.Match(want) is { Success: true } m => Unknown(arg) || long.TryParse(arg, NumberStyles.Integer, CultureInfo.InvariantCulture, out long number) && number >= long.Parse(m.Groups[1].Value) && (m.Groups[2].Length == 0 || number <= long.Parse(m.Groups[2].Value)),
        _ => want.Split('|').Contains(arg, StringComparer.OrdinalIgnoreCase),
    };

    public Batch? Token(string name) => Met_(Find(Kind.变量, name.StartsWith("C.", StringComparison.OrdinalIgnoreCase) ? "CSTR" : name.Split('[', '(')[0]));

    public Batch? Page(string name) => Met_(Find(Kind.触发页, name.Split('(')[0]));

    public static string Fix(Batch batch, string? instead) => $"等 Codex 把{batch}合进来，服务端和这个工具都换成新的，再查一遍。" + (instead == null ? "现在就要用，先换一种写法，或者先不开这个功能。" : "现在就要用：" + instead);
}
