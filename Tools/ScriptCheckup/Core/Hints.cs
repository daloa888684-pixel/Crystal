// SPDX-License-Identifier: GPL-3.0-only
using System.Text.RegularExpressions;

namespace ScriptCheckup;

/// <summary>告诉用户一条命令在这里该怎么写：先看老写法换法表，再到打包进来的手册里找例子，最后猜是不是打错字。</summary>
public sealed class Hints
{
    private readonly Dictionary<(bool Check, string Name), string> _table = [];
    private readonly Dictionary<string, List<string>> _examples = new(StringComparer.OrdinalIgnoreCase);
    private readonly EngineHost _engine;

    public Hints(EngineHost engine)
    {
        _engine = engine;
        foreach (string line in EngineHost.Source("老写法换法.txt").Split('\n'))
            if (line.TrimEnd('\r').Split('\t') is [var kind, var name, var fix] && kind is "判" or "动") _table[(kind == "判", name)] = fix;
        foreach (string manual in typeof(Hints).Assembly.GetManifestResourceNames().Where(n => n.StartsWith("手册/")))
        {
            bool code = false;
            foreach (string raw in EngineHost.Source(manual).Split('\n'))
            {
                string line = raw.Trim();
                if (line.StartsWith("```")) { code = !code; continue; }
                if (!code || line.Length is 0 or > 70 || line.Contains('…') || line.Contains("[") && line.StartsWith('[')) continue;
                string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                string name = parts[0].Equals("NOT", StringComparison.OrdinalIgnoreCase) && parts.Length > 1 ? parts[1] : parts[0];
                if (!Regex.IsMatch(name, @"^[A-Za-z][A-Za-z.]{2,}$")) continue;
                if (!_examples.TryGetValue(name, out var list)) _examples.Add(name, list = []);
                if (list.Count < 8) list.Add(line);
            }
        }
    }

    /// <summary>这一行怎么改。能照原来的数写出来的，就直接写给他抄。</summary>
    public string For(Command command, bool check) => Direct(command, check) ?? For(command.Name, check);

    /// <summary>照原来的数写出来、引擎也收的那一行。写不出来返回空。</summary>
    public string? Direct(Command command, bool check)
    {
        var (name, args) = (command.Name, command.Args);
        string? direct = check ? (name, args) switch
            {
                ("CHECKGOLD" or "CHECKCREDIT" or "LEVEL" or "HASBAGSPACE" or "GROUPCOUNT" or "PETCOUNT", [var n]) when long.TryParse(n, out _) => $"{name} >= {n}",
                ("CHECKLEVEL" or "CHECKLEVELEX", [var n]) when long.TryParse(n, out _) => $"LEVEL >= {n}",
                ("CHECKLEVEL" or "CHECKLEVELEX", [var op, var n]) when long.TryParse(n, out _) => $"LEVEL {op} {n}",
                ("CHECKHUM" or "CHECKMON", [var n, var map]) when long.TryParse(n, out _) => $"{name} >= {n} {map}",
                ("CHECKHUM" or "CHECKMON", [var map, var n]) when long.TryParse(n, out _) => $"{name} >= {n} {map}",
                ("GENDER", [var sex]) => $"CHECKGENDER {(sex.StartsWith("F", StringComparison.OrdinalIgnoreCase) || sex.StartsWith("W", StringComparison.OrdinalIgnoreCase) || sex is "女" or "1" ? "Female" : "Male")}",
                ("DAYOFWEEK", [var day]) when Weekday(day) is > 0 and var n => $"CHKWEEKDAY {n}",
                ("CHECKGAMEGOLD", [var op, var n]) => $"CHECKCREDIT {op} {n}",
                ("CHECKSLAVECOUNT", [var op, var n]) => $"PETCOUNT {op} {n}",
                ("CHECKGROUPCOUNT", [var op, var n]) => $"GROUPCOUNT {op} {n}",
                ("CHECK", [var flag]) => $"CHECK {flag} 1",
                _ => null,
            }
            : (name, args) switch
            {
                ("GIVESKILL" or "ADDSKILL", [var skill, ..]) when (EngineHost.SkillByChineseName(skill) ?? skill) is var english && Enum.TryParse<Spell>(english, true, out _) => $"GIVESKILL {english} {(args.Length > 1 ? args[1] : "3")}",
                ("GIVEBUFF", [var buff, var seconds]) when long.TryParse(seconds, out _) => $"GIVEBUFF {(Enum.TryParse<BuffType>(buff, true, out var type) && !char.IsDigit(buff[0]) ? type.ToString() : buff)} {seconds} true",
                ("TAKE" or "TAKEITEM", [var item]) when _engine.Item(item) != null => $"TAKEITEM {item} 1",
                ("LINEMESSAGE" or "SENDMSG", _) when Regex.Match(command.Line.Text, "\"[^\"]+\"") is { Success: true } text => $"LOCALMESSAGE {text.Value} Hint",
                _ => null,
            };
        if (direct != null && _engine.Probe(direct, check) is { Taken: true, Message: "" }) return "换成 " + (command.Not ? "NOT " : "") + direct + "。";
        return null;
    }

    /// <summary>星期几的英文（允许拼错一两个字母）换成 1 到 7，认不出来就是 0。</summary>
    public static int Weekday(string text)
    {
        for (int day = 1; day <= 7; day++)
            if (text.Length > 3 && text.StartsWith(((DayOfWeek)(day % 7)).ToString()[..3], StringComparison.OrdinalIgnoreCase)) return day;
        return 0;
    }

    /// <summary>这个命令怎么改。没有把握就老实说。</summary>
    private string For(string name, bool check)
    {
        if (_table.TryGetValue((check, name), out string? fix)) return (char.IsAscii(fix[0]) ? "换成 " : "") + fix + "。";
        bool known = _engine.IsCommand(name, check);
        if (known && Example(name, check) is { } example) return "手册里的写法：" + example;
        if (known) return "这个命令引擎有，但是不收这种写法。多半是少写了一段，或者数字的位置写了别的，照手册核对。";
        if (_engine.IsCommand(name, !check)) return check ? "它是动作，要写在 #ACT 下面。" : "它是判断，要写在 #IF 下面。";
        if (_engine.Similar(name, check) is { } similar) return $"是不是想写 {similar}？" + (Example(similar, check) is { } sample ? "手册里的写法：" + sample : "");
        return "引擎里没有同名的命令。查手册找替代的写法，找不到就先把这一段停掉，别留着。";
    }

    private string? Example(string name, bool check) =>
        _examples.TryGetValue(name, out var list) ? list.FirstOrDefault(l => _engine.Probe(l, check) is { Taken: true, Message: "" }) : null;
}
