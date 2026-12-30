using System.Globalization;
using System.Text.RegularExpressions;
using Server.MirDatabase;
using Server.MirEnvir;

namespace Server.MirObjects
{
    /// <summary>
    /// 物品附加属性读写 + 物品框（OK 框）脚本命令（claude/item-attr）。命令名照 GOM / 996 的写法，方便搬脚本。
    ///
    /// 位置：-1（或 OK框）= 物品框里的那件；0-13 / 武器 衣服 …… = 身上装备；14 以后 / 扩展位名字 = 扩展装备位。
    /// 属性：写中文名（攻击上限、生命、暴击、倍攻……）或 Stat 英文名或编号，和新属性命令一样。
    ///
    /// #IF
    ///   CHECKOKITEM [物品名]                           物品框里有东西（写了名字就要名字对上）
    ///   CHECKOKITEMTYPE 类型                           框里物品的类型：武器 衣服 头盔 项链 手镯 戒指 护身符 腰带 靴子 首饰 防具 装备……
    ///   CHECKITEMADDVALUE 位置 属性 比较符 数值         附加属性比较（没物品不成立）
    ///   CHECKITEMADDCOUNT 位置 比较符 数值              有几项附加属性
    /// #ACT
    ///   OPENITEMBOX @页面 [标题] [提示文字]             打开物品框。玩家放进物品后自动跑 @页面
    ///   CLOSEITEMBOX                                    关掉物品框
    ///   RETURNOKITEM                                    把框清空（物品一直在背包里，等于退回）
    ///   TAKEOKITEM                                      收走框里的物品（从背包删除，升星失败碎掉之类用）
    ///   CHANGEITEMADDVALUE 位置 属性 +|-|= 数值          改附加属性，数值可以写 5、U1、RANDOM(1,5)、1~5
    ///   GETITEMADDVALUE 位置 属性 变量                  附加属性写进变量（没物品写 -1）
    ///   GETITEMADDCOUNT 位置 变量                       附加属性条数写进变量（没物品写 -1）
    ///   CLEARITEMADDVALUE 位置 [属性]                   清一项附加属性；不写属性 = 全部清掉（洗练用）
    ///   RANDOMITEMADDVALUE 位置 属性1|属性2|... 条数 最小 最大
    ///                                                   从列出的属性里随机挑几条，每条加 最小~最大（鉴定、洗练用）
    ///   SETITEMIDENTIFY 位置 1|0                        设成已鉴定 / 未鉴定（需要鉴定的物品，未鉴定时客户端不显示附加属性）
    /// 文字里的变量：&lt;$OKITEMNAME&gt; &lt;$OKITEMTYPE&gt; &lt;$OKITEMADDLIST&gt; &lt;$OKITEMADDCOUNT&gt;
    ///   &lt;$ITEMADDVALUE(位置,属性)&gt; &lt;$ITEMADDLIST(位置)&gt; &lt;$ITEMADDCOUNT(位置)&gt; &lt;$ITEMNAMEAT(位置)&gt; &lt;$LASTRANDOMADD&gt;
    /// </summary>
    public partial class NPCSegment
    {
        private static readonly Regex ItemAddRandomRegex = new Regex(@"^(?:RANDOM|随机)\(\s*(-?\d+)\s*[,，]\s*(-?\d+)\s*\)$|^(-?\d+)\s*~\s*(-?\d+)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private bool ParseItemBoxCheck(string[] parts, string line)
        {
            switch (parts[0].ToUpper())
            {
                case "CHECKOKITEM":
                    CheckList.Add(new NPCChecks(CheckType.ItemBox, "OKITEM", parts.Length >= 2 ? parts[1] : string.Empty));
                    return true;

                case "CHECKOKITEMTYPE":
                    if (parts.Length < 2)
                    {
                        ItemBoxScriptError("CHECKOKITEMTYPE 少了类型", line);
                        CheckList.Add(new NPCChecks(CheckType.ItemBox, "FAIL"));
                        return true;
                    }
                    CheckList.Add(new NPCChecks(CheckType.ItemBox, "OKTYPE", parts[1]));
                    return true;

                case "CHECKNEWITEMVALUE":
                    if (parts.Length != 5 || !CheckNewStatOp(parts[3], line))
                    {
                        ItemBoxScriptError("CHECKNEWITEMVALUE 要写 位置 元素 比较符 数值", line);
                        CheckList.Add(new NPCChecks(CheckType.ItemBox, "FAIL"));
                    }
                    else CheckList.Add(new NPCChecks(CheckType.ItemBox, "CHECKNEWITEMVALUE", parts[1], parts[2], parts[3], parts[4]));
                    return true;

                case "CHECKITEMADDVALUEEX":
                    if (parts.Length is < 4 or > 5 || !CheckNewStatOp(parts[2], line))
                    {
                        ItemBoxScriptError("CHECKITEMADDVALUEEX 要写 位置 比较符 数值 [0或1]", line);
                        CheckList.Add(new NPCChecks(CheckType.ItemBox, "FAIL"));
                    }
                    else CheckList.Add(new NPCChecks(CheckType.ItemBox, "CHECKITEMADDVALUEEX", parts[1], parts[2], parts[3],
                        parts.Length == 5 ? parts[4] : "0"));
                    return true;

                case "CHECKITEMADDVALUE":
                    if (parts.Length < 5 || !CheckNewStatName(parts[2], line) || !CheckNewStatOp(parts[3], line))
                    {
                        if (parts.Length < 5) ItemBoxScriptError("CHECKITEMADDVALUE 要写 位置 属性 比较符 数值", line);
                        CheckList.Add(new NPCChecks(CheckType.ItemBox, "FAIL"));
                        return true;
                    }
                    CheckList.Add(new NPCChecks(CheckType.ItemBox, "ADDVALUE", parts[1], parts[2], parts[3], parts[4]));
                    return true;

                case "CHECKITEMADDCOUNT":
                    if (parts.Length < 4 || !CheckNewStatOp(parts[2], line))
                    {
                        if (parts.Length < 4) ItemBoxScriptError("CHECKITEMADDCOUNT 要写 位置 比较符 数值", line);
                        CheckList.Add(new NPCChecks(CheckType.ItemBox, "FAIL"));
                        return true;
                    }
                    CheckList.Add(new NPCChecks(CheckType.ItemBox, "ADDCOUNT", parts[1], parts[2], parts[3]));
                    return true;
            }
            return false;
        }

        private bool ParseItemBoxAct(List<NPCActions> acts, string[] parts, string line)
        {
            switch (parts[0].ToUpper())
            {
                case "OPENITEMBOX":
                    {
                        if (parts.Length < 2)
                        {
                            ItemBoxScriptError("OPENITEMBOX 要写放入后跑的页面，比如 OPENITEMBOX @鉴定放入", line);
                            return true;
                        }
                        string title = parts.Length >= 3 ? parts[2].Trim('"') : string.Empty;
                        string hint = parts.Length >= 4 ? string.Join(" ", parts, 3, parts.Length - 3).Trim('"') : string.Empty;
                        acts.Add(new NPCActions(ActionType.ItemBox, "OPEN", parts[1], title, hint));
                        return true;
                    }

                case "OPENMULTIITEMBOX":
                    if (parts.Length < 2 || !int.TryParse(parts[1], out int slots) ||
                        slots < 2 || slots > ItemBoxSlotLimits.MaxSlots)
                    {
                        return InvalidCost(acts, $"OPENMULTIITEMBOX 需要 2 至 {ItemBoxSlotLimits.MaxSlots} 个格子");
                    }
                    string multiTitle = parts.Length >= 3 ? parts[2].Trim('"') : string.Empty;
                    string multiHint = parts.Length >= 4 ? string.Join(" ", parts, 3, parts.Length - 3).Trim('"') : string.Empty;
                    acts.Add(new NPCActions(ActionType.ItemBox, "OPENMULTI", parts[1], multiTitle, multiHint));
                    return true;

                case "CLOSEITEMBOX":
                    acts.Add(new NPCActions(ActionType.ItemBox, "CLOSE"));
                    return true;

                case "RETURNOKITEM":
                case "TAKEOKITEM":
                    string slot = parts.Length >= 2 ? parts[1] : "BOX1";
                    if (parts[0].Equals("TAKEOKITEM", StringComparison.OrdinalIgnoreCase) &&
                        (parts.Length > 2 || !ItemBoxSystem.TryGetBoxSlot(slot, out _)))
                        return InvalidCost(acts, $"收取位置请写 BOX1 至 BOX{ItemBoxSlotLimits.MaxSlots}");
                    if (!ItemBoxSystem.TryGetBoxSlot(slot, out _))
                    {
                        ItemBoxScriptError($"物品框位置请写 BOX1 至 BOX{ItemBoxSlotLimits.MaxSlots}。", line);
                        return true;
                    }
                    string action = parts[0].Equals("RETURNOKITEM", StringComparison.OrdinalIgnoreCase) ? "RETURN" : "TAKE";
                    acts.Add(new NPCActions(ActionType.ItemBox, action, slot));
                    return true;

                case "SETNEWITEMVALUEEX":
                    if (parts.Length != 6 || parts[3] is not ("+" or "-" or "="))
                        ItemBoxScriptError("SETNEWITEMVALUEEX 要写 装备位置 元素 +|-|= 数值 秒数", line);
                    else acts.Add(new NPCActions(ActionType.ItemBox, ["SETNEWITEMVALUEEX", .. parts[1..]]));
                    return true;

                case "SETNEWITEMVALUE":
                    if (parts.Length != 5 || parts[3] is not ("+" or "-" or "="))
                    {
                        ScriptPoint.Reject("SETNEWITEMVALUE 要写 位置 元素 +|-|= 数值");
                        // 保留命令位置，付费确认时要在收取之前拦住这一段。
                        acts.Add(new NPCActions(ActionType.ItemBox, "INVALIDUPGRADE"));
                    }
                    else acts.Add(new NPCActions(ActionType.ItemBox, "SETNEWITEMVALUE", parts[1], parts[2], parts[3], parts[4]));
                    return true;

                case "CHANGEITEMADDVALUE":
                    if (parts.Length < 5 || !CheckNewStatName(parts[2], line))
                    {
                        if (parts.Length < 5) ItemBoxScriptError("CHANGEITEMADDVALUE 要写 位置 属性 +|-|= 数值", line);
                        return true;
                    }
                    if (parts[3] != "+" && parts[3] != "-" && parts[3] != "=")
                    {
                        ItemBoxScriptError("CHANGEITEMADDVALUE 的操作符只能写 + - =", line);
                        return true;
                    }
                    acts.Add(new NPCActions(ActionType.ItemBox, "CHANGE", parts[1], parts[2], parts[3], parts[4]));
                    return true;

                case "GETITEMADDVALUE":
                    {
                        if (parts.Length < 4 || !CheckNewStatName(parts[2], line))
                        {
                            if (parts.Length < 4) ItemBoxScriptError("GETITEMADDVALUE 要写 位置 属性 变量", line);
                            return true;
                        }
                        string spec = NewStatVarSpec(parts, 3, line);
                        if (spec == null) return true;
                        acts.Add(new NPCActions(ActionType.ItemBox, "GET", parts[1], parts[2], spec));
                        return true;
                    }

                case "GETITEMADDCOUNT":
                    {
                        if (parts.Length < 3)
                        {
                            ItemBoxScriptError("GETITEMADDCOUNT 要写 位置 变量", line);
                            return true;
                        }
                        string spec = NewStatVarSpec(parts, 2, line);
                        if (spec == null) return true;
                        acts.Add(new NPCActions(ActionType.ItemBox, "GETCOUNT", parts[1], spec));
                        return true;
                    }

                case "CLEARITEMADDVALUE":
                    if (parts.Length < 2 || (parts.Length >= 3 && !CheckNewStatName(parts[2], line)))
                    {
                        if (parts.Length < 2) ItemBoxScriptError("CLEARITEMADDVALUE 要写位置", line);
                        return true;
                    }
                    acts.Add(new NPCActions(ActionType.ItemBox, "CLEAR", parts[1], parts.Length >= 3 ? parts[2] : string.Empty));
                    return true;

                case "RANDOMITEMADDVALUE":
                    {
                        if (parts.Length < 6)
                        {
                            ItemBoxScriptError("RANDOMITEMADDVALUE 要写 位置 属性1|属性2 条数 最小 最大", line);
                            return true;
                        }
                        foreach (string name in parts[2].Split('|', StringSplitOptions.RemoveEmptyEntries))
                            if (!CheckNewStatName(name, line)) return true;
                        acts.Add(new NPCActions(ActionType.ItemBox, "RANDOM", parts[1], parts[2], parts[3], parts[4], parts[5]));
                        return true;
                    }

                case "SETITEMIDENTIFY":
                    acts.Add(new NPCActions(ActionType.ItemBox, "IDENTIFY", parts.Length >= 2 ? parts[1] : "-1", parts.Length >= 3 ? parts[2] : "1"));
                    return true;
            }
            return false;
        }

        private static void ItemBoxScriptError(string what, string line)
        {
            MessageQueue.Enqueue(string.Format("物品框脚本：{0}：{1}", what, line));
        }

        /// <summary>数值：整数、变量，或 RANDOM(1,5) / 随机(1,5) / 1~5 随机。</summary>
        private static bool TryItemAddInt(PlayerObject player, string text, out int value)
        {
            string v = ScriptVars.ResolveValue(player, text ?? string.Empty).Trim();
            Match m = ItemAddRandomRegex.Match(v);
            if (m.Success)
            {
                value = 0;
                if (!int.TryParse(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[3].Value,
                        NumberStyles.Integer, CultureInfo.InvariantCulture, out int a) ||
                    !int.TryParse(m.Groups[2].Success ? m.Groups[2].Value : m.Groups[4].Value,
                        NumberStyles.Integer, CultureInfo.InvariantCulture, out int b)) return false;
                value = ItemBoxSystem.RollInclusive(a, b);
                return true;
            }
            return TryNewStatInt(player, v, out value);
        }

        private bool RunItemBoxCheck(PlayerObject player, IList<string> p)
        {
            if (player == null || p.Count < 1) return false;

            switch (p[0])
            {
                case "OKITEM":
                    {
                        UserItem item = ItemBoxSystem.GetBoxItem(player);
                        if (item == null) return false;
                        string name = p.Count >= 2 ? p[1].Trim() : string.Empty;
                        return name.Length == 0
                            || string.Equals(item.Info.Name, name, StringComparison.OrdinalIgnoreCase)
                            || string.Equals(item.Info.FriendlyName, name, StringComparison.OrdinalIgnoreCase);
                    }

                case "OKTYPE":
                    {
                        UserItem item = ItemBoxSystem.GetBoxItem(player);
                        return item != null && p.Count >= 2 && ItemBoxSystem.TypeMatches(item.Info, p[1]);
                    }

                case "CHECKNEWITEMVALUE":
                    return CheckEtItemElement(player, p);

                case "CHECKITEMADDVALUEEX":
                    return CheckEtItemElementSum(player, p);

                case "ADDVALUE":
                    {
                        if (p.Count < 5 || !NewStatInfo.TryParse(p[2], out Stat stat) || !TryNewStatInt(player, p[4], out int right)) return false;
                        UserItem item = ItemBoxSystem.GetItem(player, p[1], out _);
                        return item != null && ScriptVars.Compare(p[3], item.AddedStats[stat], right);
                    }

                case "ADDCOUNT":
                    {
                        if (p.Count < 4 || !TryNewStatInt(player, p[3], out int right)) return false;
                        int count = ItemBoxSystem.Count(player, p[1]);
                        return count >= 0 && ScriptVars.Compare(p[2], count, right);
                    }
            }
            return false;
        }

        private void RunItemBoxAct(PlayerObject player, IList<string> p)
        {
            if (player == null || p.Count < 1) return;

            switch (p[0])
            {
                case "OPEN":
                    ItemBoxSystem.Open(player, p.Count >= 2 ? p[1] : string.Empty, p.Count >= 3 ? p[2] : string.Empty, p.Count >= 4 ? p[3] : string.Empty);
                    return;

                case "OPENMULTI":
                    if (int.TryParse(p[1], out int slots)) ItemBoxSystem.OpenMultiple(player, slots, p[2], p[3]);
                    return;

                case "CLOSE":
                    ItemBoxSystem.Close(player);
                    return;

                case "RETURN":
                    if (ItemBoxSystem.TryGetBoxSlot(p[1], out int returnSlot))
                        ItemBoxSystem.ReturnItem(player, returnSlot);
                    return;

                case "TAKE":
                    if (!ItemBoxSystem.TryGetBoxSlot(p[1], out int takeSlot) ||
                        !ItemBoxSystem.TakeItem(player, Key, takeSlot))
                        ScriptPoint.RejectCost("物品框中没有可收取的物品");
                    return;

                case "SETNEWITEMVALUEEX":
                    SetEtTimedItemElement(player, p);
                    return;

                case "SETNEWITEMVALUE":
                    ChangeEtItemElement(player, p);
                    return;

                case "CHANGE":
                    {
                        if (p.Count < 5 || !NewStatInfo.TryParse(p[2], out Stat stat)) return;
                        if (!TryItemAddInt(player, p[4], out int value))
                        {
                            MessageQueue.Enqueue(string.Format("物品框脚本：数值 {0} 不是整数，页面 {1}", p[4], Key));
                            return;
                        }
                        if (ItemBoxSystem.Change(player, p[1], stat, p[3], value, Key) == null)
                            MessageQueue.Enqueue(string.Format("物品框脚本：位置 {0} 没有物品或位置写错，页面 {1}", p[1], Key));
                        else
                            player.NPCData["LASTRANDOMADD"] = ItemBoxSystem.FormatStat(stat, value);
                        return;
                    }

                case "GET":
                    {
                        if (p.Count < 4 || !NewStatInfo.TryParse(p[2], out Stat stat)) return;
                        UserItem item = ItemBoxSystem.GetItem(player, p[1], out _);
                        int value = item?.AddedStats[stat] ?? -1;
                        ScriptVars.Act(player, new List<string> { "=", p[3], value.ToString(CultureInfo.InvariantCulture) }, Key);
                        return;
                    }

                case "GETCOUNT":
                    {
                        if (p.Count < 3) return;
                        ScriptVars.Act(player, new List<string> { "=", p[2], ItemBoxSystem.Count(player, p[1]).ToString(CultureInfo.InvariantCulture) }, Key);
                        return;
                    }

                case "CLEAR":
                    {
                        Stat? stat = null;
                        if (p.Count >= 3 && p[2].Length > 0)
                        {
                            if (!NewStatInfo.TryParse(p[2], out Stat s)) return;
                            stat = s;
                        }
                        if (!ItemBoxSystem.Clear(player, p[1], stat, Key))
                            MessageQueue.Enqueue(string.Format("物品框脚本：位置 {0} 没有物品或位置写错，页面 {1}", p[1], Key));
                        return;
                    }

                case "RANDOM":
                    {
                        if (p.Count < 6) return;
                        List<Stat> stats = new List<Stat>();
                        foreach (string name in p[2].Split('|', StringSplitOptions.RemoveEmptyEntries))
                            if (NewStatInfo.TryParse(name, out Stat s)) stats.Add(s);

                        if (!TryItemAddInt(player, p[3], out int count) || !TryItemAddInt(player, p[4], out int min) || !TryItemAddInt(player, p[5], out int max))
                        {
                            MessageQueue.Enqueue(string.Format("物品框脚本：RANDOMITEMADDVALUE 条数或数值不是整数，页面 {0}", Key));
                            return;
                        }

                        string text = ItemBoxSystem.Random(player, p[1], stats, count, min, max, Key);
                        if (text == null)
                            MessageQueue.Enqueue(string.Format("物品框脚本：位置 {0} 没有物品或位置写错，页面 {1}", p[1], Key));
                        else
                            player.NPCData["LASTRANDOMADD"] = text.Length == 0 ? "无" : text;
                        return;
                    }

                case "IDENTIFY":
                    {
                        string flag = p.Count >= 3 ? ScriptVars.ResolveValue(player, p[2]).Trim() : "1";
                        bool identified;
                        switch (flag.ToUpperInvariant())
                        {
                            case "1": case "TRUE": case "ON": case "是": case "开": identified = true; break;
                            case "0": case "FALSE": case "OFF": case "否": case "关": identified = false; break;
                            default: return;
                        }
                        if (!ItemBoxSystem.SetIdentified(player, p.Count >= 2 ? p[1] : "-1", identified))
                            MessageQueue.Enqueue(string.Format("物品框脚本：位置 {0} 没有物品或位置写错，页面 {1}", p.Count >= 2 ? p[1] : "-1", Key));
                        return;
                    }
            }
        }
    }
}
