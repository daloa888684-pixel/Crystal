using System.Drawing;
using System.Globalization;
using Server.MirDatabase;
using Server.MirEnvir;

namespace Server.MirObjects;

public partial class NPCSegment
{
    private bool ParseScriptCombat(List<NPCActions> acts, string[] parts, string line)
    {
        bool? valid = parts[0].ToUpperInvariant() switch
        {
            "CASTSKILL" or "PLAYSKILL" or "CASTSTATUS" => parts.Length is 4 or 5,
            "RELEASEMAGIC" => parts.Length is >= 5 and <= 7,
            "SETSKILLPOWER" => parts.Length == 10,
            "GETSKILLPOWER" => parts.Length == 9,
            "CHANGESPEED" => parts.Length is 3 or 4,
            "CHANGEAPPR" => parts.Length == 3,
            _ => null
        };
        if (!valid.HasValue) return false;
        if (valid.Value) acts.Add(new NPCActions(ActionType.ScriptCombat, parts));
        else MessageQueue.Enqueue($"脚本技能：页面 {Key} 的参数无效：{line}");
        return true;
    }

    private void RunScriptCombat(PlayerObject player, List<string> parts)
    {
        bool success = parts[0].ToUpperInvariant() switch
        {
            "CASTSKILL" or "PLAYSKILL" => ScriptCast(player, parts),
            "RELEASEMAGIC" => ReleaseScriptMagic(player, parts),
            "CASTSTATUS" => ScriptStatus(player, parts),
            "SETSKILLPOWER" => SetScriptPower(player, parts),
            "GETSKILLPOWER" => GetScriptPower(player, parts),
            "CHANGESPEED" => SetScriptSpeed(player, parts),
            "CHANGEAPPR" => CombatInt(parts[1], -1, 99, out int appearance) &&
                CombatInt(parts[2], appearance == -1 ? 0 : 1, 3600, out int duration) &&
                player.ChangeScriptAppearance(appearance, duration),
            _ => false
        };
        if (!success) MessageQueue.Enqueue($"脚本技能：页面 {Key} 的 {parts[0]} 执行失败。");
    }

    private static bool ScriptCast(PlayerObject player, List<string> parts)
    {
        MagicInfo info = FindSkill(parts[1]);
        if (info == null || !CombatInt(parts[^1], 0, 3, out int level)) return false;

        if (parts.Count == 5)
        {
            if (!CombatInt(parts[2], 0, short.MaxValue, out int x) ||
                !CombatInt(parts[3], 0, short.MaxValue, out int y)) return false;
            return player.CastFromScript(info.Spell, (byte)level, null, new Point(x, y));
        }

        MapObject target = FindCombatTarget(player, parts[2]);
        if (target == null) MessageQueue.Enqueue($"脚本施法：附近找不到目标 {parts[2]}。");
        return target != null && player.CastFromScript(info.Spell, (byte)level, target, target.CurrentLocation);
    }

    private static bool ScriptStatus(PlayerObject player, List<string> parts)
    {
        MapObject target = FindCombatTarget(player, parts[2]);
        if (target == null || (target != player && !target.IsAttackTarget(player)) ||
            !CombatInt(parts[3], 1, 300, out int seconds))
            return false;

        string status = parts[1].ToUpperInvariant();
        if (status == "ROOT")
        {
            target.ScriptRootUntil = Envir.Main.Time + seconds * 1000L;
            return true;
        }
        if (status == "LIFESTEAL")
        {
            if (target == player || parts.Count != 5 || !CombatInt(parts[4], 1, short.MaxValue, out int power)) return false;
            player.GetScriptCombat().ApplyDrain(target, power, seconds);
            return true;
        }

        PoisonType poison = status switch
        {
            "PETRIFY" => PoisonType.Paralysis,
            "FREEZE" => PoisonType.Frozen,
            "POISON" => PoisonType.Green,
            _ => PoisonType.None
        };
        if (poison == PoisonType.None) return false;
        int amount = 0;
        if (poison == PoisonType.Green && (parts.Count != 5 || !CombatInt(parts[4], 1, short.MaxValue, out amount))) return false;

        target.ApplyPoison(new Poison
        {
            Owner = player,
            PType = poison,
            Value = amount,
            Duration = seconds,
            TickTime = Envir.Main.Time + 1000,
            TickSpeed = 1000
        }, player);
        return true;
    }

    private static bool ReleaseScriptMagic(PlayerObject player, List<string> parts)
    {
        MagicInfo info = FindSkill(parts[1]);
        if (info == null || parts[2] != "0" || !CombatInt(parts[3], 0, 3, out int level) ||
            (parts.Count > 5 && parts[5] is not ("0" or "1")) ||
            (parts.Count > 6 && parts[6] is not ("0" or "1")))
            return false;
        MapObject target = parts[4] switch
        {
            "1" => FindCombatTarget(player, "target"),
            "2" => player,
            _ => null
        };
        return target != null && player.CastFromScript(info.Spell, (byte)level, target, target.CurrentLocation,
            parts.Count > 5 && parts[5] == "1", parts.Count > 6 && parts[6] == "1");
    }

    private static bool SetScriptPower(PlayerObject player, List<string> parts)
    {
        MagicInfo info = FindSkill(parts[1]);
        if (info == null || parts[2] is not ("=" or "+" or "-") || !CombatInt(parts[9], 0, 2_100_000, out int seconds))
            return false;
        var values = new int[6];
        for (int i = 0; i < values.Length; i++)
            if (!CombatInt(parts[i + 3], short.MinValue, short.MaxValue, out values[i])) return false;
        player.GetScriptCombat().SetPower(info.Spell, parts[2], values, seconds);
        return true;
    }

    private bool GetScriptPower(PlayerObject player, List<string> parts)
    {
        MagicInfo info = FindSkill(parts[1]);
        if (info == null) return false;
        int[] values = (player.ScriptCombat?.GetPower(info.Spell) ?? default).Values(Envir.Main.Time);
        for (int i = 0; i < values.Length; i++)
            ScriptVars.Act(player, new[] { "=", parts[i + 2], values[i].ToString(CultureInfo.InvariantCulture) }, Key);
        return true;
    }

    private static bool SetScriptSpeed(PlayerObject player, List<string> parts)
    {
        if (!CombatInt(parts[1], 1, 3, out int type) || !CombatInt(parts[2], -10, 10, out int adjustment))
            return false;
        int seconds = 0;
        if (parts.Count == 4 && !CombatInt(parts[3], 0, 2_100_000, out seconds)) return false;
        player.GetScriptCombat().SetSpeed(type, adjustment, seconds);
        return true;
    }

    private static MagicInfo FindSkill(string name)
    {
        name = name.Trim('"');
        return Envir.Main.MagicInfoList.FirstOrDefault(info =>
            info.Spell.ToString().Equals(name, StringComparison.OrdinalIgnoreCase) ||
            ((byte)info.Spell).ToString(CultureInfo.InvariantCulture) == name ||
            string.Equals(info.Name, name, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(DisplayNames.Magic(info.Name), name, StringComparison.OrdinalIgnoreCase));
    }

    private static MapObject FindCombatTarget(PlayerObject player, string label)
    {
        label = label.Trim('"');
        if (label.Equals("self", StringComparison.OrdinalIgnoreCase)) return player;
        MapObject target = label.Equals("target", StringComparison.OrdinalIgnoreCase)
            ? player.Target
            : uint.TryParse(label, NumberStyles.None, CultureInfo.InvariantCulture, out uint id)
                ? player.FindObject(id, 10)
                : Envir.Main.Objects.Where(ob => ob.CurrentMap == player.CurrentMap &&
                      ob.Race is ObjectType.Player or ObjectType.Hero or ObjectType.Monster &&
                      (ob.Name.Equals(label, StringComparison.OrdinalIgnoreCase) ||
                       ob is MonsterObject monster && monster.Info.Name.Equals(label, StringComparison.OrdinalIgnoreCase)))
                    .OrderBy(ob => Functions.MaxDistance(player.CurrentLocation, ob.CurrentLocation)).FirstOrDefault();
        return target is { Dead: false } && target.CurrentMap == player.CurrentMap &&
            target.Race is ObjectType.Player or ObjectType.Hero or ObjectType.Monster &&
            Functions.InRange(player.CurrentLocation, target.CurrentLocation, 10) ? target : null;
    }

    private static bool CombatInt(string text, int minimum, int maximum, out int value)
    {
        return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value) &&
            value >= minimum && value <= maximum;
    }
}
