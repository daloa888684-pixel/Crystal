// SPDX-License-Identifier: GPL-3.0-only
using System.Globalization;
using Server.MirDatabase;
using Server.MirEnvir;

namespace Server.MirObjects;

public partial class NPCSegment
{
    // 重数是角色持有的独立进度。按技能编号保存，改显示名、换装备不会改进度。
    // ! 开头的键既不是编号变量，也不是脚本可声明的 @命名变量。
    private const int MaxSkillRank = 10;
    private static ScriptVars.VarRef SkillRankKey(UserMagic magic) => new()
    {
        Scope = ScriptVars.VarScope.Player,
        Key = "!SkillRank." + ((byte)magic.Spell).ToString(CultureInfo.InvariantCulture),
        Display = "技能重数"
    };

    private sealed record SkillRankChange(NPCActions Action, ScriptVars.VarRef Key, int Value, bool Paid)
    {
        public void Apply(PlayerObject player)
        {
            ScriptVars.SetInt(player, Key, Value);
            if (Paid) ScriptRun.RecordPaidRank(player);
        }
    }

    private static bool IsRankAction(NPCActions act) => act.Type == ActionType.GomMovePet &&
        act.Params[0] == "SKILLLEVEL" && act.Params[4] != "0";

    private static bool BagOrCurrencyCost(NPCActions act) =>
        act.Type is ActionType.TakeItem or ActionType.TakeGold or ActionType.TakeCredit or ActionType.TakePearls or ActionType.TakeGuildGold ||
        act.Type == ActionType.CustomCurrency && act.Params.ElementAtOrDefault(1) == "-" ||
        act.Type == ActionType.VarsFetch && act.Params[0].ToUpperInvariant() is ("TAKE" or "TAKEITEM");

    // 同一段中只允许先收取，再写入一次重数。中间不能跳页、学删招式或改动收费变量。
    // 先算出确定的目标，余额和背包由 CheckBoxCosts 合并核对，通过后才逐句执行。
    private bool PrepareSkillRank(PlayerObject player, IList<NPCActions> acts, NPCActions action,
        bool paid, out SkillRankChange change)
    {
        change = null;
        using var here = (action.Source with { Role = player.Name, Page = Page?.Key }).Enter();
        bool Reject(string reason)
        {
            ScriptPoint.RejectCost("SKILLLEVEL 技能重数：" + reason);
            player.ReceiveChat("技能重数未变，未收取材料和费用。" + reason, ChatType.System);
            return false;
        }

        if (paid && ScriptRun.HasPaidRank(player))
        {
            ScriptPoint.RejectCost("SKILLLEVEL 本次已经升过一重，后续档位未收取材料和费用。");
            return false;
        }
        var p = action.Params;
        if (p[4] != "1" || p[2] is not ("=" or "+" or "-") ||
            !int.TryParse(p[3], NumberStyles.None, CultureInfo.InvariantCulture, out int amount) || amount > MaxSkillRank)
            return Reject("应写 技能名 =/+/- 0至10的整数 1。");
        var magic = GomFindMagic(player, p[1]);
        if (magic == null || magic.IsTempSpell || magic.Spell == Spell.None)
            return Reject($"请先永久学会「{p[1]}」。");
        var key = SkillRankKey(magic);
        long before = ScriptVars.GetInt(player, key);
        if (before is < 0 or > MaxSkillRank) return Reject("已存重数超出范围，请联系管理员。");
        int next = p[2] switch { "+" => (int)before + amount, "-" => (int)before - amount, _ => amount };
        if (next is < 0 or > MaxSkillRank || paid && next != before + 1)
            return Reject("重数范围为零至十重，收费时只能升一重。");

        bool seen = false;
        foreach (var act in acts)
        {
            if (IsRankAction(act))
            {
                if (seen) return Reject("每段只能写一次重数。");
                seen = true;
                continue;
            }
            bool take = BagOrCurrencyCost(act);
            if ((!seen && !take) || (seen && take) || act.Type is ActionType.InvalidCost or ActionType.TakeConquestGold ||
                act.Type == ActionType.ItemBox && act.Params[0] == "TAKE" ||
                act.Type == ActionType.ClassicGom && act.Params[0] is ("DELBOXITEM" or "TAKEDLGITEM" or "DELLINKITEM") ||
                act.Type == ActionType.VarsFetch && act.Params[0].ToUpperInvariant() is ("TAKESTORAGEITEM" or "TAKEDLGITEM"))
                return Reject("请把背包材料或费用放在升重之前，其他操作放在升重之后。");
        }
        change = new(action, key, next, paid);
        return true;
    }

    private static bool RankOutput(string name) =>
        name.Length == 0 || ScriptVars.TryParseTarget(name, out var target) && !target.IsString;

    private bool CheckSkill(PlayerObject player, IList<string> p)
    {
        var magic = GomFindMagic(player, p[1]);
        long rank = magic == null ? 0 : ScriptVars.GetInt(player, SkillRankKey(magic));
        if (rank is < 0 or > MaxSkillRank)
        {
            ScriptPoint.Reject("CHECKSKILL 已存重数超出零至十重");
            return false;
        }
        if (p[5].Length > 0 && ScriptVars.TryParseTarget(p[5], out var levelVar))
            ScriptVars.SetInt(player, levelVar, magic?.Level ?? 0);
        if (p[6].Length > 0 && ScriptVars.TryParseTarget(p[6], out var rankVar))
            ScriptVars.SetInt(player, rankVar, rank);
        if (magic == null) return false;
        if (p[2].Length == 0) return true;
        if (!GomLong(p[3], out long wanted) || p[4] == "1" && wanted is < 0 or > MaxSkillRank)
        {
            ScriptPoint.Reject("CHECKSKILL 比较值不是整数，或重数超出零至十重");
            return false;
        }
        return GomCompare(p[2], p[4] == "1" ? rank : magic.Level, wanted);
    }
}
