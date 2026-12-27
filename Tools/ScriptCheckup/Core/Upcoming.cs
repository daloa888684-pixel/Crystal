// SPDX-License-Identifier: GPL-3.0-only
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
    private bool Merged(Batch batch) => _merged.TryGetValue(batch, out bool known) ? known
        : _merged[batch] = _table.Where(p => p.Value == batch && p.Key.Item1 is Kind.判断 or Kind.动作).Take(3).Any(p => Known(p.Key.Item2, p.Key.Item1 == Kind.判断));

    private Batch? Met_(Batch? batch)
    {
        if (batch != null && Merged(batch)) return null;
        if (batch != null) Met[batch] = Met.GetValueOrDefault(batch) + 1;
        return batch;
    }

    /// <summary>引擎没有这条命令时问：等哪一批。</summary>
    public Batch? Command(string name, bool check) => Met_(Find(check ? Kind.判断 : Kind.动作, name) ?? Prefixed(name));

    /// <summary>P. 和 S1. 开头的，是对着别人跑一条命令。</summary>
    private Batch? Prefixed(string name) => Regex.IsMatch(name, @"^(P|S\d+|<\$STR\(S\d+\)>)\.[A-Z]") ? Find(Kind.动作, "MOVEX") : null;

    /// <summary>命令早就有，但是不收这种写法时问：是不是哪一批给它加了新写法。</summary>
    public Batch? Form(string name) => Met_(Find(Kind.新写法, name));

    public Batch? Token(string name) => Met_(Find(Kind.变量, name.StartsWith("C.", StringComparison.OrdinalIgnoreCase) ? "CSTR" : name.Split('[', '(')[0]));

    public Batch? Page(string name) => Met_(Find(Kind.触发页, name.Split('(')[0]));

    public static string Fix(Batch batch, string? instead) => $"等 Codex 把{batch}合进来，服务端和这个工具都换成新的，再查一遍。" + (instead == null ? "现在就要用，先换一种写法，或者先不开这个功能。" : "现在就要用：" + instead);
}
