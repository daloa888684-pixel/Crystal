using Server.MirDatabase;

namespace GomImportCheck.Import;

public sealed class ImportOptions
{
    /// <summary>GOM 版本文件夹，只读。</summary>
    public required string Version { get; init; }
    /// <summary>雄哥引擎服务端文件夹（里面有 Server.MirDB），只读，不会往里写。</summary>
    public required string Server { get; init; }
    /// <summary>结果文件夹。试搬和正式搬用同一个，对照表留在里面。</summary>
    public required string Output { get; init; }
    /// <summary>试搬：只出报告和对照表，不写数据库、不复制服务端。</summary>
    public bool Trial { get; init; } = true;
    /// <summary>false：新区，地图、NPC、刷怪、任务全部换成这个版本的。true：加进现有的世界，同名地图跳过。</summary>
    public bool KeepWorld { get; init; }
    /// <summary>上一次试搬中选中的备用出生点。每次搬入都按当前地图重新核对。</summary>
    public StartChoice? SelectedStart { get; init; }
    /// <summary>给支持的外观字段填写盛大原编号加 20000。默认按外观对照表搬。</summary>
    public bool UseShandaNumbers { get; init; }
    /// <summary>源版本使用 ET 的附加属性编号。</summary>
    public bool EtItemAttributes { get; init; }
    /// <summary>同名时默认改用 GOM 数值的种类：物品、怪物、技能、地图。不在里面的跳过。</summary>
    public HashSet<string> UseGom { get; init; } = [];
    /// <summary>导出的 NPC 窗口图片，可以空着。</summary>
    public string Pictures { get; init; } = "";
}

/// <summary>两边都有的名字。</summary>
public sealed record SameName(string Kind, string Name, string Engine, string Difference, bool UseGom, string Chosen);

/// <summary>GOM 有内容、引擎没有对应位置的字段或数值。</summary>
public sealed record Lost(string Table, string Field, string Name, string Value, string Reason);

/// <summary>没搬进来，或者搬进来但要看一眼的一条。</summary>
public sealed record Remark(string Kind, string Name, string Text, bool Skipped);

public sealed record Behaviour(string Race, int Engine, string Filled, string Basis, string Detail, List<string> Users);

/// <summary>搬完以后数一数。</summary>
public sealed record Tally(string Kind, int InVersion, int Added, int Replaced, int Skipped, int Failed, int Before, int After, string Note);

internal sealed record SkillGap(string Name, string Job, string Issue, int Uses, int Rows, string Source, int Priority, string Suggestion);

public sealed class ImportResult
{
    public required ImportOptions Options { get; init; }
    public required ScanResult Scan { get; init; }
    public ImportChecks Checks { get; } = new();
    public LookBook Looks { get; } = new();
    public List<Behaviour> Behaviours { get; } = [];
    internal List<MonsterInfo> MonsterPlaceholders { get; } = [];
    public List<SameName> SameNames { get; } = [];
    public List<Lost> Lost { get; } = [];
    public List<Remark> Remarks { get; } = [];
    public List<Tally> Tallies { get; } = [];
    public List<string> Warnings { get; } = [];
    /// <summary>没读出来、少了它就不算搬成的东西。有一条，结论就是红的。</summary>
    public List<string> Broken { get; } = [];
    /// <summary>搬进来的每一条，写进明细给用户核对。</summary>
    public List<ItemInfo> Items { get; } = [];
    public Dictionary<int, byte> ItemNameColors { get; } = [];
    public List<MonsterInfo> Monsters { get; } = [];
    public List<ItemUse> ItemUses { get; } = [];
    public List<MagicInfo> Magics { get; } = [];
    internal List<SkillGap> SkillGaps { get; } = [];
    public List<string> MissingMaps { get; } = [];
    /// <summary>地图编号 → 版本里的 .map 文件。客户端也要放同一份。</summary>
    public SortedDictionary<string, string> MapFiles { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> SharedPages { get; } = [];
    /// <summary>测试服文件夹；试搬时是空的。</summary>
    public string TestServer { get; set; } = "";
    /// <summary>写测试服时要改的配置和脚本。</summary>
    public List<FileEdit> Edits { get; } = [];
    public List<Feature> Features { get; } = [];
    public List<object[]> Parameters { get; } = [];
    public List<Suit> Suits { get; } = [];
    /// <summary>有配方的成品。</summary>
    public HashSet<string> Recipes { get; } = new(StringComparer.OrdinalIgnoreCase);
    public string Report { get; set; } = "";
    public TrialStart? Start { get; set; }
}

/// <summary>保留套装来源。已启用的行列出生成值，草稿列出不能确认的原因。</summary>
public sealed record Suit(int Line, List<string> Items, string Text, string Active = "", string Reason = "");
