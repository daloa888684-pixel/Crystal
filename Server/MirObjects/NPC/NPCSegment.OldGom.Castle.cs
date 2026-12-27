using System.Globalization;
using Server.MirEnvir;

namespace Server.MirObjects
{
    //老 GOM 命令：沙城和行会身份、收身上装备、穿到指定位置、临时加属性
    public partial class NPCSegment
    {
        #region 沙城和行会

        private static bool HoldsCastle(PlayerObject player) =>
            player.MyGuild != null && Envir.Conquests.Any(castle => castle.Guild == player.MyGuild);

        private static bool LeadsGuild(PlayerObject player) =>
            player.MyGuild != null && player.MyGuildRank != null && player.MyGuild.Ranks.Count > 0 && player.MyGuild.Ranks[0] == player.MyGuildRank;

        [OldGomCommand("ISCASTLEGUILD", 0, 0, "ISCASTLEGUILD")]
        private bool OldGomIsCastleGuild(PlayerObject player, string[] p, string[] raw) => HoldsCastle(player);

        [OldGomCommand("ISCASTLEMASTER", 0, 0, "ISCASTLEMASTER")]
        private bool OldGomIsCastleMaster(PlayerObject player, string[] p, string[] raw) => HoldsCastle(player) && LeadsGuild(player);

        [OldGomCommand("ISGUILDMASTER", 0, 0, "ISGUILDMASTER")]
        private bool OldGomIsGuildMaster(PlayerObject player, string[] p, string[] raw) => LeadsGuild(player);

        [OldGomCommand("ADDGUILDMEMBER", 1, 1, "ADDGUILDMEMBER 行会名", Shared = true)] //带人名的在 ClassicGom.Misc（claude/gom-cmd4-misc）
        private void OldGomAddGuildMember(PlayerObject player, string[] p, string[] raw)
        {
            if (player.MyGuild != null)
            {
                ScriptPoint.Reject("这个人已经有行会了");
                return;
            }
            GuildObject guild = Envir.GetGuild(p[1]);
            if (guild == null)
            {
                ScriptPoint.Reject($"找不到行会“{p[1]}”");
                return;
            }
            player.PendingGuildInvite = guild;
            player.GuildInvite(true);
        }

        [OldGomCommand("DELGUILDMEMBER", 2, 2, "DELGUILDMEMBER 行会名 人名")]
        private void OldGomDelGuildMember(PlayerObject player, string[] p, string[] raw)
        {
            GuildObject guild = Envir.GetGuild(p[1]);
            if (guild == null)
            {
                ScriptPoint.Reject($"找不到行会“{p[1]}”");
                return;
            }
            var rank = guild.Ranks.Find(r => r.Members.Exists(m => m.Name.Equals(p[2], StringComparison.OrdinalIgnoreCase)));
            if (rank == null)
            {
                ScriptPoint.Reject($"“{p[1]}”里没有“{p[2]}”这个人");
                return;
            }
            if (rank == guild.Ranks[0] && rank.Members.Count == 1)
            {
                ScriptPoint.Reject($"“{p[2]}”是“{p[1]}”唯一的会长，不能直接移出，要先换会长");
                return;
            }
            string name = rank.Members.Find(m => m.Name.Equals(p[2], StringComparison.OrdinalIgnoreCase)).Name;
            PlayerObject online = Envir.GetPlayer(name);
            if (online != null)
            {
                if (guild.Name == Settings.NewbieGuild) online.RemoveBuff(BuffType.Newbie);
                if (online.HasBuff(BuffType.Guild)) online.RemoveBuff(BuffType.Guild);
            }
            guild.DeleteMember(name);
        }

        #endregion

        #region 身上装备

        [OldGomCommand("TAKEW", 1, 2, "TAKEW 物品 [数量]", Takes = true)]
        private void OldGomTakeWorn(PlayerObject player, string[] p, string[] raw)
        {
            int count = 1;
            if (p.Length > 2 && (!int.TryParse(p[2], NumberStyles.None, CultureInfo.InvariantCulture, out count) || count < 1))
            {
                OldGomFail($"数量要写大于 0 的整数，现在是“{p[2]}”");
                return;
            }
            if (Envir.GetItemInfo(p[1].Trim('"'), out int same) == null && same < 2) OldGomFail($"找不到物品「{p[1]}」");
            else if (!player.TakeWornItems(item => GomItemNameMatch(item, p[1]), count))
                OldGomFail($"身上穿的“{p[1]}”不够 {count} 件，一件都没收，这一页后面的动作没有执行");
        }

        /// <summary>同一段里要用 TAKEW 收的，CHECKITEMW 只数收得走的那些，两边对得上。</summary>
        private bool TakesWorn() => ActList.Exists(act => act.Type == ActionType.OldGom && act.Params[0].Equals("TAKEW", StringComparison.OrdinalIgnoreCase));

        [OldGomCommand("TAKEON", 2, 2, "TAKEON 物品 位置")]
        [OldGomCommand("AUTOTAKEONITEM", 2, 2, "AUTOTAKEONITEM 物品 位置", Shared = true)]
        private void OldGomTakeOn(PlayerObject player, string[] p, string[] raw)
        {
            int slot = GomSlot(player, p[2]); //位置按 GOM 的编号：0 衣服、1 武器……
            if (slot < 0 || BagSlotTable.IsBagIndex(slot))
            {
                ScriptPoint.Reject($"没有“{p[2]}”这个装备位置");
                return;
            }
            if (FindGomItemInfo(p[1]) is not { } info) return;
            UserItem item = player.Info.Inventory.FirstOrDefault(i => i?.Info?.Index == info.Index);
            if (item == null) ScriptPoint.Reject($"背包里没有“{p[1]}”");
            else if (!player.GomEquip(item, slot)) ScriptPoint.Reject($"“{p[1]}”穿不到“{p[2]}”这个位置，请看等级、职业、性别和负重");
        }

        #endregion

        #region 临时属性

        [OldGomCommand("CHANGEHUMABILITY", 3, 4, "CHANGEHUMABILITY 属性(1到20) +|-|= 数值 [秒]")]
        private void OldGomChangeAbility(PlayerObject player, string[] p, string[] raw)
        {
            int seconds = 0;
            if (!int.TryParse(p[1], NumberStyles.None, CultureInfo.InvariantCulture, out int number) || number < 1 || number > PlayerObject.GomAbilityStats.Length)
                ScriptPoint.Reject($"属性要写 1 到 {PlayerObject.GomAbilityStats.Length}，现在是“{p[1]}”");
            else if (p[2] is not ("+" or "-" or "="))
                ScriptPoint.Reject($"操作符要写 + - =，现在是“{p[2]}”");
            else if (!int.TryParse(p[3], NumberStyles.None, CultureInfo.InvariantCulture, out int value))
                ScriptPoint.Reject($"数值要写 0 到 {int.MaxValue} 的整数，现在是“{p[3]}”");
            else if (p.Length > 4 && !int.TryParse(p[4], NumberStyles.None, CultureInfo.InvariantCulture, out seconds))
                ScriptPoint.Reject($"时间要写秒数，现在是“{p[4]}”");
            else if (!player.ChangeGomAbility(PlayerObject.GomAbilityStats[number - 1], p[2], value, seconds))
                ScriptPoint.Reject("同时生效的限时属性太多了，这一次没有加");
        }

        #endregion
    }
}
