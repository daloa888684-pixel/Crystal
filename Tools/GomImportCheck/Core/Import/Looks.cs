using System.Text;
using System.Text.RegularExpressions;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;

namespace GomImportCheck.Import;

public enum LookBasis
{
    /// <summary>用户在对照表里填的。</summary>
    Filled,
    /// <summary>引擎现有数据库里有同名的，用它的编号；GOM 里外观编号一样的其他东西跟着用。</summary>
    SameName,
    /// <summary>这个版本里对上名字的那些，两边编号都一样，所以剩下的也照抄。</summary>
    SameNumbering,
    /// <summary>没有依据，先放一个占位的，等用户确认。</summary>
    Unsure,
    /// <summary>主动选择用盛大原编号换算。</summary>
    Shanda,
}

/// <summary>一个 GOM 外观编号对到引擎的哪个编号，依据是什么。</summary>
public sealed class LookEntry(string kind, string number)
{
    public string Kind { get; } = kind;
    /// <summary>GOM 编号。</summary>
    public string Number { get; } = number;
    public int Target { get; set; }
    public int ShandaUses { get; internal set; }
    public LookBasis Basis { get; set; } = LookBasis.Unsure;
    public string Detail { get; set; } = "";
    public string Filled { get; set; } = "";
    internal bool Conflicting { get; set; }
    public int UserCount { get; internal set; }
    public List<string> Users { get; } = [];
}

/// <summary>
/// 默认按手填、同名和整批同号依次选择，其余列出占位图。
/// 选择盛大编号时只换算确实搬入的外观字段，保留手填栏。
/// </summary>
public sealed class LookBook
{
    public const string Icon = "物品图标", Armour = "衣服外观", Weapon = "武器外观", Shield = "盾牌外观", Monster = "怪物外观", Npc = "NPC 外观", MiniMap = "小地图";
    private readonly Dictionary<(string, string), LookEntry> _entries = [];
    private readonly Dictionary<(string, string), string> _filled = [];
    private readonly Dictionary<string, List<(int Gom, int Engine)>> _pairs = [];

    public IEnumerable<LookEntry> Entries => _entries.Values;

    internal bool ManualArtwork(string kind, string number) => _filled.ContainsKey((kind, number));

    internal void MarkArtwork(string kind, string number, ushort encoded, string library)
    {
        if (!_entries.TryGetValue((kind, number), out var entry)) return;
        entry.Target = encoded;
        entry.Basis = LookBasis.Shanda;
        entry.Detail = $"已按原编号读取 {library} 导出的图片";
    }
    public LookEntry this[string kind, string number] => _entries[(kind, number)];

    public void ReadFilled(string path)
    {
        if (!File.Exists(path)) return;
        foreach (string[] row in Csv.Read(path))
            if (row.Length > 3 && row[3].Length > 0)
            {
                if (!ushort.TryParse(row[3], out _)) throw new UserException($"{Tables.Looks}：{row[0]} {row[1]} 填的“{row[3]}”不是编号，要填 0 到 65535 的数字");
                _filled[(row[0], row[1])] = row[3];
            }
    }

    public LookEntry Use(string kind, string number, string user)
    {
        if (!_entries.TryGetValue((kind, number), out var entry))
        {
            _entries[(kind, number)] = entry = new(kind, number);
            if (_filled.GetValueOrDefault((kind, number)) is { } filled) (entry.Filled, entry.Target, entry.Basis, entry.Detail) = (filled, int.Parse(filled), LookBasis.Filled, "你填的");
        }
        entry.UserCount++;
        if (entry.Users.Count < 200) entry.Users.Add(user);
        return entry;
    }

    /// <summary>按名字对上了一个：记下来，同外观编号的都跟着用。</summary>
    public void Learn(string kind, string number, int target, string name)
    {
        var entry = _entries[(kind, number)];
        if (int.TryParse(number, out int gom))
        {
            if (!_pairs.TryGetValue(kind, out var pairs)) _pairs[kind] = pairs = [];
            pairs.Add((gom, target));
        }
        if (entry.Conflicting) return;
        if (kind == Monster && entry.Basis == LookBasis.SameName && entry.Target != target)
        {
            entry.Conflicting = true;
            entry.Basis = LookBasis.Unsure;
            entry.Detail = $"同一个原编号对到 {entry.Target} 和 {target} 等多个外观，未按第一种套用。";
            return;
        }
        if (entry.Basis is LookBasis.Filled or LookBasis.SameName)
        {
            if (entry.Basis == LookBasis.SameName && entry.Target != target && !entry.Detail.Contains("也对上")) entry.Detail += $"；“{name}”也对上了，但它在引擎里是 {target} 号，只用了前一个";
            return;
        }
        (entry.Target, entry.Basis, entry.Detail) = (target, LookBasis.SameName, $"引擎里的“{name}”用这个号");
    }

    /// <summary>对上名字的够多、而且几乎全部同号，才认为这一类两边编号相同。</summary>
    public (int Matched, int Equal) Agreement(string kind) => _pairs.TryGetValue(kind, out var pairs)
        ? (pairs.Distinct().Count(), pairs.Distinct().Count(p => p.Gom == p.Engine)) : (0, 0);

    /// <param name="placeholder">占位编号，按用到它的东西的名字给。</param>
    public void Settle(string kind, Func<LookEntry, (int Target, string Detail)> placeholder)
    {
        var (matched, equal) = Agreement(kind);
        bool same = matched >= 20 && equal >= matched * 0.95;
        foreach (var entry in _entries.Values.Where(e => e.Kind == kind && e.Basis == LookBasis.Unsure))
        {
            if (!entry.Conflicting && same && int.TryParse(entry.Number, out int number) && number is >= 0 and <= ushort.MaxValue)
                (entry.Target, entry.Basis, entry.Detail) = (number, LookBasis.SameNumbering, $"对上名字的 {matched} 个里有 {equal} 个两边同号");
            else
            {
                var (target, detail) = placeholder(entry);
                entry.Target = target;
                entry.Detail = (entry.Conflicting ? entry.Detail : "") + detail;
            }
        }
    }

    public static string Word(LookBasis basis) => basis switch
    {
        LookBasis.Filled => "你填的", LookBasis.SameName => "按名字对上", LookBasis.SameNumbering => "整批同号", LookBasis.Shanda => "盛大编号", _ => "拿不准",
    };

    public void Write(string path) => Csv.Write(path, ["种类", "GOM 编号", "现在用的引擎编号", "我填的引擎编号", "依据", "说明", "用在几个上", "例子"],
        _entries.Values.OrderBy(e => e.Kind, StringComparer.Ordinal).ThenByDescending(e => e.Basis).ThenByDescending(e => e.UserCount)
            .Select(e => new object[] { e.Kind, e.Number, e.Target, e.Filled, Word(e.Basis), e.Detail, e.UserCount, string.Join("、", e.Users.Distinct().Take(4)) })
            .Concat(_filled.Where(f => !_entries.ContainsKey(f.Key)).Select(f => new object[] { f.Key.Item1, f.Key.Item2, f.Value, f.Value, Word(LookBasis.Filled), "这次没用到，先留着", 0, "" })));
}

/// <summary>引擎现有的物品和怪物，按内部名、中文显示名都能找到。只在搬入之前建一次，不含新搬进来的。</summary>
public sealed class ReferenceNames
{
    private readonly Dictionary<string, List<ItemInfo>> _items = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<MonsterInfo>> _monsters = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Spell> _skills = new(StringComparer.OrdinalIgnoreCase);
    public IReadOnlyList<ItemInfo> Items { get; }
    public IReadOnlyList<MonsterInfo> Monsters { get; }

    public ReferenceNames(string? localization)
    {
        Items = [.. Envir.Main.ItemInfoList];
        Monsters = [.. Envir.Main.MonsterInfoList];
        // 引擎自己的汉化对照表：英文内部名 → 中文显示名
        if (localization != null) DisplayNames.Load(localization);
        try
        {
            foreach (var skill in Envir.Main.MagicInfoList)
            {
                if (skill.Spell == Spell.None || !Enum.IsDefined(skill.Spell)) continue;
                string code = skill.Spell.ToString();
                Register(skill.Name, skill.Spell);
                Register(code, skill.Spell);
                Register(DisplayNames.Magic(skill.Name), skill.Spell);
                Register(DisplayNames.Magic(code), skill.Spell);
            }
            foreach (string line in Engine.Source("Magics.txt").Split('\n'))
                if (!line.StartsWith('#') && line.Trim().Split('\t') is [var code, var name] &&
                    Enum.TryParse(code, true, out Spell spell) && spell != Spell.None && Envir.Main.MagicInfoList.Exists(m => m.Spell == spell))
                    Register(name, spell);
            foreach (var item in Items) Add(_items, item, item.Name, localization == null ? "" : DisplayNames.Item(item.Name, item.BaseName));
            foreach (var monster in Monsters)
                Add(_monsters, monster, monster.Name, localization == null && monster.LegacyGameName == null ? "" : monster.GameName,
                    monster.LegacyGameName ?? "");
        }
        finally { DisplayNames.Load(""); }
    }

    private void Register(string name, Spell spell)
    {
        string key = Key(name);
        if (key.Length == 0 || key.All(char.IsDigit)) return;
        if (!_skills.TryAdd(key, spell) && _skills[key] != spell) _skills[key] = Spell.None;
    }

    public Spell Skill(string name, out string issue)
    {
        bool found = _skills.TryGetValue(Key(name), out var spell);
        issue = !found ? "底板没有能按名字确认的技能" : spell == Spell.None ? "名字对应多个技能，请核对底板" : "";
        return found ? spell : Spell.None;
    }

    private static void Add<T>(Dictionary<string, List<T>> index, T value, params string[] names)
    {
        foreach (string name in names.Where(n => n.Length > 0).Select(Key).Distinct())
        {
            if (!index.TryGetValue(name, out var list)) index[name] = list = [];
            list.Add(value);
        }
    }

    public static string Key(string name) => Regex.Replace(name.Replace('（', '(').Replace('）', ')'), @"\s+", "");

    /// <summary>名字对得上、类型也一样才算。先找内部名完全一样的，再找中文名。</summary>
    public ItemInfo? Item(string name, ItemType type) => _items.GetValueOrDefault(Key(name))?.Where(i => i.Type == type)
        .OrderByDescending(i => i.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).FirstOrDefault();

    /// <summary>GOM 的怪物名后面常带数字（白野猪1），引擎显示时会去掉，所以去掉数字再找一次。</summary>
    public MonsterInfo? Monster(string name, out bool uncertain)
    {
        var matches = _monsters.GetValueOrDefault(Key(name)) ?? _monsters.GetValueOrDefault(Key(Regex.Replace(name, @"\d+$", "")));
        uncertain = matches != null && matches.Select(m => (m.Image, m.AI)).Distinct().Skip(1).Any();
        if (matches == null) return null;
        if (uncertain)
            return matches.OrderBy(m => m.Name.Any(char.IsDigit)).ThenBy(m => m.Index).First();
        return matches.OrderByDescending(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).ThenBy(m => m.Index).First();
    }
}
