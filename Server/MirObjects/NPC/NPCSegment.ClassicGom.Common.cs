using System.Globalization;
using System.Text.RegularExpressions;
using Server.MirEnvir;
using S = ServerPackets;

namespace Server.MirObjects;

/// <summary>
/// 老 GOM 还缺的常用命令（claude/gom-cmd5-small）。
/// #IF
///   CHECKSTATEVALUE 11               身上有没有这种状态（老 GOM 的编号）
///   CHECKWARGUILD、CHECKALLYGUILD     不写行会 = 当前对象的行会
///   CHECKREVIVAL [变量]               现在死了能不能复活，变量收还要等几秒
///   M.CHECKHPPER > 30 [0|1|2]         当前怪物剩下的血
/// #ACT
///   GETSTATEVALUE 11 N1              这种状态还剩几秒
///   M.ADDHPPER +|-|= 数 [0|1|2]       给当前怪物加血、扣血
///   INC、DEC N1 [数]                 临时变量加减，不写数是 1
///   ALLOWDROP 0|1                    写在爆率“物品|@页面”指的那一页里：这件掉不掉
///   RANDOMTEXT NEWRANDOM*甲|乙* | S1   RANDOMSPLIT 甲#2|乙#1 0 S1 [2 S2]
///   PLAYMUSIC、PLAY 文件 [次数] [0|1|2|4]   ENABLESENDSAY   CHANGEPERMISSION 0
/// 命令前面加 P. 是对面那个人，加 S1. 是变量 S1 里写着名字的那个人：P.CHECKLEVELEX > 30、S1.GAMEGOLD + 10
/// </summary>
public partial class NPCSegment
{
    static partial void AddClassicGomCommon(Dictionary<string, ClassicGomCommand> table)
    {
        table[ClassicGomRouted] = new(ClassicGomRouted, _ => ClassicGomPassOn, RunClassicGomRoutedCheck, RunClassicGomRoutedAct);
        table[ClassicGomReached] = new(ClassicGomReached, _ => ClassicGomPassOn, Act: _ => _classicGomReached = true);

        // INC N1 1、DEC N1：临时变量原来只有 MOV 认，这两条整行没用。
        foreach (string name in new[] { "INC", "DEC" })
        {
            var wrapped = table[name];
            table[name] = wrapped with { Parse = a => a.Count > 0 && ClassicGomTempVar.IsMatch(a[0]) && !ScriptVars.TryParseVar(a[0], out _) ? ClassicGomCount(a, 1, 64) : wrapped.Parse(a) };
        }

        // 引擎的写法是 LEVEL > 40；这个主要给 P.CHECKLEVELEX 用。
        table["CHECKLEVELEX"] = new("CHECKLEVELEX > 40", a => ClassicGomFirstError(ClassicGomCompareAt(a, 0), ClassicGomCount(a, 2, 2), ClassicGomNumberAt(a, 1, 0, ushort.MaxValue, "等级")),
            Check: call => call.Number(1, 0, ushort.MaxValue, "等级", out long level) && call.Compare(0, call.Player.Level, level));

        table["CHECKSTATEVALUE"] = new("CHECKSTATEVALUE 11", a => a.Count == 1 ? ClassicGomStateAt(a) : ClassicGomPassOn,
            Check: call => ClassicGomStateLeft(call.Player, int.Parse(call.Name(0), CultureInfo.InvariantCulture)) > 0);
        table["GETSTATEVALUE"] = new("GETSTATEVALUE 11 N1", a => a.Count == 2 && int.TryParse(a[0], out _) ? ClassicGomFirstError(ClassicGomStateAt(a), ClassicGomTargetAt(a, 1)) : ClassicGomPassOn,
            Act: call => call.Set(call.Name(1), ClassicGomStateLeft(call.Player, int.Parse(call.Name(0), CultureInfo.InvariantCulture))));

        foreach (bool war in new[] { true, false })
            table[war ? "CHECKWARGUILD" : "CHECKALLYGUILD"] = new(war ? "CHECKWARGUILD" : "CHECKALLYGUILD", a => a.Count == 0 ? null : ClassicGomPassOn, Check: call =>
                call.Player.MyGuild is { } mine && (ScriptTriggers.CurrentTarget(call.Player) as PlayerObject)?.MyGuild is { } other && mine != other &&
                (war ? mine.IsEnemy(other) : mine.AllyGuilds.Contains(other)));

        table["CHECKREVIVAL"] = new("CHECKREVIVAL N1", a => ClassicGomFirstError(ClassicGomCount(a, 0, 1), a.Count > 0 ? ClassicGomTargetAt(a, 0) : null), Check: call =>
        {
            bool worn = call.Player.SpecialMode.HasFlag(SpecialItemMode.Revival);
            long left = Math.Max(0, (call.Player.LastRevivalTime - Envir.Time + 999) / 1000);
            if (call.Count > 0) call.Set(call.Name(0), worn ? left : int.MaxValue); // 没戴复活装备，老 GOM 给一个很大的数
            return worn && left == 0;
        });

        table["M.CHECKHPPER"] = new("M.CHECKHPPER > 30", a => ClassicGomFirstError(ClassicGomCompareAt(a, 0), ClassicGomCount(a, 2, 3), ClassicGomNumberAt(a, 1, 0, 10_000, "比例"), a.Count > 2 ? ClassicGomNumberAt(a, 2, 0, 2, "进制") : null), Check: call =>
            ClassicGomMonster(call) is { } monster && call.Number(1, 0, 10_000, "比例", out long part) && ClassicGomOption(call, 2, 2, "进制", out int scale) &&
            call.Compare(0, monster.HP * ClassicGomScale(scale), part * Math.Max(1, monster.Stats[Stat.HP])));
        table["M.ADDHPPER"] = new("M.ADDHPPER + 10", a => ClassicGomFirstError(ClassicGomCount(a, 2, 3), a.Count == 0 || a[0] is "+" or "-" or "=" ? null : $"「{a[0]}」不对，要写 + - 或 =",
            ClassicGomNumberAt(a, 1, 0, 10_000, "比例"), a.Count > 2 ? ClassicGomNumberAt(a, 2, 0, 2, "进制") : null), Act: call =>
        {
            if (!call.Number(1, 0, 10_000, "比例", out long part) || !ClassicGomOption(call, 2, 2, "进制", out int scale) || ClassicGomMonster(call) is not { } monster) return;
            // 不借 M.HUMANHP：那条一次最多认 100 万，血厚的首领会没反应。
            long amount = Math.Min(int.MaxValue, (long)monster.Stats[Stat.HP] * part / ClassicGomScale(scale));
            long change = call.Text(0) switch { "+" => amount, "-" => -amount, _ => amount - monster.HP };
            change = Math.Clamp(change, -monster.HP, Math.Max(0, (long)monster.Stats[Stat.HP] - monster.HP));
            if (!monster.Dead && change != 0) new ScriptHealthTicks(monster, (int)change, 1, 500, -1, 0).Apply();
        });

        table["M.MAKEPOSION"] = new("M.MAKEPOSION 5 秒数",
            a => ClassicGomFirstError(ClassicGomCount(a, 2, 2),
                a.Count > 0 && a[0] != "5" ? "当前只支持怪物麻痹（类型 5）" : null,
                ClassicGomNumberAt(a, 1, 1, 300, "秒数")),
            Act: call =>
            {
                if (!call.Number(1, 1, 300, "秒数", out long seconds)) return;
                var player = call.Player;
                if (ScriptTriggers.CurrentTarget(player, chosen: false) is not MonsterObject { Dead: false, Master: null } monster ||
                    player.CurrentMap != monster.CurrentMap || !monster.IsAttackTarget(player))
                {
                    call.Fail("没有可麻痹的当前受击怪物");
                    return;
                }
                monster.ApplyPoison(new Poison
                {
                    Owner = player,
                    PType = PoisonType.Paralysis,
                    Duration = seconds,
                    TickTime = Envir.Time + 1000,
                    TickSpeed = 1000
                }, player);
            });

        table["ALLOWDROP"] = new("ALLOWDROP 1", a => ClassicGomFirstError(ClassicGomCount(a, 0, 1), a.Count > 0 ? ClassicGomNumberAt(a, 0, 0, 1, "掉不掉") : null), Act: call =>
        {
            if (ClassicGomOption(call, 0, 1, "掉不掉", out int allow) && !ScriptTriggers.DecideDrop(call.Player, allow == 1)) call.Fail("只能写在爆率文件里“物品|@页面”指的那一页里");
        });

        table["RANDOMTEXT"] = new("RANDOMTEXT NEWRANDOM*甲|乙* | S1", a => a.Count < 3 ? "少写了参数" : ClassicGomFirstError(ClassicGomTargetAt(a, a.Count - 1),
            ClassicGomRandomText.IsMatch(string.Join(' ', a.SkipLast(2))) || a[0].Contains("<$") ? null : "第一段要写成 NEWRANDOM*甲|乙* 或 RANDOM*{1/10}甲|{1/1}乙*"), FreeText: true, Act: call =>
        {
            var match = ClassicGomRandomText.Match(string.Join(' ', Enumerable.Range(0, call.Count - 2).Select(call.Text)));
            if (!match.Success) { call.Fail("第一段要写成 NEWRANDOM*甲|乙* 或 RANDOM*{1/10}甲|{1/1}乙*"); return; }
            string[] entries = match.Groups[2].Value.Split(call.Text(call.Count - 2), StringSplitOptions.RemoveEmptyEntries);
            if (entries.Length == 0) { call.Fail("一段字都没有"); return; }
            if (match.Groups[1].Length > 0) { call.Set(call.Name(call.Count - 1), entries[Envir.Random.Next(entries.Length)]); return; }
            string picked = string.Empty; // 从左到右一个个试，都没中就是空的
            foreach (string entry in entries)
            {
                var chance = ClassicGomChance.Match(entry);
                if (!chance.Success || !int.TryParse(chance.Groups[1].Value, out int hit) || !int.TryParse(chance.Groups[2].Value, out int of) || of < 1) { call.Fail($"「{entry}」前面要写几率，比如 {{1/10}}"); return; }
                if (Envir.Random.Next(of) >= hit) continue;
                picked = chance.Groups[3].Value;
                break;
            }
            call.Set(call.Name(call.Count - 1), picked);
        });

        table["RANDOMSPLIT"] = new("RANDOMSPLIT 甲#2|乙#1 0 S1 2 S2", a => ClassicGomFirstError(a.Count is 3 or 5 ? null : "参数要写 3 个或 5 个", ClassicGomNumberAt(a, 1, 0, 2, "返回模式"), ClassicGomTargetAt(a, 2),
            a.Count == 5 ? ClassicGomFirstError(ClassicGomNumberAt(a, 3, 0, 2, "剩余的返回模式"), ClassicGomTargetAt(a, 4)) : null), FreeText: true, Act: call =>
        {
            if (!call.Number(1, 0, 2, "返回模式", out long mode) || !ClassicGomOption(call, 3, 2, "剩余的返回模式", out int restMode)) return;
            var entries = new List<(string Text, long Weight)>();
            foreach (string entry in call.Text(0).Split('|', StringSplitOptions.RemoveEmptyEntries))
            {
                int mark = entry.LastIndexOf('#');
                if (mark < 0 || !int.TryParse(entry.AsSpan(mark + 1), NumberStyles.None, CultureInfo.InvariantCulture, out int weight) || weight < 1) { call.Fail($"「{entry}」要写成 名字#几率，几率大于 0"); return; }
                entries.Add((entry[..mark], weight));
            }
            if (entries.Count == 0) { call.Fail("没有东西可以抽"); return; } // 连着抽，前面已经抽光了
            long total = entries.Sum(entry => entry.Weight);
            if (total > int.MaxValue) { call.Fail("几率加起来太大了"); return; }
            long roll = Envir.Random.Next((int)total);
            int at = entries.FindIndex(entry => (roll -= entry.Weight) < 0);
            static string Show((string Text, long Weight) entry, long how) => how switch { 0 => entry.Text, 1 => ClassicGomDigits(entry.Weight), _ => $"{entry.Text}#{entry.Weight}" };
            call.Set(call.Name(2), Show(entries[at], mode));
            entries.RemoveAt(at);
            if (call.Count == 5 && !call.Failed) call.Set(call.Name(4), string.Join('|', entries.Select(entry => Show(entry, restMode))));
        });

        table["PLAYMUSIC"] = table["PLAY"] = new("PLAYMUSIC 100.mp3 1 0", a => ClassicGomFirstError(ClassicGomCount(a, 1, 3), a.Count > 1 ? ClassicGomNumberAt(a, 1, 0, 999, "次数") : null,
            a.Count > 2 && a[2] is not ("0" or "1" or "2" or "4") ? $"放给谁「{a[2]}」不对：0 自己 1 全服 2 同地图 4 同屏" : null), Act: call =>
        {
            if (!ClassicGomSounds.TryFind(call.Text(0), out int sound)) { call.Fail($"Configs\\GomSounds.txt 里没写声音「{call.Text(0)}」是几号"); return; }
            var player = call.Player;
            IEnumerable<PlayerObject> listeners = call.Text(2) switch
            {
                "1" => Envir.Players,
                "2" => player.CurrentMap.Players,
                "4" => player.CurrentMap.Players.Where(other => Functions.InRange(other.CurrentLocation, player.CurrentLocation, Globals.DataRange)),
                _ => [player],
            };
            foreach (var listener in listeners.ToArray()) listener.Enqueue(new S.PlaySound { Sound = sound });
        });

        table["ENABLESENDSAY"] = new("ENABLESENDSAY", a => ClassicGomCount(a, 0, 0), Act: call =>
        {
            try { ChatBanStore.Clear([.. ChatBanStore.Preview().Where(ban => ban.CharacterId == call.Player.Info.Index)]); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { call.Fail("禁言名单存不了：" + error.Message); }
        });

        // 老版本里常藏着给自己管理员的后门。引擎只收“收回”，给权限要在 M2 里加。
        table["CHANGEPERMISSION"] = new("CHANGEPERMISSION 0", a => ClassicGomFirstError(ClassicGomCount(a, 1, 1), a.Count == 0 || a[0] == "0" ? null : "脚本不能给人管理权限，要给就在 M2 的账号管理里加"), Act: call => call.Player.IsGM = false);

        // 不带前缀的 MOVEX 和 MOV 一样；S1.MOVEX S2 值 在下面分发时处理。
        table["MOVEX"] = new("S1.MOVEX S2 值", a => ClassicGomFirstError(ClassicGomCount(a, 2, 64), ClassicGomTargetAt(a, 0)), FreeText: true, Act: call => call.Set(call.Name(0), call.TextFrom(1)));
    }

    #region 状态

    /// <summary>引擎有的状态。3、6、7 老 GOM 没定义；13 紫毒、15 护体神盾引擎没有。</summary>
    private static string ClassicGomStateAt(List<string> args) => args[0] is "0" or "1" or "2" or "4" or "5" or "8" or "9" or "10" or "11" or "12" or "14" or "16" ? null
        : $"状态「{args[0]}」不对，能写 0 绿毒 1 红毒 2 不能攻击 4 不能移动 5 麻痹 8 隐身 9 神圣战甲 10 幽灵盾 11 魔法盾 12 冰冻 14 蛛网 16 无极真气";

    private static long ClassicGomStateLeft(PlayerObject player, int state)
    {
        long Poison(params PoisonType[] types) => types.Max(player.GomPoisonRemainingSeconds);
        long Left(params BuffType[] types) => player.Buffs.Where(buff => types.Contains(buff.Type) && !buff.FlagForRemoval)
            .Select(buff => buff.StackType == BuffStackType.Infinite ? int.MaxValue : Math.Max(0, (buff.ExpireTime - (buff.Paused ? 0 : Envir.Time - buff.LastTime) + 999) / 1000)).DefaultIfEmpty().Max();
        return state switch
        {
            0 => Poison(PoisonType.Green),
            1 => Poison(PoisonType.Red),
            2 => Poison(PoisonType.Stun, PoisonType.Dazed, PoisonType.Paralysis, PoisonType.LRParalysis, PoisonType.Frozen),
            4 => Poison(PoisonType.Paralysis, PoisonType.LRParalysis, PoisonType.Frozen),
            5 => Poison(PoisonType.Paralysis, PoisonType.LRParalysis),
            8 => Left(BuffType.Hiding, BuffType.ClearRing),
            9 => Left(BuffType.BlessedArmour),
            10 => Left(BuffType.SoulShield),
            11 => Left(BuffType.MagicShield),
            12 => Poison(PoisonType.Frozen),
            14 => Poison(PoisonType.Slow),
            _ => Left(BuffType.UltimateEnhancer),
        };
    }

    #endregion

    private static MonsterObject ClassicGomMonster(ClassicGomCall call) => ScriptTriggers.CurrentTarget(call.Player, chosen: false) as MonsterObject ?? TriggerMonster(call.Player, null);
    private static long ClassicGomScale(int scale) => scale switch { 0 => 100, 1 => 1000, _ => 10_000 };
    private static readonly Regex ClassicGomRandomText = new(@"^(NEW)?RANDOM\*(.*)\*$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex ClassicGomChance = new(@"^\{(\d+)/(\d+)\}(.*)$", RegexOptions.Compiled);

    #region 对着别人跑一条命令

    private const string ClassicGomRouted = "@ROUTED", ClassicGomReached = "@REACHED";
    private static readonly Regex ClassicGomRoute = new(@"^\s*(?:P|(?<who>[STA]\d{1,4}|S\$[^.\s<>()]+|<\$STR\([^<>()]+\)>))\.(?<command>[A-Za-z]+)(?=\s|$)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    /// <summary>换页面、停脚本、关窗口的命令要跟着点击的人走，不能让别人跑。</summary>
    private static readonly HashSet<string> ClassicGomStays = new(["GOTO", "BREAK", "CLOSE", "CALL", "CALLEX", "RETURN", "DELAYGOTO", "DELAYCALL", "GROUPGOTO", "GOTOLABEL", "GOTOLABELEX", "ETLOOPGOTO", "HCALL",
        "WHILE", "ENDWHILE", "NOT", "CLEARDELAYGOTO", "OPENMERCHANTDLG", "STOPOP", "ALLOWDROP", "CANCEL"], StringComparer.OrdinalIgnoreCase);
    [ThreadStatic] private static bool _classicGomReached;
    private List<NPCSegment> _classicGomRoutes;

    /// <summary>P.命令、S1.命令。认得前缀就归这里管，后面的命令交给原来的代码认。</summary>
    private bool ParseClassicGomRoute(string line, List<NPCActions> acts)
    {
        var route = ClassicGomRoute.Match(line);
        if (!route.Success) return false;
        string command = route.Groups["command"].Value, who = route.Groups["who"].Value, rest = line[(route.Index + route.Length - command.Length)..];
        var inner = new NPCSegment(Page, [], [], [], [], []);
        string error = null;
        if (ClassicGomStays.Contains(command)) error = $"{command.ToUpperInvariant()} 不能对着别人用";
        else if (acts == null) inner.ParseCheck(rest);
        else inner.ParseAct(inner.ActList, rest);

        var reached = new NPCActions(ActionType.ClassicGom, ClassicGomReached);
        if (error == null && (acts == null ? inner.CheckList.Count != 1 : inner.ActList.Count == 0)) error = $"前缀后面的命令没认出来：{rest}";
        if (error != null)
        {
            ScriptPoint.Reject(error);
            if (acts == null) CheckList.Add(new NPCChecks(CheckType.ClassicGom, ClassicGomInvalid));
            else acts.Add(new NPCActions(ActionType.ClassicGom, ClassicGomInvalid));
            return true;
        }
        inner.ActList.Add(reached); // 前面哪条停了就跑不到这里
        (_classicGomRoutes ??= []).Add(inner);
        string index = ClassicGomDigits(_classicGomRoutes.Count - 1), kind = command.Equals("MOVEX", StringComparison.OrdinalIgnoreCase) ? "X" : string.Empty;
        string value = kind.Length > 0 && rest.Split((char[])null, 3, StringSplitOptions.RemoveEmptyEntries) is { Length: 3 } words ? words[2] : string.Empty;
        string[] stored = [ClassicGomRouted, index, who, kind, value];
        if (acts == null) CheckList.Add(new NPCChecks(CheckType.ClassicGom, stored));
        else acts.Add(new NPCActions(ActionType.ClassicGom, stored));
        return true;
    }

    /// <summary>前缀说的是谁。对面没人不算脚本错；变量里的名字不在线要报出来。</summary>
    private static PlayerObject ClassicGomRouteTo(ClassicGomCall call)
    {
        if (call.Name(1).Length == 0) return FrontPlayer(call.Player, out _);
        string name = call.Text(1).Trim();
        if (ClassicGomTempVar.IsMatch(name)) name = call.Player.NPCVar.Find(pair => pair.Key.Equals(name, StringComparison.OrdinalIgnoreCase)).Value ?? string.Empty;
        var other = name.Length == 0 ? null : Envir.GetPlayer(name);
        if (other == null) call.Fail(name.Length == 0 ? $"{call.Name(1)} 里没有名字" : $"「{name}」不在线");
        return other;
    }

    private static bool RunClassicGomRoutedCheck(ClassicGomCall call) =>
        ClassicGomRouteTo(call) is { } other && call.Segment._classicGomRoutes[int.Parse(call.Name(0), CultureInfo.InvariantCulture)].Check(other);

    /// <summary>没人、不在线、那条命令没做成，都停在这里，免得后面的照给。</summary>
    private static void RunClassicGomRoutedAct(ClassicGomCall call)
    {
        if (ClassicGomRouteTo(call) is not { } other) { call.Stop(); return; }
        var inner = call.Segment._classicGomRoutes[int.Parse(call.Name(0), CultureInfo.InvariantCulture)];
        if (call.Name(2) == "X") // MOVEX：变量是那个人的，值照点击的人算
        {
            new ClassicGomCall(inner, other, inner.ActList[0].Params, inner.ActList[0].Params).Set(inner.ActList[0].Params[1], call.Text(3));
            return;
        }
        _classicGomReached = false;
        inner.Act(inner.ActList, other, out _); // 收取失败也走不到末尾，下面照样停
        if (!_classicGomReached) call.Stop();
    }

    #endregion

    #region 显示变量

    private static Dictionary<int, int> _classicGomColours;

    /// <summary>颜色变回老 GOM 的 0 到 255 号。几个号颜色一样时算大的；不是那 256 种的算 255。</summary>
    private static int ClassicGomColourIndex(int colour)
    {
        _classicGomColours ??= Enumerable.Range(0, 256).GroupBy(ClassicGomColour).ToDictionary(same => same.Key, same => same.Max());
        return _classicGomColours.GetValueOrDefault(colour, 255);
    }

    static partial void AddClassicGomCommonTokens(Dictionary<string, Func<PlayerObject, int, string>> table)
    {
        static ConquestObject Castle(PlayerObject player) => GomScriptValues.Castle(player);
        table["REPAIRDOORGOLD"] = (player, _) => ClassicGomDigits(Castle(player)?.GuildInfo.GateList.Sum(gate => (long)gate.GetRepairCost()) ?? 0);
        table["REPAIRWALLGOLD"] = (player, _) => ClassicGomDigits(Castle(player)?.GuildInfo.WallList.Sum(wall => (long)wall.GetRepairCost()) ?? 0);
        table["ARCHERFEE"] = (player, _) => ClassicGomDigits(Castle(player)?.GuildInfo.ArcherList.Select(archer => (long)archer.Info.RepairCost).DefaultIfEmpty().Max() ?? 0);
        table["UPGRADEWEAPONFEE"] = (player, _) => ClassicGomDigits((player.Info.Equipment[(int)EquipmentSlot.Weapon]?.Info.RequiredAmount ?? 0) * 10L * Settings.RefineCost);
        table["USERWEAPON"] = (player, _) => (player.Info.CurrentRefine ?? player.Info.Equipment[(int)EquipmentSlot.Weapon])?.Info.FriendlyName ?? string.Empty;

        table["CURRTEMCOLOR"] = table["CURITEMCOLOR"] = (player, _) => ClassicGomDigits(ClassicGomEventItem(player)?.Item is { } item ? ClassicGomColourIndex(ClassicGomNameColour(item)) : 255);
        table["SCATTERITEMNAME"] = (player, _) => ClassicGomEventItem(player)?.Info.FriendlyName ?? string.Empty;
        table["SCATTERITEMX"] = (player, _) => ScriptTriggers.TryGetArg(player, "SCATTERX", out string x) ? x : ClassicGomDigits(player.CurrentLocation.X);
        table["SCATTERITEMY"] = (player, _) => ScriptTriggers.TryGetArg(player, "SCATTERY", out string y) ? y : ClassicGomDigits(player.CurrentLocation.Y);
    }

    #endregion
}
