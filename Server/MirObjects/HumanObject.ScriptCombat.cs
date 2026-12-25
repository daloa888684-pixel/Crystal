using System.Drawing;
using Server.MirDatabase;
using Server.MirEnvir;

namespace Server.MirObjects;

public partial class HumanObject
{
    internal ScriptCombatState ScriptCombat { get; private set; }

    internal ScriptCombatState GetScriptCombat() => ScriptCombat ??= new ScriptCombatState();

    private bool CanScriptCastIgnoringAction => !Dead && Mount.CanAttack &&
        (CurrentPoison & (PoisonType.Stun | PoisonType.Dazed | PoisonType.Frozen)) == 0 &&
        AllowedByNormalParalysis(ParalysisActions.Cast);

    internal bool CastFromScript(Spell spell, byte level, MapObject target, Point location,
        bool silent = false, bool bypassAction = false)
    {
        if ((bypassAction ? !CanScriptCastIgnoringAction : !CanCast) || CurrentMap == null || !CurrentMap.ValidPoint(location))
        {
            MessageQueue.Instance.Enqueue($"脚本施法 {spell}：当前人物状态或目标坐标不允许施法。");
            return false;
        }
        if (!MapAllowsSpell(spell)) return false;

        var magic = new UserMagic(spell) { Level = level, IsScriptCast = true };
        if (magic.Info == null || (magic.Info.Range != 0 && !Functions.InRange(CurrentLocation, location, magic.Info.Range)))
        {
            MessageQueue.Instance.Enqueue($"脚本施法 {spell}：技能不存在或超出施法范围。");
            return false;
        }
        MirDirection direction = location == CurrentLocation ? Direction : Functions.DirectionFromPoint(CurrentLocation, location);
        if (runningScriptCast) return false;
        runningScriptCast = true;
        try
        {
            CastMagic(magic, direction, target?.ObjectID ?? 0, location, true, silent, bypassAction);
        }
        finally
        {
            runningScriptCast = false;
        }
        return true;
    }

    private bool runningScriptCast;

    internal bool ChangeScriptAppearance(int appearance, int seconds)
    {
        if (HasBuff(BuffType.Transform, out Buff current))
        {
            if (!current.Get<bool>("ScriptAppearance")) return false;
            RemoveBuff(BuffType.Transform);
        }
        if (appearance < 0) return true;

        Buff buff = AddBuff(BuffType.Transform, this, seconds * 1000, new Stats(), values: appearance);
        buff.Set("ScriptAppearance", true);
        return true;
    }
}
