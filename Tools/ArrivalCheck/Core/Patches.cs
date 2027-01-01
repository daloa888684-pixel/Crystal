using System.Buffers.Binary;
using System.Text.RegularExpressions;

namespace ArrivalCheck;

public enum Use { Interface, Dialog, Item, Body, Monster, Npc, Magic, Ground, Map, Sound, Other }

/// <param name="Count">图的位置数，-1 是没去数。</param>
public sealed record Patch(Entry File, string Format, Use Use, int Count, string Trouble);

/// <summary>客户端补丁。只数个数、大小，认格式，认哪些是界面用的。PAK 和 JPK 只看名字和大小，不打开。</summary>
public sealed class Patches
{
    public List<Patch> All { get; } = [];
    public List<Entry> Maps { get; } = [];
    public IEnumerable<Patch> Of(string format) => All.Where(p => p.Format == format);
    public List<Patch> Interface => All.Where(p => p.Use is Use.Interface or Use.Dialog).ToList();

    public static readonly (string Format, string Ext, string How)[] Formats =
    [
        ("WZL", ".wzl", "普通格式，能直接读"), ("WIL", ".wil", "普通格式，能直接读"),
        ("PAK", ".pak", "要用你的补丁工具加卖家给的密码导成 PNG"), ("JPK", ".jpk", "加了密的格式，没有工具能读，只能找卖家要没加密的图"),
        ("MIZ", ".miz", "传奇 3 的格式，能直接读"), ("Lib", ".lib", "雄哥引擎自己的格式，直接能用"),
    ];

    /// <summary>按图库的名字认用途。名字是各引擎公用的老叫法。</summary>
    private static readonly (Use Use, Regex Name)[] Names =
    [
        (Use.Interface, R(@"^(prguse|newopui|chrsel|nselect|title|magicon|book\d*$|gameui|login|opui|board|proguse|nloginmenu)|^ui|ui$|ui_|_ui|界面|登录|登陆|选人|背包|面板")),
        (Use.Item, R(@"^(items?|dnitems?|stateitem|stateeffect|bagitem|shop)\d*|物品|装备图标")),
        (Use.Body, R(@"^(cbo)?(hum|hair|weapon|wep|shield|wing|horse|helmet|cloak)|衣服|武器|翅膀|时装|盾")),
        (Use.Monster, R(@"^(mon|dragon|boss)|怪")), (Use.Npc, R(@"^npc")),
        (Use.Magic, R(@"^(magic|effect|cboeffect|dnmagic|buff|eff)|技能|特效|光环")),
        (Use.Ground, R(@"^(tiles|smtiles|objects|mmap|minimap|anitiles|houses|cliffs|dungeons|walls)|地图|地砖")),
    ];
    private static Regex R(string pattern) => new(pattern, RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static Use UseOf(string stem)
    {
        foreach (var (use, name) in Names) if (name.IsMatch(stem)) return use;
        return Use.Other;
    }

    /// <param name="wanted">脚本里 NPC 窗口点名要用的图库。</param>
    public Patches(Inventory all, string envir, IReadOnlySet<string> wanted, Secrets secrets)
    {
        var paths = all.Files.GroupBy(f => f.Path, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        foreach (var file in all.Files)
        {
            if (envir.Length > 0 && file.Path.StartsWith(envir + "/", StringComparison.OrdinalIgnoreCase)) continue;
            if (file.Ext == ".map") { Maps.Add(file); continue; }
            var format = Formats.FirstOrDefault(f => f.Ext == file.Ext);
            if (format.Format == null) continue;
            string trouble = "", index = file.Ext switch { ".wzl" => ".wzx", ".wil" => ".wix", ".miz" => ".mix", _ => "" };
            int count = -1;
            // .lib 也可能是编程用的库文件，不在 Data 下面的不算图
            if (file.Ext == ".lib" && !Regex.IsMatch(file.Folder, @"(^|/)data($|/)", RegexOptions.IgnoreCase)) continue;
            if (index.Length > 0)
            {
                if (!paths.TryGetValue(file.Path[..^4] + index, out var twin)) trouble = $"少了配套的 {secrets.Hide(file.Stem + index)}，没有它读不出图";
                else if (all.Real) { (count, trouble) = Positions(twin); if (trouble.EndsWith("打不开")) all.Shut(twin); }
            }
            if (trouble.Length == 0 && file.Size == 0) trouble = "是空文件";
            All.Add(new(file, format.Format, wanted.Contains(file.Stem) ? Use.Dialog : UseOf(file.Stem), count, trouble));
        }
    }

    /// <summary>索引文件第 44 字节写着有几个位置。</summary>
    private static (int, string) Positions(Entry index)
    {
        try
        {
            using var stream = File.OpenRead(index.Full!);
            var head = new byte[48];
            if (stream.ReadAtLeast(head, 48, false) < 48) return (0, index.Size == 0 ? $"{index.Name} 是空的" : $"{index.Name} 不完整");
            int count = BinaryPrimitives.ReadInt32LittleEndian(head.AsSpan(44));
            return count < 0 || 48 + (long)count * 4 > stream.Length + 8 ? (-1, "") : (count, "");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return (-1, $"{index.Name} 打不开"); }
    }

    /// <summary>盛大原版客户端的图库全在一个 Data 里。全是原版的，说明没给版本自己的补丁。</summary>
    public bool OnlyStock()
    {
        if (All.Count == 0 || All.Any(p => p.Format is not ("WZL" or "WIL"))) return false;
        var stock = All.GroupBy(p => p.File.Folder, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() >= 30 && new[] { "tiles", "objects", "hum", "weapon", "mon1", "prguse" }.All(n => g.Any(p => p.File.Stem.Equals(n, StringComparison.OrdinalIgnoreCase)))).Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return stock.Count > 0 && All.All(p => stock.Contains(p.File.Folder));
    }

    public static string Name(Use use) => use switch
    {
        Use.Interface => "界面", Use.Dialog => "NPC 窗口用到", Use.Item => "物品图标", Use.Body => "人物装备", Use.Monster => "怪物", Use.Npc => "NPC",
        Use.Magic => "技能特效", Use.Ground => "地图地面", _ => "认不出用途",
    };
}
