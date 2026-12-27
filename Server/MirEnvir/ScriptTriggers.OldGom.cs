using System.Globalization;
using System.Text.RegularExpressions;
using Server.MirDatabase;
using Server.MirObjects;

namespace Server.MirEnvir
{
    /// <summary>
    /// 老 GOM 的技能和物品触发，写在 00Default.txt：
    ///   [@MagSelfFunc技能号]  放这个技能（对自己、对地面，或者没写下面更具体的那一页）
    ///   [@MagTagFunc技能号]   对别人放，在放技能的人身上跑
    ///   [@MagTagFuncEx技能号] 被人放，在挨打的人身上跑
    ///   [@MagMonFunc技能号]   对怪放
    ///   [@DropItem物品号]     自己扔了这件物品
    ///   [@HumDropItem]        死亡掉落物品
    ///   [@ItemDamage位置]     身上这个位置的装备持久没了，位置按 GOM 的编号
    /// </summary>
    public static partial class ScriptTriggers
    {
        private static readonly Regex OldGomPage = new(@"^(?:(Mag(?:SelfFunc|TagFuncEx|TagFunc|MonFunc))(\d{1,5})|DropItem\d{1,9}|HumDropItem|ChangeSPTimeOut(?:[12]?\d|30)|ItemDamage(?:1[0-6]|\d))$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

        /// <summary>00Default.txt 里这些页要载入。技能号不认识也载入，但写日志，不悄悄当没看见。</summary>
        internal static bool IsOldGomPage(string name)
        {
            Match match = OldGomPage.Match(name);
            if (!match.Success) return false;
            if (match.Groups[2].Success && !GomServerInfo.KnowsSpell(int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture)))
                MessageQueue.Instance.Enqueue($"脚本触发：不知道 GOM 的 {match.Groups[2].Value} 号是哪个技能，[@{name}] 不会响。在 Configs\\GomIds.txt 加一行：技能 {match.Groups[2].Value} 技能名");
            return true;
        }

        #region 技能

        /// <summary>放魔法。targetID 是客户端点中的目标，没有就是对自己或地面。</summary>
        internal static void OnOldGomMagic(PlayerObject player, UserMagic magic, uint targetID)
        {
            if (magic?.Info == null || magic.IsScriptCast) return; //脚本放的技能不算，不然在页里放技能会自己触发自己
            MapObject target = targetID == 0 ? null : FindObject(player, targetID);
            QueueOldGomSkill(player, magic.Spell, magic.Level, Reaches(player, magic.Spell, target) ? target : null);
        }

        private const int MaxCastRange = 10; //和引擎找施法目标用的距离一样

        //这些是帮人的技能，不要求对方能打
        private static readonly HashSet<Spell> HelpfulSpells = new()
        {
            Spell.Healing, Spell.MassHealing, Spell.HealingCircle, Spell.Purification, Spell.SoulShield, Spell.BlessedArmour,
            Spell.UltimateEnhancer, Spell.EnergyShield, Spell.Hiding, Spell.MassHiding, Spell.Revelation,
        };

        /// <summary>真的够得着、打得到才算“对别人放”。够不着、在安全区、对方不能打的，只算放了技能。</summary>
        private static bool Reaches(PlayerObject player, Spell spell, MapObject target)
        {
            if (target == null) return false;
            if (target == player) return true;
            if (target.Dead || !Functions.InRange(player.CurrentLocation, target.CurrentLocation, MaxCastRange)) return false;
            return HelpfulSpells.Contains(spell) || target.IsAttackTarget(player) && !target.IsFriendlyTarget(player);
        }

        /// <summary>带剑法的攻击，目标取正前方那一格。</summary>
        internal static void OnOldGomAttack(PlayerObject player, Spell spell)
        {
            RememberSwing(player, spell); //[@Attack] 里的技能号（claude/gom-cmd3-combat）
            if (spell == Spell.None || GomServerInfo.SpellIds(spell).Count == 0) return;
            MapObject target = null;
            if (player.CurrentMap?.ValidPoint(player.Front) == true)
                target = player.CurrentMap.GetCell(player.Front)?.Objects?.FirstOrDefault(ob => !ob.Dead && ob.Race is ObjectType.Player or ObjectType.Monster);
            QueueOldGomSkill(player, spell, player.GetMagic(spell)?.Level ?? 0, Reaches(player, spell, target) ? target : null);
        }

        private static void QueueOldGomSkill(PlayerObject player, Spell spell, int level, MapObject target)
        {
            if (player == null) return;
            foreach (int id in GomServerInfo.SpellIds(spell))
            {
                string page = null;
                if (target is PlayerObject other && other != player)
                {
                    string hit = $"[@MagTagFuncEx{id}]";
                    if (HasPage(hit)) Enqueue(other, new[] { hit }, WithCurrentTarget(SkillArgs(spell, id, level, player.Name), player));
                    page = $"[@MagTagFunc{id}]";
                }
                else if (target is MonsterObject) page = $"[@MagMonFunc{id}]";

                if (page == null || !HasPage(page)) page = $"[@MagSelfFunc{id}]";
                if (HasPage(page)) Enqueue(player, new[] { page }, WithCurrentTarget(SkillArgs(spell, id, level, TargetName(player, target)), target));
            }
        }

        private static string TargetName(PlayerObject player, MapObject target) =>
            target is MonsterObject monster ? monster.Info.GameName : target?.Name ?? player.Name;

        private static Dictionary<string, string> SkillArgs(Spell spell, int id, int level, string target) => new()
        {
            ["MAGICID"] = id.ToString(CultureInfo.InvariantCulture),
            ["MAGICCODE"] = spell.ToString(),
            ["MAGICNAME"] = DisplayNames.Magic(Envir.MagicInfoList.Find(m => m.Spell == spell)?.Name ?? spell.ToString()),
            ["MAGICLEVEL"] = level.ToString(CultureInfo.InvariantCulture),
            ["TARGETNAME"] = target,
            ["CURRRTARGETNAME"] = target,
        };

        #endregion

        /// <summary>CHANGESP 开的特殊属性到时间了。</summary>
        internal static void OnSpecialTimeOut(PlayerObject player, int number)
        {
            string page = $"[@ChangeSPTimeOut{number}]";
            if (HasPage(page)) Enqueue(player, new[] { page }, new Dictionary<string, string>());
        }

        #region 物品

        /// <summary>物品真正落地之后。death 为真是死亡掉落，否则是自己扔的。</summary>
        internal static void OnOldGomDrop(PlayerObject player, UserItem item, bool death)
        {
            if (item?.Info == null) return;
            var keys = new List<string>();
            if (death)
            {
                if (HasPage("[@HumDropItem]")) keys.Add("[@HumDropItem]");
            }
            else
            {
                foreach (int id in GomServerInfo.ItemIds(item.Info))
                    if (HasPage($"[@DropItem{id}]")) keys.Add($"[@DropItem{id}]");
                if (HasPage("[@DropItem0]") && !keys.Contains("[@DropItem0]") && GomServerInfo.ZeroIsAnyItem) keys.Add("[@DropItem0]");
            }
            if (keys.Count == 0) return;

            var args = ItemArgs(item, -1);
            AddEtItemArgs(args, item); //LINKPICKUPITEM 能关联到这一件
            if (death) args["CURRRTARGETNAME"] = player.LastHitter is MonsterObject monster ? monster.Info.GameName : player.LastHitter?.Name ?? string.Empty;
            Enqueue(player, keys.ToArray(), args);
        }

        private static void OnOldGomBroken(PlayerObject player, UserItem item, int slot)
        {
            if (slot < 0) return;
            string page = $"[@ItemDamage{EtEquipmentPosition(player, slot)}]";
            if (!HasPage(page)) return;
            var args = ItemArgs(item, slot);
            AddEtItemArgs(args, item);
            Enqueue(player, new[] { page }, args);
        }

        #endregion
    }
}
