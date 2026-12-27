// SPDX-License-Identifier: GPL-3.0-only
namespace ScriptCheckup;

/// <summary>越靠前越要紧。</summary>
public enum Severity
{
    /// <summary>会白送东西，或者会让服务端停掉、开不起来。</summary>
    严重,
    /// <summary>玩家会白丢东西，或者整页、整段不执行，或者玩家的客户端会卡住。</summary>
    重要,
    /// <summary>写了没用，或者效果和看上去不一样。</summary>
    一般,
    /// <summary>不一定错，要自己看一眼。</summary>
    提醒,
}

/// <param name="Id">规则编号，说明书里按这个号找。</param>
/// <param name="File">相对服务端文件夹的路径。</param>
/// <param name="Line">第几行，从 1 数；0 表示说的是整个文件。</param>
/// <param name="Text">那一行原来写的什么。</param>
/// <param name="What">有什么问题、会怎样。</param>
/// <param name="Fix">怎么改。</param>
public sealed record Finding(Severity Severity, string Id, string Title, string File, int Line, string Text, string What, string Fix)
{
    /// <summary>在哪一页，比如 [@兑换]。</summary>
    public string Page { get; init; } = "";
    /// <summary>这个文件的编码混着或者认不准，不自动改。</summary>
    public bool Untouchable { get; init; }
}

/// <summary>要直接给用户看的话，不带程序错误的细节。</summary>
public sealed class UserException(string message) : Exception(message);

public enum ScriptKind { Npc, Default, Monster, Robot, Called }

/// <summary>脚本里的一行，记着它原来在哪个文件第几行。引用进来的行记的是被引用的文件。</summary>
public sealed record SourceLine(string Text, string File, int Number);

/// <summary>引擎对一条命令的反应。</summary>
public enum Verdict
{
    /// <summary>收下了。</summary>
    Taken,
    /// <summary>一声不吭地扔掉。</summary>
    Dropped,
    /// <summary>报了错，也没有收。</summary>
    Refused,
    /// <summary>报了错，但是收下了（判断一般当成不成立）。</summary>
    Complained,
}

/// <summary>#IF 下面的一条判断，或者 #ACT 下面的一条动作。</summary>
public sealed class Command
{
    public required SourceLine Line { get; init; }
    /// <summary>命令名，大写。NOT 开头的判断，这里是 NOT 后面那个。</summary>
    public required string Name { get; init; }
    /// <summary>命令名后面的几段。引号里的空格不拆，引号留着。</summary>
    public required string[] Args { get; init; }
    public bool Not { get; init; }
    public Verdict Verdict { get; set; } = Verdict.Taken;
    public string Message { get; set; } = "";
    /// <summary>引擎把它记成了什么类型、哪几个参数。</summary>
    public List<(string Type, string[] Params)> Engine { get; } = [];

    public string Arg(int index) => index < Args.Length ? Args[index] : "";
    public override string ToString() => Line.Text.Trim();
}

public sealed class Segment
{
    /// <summary>#OR 是 1，#IF(n) 是 n，普通 #IF 是 0（要全部满足）。</summary>
    public int Need { get; set; }
    public bool StartsWithIf { get; set; }
    public SourceLine? Head { get; set; }
    public List<Command> Checks { get; } = [];
    public List<Command> Acts { get; } = [];
    public List<Command> ElseActs { get; } = [];
    public List<SourceLine> Say { get; } = [];
    public List<SourceLine> ElseSay { get; } = [];
    public IEnumerable<(List<Command> List, bool Else)> Lists => [(Acts, false), (ElseActs, true)];
}

public sealed class Page
{
    /// <summary>带方括号，照原样写，比如 [@Main]。</summary>
    public required string Key { get; init; }
    public required SourceLine Header { get; init; }
    public List<SourceLine> Lines { get; } = [];
    public List<Segment> Segments { get; } = [];
    /// <summary>引擎从这一页认出来的、能走去的页。</summary>
    public HashSet<string> Targets { get; } = new(StringComparer.OrdinalIgnoreCase);
    public bool Reachable { get; set; }
    /// <summary>不用别的页指过来，引擎自己会从这一页开始。</summary>
    public bool Entry { get; set; }
    /// <summary>Entry，加上别的脚本用 CALLEX 直接叫到的页。</summary>
    public bool Door { get; set; }
    /// <summary>引擎载入了几份。多于一份的，走到这一页就会执行几遍。</summary>
    public int Copies { get; set; }
    public string Name => Key.Trim('[', ']');
    public IEnumerable<Command> AllActs => Segments.SelectMany(s => s.Acts.Concat(s.ElseActs));
    public IEnumerable<Command> AllChecks => Segments.SelectMany(s => s.Checks);
}

public sealed class Script
{
    public required string File { get; init; }
    public required ScriptKind Kind { get; init; }
    public List<SourceLine> Lines { get; } = [];
    public List<Page> Pages { get; } = [];
    public Page? Find(string key) => Pages.FirstOrDefault(p => p.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
}
