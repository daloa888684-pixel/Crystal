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
