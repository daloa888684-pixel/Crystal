using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace GomImportCheck.Import;

/// <summary>对照表里的一行：GOM 的哪个字段，写到引擎的哪个字段，中间怎么换算。</summary>
/// <param name="Table">物品、怪物、技能；“分类”是物品分类号（StdMode）对引擎的物品类型。</param>
/// <param name="Modes">只用在哪些 StdMode 上，* 是全部。</param>
public sealed record FieldRule(string Table, string Modes, string From, string To, string Convert, string Note)
{
    private HashSet<int>? _modes;

    public bool Covers(int mode)
    {
        if (Modes is "*" or "") return true;
        _modes ??= [.. Regex.Matches(Modes, @"\d+").Select(m => int.Parse(m.Value, CultureInfo.InvariantCulture))];
        return _modes.Contains(mode);
    }

    /// <summary>换算只有加减乘除，从左到右算：*-1、/10、-10。</summary>
    public double Apply(double value)
    {
        foreach (Match m in Regex.Matches(Convert, @"([*/+-])\s*(-?\d+(?:\.\d+)?)"))
        {
            double number = double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
            value = m.Groups[1].Value switch { "*" => value * number, "/" => value / number, "+" => value + number, _ => value - number };
        }
        return value;
    }

    public bool ConvertIsValid => Regex.IsMatch(Convert, @"^\s*([*/+-]\s*-?\d+(\.\d+)?\s*)*$") && !Regex.IsMatch(Convert, @"/\s*-?0+(\.0+)?\s*($|[*/+-])");
}

/// <summary>可以改的几张对照表。文件在就读文件里的，不在就用这里的默认值，写出去给用户改。</summary>
public static class Tables
{
    public const string Fields = "字段对照表.csv", Looks = "外观对照表.csv", Races = "怪物行为对照表.csv", Names = "同名清单.csv", Parameters = "参数对照表.csv";

    // 引擎字段里带 〔〕 的，不是照抄一个数，由程序按说明处理
    public const string Ignore = "〔不搬〕", Tell = "〔没搬，列出来〕", Look = "〔外观对照表〕", Behaviour = "〔怪物行为对照表〕", Requirement = "〔需要条件〕", Speed = "〔武器攻速〕", Source = "〔强度或神圣〕",
        Special = "〔特殊戒指〕", Stack = "〔持久或叠加〕", Shape = "〔用途〕", Time = "〔持续时间〕", Count = "〔触发编号〕", Cost = "〔耗蓝〕", Health = "〔装备体力〕", Mana = "〔装备魔法〕", NameColor = "〔名字颜色〕";

    public static readonly string[] Handled = [Ignore, Tell, Look, Behaviour, Requirement, Speed, Source, Special, Stack, Shape, Time, Count, Cost, Health, Mana, NameColor];

    private const string Formula = "两边伤害公式不一样，照抄会很强或者很弱，继续用引擎的";

    private static FieldRule R(string table, string modes, string from, string to, string convert = "", string note = "") => new(table, modes, from, to, convert, note);

    /// <summary>
    /// 默认对照。物品按分类分组，因为 GOM 的 AC、MAC 在不同分类里意思不一样（武器的 AC 是幸运，项链的 MAC2 可能是幸运，也可能是敏捷）。
    /// 同一个 GOM 字段，写在前面、分类对得上的那几行全部生效；〔不搬〕不再提醒，〔没搬，列出来〕会写进报告，原因就是说明那一列。
    /// </summary>
    public static List<FieldRule> DefaultFields()
    {
        const string potions = "0 1", weapons = "5 6 68 69", luckNecklace = "19", accuracy = "20 24", speedNecklace = "21", speedRing = "23";
        var list = new List<FieldRule>();
        foreach (var (mode, type, note) in new[]
        {
            ("0", "Potion", "药品"), ("1", "Potion", "食物"), ("2", "Nothing", "储存罐，引擎没有"), ("3", "Scroll", "卷轴"), ("4", "Book", "技能书"), ("5", "Weapon", "武器"), ("6", "Weapon", "武器"),
            ("10", "Armour", "男衣服"), ("11", "Armour", "女衣服"), ("15", "Helmet", "头盔"), ("16", "Hat", "斗笠"), ("19", "Necklace", "项链"), ("20", "Necklace", "项链"), ("21", "Necklace", "项链"),
            ("22", "Ring", "戒指"), ("23", "Ring", "戒指"), ("24", "Bracelet", "手镯"), ("25", "Amulet", "护身符和毒药"), ("26", "Bracelet", "手镯"), ("30", "Torch", "照明；Source 是 1 的当勋章（Medal），要在引擎里开扩展装备位"), ("31", "Nothing", "捆装物品；有触发编号的自动变成脚本物品"),
            ("40", "Meat", "肉"), ("41", "Quest", "任务物品"), ("42", "CraftingMaterial", "制作原料"), ("43", "Ore", "矿石"), ("48", "Shield", "盾牌"), ("51", "Amulet", "符"),
            ("52", "Boots", "鞋子"), ("62", "Boots", "鞋子"), ("53", "Stone", "宝石"), ("63", "Stone", "宝石"), ("54", "Belt", "腰带"), ("64", "Belt", "腰带"),
            ("66", "FashionArmour", "时装男衣"), ("67", "FashionArmour", "时装女衣"), ("68", "FashionWeapon", "时装武器"), ("69", "FashionWeapon", "时装武器"),
        }) list.Add(R("分类", mode, "StdMode", type, "", note));

        list.AddRange([
            R("物品", "*", "Name", Ignore, "", "名字照搬"), R("物品", "*", "Idx", Ignore, "", "编号接在引擎现有的后面"), R("物品", "*", "StdMode", Ignore, "", "看上面的分类"),
            R("物品", "*", "Looks", Look, "", "背包里的图"), R("物品", "*", "Shape", Shape, "", "衣服武器是穿上的样子，药和卷轴是用途，首饰是特殊功能"),
            R("物品", "*", "Weight", "Weight", "", "重量，最多 255"), R("物品", "*", "DuraMax", Stack, "", "OverLap 大于 0 时是能叠几个，其他是持久"), R("物品", "*", "OverLap", Ignore, "", "和 DuraMax 一起处理"),
            R("物品", "*", "Price", "Price", "", "价格"), R("物品", "*", "Need", Requirement, "", "需要等级、攻击、魔法、道术、职业"), R("物品", "*", "NeedLevel", Ignore, "", "和 Need 一起处理"),
            R("物品", "*", "Stock", Ignore, "", "GOM 的库存标记，引擎用不到"),
            R("物品", "*", "DC", "MinDC"), R("物品", "*", "DC2", "MaxDC"), R("物品", "*", "MC", "MinMC"), R("物品", "*", "MC2", "MaxMC"), R("物品", "*", "SC", "MinSC"), R("物品", "*", "SC2", "MaxSC"),
            R("物品", potions, "AC", "HP", "", "加血"), R("物品", potions, "MAC", "MP", "", "加蓝"), R("物品", potions, "AC2", "AttackSpeed", "", "加速度"), R("物品", potions, "MAC2", Time, "", "持续几秒；大于 0 的当作限时加属性的药"),
            R("物品", weapons, "AC", "Luck", "", "幸运"), R("物品", weapons, "AC2", "Accuracy", "", "准确"), R("物品", weapons, "MAC", "Luck", "*-1", "诅咒"), R("物品", weapons, "MAC2", Speed, "", "大于 10 的是加攻速，10 以内是减攻速"),
            R("物品", weapons, "Source", Source, "", "1 到 10 是强度，负数是神圣"), R("物品", "5 6 30 68 69", "AniCount", Special, "", "111 隐身、112 传送、113 麻痹、114 复活…"),
            R("物品", luckNecklace, "AC2", "MagicResist", "", "魔法躲避"), R("物品", luckNecklace, "MAC", "Luck", "*-1", "诅咒"), R("物品", luckNecklace, "MAC2", "Luck", "", "幸运"),
            R("物品", accuracy, "AC2", "Accuracy", "", "准确"), R("物品", accuracy, "MAC2", "Agility", "", "敏捷"),
            R("物品", speedNecklace, "AC", "AttackSpeed", "", "攻速加"), R("物品", speedNecklace, "MAC", "AttackSpeed", "*-1", "攻速减"), R("物品", speedNecklace, "AC2", "HealthRecovery", "", "体力恢复"), R("物品", speedNecklace, "MAC2", "SpellRecovery", "", "魔法恢复"),
            R("物品", speedRing, "AC", "AttackSpeed", "", "攻速加"), R("物品", speedRing, "MAC", "AttackSpeed", "*-1", "攻速减"), R("物品", speedRing, "AC2", "PoisonResist", "", "毒物躲避"), R("物品", speedRing, "MAC2", "PoisonRecovery", "", "中毒恢复"),
        ]);
        const string gear = "5 6 10 11 15 16 19 20 21 22 23 24 26 30 48 52 53 54 62 63 64 66 67 68 69";
        foreach (string field in new[] { "体力", "生命", "生命值", "HP" }) list.Add(R("物品", gear, field, Health, "", "装备加血上限，同值只算一次"));
        foreach (string field in new[] { "魔法", "魔法值", "MP" }) list.Add(R("物品", gear, field, Mana, "", "装备加蓝上限，同值只算一次，魔攻仍看 MC 和 MC2"));
        foreach (string field in new[] { "物品颜色", "名字颜色", "名称颜色", "物品名称颜色", "NameColor", "NameColour", "Color" })
            list.Add(R("物品", "*", field, NameColor, "", "1 到 255 为名字调色板编号，0 沿用默认，不改变品级"));
        // 其余的装备：AC、MAC 就是防御和魔防
        foreach (var (from, to, note) in new[] { ("AC", "MinAC", "防御下限"), ("AC2", "MaxAC", "防御上限"), ("MAC", "MinMAC", "魔防下限"), ("MAC2", "MaxMAC", "魔防上限") })
            list.Add(R("物品", "10 11 15 16 22 26 48 52 53 54 62 63 64 66 67", from, to, "", note));
        list.Add(R("物品", "30", "Source", Ignore, "", "1 是不会烧完，当勋章"));
        list.Add(R("物品", "30", "AC2", "MaxAC", "", "勋章的防御"));
        list.Add(R("物品", "30", "MAC2", "MaxMAC", "", "勋章的魔防"));
        list.Add(R("物品", "30", "AC", "MinAC", "", "勋章的防御"));
        list.Add(R("物品", "30", "MAC", "MinMAC", "", "勋章的魔防"));
        list.Add(R("物品", "2 31", "AniCount", Count, "", "双击触发脚本的编号，只有 31 类用得上"));

        list.AddRange([
            R("怪物", "*", "Name", Ignore, "", "名字照搬"), R("怪物", "*", "Idx", Ignore), R("怪物", "*", "SID", Ignore), R("怪物", "*", "RaceImg", Ignore, "", "攻击动作号，引擎的动作跟着外观走"),
            R("怪物", "*", "Race", Behaviour, "", "怪物的打法"), R("怪物", "*", "Appr", Look, "", "怪物的样子"),
            R("怪物", "*", "Lvl", "Level"), R("怪物", "*", "Undead", "Undead", "", "不死系"), R("怪物", "*", "CoolEye", "CoolEye", "", "看得见隐身的几率，最多 100"), R("怪物", "*", "Exp", "Experience"), R("怪物", "*", "HP", "HP"),
            R("怪物", "*", "AC", "MinAC", "", "没有 AC2 这一列时，上下限都用它"), R("怪物", "*", "AC2", "MaxAC"), R("怪物", "*", "MAC", "MinMAC", "", "没有 MAC2 这一列时，上下限都用它"), R("怪物", "*", "MAC2", "MaxMAC"),
            R("怪物", "*", "DC", "MinDC"), R("怪物", "*", "DCMAX", "MaxDC"), R("怪物", "*", "MC", "MinMC", "", "没有 MCMAX 这一列时，上下限都用它"), R("怪物", "*", "MCMAX", "MaxMC"), R("怪物", "*", "SC", "MinSC", "", "没有 SCMAX 这一列时，上下限都用它"), R("怪物", "*", "SCMAX", "MaxSC"),
            R("怪物", "*", "MP", Tell, "", "引擎的怪物没有蓝"), R("怪物", "*", "WalkStep", Tell, "-1", "引擎没有走几步歇一下的设置，会一直走"), R("怪物", "*", "WalkWait", Tell, "", "引擎没有走几步歇一下的设置，会一直走"),
            R("怪物", "*", "SPEED", "Agility", "", "敏捷"), R("怪物", "*", "HIT", "Accuracy", "", "准确"), R("怪物", "*", "WALK_SPD", "MoveSpeed", "", "走一步的毫秒"), R("怪物", "*", "ATTACK_SPD", "AttackSpeed", "", "打一下的毫秒"),
        ]);

        list.AddRange([
            R("技能", "*", "MagName", Ignore, "", "用来找引擎里的技能"), R("技能", "*", "MagID", Ignore), R("技能", "*", "EffectType", Ignore, "", "动作，引擎自带"), R("技能", "*", "Effect", Ignore, "", "动画，引擎自带"), R("技能", "*", "Job", Ignore, "", "职业跟着技能走"), R("技能", "*", "Descr", Ignore),
            R("技能", "*", "NeedL1", "Level1"), R("技能", "*", "NeedL2", "Level2"), R("技能", "*", "NeedL3", "Level3"), R("技能", "*", "L1Train", "Need1", "", "熟练度"), R("技能", "*", "L2Train", "Need2"), R("技能", "*", "L3Train", "Need3"),
            R("技能", "*", "Spell", Cost, "", "GOM 每级耗蓝 = Spell ÷ 4 ×（等级 + 1）+ DefSpell，换成引擎的基础 + 每级"), R("技能", "*", "DefSpell", Ignore, "", "和 Spell 一起处理"),
            R("技能", "*", "Power", Tell, "", Formula), R("技能", "*", "MaxPower", Tell, "", Formula), R("技能", "*", "DefPower", Tell, "", Formula), R("技能", "*", "DefMaxPower", Tell, "", Formula), R("技能", "*", "Delay", Tell, "", "两边冷却的算法不一样，继续用引擎的"),
        ]);
        return list;
    }

    // ---------- 读写 ----------

    public static void WriteFields(string path, IEnumerable<FieldRule> rules)
    {
        Csv.Write(path, ["表", "分类（StdMode，* 是全部）", "GOM 字段", "引擎字段", "换算", "说明"],
            rules.Select(r => new object[] { r.Table, r.Modes, r.From, r.To, r.Convert, r.Note }));
    }

    public static List<FieldRule> ReadFields(string path, Func<string, string, bool> knownTarget)
    {
        var rules = new List<FieldRule>();
        int line = 1;
        foreach (string[] row in Csv.Read(path))
        {
            line++;
            if (row.Length < 4 || row[2].Length == 0) continue;
            string to = Regex.Replace(row[3], @"（.*$", "").Trim();
            var rule = new FieldRule(row[0], row[1].Length == 0 ? "*" : row[1], row[2], to.Length == 0 ? Ignore : to, row.Length > 4 ? row[4] : "", row.Length > 5 ? row[5] : "");
            if (rule.Table is not ("物品" or "怪物" or "技能" or "分类")) throw new UserException($"{Fields} 第 {line} 行：第一列只能写 物品、怪物、技能、分类");
            if (!knownTarget(rule.Table, rule.To)) throw new UserException($"{Fields} 第 {line} 行：引擎没有“{rule.To}”这个字段");
            if (!rule.ConvertIsValid) throw new UserException($"{Fields} 第 {line} 行：换算看不懂“{rule.Convert}”，只能写加减乘除，比如 *-1、/10");
            rules.Add(rule);
        }
        if (rules.Count == 0) throw new UserException($"{Fields} 是空的，删掉它再运行一次，会重新生成");
        return rules;
    }
}

/// <summary>给用户看和改的表格。Excel 另存后会变成 GBK，读的时候自动分辨。</summary>
public static class Csv
{
    public static void Write(string path, string[] head, IEnumerable<object[]> rows)
    {
        var text = new StringBuilder(string.Join(',', head)).Append("\r\n");
        foreach (object[] row in rows) text.Append(string.Join(',', row.Select(Cell))).Append("\r\n");
        try { File.WriteAllText(path, text.ToString(), new UTF8Encoding(true)); }
        catch (IOException) { throw new UserException($"{Path.GetFileName(path)} 正被别的程序打开（多半是 Excel），关掉再来一次"); }
    }

    private static string Cell(object value)
    {
        string text = System.Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
        // = 开头的内容，不让 Excel 当公式算
        if (text.Length > 0 && value is string && "=+-@".Contains(text[0])) text = "'" + text;
        return text.IndexOfAny([',', '"', '\n', '\r']) < 0 ? text : $"\"{text.Replace("\"", "\"\"")}\"";
    }

    public static List<string[]> Read(string path)
    {
        try { return TextTable.Read(path).Rows.Select(r => r.Select(c => c.Trim().TrimStart('\'')).ToArray()).ToList(); }
        catch (IOException) { throw new UserException($"{Path.GetFileName(path)} 打不开，先把 Excel 关掉"); }
    }
}
