using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Server.MirDatabase;
using Server.MirEnvir;

namespace Server.MirObjects;

/// <summary>
/// 老 GOM 常用的显示变量，和取这些内容的命令（claude/gom-cmd3-values）。
/// #IF
///   CHECKSCRIPTPARAM 1,2,3                    点进来的按钮带的参数是不是这一组
///   CHECKRANDOMNO                             写在 [@@页面] 里：玩家输入的是不是 SETRANDOMNO 出的数，对不对都只能试一次
///   EQUAL 内容                                 后面什么都不写 = 内容是空的
/// #ACT
///   SETRANDOMNO                               出一个四位数，用 &lt;$RANDOMNO&gt; 显示
///   GETUSERNAME S10|10                        自己的名字
///   GETOPPOSITEHUMNAME 变量                    面对面那个人的名字，没有就是空的
///   GETUSERITEMNAME 位置 10                    身上装备的名字放进 S10
///   GETITEMNAMEBYMAKEINDEX 唯一编号 变量 0|1    1 = 取改过的名字
///   GETITEMFIELDVALUE 位置 字段 变量            身上装备的内容，位置 -1 = 放装备窗口里那件
///   GETDBMONSTERFIELDVALUE 怪物 字段 变量       GOM 的字段名 APPR RACE LVL HP MP …
///   GETRANDOMLINETEXT|GETRANDOMTEXT 文件 [变量] [行数]   随机一行，不写变量放进 S0；写了行数就取那一行，从 1 数
///   INCFILTLIST|INCFILELIST 位置,位置 变量 文件  身上有文件里写的装备，就把下一行的数加进变量
///   SETSTRINGBLANK 变量 长度 0|1               补空格，0 = 前面 1 = 后面，汉字算两个
///   CLEARDELAYGOTO 0                          清掉还没跳的 DELAYGOTO
/// </summary>
public partial class NPCSegment
{
    private sealed class UsedItem { public string Name; public ulong Id; }
    private static readonly ConditionalWeakTable<PlayerObject, UsedItem> UsedItems = new();
    private static readonly ConditionalWeakTable<PlayerObject, string> RandomNumbers = new();
    private sealed class Guess { public object Typed; public long Time; public bool Right; }
    private static readonly ConditionalWeakTable<PlayerObject, Guess> Guesses = new();
    private static readonly long StartedAt = ScriptLang.NowStamp;

    /// <summary>双击物品跑脚本之前记下来，&lt;$USEITEMNAME&gt; &lt;$USEITEMMAKEINDEX&gt; 用。</summary>
    internal static void RememberUsedItem(PlayerObject player, UserItem item) =>
        UsedItems.AddOrUpdate(player, new UsedItem { Name = item.Info.Name, Id = item.UniqueID });

    static partial void AddClassicGomValues(Dictionary<string, ClassicGomCommand> table)
    {
        table["CHECKSCRIPTPARAM"] = new("CHECKSCRIPTPARAM 1,2,3", a => a.Count == 0 ? "少写了参数" : null, FreeText: true,
            Check: call =>
            {
                string[] expected = call.TextFrom(0).Split(',').Select(word => word.Trim().Trim('"')).ToArray();
                return expected.SequenceEqual(NPCScript.CurrentFlowArguments(call.Player), StringComparer.OrdinalIgnoreCase);
            });

        table["EQUAL"] = new("EQUAL 内容（后面不写 = 是空的）", a => a.Count == 1 ? null : ClassicGomPassOn, World: true, FreeText: true,
            Check: call =>
            {
                string text = call.Text(0).Trim();
                var unread = GomStrWrap.Match(text);
                return text.Length == 0 || unread.Success && ClassicGomTempVar.IsMatch(unread.Groups[1].Value); // 没写过的临时变量会原样留着
            });

        table["SETRANDOMNO"] = new("SETRANDOMNO", a => ClassicGomCount(a, 0, 0),
            Act: call => RandomNumbers.AddOrUpdate(call.Player, Envir.Random.Next(1000, 10000).ToString(CultureInfo.InvariantCulture)));

        table["CHECKRANDOMNO"] = new("CHECKRANDOMNO（写在 [@@页面] 里）", a => ClassicGomCount(a, 0, 0),
            Check: call =>
            {
                call.Player.NPCData.TryGetValue("NPCInputStr", out object typed);
                // 同一页里写了两段判断，问的是同一次输入，给同样的答案。
                if (typed != null && Guesses.TryGetValue(call.Player, out var last) && last.Time == Envir.Time && ReferenceEquals(last.Typed, typed)) return last.Right;
                bool right = RandomNumbers.TryGetValue(call.Player, out string number) && typed is string text && text.Trim() == number;
                RandomNumbers.Remove(call.Player); // 猜一次就作废，不能一直试
                Guesses.AddOrUpdate(call.Player, new Guess { Typed = typed, Time = Envir.Time, Right = right });
                return right;
            });

        table["GETUSERNAME"] = new("GETUSERNAME S10", a => ClassicGomFirstError(ClassicGomCount(a, 1, 1), ClassicGomTextTargetAt(a, 0)),
            Act: call => SetClassicGomText(call, call.Name(0), call.Player.Name));

        table["GETOPPOSITEHUMNAME"] = new("GETOPPOSITEHUMNAME S0", a => ClassicGomFirstError(ClassicGomCount(a, 1, 1), ClassicGomTextTargetAt(a, 0)),
            Act: call =>
            {
                var player = call.Player;
                var front = player.CurrentMap?.ValidPoint(player.Front) == true ? player.CurrentMap.GetCell(player.Front).Objects : null;
                var opposite = front?.OfType<PlayerObject>().FirstOrDefault(other => !other.Dead && Functions.ReverseDirection(other.Direction) == player.Direction);
                SetClassicGomText(call, call.Name(0), opposite?.Name ?? string.Empty);
            });

        table["GETUSERITEMNAME"] = new("GETUSERITEMNAME 位置 S10",
            a => a.Count == 2 && int.TryParse(a[1], NumberStyles.None, CultureInfo.InvariantCulture, out _)
                ? ClassicGomFirstError(ClassicGomNumberAt(a, 0, 0, 16, "位置"), ClassicGomTextTargetAt(a, 1)) : ClassicGomPassOn,
            Act: call =>
            {
                if (call.Number(0, 0, 16, "位置", out _)) SetClassicGomText(call, call.Name(1), ClassicGomWorn(call.Player, call.Text(0))?.Info.Name ?? string.Empty);
            });

        table["GETITEMNAMEBYMAKEINDEX"] = new("GETITEMNAMEBYMAKEINDEX 唯一编号 S2 [0|1]",
            a => a.Count == 3 ? ClassicGomFirstError(ClassicGomTargetAt(a, 1), ClassicGomNumberAt(a, 2, 0, 1, "第三个参数")) : ClassicGomPassOn,
            Act: call =>
            {
                if (!call.Number(2, 0, 1, "第三个参数", out long renamed)) return;
                var item = ulong.TryParse(call.Text(0), NumberStyles.None, CultureInfo.InvariantCulture, out ulong id) && id > 0 ? call.Player.GomFindItemById(id) : null;
                call.Set(call.Name(1), item == null ? string.Empty : renamed == 1 ? item.FriendlyName : item.Info.Name);
            });

        table["GETITEMFIELDVALUE"] = new("GETITEMFIELDVALUE 位置 字段 N1",
            a => ClassicGomFirstError(ClassicGomCount(a, 3, 3), ClassicGomNumberAt(a, 0, -1, 16, "位置"),
                a.Count > 1 && !a[1].Contains("<$") && !ClassicGomItemFields.ContainsKey(a[1].Trim('"')) ? ClassicGomNoField(a[1]) : null, ClassicGomTargetAt(a, 2)),
            Act: call =>
            {
                if (!call.Number(0, -1, 16, "位置", out long slot)) return;
                string field = call.Text(1);
                if (!ClassicGomItemFields.TryGetValue(field, out var read))
                {
                    call.Fail(ClassicGomNoField(field));
                    return;
                }
                var item = slot < 0 ? ItemBoxSystem.GetItem(call.Player, "-1", out _) : ClassicGomWorn(call.Player, call.Text(0));
                call.Set(call.Name(2), item == null ? ClassicGomTextFields.Contains(field) ? string.Empty : "0" : read(item));
            });

        table["GETDBMONSTERFIELDVALUE"] = new("GETDBMONSTERFIELDVALUE 怪物名 HP N1",
            a =>
            {
                if (a.Count != 3) return ClassicGomPassOn;
                string wrong = ClassicGomTargetAt(a, 2);
                // 引擎原来就有的字段交给原来的命令，它不收 N0 这种临时变量，那时才在这里读。
                return ClassicGomMonsterFields.ContainsKey(a[1].Trim('"')) ? wrong : wrong == null && !ScriptVars.TryParseVar(a[2], out _) && IsGomMonsterField(a[1]) ? null : ClassicGomPassOn;
            }, World: true,
            Act: call =>
            {
                var info = Envir.GetMonsterInfo(call.Text(0)) ?? FindGomMonsterInfo(call.Text(0));
                if (info == null) call.Stop();
                else if (ClassicGomMonsterFields.TryGetValue(call.Text(1), out var read)) call.Set(call.Name(2), read(info));
                else call.Set(call.Name(2), Convert.ToString(ReadGomMonsterField(info, call.Text(1)), CultureInfo.InvariantCulture));
            });

        table["GETRANDOMLINETEXT"] = table["GETRANDOMTEXT"] = new("GETRANDOMLINETEXT 文件 [S0] [行数]",
            a =>
            {
                if (a.Count > 0 && a[^1].Equals("OLDMODE", StringComparison.OrdinalIgnoreCase)) a.RemoveAt(a.Count - 1);
                return ClassicGomFirstError(ClassicGomCount(a, 1, 3), a.Count > 1 ? ClassicGomTargetAt(a, 1) : null, a.Count > 2 ? ClassicGomNumberAt(a, 2, 0, 1_000_000, "行数") : null);
            }, World: true,
            Act: call =>
            {
                long row = 0;
                if (call.Count > 2 && !call.Number(2, 0, 1_000_000, "行数", out row)) return;
                if (ClassicGomLines(call, 0) is not { } lines) return;
                string[] texts = lines.Where(line => !string.IsNullOrWhiteSpace(line) && !line.TrimStart().StartsWith(';')).ToArray();
                SetClassicGomText(call, call.Count > 1 ? call.Name(1) : "0", texts.Length == 0 || row > texts.Length ? string.Empty : texts[row == 0 ? Envir.Random.Next(texts.Length) : row - 1].Trim());
            });

        // 引擎原来就有 GETRANDOMTEXT 文件 A1，文件从 NPCs 目录算。路径不是 ..\ 开头的照旧。
        var randomLine = table["GETRANDOMTEXT"];
        table["GETRANDOMTEXT"] = randomLine with { Parse = a => a.Count == 2 && !a[0].Trim('"').StartsWith("..", StringComparison.Ordinal) && ClassicGomTempVar.IsMatch(a[1]) ? ClassicGomPassOn : randomLine.Parse(a) };

        table["INCFILTLIST"] = table["INCFILELIST"] = new("INCFILTLIST 0,1,2 N1 文件", a => ClassicGomFirstError(ClassicGomCount(a, 3, 3),
                a.Count > 0 && !a[0].Contains("<$") && a[0].Split(',').Any(word => !int.TryParse(word, out int slot) || slot is < 0 or > 47) ? "位置要写 0 到 47，用逗号隔开" : null,
                ClassicGomTargetAt(a, 1)),
            Act: call =>
            {
                if (ClassicGomLines(call, 2) is not { } lines) return;
                // 引擎只有 0 到 16 号位置，GOM 后面的首饰盒、时装格子没有，算没穿。
                var worn = call.Text(0).Split(',').Where(word => int.TryParse(word, out _)).Distinct().Select(word => ClassicGomWorn(call.Player, word)).Where(item => item != null).ToList();
                string[] texts = lines.Select(line => line.Trim()).Where(line => line.Length > 0 && !line.StartsWith(';')).ToArray();
                if (!ClassicGomRead(call, call.Name(1), out long sum)) { call.Stop(); return; }
                for (int i = 0; i + 1 < texts.Length; i += 2)
                {
                    if (!long.TryParse(texts[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out long value) || Math.Abs(value) > int.MaxValue)
                    {
                        call.Fail($"文件里「{texts[i]}」下面一行要写数字，现在是「{texts[i + 1]}」");
                        return;
                    }
                    int hits = worn.Count(item => item.Info.Name.Equals(texts[i], StringComparison.OrdinalIgnoreCase) || item.Info.FriendlyName.Equals(texts[i], StringComparison.OrdinalIgnoreCase));
                    sum += hits * value;
                }
                call.Set(call.Name(1), sum);
            });

        table["SETSTRINGBLANK"] = new("SETSTRINGBLANK S10 20 0|1",
            a => ClassicGomFirstError(ClassicGomCount(a, 3, 3), ClassicGomTargetAt(a, 0), ClassicGomNumberAt(a, 1, 1, 200, "长度"), ClassicGomNumberAt(a, 2, 0, 1, "第三个参数")),
            Act: call =>
            {
                if (!call.Number(1, 1, 200, "长度", out long width) || !call.Number(2, 0, 1, "第三个参数", out long after)) return;
                string text = ScriptVars.TryParseVar(call.Name(0), out var lasting) ? ScriptVars.GetString(call.Player, lasting)
                    : call.Player.NPCVar.Find(pair => pair.Key.Equals(call.Name(0), StringComparison.OrdinalIgnoreCase)).Value ?? string.Empty;
                string blank = new(' ', (int)Math.Max(0, width - text.Sum(letter => letter > 0xFF ? 2 : 1)));
                call.Set(call.Name(0), after == 1 ? text + blank : blank + text);
            });

        table["CLEARDELAYGOTO"] = new("CLEARDELAYGOTO 0",
            a => a.Count == 0 || a[0] != "0" ? ClassicGomPassOn : a.Count == 1 || a.Count == 2 && a[1] == "0" ? null : "引擎的 DELAYGOTO 不分组，不能只清一组",
            Act: call => call.Segment.RunNoticeAction(call.Player, ["CLEARDELAYGOTO"]));
    }

    #region 取内容

    /// <summary>收文字的变量，GOM 可以只写编号：10 就是 S10。</summary>
    private static string ClassicGomTextTargetAt(List<string> args, int index) =>
        index < args.Count && int.TryParse(args[index], NumberStyles.None, CultureInfo.InvariantCulture, out int number) && number <= 999 ? null : ClassicGomTargetAt(args, index);

    private static void SetClassicGomText(ClassicGomCall call, string name, string value)
    {
        if (!int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out int index))
        {
            call.Set(name, value);
            return;
        }
        // 导入工具把 S10 换成了 T5010，这里只有编号它换不了，所以两边都写。
        if (index <= 9) call.Set("S" + index, value);
        call.Set("T" + (5000 + index), value);
    }

    private static UserItem ClassicGomWorn(PlayerObject player, string position)
    {
        int slot = GomSlot(player, position);
        return slot < 0 ? null : player.Info.Equipment[slot];
    }

    private static List<string> ClassicGomLines(ClassicGomCall call, int index)
    {
        if (GomTextFiles.TryResolve(call.Text(index), out string path, out string error) && GomTextFiles.PeekLines(path, out error) is { } lines) return lines.ToList();
        call.Fail(error);
        return null;
    }

    private static string ClassicGomDigits(long value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>GOM 的物品类型号。装备的和穿戴判断用同一张表。</summary>
    private static int ClassicGomStdMode(ItemInfo info) => ScriptTriggers.EtWearStdMode(info) is >= 0 and var worn ? worn : info.Type switch
    {
        ItemType.Potion => 0,
        ItemType.Scroll => 3,
        ItemType.Book => 4,
        ItemType.Script => 31,
        ItemType.Meat => 40,
        ItemType.CraftingMaterial => 42,
        ItemType.Ore => 43,
        _ => 41,
    };

    private static readonly HashSet<string> ClassicGomTextFields = new(["NAME", "NAME_G"], StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, Func<UserItem, string>> ClassicGomItemFields = new(StringComparer.OrdinalIgnoreCase)
    {
        ["MAKEINDEX"] = item => item.UniqueID.ToString(CultureInfo.InvariantCulture),
        ["NAME"] = item => item.Info.Name,
        ["NAME_G"] = item => item.FriendlyName,
        ["DURA"] = item => ClassicGomDigits(item.CurrentDura),
        ["DURAMAX"] = item => ClassicGomDigits(item.MaxDura),
        ["UPGRADECOUNT"] = item => ClassicGomDigits(ItemInstanceStore.UpgradeCount(item)),
        ["IDX"] = item => ClassicGomDigits(item.Info.Index),
        ["STDMODE"] = item => ClassicGomDigits(ClassicGomStdMode(item.Info)),
        ["SHAPE"] = item => ClassicGomDigits(item.Info.Shape),
        ["WEIGHT"] = item => ClassicGomDigits(item.Info.Weight),
        ["ANICOUNT"] = item => ClassicGomDigits(item.Info.Effect),
        ["LOOKS"] = item => ClassicGomDigits(item.Info.Image),
        ["PRICE"] = item => ClassicGomDigits(item.Info.Price),
        ["NEED"] = item => ClassicGomDigits((long)item.Info.RequiredType),
        ["NEEDLEVEL"] = item => ClassicGomDigits(item.Info.RequiredAmount),
        ["AC"] = item => ClassicGomDigits(item.Info.Stats[Stat.MinAC]),
        ["AC2"] = item => ClassicGomDigits(item.Info.Stats[Stat.MaxAC]),
        ["MAC"] = item => ClassicGomDigits(item.Info.Stats[Stat.MinMAC]),
        ["MAC2"] = item => ClassicGomDigits(item.Info.Stats[Stat.MaxMAC]),
        ["DC"] = item => ClassicGomDigits(item.Info.Stats[Stat.MinDC]),
        ["DC2"] = item => ClassicGomDigits(item.Info.Stats[Stat.MaxDC]),
        ["MC"] = item => ClassicGomDigits(item.Info.Stats[Stat.MinMC]),
        ["MC2"] = item => ClassicGomDigits(item.Info.Stats[Stat.MaxMC]),
        ["SC"] = item => ClassicGomDigits(item.Info.Stats[Stat.MinSC]),
        ["SC2"] = item => ClassicGomDigits(item.Info.Stats[Stat.MaxSC]),
        ["HP"] = item => ClassicGomDigits(item.Info.Stats[Stat.HP]),
        ["MP"] = item => ClassicGomDigits(item.Info.Stats[Stat.MP]),
    };

    private static string ClassicGomNoField(string field) => $"不认识字段「{field}」，能写 {string.Join(' ', ClassicGomItemFields.Keys)}";

    private static bool IsGomMonsterField(string field) =>
        TryGomItemStat(field, out _) || field.Trim('"').ToUpperInvariant() is "NAME" or "DISPLAYNAME" or "INDEX" or "LEVEL" or "EXPERIENCE" or "EXP" or "AI" or "VIEWRANGE" or "ATTACKSPEED" or "MOVESPEED" or "ISBOSS";

    private static readonly Dictionary<string, Func<MonsterInfo, string>> ClassicGomMonsterFields = new(StringComparer.OrdinalIgnoreCase)
    {
        ["APPR"] = info => ClassicGomDigits((long)info.Image),
        ["RACE"] = info => ClassicGomDigits(info.AI),
        ["LVL"] = info => ClassicGomDigits(info.Level),
        ["UNDEAD"] = info => info.Undead ? "1" : "0",
        ["COOLEYE"] = info => ClassicGomDigits(info.CoolEye),
        ["AC"] = info => ClassicGomDigits(info.Stats[Stat.MaxAC]),
        ["MAC"] = info => ClassicGomDigits(info.Stats[Stat.MaxMAC]),
        ["DC"] = info => ClassicGomDigits(info.Stats[Stat.MinDC]),
        ["DCMAX"] = info => ClassicGomDigits(info.Stats[Stat.MaxDC]),
        ["MC"] = info => ClassicGomDigits(info.Stats[Stat.MaxMC]),
        ["SC"] = info => ClassicGomDigits(info.Stats[Stat.MaxSC]),
        ["SPEED"] = info => ClassicGomDigits(info.Stats[Stat.Agility]),
        ["HIT"] = info => ClassicGomDigits(info.Stats[Stat.Accuracy]),
        ["WALK_SPD"] = info => ClassicGomDigits(info.MoveSpeed),
        ["ATTACK_SPD"] = info => ClassicGomDigits(info.AttackSpeed),
    };

    #endregion

    #region 显示变量

    /// <summary>&lt;$CONST(N0)&gt; 就是 N0 这两个字，不当变量读。</summary>
    private static readonly Regex ClassicGomConst = new(@"<\$CONST\(([^()<>]*)\)>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static string ReplaceClassicGomConst(string text) =>
        text.Contains("<$CONST(", StringComparison.OrdinalIgnoreCase) ? ClassicGomConst.Replace(text, "$1") : text;

    /// <summary>不用知道是谁的变量，机器人、怪物页里也有内容。</summary>
    private static readonly HashSet<string> ClassicGomWorldTokens = new(["HOUR", "SECOND", "TIME", "DATETIME", "STATSERVERTIME", "TIMEUNIX", "TIMEUNIXS",
        "REALLYCOUNT", "DUMMYCOUNT", "OFFLINECOUNT"], StringComparer.OrdinalIgnoreCase);

    static partial void AddClassicGomValueTokens(Dictionary<string, Func<PlayerObject, int, string>> table)
    {
        void Number(string name, Func<PlayerObject, long> read) => table[name] = (player, _) => ClassicGomDigits(read(player));
        void Text(string name, Func<PlayerObject, string> read) => table[name] = (player, _) => read(player) ?? string.Empty;

        // 人物
        Number("HIT", player => player.Stats[Stat.Accuracy]);
        Number("SPD", player => player.Stats[Stat.Agility]);
        Number("HITSPD", player => player.Stats[Stat.AttackSpeed]);
        Number("DIR", player => (byte)player.Direction);
        Number("REBORN", player => player.RebirthLevel);
        Number("SUCKDAMAGE", player => BonusPoints.Used(player, BonusPoints.Slots));
        table["RANDOMNO"] = (player, _) => RandomNumbers.TryGetValue(player, out string number) ? number : string.Empty;
        table["GETEXP"] = (player, _) => ScriptTriggers.TryGetInterceptArgs(player, out var args) && args.TryGetValue("GETEXP", out string exp) ? exp : "0";
        Text("USERALLNAME", player => player.Name);
        Text("DEARNAME", player => player.Info.Married == 0 ? null : Envir.GetCharacterInfo(player.Info.Married)?.Name);
        Text("STNAME", player => player.Info.Mentor == 0 ? null : Envir.GetCharacterInfo(player.Info.Mentor)?.Name);
        Number("BAGCOUNT", player => player.Info.Inventory.Count(item => item != null));
        Number("BAGMAXCOUNT", player => player.Info.Inventory.Length);
        Number("REVIVALTIME", _ => 300);
        Number("REVIVALTIMEEX", player => Math.Max(0, (player.LastRevivalTime - Envir.Time + 999) / 1000));
        Number("RECALLREMAININGTIME", player => player.ActionList.Where(action => !action.FlaggedToRemove && action.Type == DelayedType.NPC && action.Params.Length > 4 && action.Params[3] is Map)
            .Select(action => (action.Time - Envir.Time + 999) / 1000).Where(left => left > 0).DefaultIfEmpty().Min());
        table["TEAM"] = (player, index) =>
        {
            var team = player.GroupMembers;
            return team == null || index >= team.Count ? string.Empty : team[index].Name;
        };

        // 地图
        Text("MAPTITLE", player => player.CurrentMap?.Info?.Title);
        Text("MAPNAME", player => player.CurrentMap?.Info?.Title);
        Number("MAPWIDTH", player => player.CurrentMap?.Width ?? 0);
        Number("MAPHEIGHT", player => player.CurrentMap?.Height ?? 0);

        // 时间
        Text("HOUR", _ => ScriptLang.LocalNow.ToString("%H", CultureInfo.InvariantCulture));
        Text("SECOND", _ => ScriptLang.LocalNow.ToString("%s", CultureInfo.InvariantCulture));
        Text("TIME", _ => ScriptLang.LocalNow.ToString("HH:mm:ss", CultureInfo.InvariantCulture));
        Text("DATETIME", _ => ScriptLang.LocalNow.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
        Text("STATSERVERTIME", _ => ScriptLang.StampToLocal(StartedAt).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
        table["TIMEUNIX"] = (_, digits) =>
        {
            long stamp = new DateTimeOffset(ScriptLang.UtcNow).ToUnixTimeMilliseconds();
            return digits switch { 0 => ClassicGomDigits(stamp), 9 => ClassicGomDigits(stamp % 1_000_000_000), _ => null };
        };
        Number("TIMEUNIXS", _ => ScriptLang.NowStamp);

        // 在线人数。引擎没有假人和离线挂机。
        Number("REALLYCOUNT", _ => Envir.PlayerCount);
        Number("DUMMYCOUNT", _ => 0);
        Number("OFFLINECOUNT", _ => 0);

        // 杀怪
        Text("MONKILLER", player => GomScriptValues.ReplaceTokens(player, "<$KILLER>"));
        Text("KILLMONDBNAME", player => ScriptTriggers.TryGetArg(player, "MONCODE", out string code) ? code : player.GomLastKilledMonster?.Name);
        Number("KILLMONNAME_MAXHP", player => player.GomLastKilledMonster?.Stats[Stat.HP] ?? 0);

        // 身上的装备。G_ 开头是改过的名字。
        foreach (var (name, position) in new[] { ("DRESS", 0), ("WEAPON", 1), ("RIGHTHAND", 2), ("NECKLACE", 3), ("HELMET", 4), ("ARMRING_R", 5), ("ARMRING_L", 6), ("RING_R", 7), ("RING_L", 8),
            ("BUJUK", 9), ("BELT", 10), ("BOOTS", 11), ("CHARM", 12), ("HAT", 13), ("DRUM", 14), ("HORSE", 15), ("SHIELD", 16) })
        {
            string slot = ClassicGomDigits(position);
            if (position >= 13) Text(name, player => ClassicGomWorn(player, slot)?.Info.FriendlyName); // 前面那些引擎本来就有
            Text("G_" + name, player => ClassicGomWorn(player, slot)?.FriendlyName);
        }
        table["USEITEM"] = (player, position) => position > 16 ? "0" : ClassicGomWorn(player, ClassicGomDigits(position))?.UniqueID.ToString(CultureInfo.InvariantCulture) ?? "0";
        table["UPGRADECOUNT"] = (player, position) => ClassicGomDigits(position == 0
            ? player.Info.Equipment.Where((item, slot) => item != null && !BagSlotTable.IsBagIndex(slot)).Sum(item => (long)ItemInstanceStore.UpgradeCount(item))
            : ItemInstanceStore.UpgradeCount(position is > 10 and <= 20 ? ClassicGomWorn(player, ClassicGomStarPositions[position - 11]) : ClassicGomWorn(player, ClassicGomDigits(position))));

        // 触发里的“当前物品”和刚用掉的物品
        Text("USEITEMNAME", player => UsedItems.TryGetValue(player, out var used) ? used.Name : null);
        table["USEITEMMAKEINDEX"] = (player, _) => UsedItems.TryGetValue(player, out var used) ? used.Id.ToString(CultureInfo.InvariantCulture) : "0";
        Text("EXPIREDITEMNAME", player => ScriptTriggers.TryGetArg(player, "ITEMNAME", out string name) ? name : null);
        Text("CURRITEMCOUNT", player => ScriptTriggers.TryGetArg(player, "ITEMCOUNT", out string count) ? count : "0");
        Text("CURRTAKETEMPOS", player => ScriptTriggers.CurrentWearPosition(player));
        foreach (string prefix in new[] { "CURRTEM", "CURITEM" })
        {
            Text("G_" + prefix + "NAME", player => ClassicGomEventItem(player) is var (item, info) ? item?.FriendlyName ?? info.FriendlyName : null);
            Number(prefix + "INDEX", player => ClassicGomEventItem(player)?.Info.Index ?? 0);
            Number(prefix + "STDMODE", player => ClassicGomEventItem(player)?.Info is { } info ? ClassicGomStdMode(info) : 0);
            Number(prefix + "SHAPE", player => ClassicGomEventItem(player)?.Info.Shape ?? 0);
            Number(prefix + "ANICOUNT", player => ClassicGomEventItem(player)?.Info.Effect ?? 0);
            Number(prefix + "LOOKS", player => ClassicGomEventItem(player)?.Info.Image ?? 0);
            Number(prefix + "DURAMAX", player => ClassicGomEventItem(player) is var (item, info) ? item?.MaxDura ?? info.Durability : 0);
        }
    }

    /// <summary>&lt;$UPGRADECOUNT11&gt; 起的另一套编号：武器 盔甲 头盔 项链 左手镯 右手镯 左戒指 右戒指 腰带 靴子。</summary>
    private static readonly string[] ClassicGomStarPositions = ["1", "0", "4", "3", "6", "5", "8", "7", "10", "11"];

    /// <summary>触发页面说的那件物品。已经不在身上的（扔了、掉了）只有物品资料。</summary>
    private static (UserItem Item, ItemInfo Info)? ClassicGomEventItem(PlayerObject player)
    {
        if (ScriptTriggers.TryGetArg(player, "CURITEMMAKEINDEX", out string text) && ulong.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out ulong id) &&
            player.GomFindItemById(id) is { } item) return (item, item.Info);
        if (!ScriptTriggers.TryGetArg(player, "ITEMCODE", out string name) && !ScriptTriggers.TryGetArg(player, "CURITEMNAME", out name)) return null;
        return Envir.GetItemInfo(name) is { } info ? (null, info) : null;
    }

    #endregion
}
