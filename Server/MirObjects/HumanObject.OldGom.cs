namespace Server.MirObjects;

//脚本限制和脚本附加的打击效果（claude/gom-old-states）。只有玩家有，英雄和假人走这里的空实现
public partial class HumanObject
{
    /// <summary>脚本准不准做这个动作：走、跑、攻击、放技能。</summary>
    internal virtual bool ScriptLets(ParalysisActions action) => true;

    /// <summary>打中目标、扣血之前。damage 是减完防御的伤害。</summary>
    internal virtual void ScriptHit(MapObject target, int damage) { }

    /// <summary>ChangeSP 11：麻痹戒指触发时再按这个机率过一次。</summary>
    internal virtual bool ScriptParalyzeRoll() => true;
}
