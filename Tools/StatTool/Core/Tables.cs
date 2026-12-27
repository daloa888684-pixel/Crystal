// SPDX-License-Identifier: GPL-3.0-only
using System.Globalization;
using System.Text;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;

namespace StatTool;

/// <summary>表里的一列。Get 给出统一写法的文字，Set 收同样的文字，写得不对就报错。</summary>
public sealed class Field
{
    public required string Title { get; init; }
    public required Func<object, string> Get { get; init; }
    public Action<object, string>? Set { get; init; }
    /// <summary>记住这一格原来到底存的什么，返回的动作能把它原样放回同一行去。写完核对时用。</summary>
    public Func<object, Action<object>> Keep { get => _keep ?? (row => { string old = Get(row); return again => Set!(again, old); }); init => _keep = value; }
    private readonly Func<object, Action<object>>? _keep;
    public bool Number { get; init; }
    public double Width { get; init; } = 9;
    /// <summary>空格子的意思：属性列是 0，别的数字列不许空。</summary>
    public bool BlankIsZero { get; init; }
    /// <summary>不常用的属性，谁都没用到时先藏起来。</summary>
    public bool Rare { get; init; }
    public string[] Options { get; init; } = [];
    public string Help { get; init; } = "";

    /// <summary>把用户填的内容换成统一写法。</summary>
    public string Normal(string text)
    {
        text = text.Trim();
        if (!Number) return text;
        text = text.Normalize(NormalizationForm.FormKC).Replace(",", "").Trim();
        if (text.Length == 0) return BlankIsZero ? "0" : "";
        if (!decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal value)) throw new UserException($"「{text}」不是数字");
        return Text(value);
    }

    public static string Text(decimal value) => value.ToString("0.########", CultureInfo.InvariantCulture);
}

/// <summary>一张表：物品、怪物、技能或者升级经验。</summary>
public sealed class Table
{
    public required string Name { get; init; }
    public required string KeyTitle { get; init; }
    public required Func<object, string> Key { get; init; }
    public required Func<IEnumerable<object>> Rows { get; init; }
    public required List<Field> Fields { get; init; }
    /// <summary>怎么称呼这一行。</summary>
    public required Func<object, string> Call { get; init; }
    /// <summary>照名字新建一行；空的表示这张表不能加。</summary>
    public Func<string, object>? Create { get; init; }
    public Action<object>? Remove { get; init; }

    /// <summary>按编号找行。数据库里两行编号一样时，引擎用的是前一行，这里也一样。</summary>
    public Dictionary<string, object> ByKey()
    {
        var all = new Dictionary<string, object>();
        foreach (object row in Rows()) all.TryAdd(Key(row), row);
        return all;
    }

    public Field? Find(string title) => Fields.FirstOrDefault(f => f.Title == title);
}

public static class Tables
{
    public const string Inner = "内部名", Shown = "游戏里的名字";

    public static List<Table> All() => [Items(), Monsters(), Magics(), Levels()];

    private static T Range<T>(string text, string title) where T : struct, System.Numerics.IMinMaxValue<T>, System.Numerics.INumber<T>
    {
        if (!decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal value) || value != decimal.Truncate(value)) throw new UserException($"{title}要填整数，现在是「{text}」");
        decimal low = decimal.CreateChecked(T.MinValue), high = decimal.CreateChecked(T.MaxValue);
        if (value < low || value > high) throw new UserException($"{title}只能填 {low:0} 到 {high:0}，现在是 {text}");
        return T.CreateChecked(value);
    }

    private static Field Num<TRow, T>(string title, Func<TRow, T> get, Action<TRow, T> set, string help = "", double width = 9) where T : struct, System.Numerics.IMinMaxValue<T>, System.Numerics.INumber<T> => new()
    {
        Title = title, Number = true, Width = width, Help = help,
        Get = row => Field.Text(decimal.CreateChecked(get((TRow)row))),
        Set = (row, text) => set((TRow)row, Range<T>(text, title)),
    };

    private static Field Real<TRow>(string title, Func<TRow, float> get, Action<TRow, float> set, string help = "") => new()
    {
        Title = title, Number = true, Help = help,
        Get = row => Field.Text((decimal)get((TRow)row)),
        Set = (row, text) => set((TRow)row, float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float value) && value is >= -1000000 and <= 1000000 ? value : throw new UserException($"{title}的数不对：{text}")),
    };

    private static Field Flag<TRow>(string title, Func<TRow, bool> get, Action<TRow, bool> set, string help = "") => new()
    {
        Title = title, Options = ["是", "否"], Help = help,
        Get = row => get((TRow)row) ? "是" : "否",
        Set = (row, text) => set((TRow)row, text switch { "是" or "1" or "TRUE" or "true" => true, "否" or "0" or "FALSE" or "false" => false, _ => throw new UserException($"{title}只能填「是」或「否」，现在是「{text}」") }),
    };

    private static Field Choice<TRow, T>(string title, IReadOnlyDictionary<T, string> names, Func<TRow, T> get, Action<TRow, T> set, string help = "") where T : struct, Enum => new()
    {
        Title = title, Options = [.. names.Values], Help = help,
        Get = row => names.GetValueOrDefault(get((TRow)row)) ?? Convert.ToInt64(get((TRow)row)).ToString(),
        Set = (row, text) =>
        {
            foreach (var (value, name) in names) if (name == text) { set((TRow)row, value); return; }
            // 引擎以后加了新选项、这里还没有中文名的，表里写的是编号，原样填回来也认
            if (long.TryParse(text, out long number) && Enum.ToObject(typeof(T), number) is T raw && Convert.ToInt64(raw) == number && Enum.IsDefined(raw) && !names.ContainsKey(raw)) { set((TRow)row, raw); return; }
            throw new UserException($"{title}没有「{text}」这一项，能填的有：{string.Join("、", names.Values)}");
        },
    };

    private static Field Flags<TRow, T>(string title, (T Value, string Name)[] names, string none, string all, Func<TRow, T> get, Action<TRow, T> set, string help) where T : struct, Enum => new()
    {
        Title = title, Width = 14, Help = help + $"可以写几个，用顿号隔开：{string.Join("、", names.Select(n => n.Name))}。" + (none.Length > 0 ? $"都没有写「{none}」。" : "") + (all.Length > 0 ? $"全部都行写「{all}」。" : ""),
        Get = row =>
        {
            long value = Convert.ToInt64(get((TRow)row)), left = value;
            var parts = new List<string>();
            foreach (var (one, name) in names) if ((left & Convert.ToInt64(one)) == Convert.ToInt64(one)) { parts.Add(name); left &= ~Convert.ToInt64(one); }
            if (left != 0) return value.ToString(); // 有认不出的位，写编号，免得丢
            return parts.Count == 0 ? none.Length > 0 ? none : "0" : all.Length > 0 && parts.Count == names.Length ? all : string.Join("、", parts);
        },
        Set = (row, text) =>
        {
            long value = 0;
            if (text.Length == 0) throw new UserException($"{title}不能空着");
            if (all.Length > 0 && text == all) value = names.Aggregate(0L, (sum, n) => sum | Convert.ToInt64(n.Value));
            else if (long.TryParse(text, out long number))
            {
                // 只认工具自己写出来的那种编号：里面有引擎认得、这里还没有中文名的一项
                long known = Enum.GetValues<T>().Aggregate(0L, (sum, one) => sum | Convert.ToInt64(one)), named = names.Aggregate(0L, (sum, n) => sum | Convert.ToInt64(n.Value));
                if ((number & ~known) != 0 || (number & ~named) == 0) throw new UserException($"{title}要写名字，不能写编号「{text}」，能填的有：{string.Join("、", names.Select(n => n.Name))}");
                value = number;
            }
            else if (text != none)
                foreach (string part in text.Split(['、', ',', '，', '/', ' ', '+'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    int at = Array.FindIndex(names, n => n.Name == part);
                    if (at < 0) throw new UserException($"{title}没有「{part}」这一项，能填的有：{string.Join("、", names.Select(n => n.Name))}");
                    value |= Convert.ToInt64(names[at].Value);
                }
            var made = (T)Enum.ToObject(typeof(T), value);
            if (Convert.ToInt64(made) != value) throw new UserException($"{title}的编号不对：{text}");
            set((TRow)row, made);
        },
    };

    private static Field Words<TRow>(string title, Func<TRow, string> get, Action<TRow, string>? set, double width, string help = "") => new()
    {
        Title = title, Width = width, Help = help,
        // 表格里换行只有一个字符，数据库里原来是两个的照旧存两个
        Get = row => (get((TRow)row) ?? "").Replace("\r\n", "\n").Trim(),
        Set = set == null ? null : (row, text) => set((TRow)row, (get((TRow)row) ?? "").Contains("\r\n") ? text.Replace("\n", "\r\n") : text),
        // 原来的换行写法、头尾空格在表格里看不出来，要照原文还
        Keep = row => { string old = get((TRow)row); return again => set!((TRow)again, old); },
    };

    private static IEnumerable<Field> StatFields<TRow>(Func<TRow, Stats> of) => Names.AllStats.Select(stat => new Field
    {
        Title = Names.Of(stat), Number = true, BlankIsZero = true, Width = 8, Rare = Names.Common.All(c => c.Stat != stat),
        Get = row => Field.Text(of((TRow)row)[stat]),
        Set = (row, text) => of((TRow)row)[stat] = Range<int>(text, Names.Of(stat)),
    });

    // 套装引擎里只有英文名，照用
    private static readonly Dictionary<ItemSet, string> Sets = Enum.GetValues<ItemSet>().ToDictionary(s => s, s => s == ItemSet.None ? "无" : s.ToString());

    private static Table Items() => new()
    {
        Name = "物品", KeyTitle = "编号",
        Key = row => ((ItemInfo)row).Index.ToString(),
        Call = row => Names.Item((ItemInfo)row),
        Rows = () => Envir.Main.ItemInfoList,
        Create = name =>
        {
            Fresh(name, Envir.Main.ItemInfoList.Select(i => i.Name));
            if (name.StartsWith("GROUP", StringComparison.OrdinalIgnoreCase) || name.Equals("Gold", StringComparison.OrdinalIgnoreCase)) throw new UserException($"内部名「{name}」写进爆率会被引擎当成组或者金币，要换一个");
            var item = new ItemInfo { Index = Envir.Main.ItemIndex = Math.Max(Envir.Main.ItemIndex, Envir.Main.ItemInfoList.Max(i => (int?)i.Index) ?? 0) + 1, Name = name };
            Envir.Main.ItemInfoList.Add(item);
            return item;
        },
        Remove = row => Envir.Main.ItemInfoList.Remove((ItemInfo)row),
        Fields =
        [
            Words<ItemInfo>(Shown, Names.Item, null, 18, "只给你看的，改了不算。中文名在 Localization 文件夹里改。"),
            Words<ItemInfo>(Inner, i => i.Name, null, 18, "爆率和脚本都按这个名字找物品，所以这里不能改；加新物品时要填一个没用过的。"),
            Choice<ItemInfo, ItemType>("类型", Names.Types, i => i.Type, (i, v) => i.Type = v),
            Choice<ItemInfo, ItemGrade>("品质", Names.Grades, i => i.Grade, (i, v) => i.Grade = v),
            Choice<ItemInfo, RequiredType>("要求看什么", Names.Needs, i => i.RequiredType, (i, v) => i.RequiredType = v, "穿戴或使用的要求看哪一项，一般是等级。"),
            Num<ItemInfo, byte>("要求多少", i => i.RequiredAmount, (i, v) => i.RequiredAmount = v, "引擎最多认到 255。"),
            Flags<ItemInfo, RequiredClass>("职业", Names.Classes, "", "全职业", i => i.RequiredClass, (i, v) => i.RequiredClass = v, "哪些职业能用。"),
            Choice<ItemInfo, RequiredGender>("性别", Names.Genders, i => i.RequiredGender, (i, v) => i.RequiredGender = v),
            Num<ItemInfo, uint>("价格", i => i.Price, (i, v) => i.Price = v, "商店卖多少金币，玩家卖给商店大约是一半。", 11),
            .. StatFields<ItemInfo>(i => i.Stats),
            Num<ItemInfo, ushort>("持久", i => i.Durability, (i, v) => i.Durability = v, "1000 等于游戏里显示的 1 点。"),
            Num<ItemInfo, byte>("重量", i => i.Weight, (i, v) => i.Weight = v),
            Num<ItemInfo, ushort>("叠加数量", i => i.StackSize, (i, v) => i.StackSize = v, "一格能放几个。"),
            Num<ItemInfo, byte>("镶嵌孔", i => i.Slots, (i, v) => i.Slots = v),
            Choice<ItemInfo, ItemSet>("套装", Sets, i => i.Set, (i, v) => i.Set = v),
            Flags<ItemInfo, BindMode>("绑定", Names.Binds, "无", "", i => i.Bind, (i, v) => i.Bind = v, ""),
            Flags<ItemInfo, SpecialItemMode>("特殊功能", Names.Specials, "无", "", i => i.Unique, (i, v) => i.Unique = v, ""),
            Num<ItemInfo, byte>("极品规则编号", i => i.RandomStatsId, (i, v) => i.RandomStatsId = v, "RandomItemStats.ini 里的第几组。"),
            Flag<ItemInfo>("开局就有", i => i.StartItem, (i, v) => i.StartItem = v),
            Flag<ItemInfo>("要鉴定", i => i.NeedIdentify, (i, v) => i.NeedIdentify = v),
            Flag<ItemInfo>("组队提示拾取", i => i.ShowGroupPickup, (i, v) => i.ShowGroupPickup = v),
            Flag<ItemInfo>("爆出全服公告", i => i.GlobalDropNotify, (i, v) => i.GlobalDropNotify = v),
            Flag<ItemInfo>("按职业变", i => i.ClassBased, (i, v) => i.ClassBased = v),
            Flag<ItemInfo>("按等级变", i => i.LevelBased, (i, v) => i.LevelBased = v),
            Flag<ItemInfo>("能挖矿", i => i.CanMine, (i, v) => i.CanMine = v),
            Flag<ItemInfo>("穿上能快跑", i => i.CanFastRun, (i, v) => i.CanFastRun = v),
            Flag<ItemInfo>("能觉醒", i => i.CanAwakening, (i, v) => i.CanAwakening = v),
            Num<ItemInfo, short>("外形", i => i.Shape, (i, v) => i.Shape = v, "武器衣服的样子；药水卷轴是用途编号，不清楚别动。"),
            Num<ItemInfo, byte>("特效", i => i.Effect, (i, v) => i.Effect = v),
            Num<ItemInfo, ushort>("图标", i => i.Image, (i, v) => i.Image = v),
            Num<ItemInfo, byte>("亮度", i => i.Light, (i, v) => i.Light = v),
            Words<ItemInfo>("说明文字", i => i.ToolTip, (i, v) => i.ToolTip = v, 24),
        ],
    };

    private static Table Monsters() => new()
    {
        Name = "怪物", KeyTitle = "编号",
        Key = row => ((MonsterInfo)row).Index.ToString(),
        Call = row => Names.Monster((MonsterInfo)row),
        Rows = () => Envir.Main.MonsterInfoList,
        Create = name =>
        {
            Fresh(name, Envir.Main.MonsterInfoList.Select(i => i.Name));
            if (name.IndexOfAny(['/', '\\', ':', '*', '?', '<', '>', '|']) >= 0 || name.Contains("..")) throw new UserException($"内部名「{name}」要拿来做爆率文件的名字，不能有 / \\ : * ? < > | 和「..」，不然服务端会开不起来");
            var monster = new MonsterInfo { Index = Envir.Main.MonsterIndex = Math.Max(Envir.Main.MonsterIndex, Envir.Main.MonsterInfoList.Max(i => (int?)i.Index) ?? 0) + 1, Name = name };
            Envir.Main.MonsterInfoList.Add(monster);
            return monster;
        },
        Remove = row => Envir.Main.MonsterInfoList.Remove((MonsterInfo)row),
        Fields =
        [
            Words<MonsterInfo>(Shown, Names.Monster, null, 18, "只给你看的，改了不算。中文名在 Localization 文件夹里改。"),
            Words<MonsterInfo>(Inner, m => m.Name, null, 18, "爆率和脚本都按这个名字找怪，所以这里不能改；加新怪时要填一个没用过的。"),
            Num<MonsterInfo, ushort>("等级", m => m.Level, (m, v) => m.Level = v),
            Num<MonsterInfo, uint>("经验", m => m.Experience, (m, v) => m.Experience = v, "打死一只给多少，还没乘服务器的经验倍数。", 11),
            .. StatFields<MonsterInfo>(m => m.Stats),
            Num<MonsterInfo, ushort>("出手间隔", m => m.AttackSpeed, (m, v) => m.AttackSpeed = v, "毫秒，越小打得越快。"),
            Num<MonsterInfo, ushort>("走路间隔", m => m.MoveSpeed, (m, v) => m.MoveSpeed = v, "毫秒，越小走得越快。"),
            Num<MonsterInfo, byte>("看多远", m => m.ViewRange, (m, v) => m.ViewRange = v),
            Num<MonsterInfo, byte>("看破隐身%", m => m.CoolEye, (m, v) => m.CoolEye = v),
            Flag<MonsterInfo>("是 BOSS", m => m.IsBoss, (m, v) => m.IsBoss = v),
            Flag<MonsterInfo>("不死系", m => m.Undead, (m, v) => m.Undead = v),
            Flag<MonsterInfo>("能诱惑", m => m.CanTame, (m, v) => m.CanTame = v),
            Flag<MonsterInfo>("能推开", m => m.CanPush, (m, v) => m.CanPush = v),
            Flag<MonsterInfo>("能召回", m => m.CanRecall, (m, v) => m.CanRecall = v),
            Flag<MonsterInfo>("自动显形", m => m.AutoRev, (m, v) => m.AutoRev = v),
            Num<MonsterInfo, byte>("打法编号", m => m.AI, (m, v) => m.AI = v, "怪物会什么招，不清楚别动。"),
            Num<MonsterInfo, byte>("特效", m => m.Effect, (m, v) => m.Effect = v),
            Num<MonsterInfo, ushort>("外形", m => (ushort)m.Image, (m, v) => m.Image = (Monster)v),
            Num<MonsterInfo, byte>("亮度", m => m.Light, (m, v) => m.Light = v),
            Words<MonsterInfo>("爆率文件", m => m.DropPath, (m, v) => m.DropPath = v, 18, "空着就用内部名找。"),
        ],
    };

    private static Table Magics() => new()
    {
        Name = "技能", KeyTitle = "技能",
        Key = row => ((MagicInfo)row).Spell.ToString(),
        Call = row => Names.Magic((MagicInfo)row),
        Rows = () => Envir.Main.MagicInfoList,
        Fields =
        [
            Words<MagicInfo>(Shown, Names.Magic, null, 14, "只给你看的，改了不算。"),
            Num<MagicInfo, byte>("耗蓝", m => m.BaseCost, (m, v) => m.BaseCost = v, "0 级时耗多少蓝。"),
            Num<MagicInfo, byte>("每级多耗蓝", m => m.LevelCost, (m, v) => m.LevelCost = v),
            Num<MagicInfo, byte>("练 1 级要等级", m => m.Level1, (m, v) => m.Level1 = v),
            Num<MagicInfo, byte>("练 2 级要等级", m => m.Level2, (m, v) => m.Level2 = v),
            Num<MagicInfo, byte>("练 3 级要等级", m => m.Level3, (m, v) => m.Level3 = v),
            Num<MagicInfo, ushort>("到 1 级熟练度", m => m.Need1, (m, v) => m.Need1 = v),
            Num<MagicInfo, ushort>("到 2 级熟练度", m => m.Need2, (m, v) => m.Need2 = v),
            Num<MagicInfo, ushort>("到 3 级熟练度", m => m.Need3, (m, v) => m.Need3 = v),
            Num<MagicInfo, uint>("冷却", m => m.DelayBase, (m, v) => m.DelayBase = v, "毫秒，0 级时的冷却。"),
            Num<MagicInfo, uint>("每级少冷却", m => m.DelayReduction, (m, v) => m.DelayReduction = v, "毫秒。"),
            Num<MagicInfo, ushort>("固定威力", m => m.PowerBase, (m, v) => m.PowerBase = v, "加在人物攻击、魔法或道术上，不随技能等级变。"),
            Num<MagicInfo, ushort>("固定威力浮动", m => m.PowerBonus, (m, v) => m.PowerBonus = v, "每次在固定威力上再随机加 0 到这个数。"),
            Num<MagicInfo, ushort>("练级威力", m => m.MPowerBase, (m, v) => m.MPowerBase = v, "0 级给四分之一，3 级给全部。"),
            Num<MagicInfo, ushort>("练级威力浮动", m => m.MPowerBonus, (m, v) => m.MPowerBonus = v),
            Real<MagicInfo>("伤害倍数", m => m.MultiplierBase, (m, v) => m.MultiplierBase = v, "1 就是原样。"),
            Real<MagicInfo>("每级加倍数", m => m.MultiplierBonus, (m, v) => m.MultiplierBonus = v),
            Num<MagicInfo, byte>("距离", m => m.Range, (m, v) => m.Range = v, "几格以内能放，0 是不看距离。"),
            Num<MagicInfo, byte>("图标", m => m.Icon, (m, v) => m.Icon = v),
        ],
    };

    /// <summary>升级经验里的一级。</summary>
    public sealed class Level(int number) { public int Number { get; } = number; }

    private static Table Levels()
    {
        var rows = Enumerable.Range(1, Settings.ExperienceList.Count).Select(n => (object)new Level(n)).ToList();
        return new()
        {
            Name = "升级经验", KeyTitle = "等级",
            Key = row => ((Level)row).Number.ToString(),
            Call = row => $"{((Level)row).Number} 级",
            Rows = () => rows,
            Fields =
            [
                new Field
                {
                    Title = "升到下一级要多少经验", Number = true, Width = 24, Help = "怪物给的经验会先乘服务器的经验倍数。",
                    Get = row => Settings.ExperienceList[((Level)row).Number - 1].ToString(),
                    Set = (row, text) => Settings.ExperienceList[((Level)row).Number - 1] = Range<long>(text, "经验") is > 0 and var value ? value : throw new UserException("经验要大于 0"),
                },
            ],
        };
    }

    private static void Fresh(string name, IEnumerable<string> used)
    {
        string plain = name.Replace(" ", "");
        if (plain.Length == 0) throw new UserException("新加的一行要填内部名");
        if (name.Any(c => c is ',' or ';' or '\t' or '"' || char.IsControl(c))) throw new UserException($"内部名「{name}」里有逗号、分号、引号这类字符，脚本里会认不出");
        if (used.Any(u => u.Replace(" ", "").Equals(plain, StringComparison.OrdinalIgnoreCase))) throw new UserException($"内部名「{name}」已经有了，新加的要换一个名字");
    }
}
