namespace GomImportCheck;

/// <summary>脚本里的一处（一行命令、一个触发页面、一个变量……）。</summary>
public sealed record Finding(string Category, string Name, Outcome Outcome, string File, int Line, string Before, string After, string Note, bool Confirm);

/// <summary>找不到的东西：物品、怪物、地图、脚本文件、页面。</summary>
public sealed record Missing(string Kind, string Name, string File, int Line, string Detail);

/// <summary>爆率、刷怪、地图这类数据文件。</summary>
public sealed record DataFile(string Title, string File, int Total, int Direct, int Converted, int Failed, string Note);

/// <summary>数据文件里读不了的一行。</summary>
public sealed record BadLine(string Title, string File, int Line, string Text, string Reason);

public sealed record MapFlag(string Name, Outcome Outcome, int Count, string Example, string Note);

/// <summary>改好的副本里改了哪一行。</summary>
public sealed record Change(string File, string Source, int Line, string Before, string After, string Note, bool Confirm);

/// <summary>同一个命令合在一起。</summary>
public sealed record Group(string Category, string Name, Outcome Outcome, int Count, int Files, string Purpose, string Note, string Example, string ExampleAfter, bool Confirm, int Impact, IReadOnlyList<string> FileList);

/// <summary>整页停用；触发页从出问题的地方往后停；只有对话的页，光停条件认不出的那几段。</summary>
public enum Stopping { Whole, Rest, Part }

/// <summary>因为有认不出的条件或扣除，停用的页面。</summary>
public sealed record StoppedPage(string File, string Page, int Line, Stopping How, string Why)
{
    public bool Partial => How != Stopping.Whole;
    public string HowMuch => How switch { Stopping.Whole => "整页", Stopping.Rest => "后半截", _ => "只停几段" };
    /// <summary>NPC 的第一页停了，这个 NPC 点开什么都没有。</summary>
    public bool Door => How == Stopping.Whole && Page.Equals("[@main]", StringComparison.OrdinalIgnoreCase) && !ScanResult.IsGlobal(File);
}

internal sealed record SourcePage(string File, string Label, int Start, int End);


public sealed class ScanResult
{
    public required GameVersion Version { get; init; }
    internal Import.SourceLocations Sources { get; } = new();
    public Import.ImportChecks Checks { get; } = new();
    public required GomDatabase Database { get; init; }
    public List<Finding> Findings { get; } = [];
    public List<Missing> Missing { get; } = [];
    public List<DataFile> Data { get; } = [];
    public List<BadLine> BadLines { get; } = [];
    internal List<Import.Lost> ShandaNumberIssues { get; } = [];
    public List<Change> Changes { get; } = [];
    public List<StoppedPage> Stopped { get; } = [];
    internal List<SourcePage> SourcePages { get; } = [];
    internal HashSet<(string File, string Label)> UnfinishedCharges { get; } = [];
    internal Dictionary<(string File, string Label), TradePage> Trades { get; } = [];
    public List<Pitfall> Pitfalls { get; set; } = [];
    public List<TextFile> Encrypted { get; } = [];
    public List<TextFile> Unreadable { get; } = [];
    /// <summary>条件里用到、却加密或者打不开的名单。</summary>
    public List<TextFile> BrokenLists { get; } = [];
    public List<string> Warnings { get; } = [];
    /// <summary>对话框要用的图。</summary>
    public DialogPictures Pictures { get; set; } = new([], null);
    /// <summary>窗口排版里转不过来，或者转了但少了东西的地方。</summary>
    public List<WindowGap> Windows { get; } = [];
    /// <summary>按坐标排好的页。</summary>
    public List<(string File, string Page, bool Big)> LaidPages { get; } = [];
    /// <summary>相对“改好的”文件夹的路径 → 内容。</summary>
    public SortedDictionary<string, string> Output { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, int> Encodings { get; } = [];
    public int ScriptFiles { get; set; }
    /// <summary>改好的脚本再交给引擎载入一遍的结果。</summary>
    public int LoadedScripts { get; set; }
    public List<(string File, string Message)> LoadProblems { get; } = [];
    public List<string> NotChecked { get; } = [];
    /// <summary>MapInfo 里的地图参数。</summary>
    public List<MapFlag> MapFlags { get; } = [];
    public Func<string, string> Purpose { get; set; } = _ => "";

    public int Count(Outcome outcome) => Findings.Count(f => f.Outcome == outcome);

    /// <summary>能用的百分比：直接能跑 + 自动改好，除以全部。一处不支持都没有才给 100。</summary>
    public int Score
    {
        get
        {
            if (Findings.Count == 0) return 0;
            int bad = Count(Outcome.No);
            return bad == 0 ? 100 : Math.Min(99, (int)Math.Round(100.0 * (Findings.Count - bad) / Findings.Count));
        }
    }

    private List<Group>? _groups;
    /// <summary>按影响大小排：次数 + 用到的文件数，全局脚本里的再加重（那里坏了全服都受影响）。</summary>
    public List<Group> Groups => _groups ??= Findings.GroupBy(f => (f.Category, Name: f.Name.ToUpperInvariant(), f.Outcome)).Select(g =>
    {
        var files = g.GroupBy(f => f.File).OrderByDescending(x => x.Count()).Select(x => x.Key).ToList();
        int global = g.Count(f => IsGlobal(f.File));
        // 同一个命令可能有几种写法，例子用最常见的那种
        var notes = g.GroupBy(f => f.Note).OrderByDescending(x => x.Count()).ToList();
        var typical = notes[0].First();
        string note = string.Join("；", notes.Select(n => n.Key).Where(n => n.Length > 0).Take(3));
        return new Group(g.Key.Category, g.First().Name, g.Key.Outcome, g.Count(), files.Count, Purpose(g.Key.Name), note, typical.Before, typical.After,
            g.Any(f => f.Confirm), g.Count() + files.Count * 3 + global * 2, files);
    }).OrderByDescending(g => g.Impact).ThenBy(g => g.Name, StringComparer.OrdinalIgnoreCase).ToList();

    public static bool IsGlobal(string file) => file.EndsWith("QFunction-0.txt", StringComparison.OrdinalIgnoreCase) || file.EndsWith("QManage.txt", StringComparison.OrdinalIgnoreCase);
}
