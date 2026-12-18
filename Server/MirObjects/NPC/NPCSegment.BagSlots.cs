using Server.MirEnvir;

namespace Server.MirObjects
{
    /// <summary>
    /// 背包侧边专属格的脚本命令（feature: claude/bag-side-slots，实现在 Server/MirEnvir/BagSlotConfig.cs）。英文命令和中文命令都认。
    /// 位置：BagSlots.ini 里的格子名（如 灵符），或 专属1-专属12。
    /// #IF：
    ///   CHECKBAGSLOT 位置                 这个专属格里有没有放东西
    ///   CHECKBAGSLOT 位置 物品名          这个专属格里放的是不是这件（内部名或中文名）
    ///   CHECKBAGSLOTCOUNT 比较符 数量     专属格一共放了几件（比较符 &gt; &lt; == = &gt;= &lt;= !=）
    /// #ACT：
    ///   GIVEBAGSLOT 位置 物品名           给一件新物品并直接放进专属格（位置写 * = 自动找能放的格子；格子原来有东西会换回背包）
    ///   TAKEBAGSLOT 位置                  收走专属格里的物品（直接删除）
    /// 取值：&lt;$BAGSLOT(位置)&gt; 格子里物品的名字，&lt;$BAGSLOTCOUNT&gt; 一共放了几件。
    /// </summary>
    public partial class NPCSegment
    {
        private bool ParseBagSlotCheck(string[] parts)
        {
            switch (parts[0].ToUpper())
            {
                case "CHECKBAGSLOT":
                case "检查专属格":
                    if (parts.Length < 2) return BadBagSlot(parts, "CHECKBAGSLOT 位置 [物品名]");
                    CheckList.Add(new NPCChecks(CheckType.BagSlot, "ITEM", parts[1], parts.Length > 2 ? string.Join(" ", parts.Skip(2)) : string.Empty));
                    return true;
                case "CHECKBAGSLOTCOUNT":
                case "检查专属格数量":
                    if (parts.Length < 3) return BadBagSlot(parts, "CHECKBAGSLOTCOUNT 比较符 数量");
                    CheckList.Add(new NPCChecks(CheckType.BagSlot, "COUNT", parts[1], parts[2]));
                    return true;
            }
            return false;
        }

        private bool ParseBagSlotAct(List<NPCActions> acts, string[] parts)
        {
            switch (parts[0].ToUpper())
            {
                case "GIVEBAGSLOT":
                case "给专属格物品":
                    if (parts.Length < 3) return BadBagSlot(parts, "GIVEBAGSLOT 位置 物品名");
                    acts.Add(new NPCActions(ActionType.BagSlot, new[] { "GIVE" }.Concat(parts.Skip(1)).ToArray()));
                    return true;
                case "TAKEBAGSLOT":
                case "收专属格物品":
                    if (parts.Length < 2) return BadBagSlot(parts, "TAKEBAGSLOT 位置");
                    acts.Add(new NPCActions(ActionType.BagSlot, "TAKE", parts[1]));
                    return true;
            }
            return false;
        }

        /// <summary>执行 CheckType.BagSlot，条件成立返回 true。</summary>
        private bool RunBagSlotCheck(PlayerObject player, IList<string> param)
        {
            if (player == null || param.Count < 2) return false;
            switch (param[0])
            {
                case "ITEM":
                    {
                        UserItem item = BagSlotConfig.GetItem(player, param[1]);
                        string name = param.Count > 2 ? param[2] : string.Empty;
                        if (string.IsNullOrWhiteSpace(name)) return item != null;
                        return BagSlotConfig.NameMatches(item, name);
                    }
                case "COUNT":
                    {
                        if (param.Count < 3 || !int.TryParse(param[2], out int count)) return false;
                        try
                        {
                            string op = param[1] == "=" ? "==" : param[1]; //写 = 也认
                            return Compare(op, BagSlotConfig.CountUsed(player), count);
                        }
                        catch (ArgumentException)
                        {
                            MessageQueue.Enqueue(string.Format("CHECKBAGSLOTCOUNT 比较符写错了：{0}（脚本 {1}）", param[1], Key));
                            return false;
                        }
                    }
            }
            return false;
        }

        private static bool BadBagSlot(string[] parts, string usage)
        {
            MessageQueue.Enqueue(string.Format("背包专属格脚本命令参数不够：{0}（写法：{1}）", string.Join(" ", parts), usage));
            return true;
        }
    }
}
