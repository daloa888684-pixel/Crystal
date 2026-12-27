// SPDX-License-Identifier: GPL-3.0-only
namespace ScriptCheckup;

/// <summary>
/// 有些毛病是引擎的，以后会修好。每次检查前先让一个假玩家跑一小段，看这一版引擎现在怎么做，
/// 修好了的就不再吓唬人。
/// </summary>
public sealed class Behaviour(EngineHost engine)
{
    /// <summary>不认识的判断直接扔掉，等于没写条件。</summary>
    public bool UnknownCheckPasses { get; } = engine.Rehearse(0, "#IF", "没有这条判断 1", "#ACT", "GIVEGOLD 5").Gold == 5;
    /// <summary>钱不够扣，下面照样给。</summary>
    public bool GivesAfterFailedTake { get; } = engine.Rehearse(1, "#ACT", "TAKEGOLD 5", "GIVEGOLD 7").Gold == 7;
    /// <summary>收不够就一点不收、这一段从这一行停下的命令。前面已经给了的、扣了的不退，别的段照样走。</summary>
    public HashSet<string> HaltingTakes { get; } = new[] { "TAKEGOLD 5", "TAKECREDIT 5", "TAKEPEARLS 5", "TAKEGUILDGOLD 5", "TAKECURRENCY 声望 5", "减货币 声望 5", "TAKE 体检没有 1", "TAKEITEM 体检没有 1", "TAKESTORAGEITEM 体检没有 1", "TAKEDLGITEM", "TAKEOKITEM" }
        .Where(line => engine.Probe(line, false).Taken && engine.Rehearse(1, "#ACT", line, "GIVEGOLD 7") is { Gold: 1, Crash: null }).Select(line => line.Split(' ')[0]).ToHashSet();
    /// <summary>比较符写错的那一段，成立、不成立两边都不执行。</summary>
    public bool BadOperatorSkips { get; } = engine.Rehearse(0, "#IF", "CHECKGOLD => 1", "#ACT", "GIVEGOLD 5", "#ELSEACT", "GIVEGOLD 3").Gold == 0;
    /// <summary>认不出的收取命令直接跳过，下面照样给。</summary>
    public bool UnreadableTakePasses { get; } = engine.Rehearse(0, "#ACT", "TAKEGOLD^1000", "GIVEGOLD 5").Gold > 0;
    /// <summary>[@_Daily] 过了零点重启过服务端，还没上线的人收不到。每人自己记日期以后就不会漏。</summary>
    public bool DailyMissed { get; } = typeof(Server.MirObjects.PlayerObject).GetMethod("DailyDue", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic) == null;
    /// <summary>定时只写了小时，那个小时里每一分钟都算对上。</summary>
    public bool HourMatchesEveryMinute { get; } = engine.HourMatchesEveryMinute();
    /// <summary>名单文件还没有的时候，查名单的那一行会被扔掉。</summary>
    public bool MissingListDropped { get; } = !engine.Probe("CHECKNAMELIST 体检没有的名单.txt", true).Taken;
    /// <summary>最后一段的 BREAK 会留给下一个点这一页的人。</summary>
    public bool BreakLeaks { get; } = engine.BreakLeaks();
    /// <summary>一个 NPC 的脚本读不进来只少这一个 NPC，互相 CALL 只丢那一行，服务端照样开得起来。</summary>
    public static bool LoadsGuarded { get; } = typeof(Server.MirObjects.NPCScript).GetMethod("RejectCycle", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic) != null;
    /// <summary>脚本出错、绕圈只停这一次执行，不会拖垮整个服务端。</summary>
    public bool RunsGuarded { get; } = typeof(Server.MirObjects.NPCScript).Assembly.GetType("Server.MirObjects.ScriptRun") != null;
    /// <summary>CHECKTIMER 永远不成立。</summary>
    public bool TimerNeverHolds { get; } = engine.Rehearse(0, "#IF", "CHECKTIMER 体检 >= 0", "#ACT", "GIVEGOLD 5").Gold == 0;
    /// <summary>没带宝宝也能过 PETLEVEL。</summary>
    public bool PetLevelPassesAlone { get; } = engine.Rehearse(0, "#IF", "PETLEVEL >= 7", "#ACT", "GIVEGOLD 5").Gold == 5;
    /// <summary>RANDOM 0 每次都中。</summary>
    public bool RandomZeroAlwaysHits { get; } = engine.Rehearse(0, "#IF", "RANDOM 0", "#ACT", "GIVEGOLD 5").Gold == 5;
    /// <summary>RANDOM 后面是负数会让服务端停掉。</summary>
    public bool RandomNegativeStops { get; } = engine.Rehearse(0, "#IF", "RANDOM -3", "#ACT", "GIVEGOLD 5").Crash != null;
    /// <summary>比较符写错会让服务端停掉（GROUPCOUNT、PETCOUNT、CHECKHUM 这一类）。</summary>
    public bool BadOperatorStops { get; } = engine.Rehearse(0, "#IF", "PETCOUNT => 1", "#ACT", "GIVEGOLD 5").Crash != null;
    /// <summary>标志位正好写到上限会让服务端停掉。</summary>
    public bool LastFlagStops { get; } = engine.Rehearse(0, "#IF", $"CHECK [{Globals.FlagIndexCount}] 1", "#ACT", "GIVEGOLD 5").Crash != null;
    /// <summary>临时变量除以 0 会让服务端停掉。</summary>
    public bool DivideByZeroStops { get; } = engine.Rehearse(0, "#ACT", "MOV M1 5", "CALC M1 / 0", "GIVEGOLD 5").Crash != null;
    /// <summary>几个触发页都能走到的页，引擎会载入好几份。</summary>
    public bool SharedPageRepeats { get; } = engine.Copies(["[@_Login]", "#ACT", "GOTO @体检", "[@_LevelUp]", "#ACT", "GOTO @体检", "[@体检]", "#ACT", "GIVEGOLD 5"], ScriptKind.Default).GetValueOrDefault("[@体检]") > 1;
}
