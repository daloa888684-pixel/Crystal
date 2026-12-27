using Server.MirEnvir;
using Server.MirObjects.Monsters;

namespace Server.MirObjects;

/// <summary>老 GOM 的切割和怪物标识要用到的怪物状态（claude/gom-cmd3-combat）。只在内存里，怪没了就没了。</summary>
public partial class MonsterObject
{
    private readonly record struct ClassicGomMark(byte Value, long Until);
    private ClassicGomMark[] _classicGomMarks;

    /// <summary>最后打它一下的，用来分清是人打死的还是宝宝打死的。</summary>
    internal MapObject ClassicGomStriker { get; private set; }

    internal bool ScriptTaunted => _scriptTauntTarget != null && Envir.Time < _scriptTauntUntil;

    /// <param name="seconds">0 = 一直有效。</param>
    internal void SetClassicGomMark(int slot, int value, int seconds)
    {
        _classicGomMarks ??= new ClassicGomMark[10];
        _classicGomMarks[slot] = new ClassicGomMark((byte)value, seconds == 0 ? long.MaxValue : Envir.Time + seconds * 1000L);
    }

    internal int GetClassicGomMark(int slot) =>
        _classicGomMarks != null && _classicGomMarks[slot] is var mark && Envir.Time < mark.Until ? mark.Value : 0;

    /// <summary>
    /// 切割不走 Attacked，所以“这会儿打不动”的怪在这里再问一遍：城墙、城门、守城弓箭手要正在攻城，而且不是自己行会的城；
    /// 本来就打不掉血的机关怪、还没到阶段的首领、睡着的不能切。
    /// </summary>
    internal bool ClassicGomCuttable(HumanObject attacker) => this switch
    {
        Wall wall => AtSiege(wall.Conquest, attacker),
        CastleGate gate => AtSiege(gate.Conquest, attacker),
        ConquestArcher archer => AtSiege(archer.Conquest, attacker),
        HellLord lord => lord.Vulnerable,
        BlockingObject => false, // 城门两边占位置的格子，要切就切城门本身
        ThunderElement or GuardianRock or EvilMirBody or Trainer or Guard => false,
        DragonStatue { Sleeping: true } or EvilMir { Sleeping: true } => false,
        _ => true,
    };

    private static bool AtSiege(ConquestObject conquest, HumanObject attacker) =>
        conquest is { WarIsOn: true } && (attacker.MyGuild == null || conquest.GuildInfo.Owner != attacker.MyGuild.Guildindex);

    /// <summary>脚本切割掉的血。算在这个人头上，经验和掉落照正常打怪给。</summary>
    internal void ClassicGomCut(PlayerObject player, int amount)
    {
        amount = LimitScriptIncoming(amount);
        if (EXPOwner == null || EXPOwner.Dead) EXPOwner = player;
        if (EXPOwner == player) EXPOwnerTime = Envir.Time + EXPOwnerDelay;
        ClassicGomStriker = player;
        ApplyCombatHealthChange(-amount, player);
    }
}
