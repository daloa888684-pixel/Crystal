using System.Globalization;
using Server.MirEnvir;

namespace Server.MirObjects
{
    /// <summary>
    /// 新属性脚本命令（claude/new-stats）。属性名写中文名（倍攻、切割……原有的攻击上限、生命也认）或 Stat 英文名。
    /// 装备位置写法和强化一样：武器 衣服 头盔 项链 左手镯 右手镯 左戒指 右戒指 腰带 靴子 护身符 宝石 坐骑，或 0-13。
    ///
    /// #IF
    ///   CHECKSTAT 属性 比较符 数值              人物当前合计属性（装备+buff+其它）
    ///   CHECKITEMSTAT 位置 属性 比较符 数值      身上装备的“附加属性”（没穿装备时不成立）
    /// #ACT
    ///   SETITEMSTAT 位置 属性 数值               设置装备附加属性（写 0 清掉这一项）
    ///   ADDITEMSTAT 位置 属性 数值               装备附加属性加减（负数是减）
    ///   CLEARITEMSTAT 位置 [属性]                清掉一项附加属性；不写属性 = 清掉这件装备全部附加属性（洗练用，小心）
    ///   GETSTAT 属性 变量                        人物合计属性写进变量（U1 或 HUMAN 名字）
    ///   GETITEMSTAT 位置 属性 变量               装备附加属性写进变量（没穿写 -1）
    ///   ADDSTATBUFF 属性 数值 [秒数]             属性 buff（同一个 buff 可放多种属性；数值 0 去掉这项；秒数不写/0 = 沿用或长期）
    ///   CLEARSTATBUFF                            去掉属性 buff
    /// 比较符：= != &gt; &lt; &gt;= &lt;=。数值可以写变量（U1、%A0 之类）。
    /// “附加属性”是 UserItem.AddedStats，和物品资料里的基础属性分开存，脚本只改附加属性。
    /// </summary>
    public partial class NPCSegment
    {
        private bool ParseNewStatCheck(string[] parts, string line)
        {
            switch (parts[0].ToUpper())
            {
                case "CHECKSTAT":
                    if (parts.Length < 4 || !CheckNewStatName(parts[1], line) || !CheckNewStatOp(parts[2], line))
                    {
                        CheckList.Add(new NPCChecks(CheckType.NewStat, "FAIL")); //写错了就让这条检查不成立，免得条件被跳过
                        return true;
                    }
                    CheckList.Add(new NPCChecks(CheckType.NewStat, "STAT", parts[1], parts[2], parts[3]));
                    return true;

                case "CHECKITEMSTAT":
                    if (parts.Length < 5 || !CheckNewStatName(parts[2], line) || !CheckNewStatOp(parts[3], line))
                    {
                        CheckList.Add(new NPCChecks(CheckType.NewStat, "FAIL"));
                        return true;
                    }
                    CheckList.Add(new NPCChecks(CheckType.NewStat, "ITEM", parts[1], parts[2], parts[3], parts[4]));
                    return true;
            }
            return false;
        }

        private bool ParseNewStatAct(List<NPCActions> acts, string[] parts, string line)
        {
            switch (parts[0].ToUpper())
            {
                case "ADDHUMNEWVALUE":
                    if (parts.Length is 4 or 5 && parts[2] is ("+" or "-" or "="))
                        acts.Add(new NPCActions(ActionType.NewStat, ["ADDHUMNEWVALUE", .. parts[1..]]));
                    else MessageQueue.Enqueue($"ADDHUMNEWVALUE 要写 元素 +|-|= 数值 [秒数]：{line}");
                    return true;

                case "CHANGEHUMNEWVALUE":
                    if (parts.Length == 5)
                        acts.Add(new NPCActions(ActionType.NewStat, ["CHANGEHUMNEWVALUE", .. parts[1..]]));
                    else MessageQueue.Enqueue($"CHANGEHUMNEWVALUE 要写 元素 百分比 秒数 威力倍数：{line}");
                    return true;

                case "SETITEMSTAT":
                case "ADDITEMSTAT":
                    if (parts.Length < 4 || !CheckNewStatName(parts[2], line)) return true;
                    acts.Add(new NPCActions(ActionType.NewStat, parts[0].ToUpper() == "SETITEMSTAT" ? "SETITEM" : "ADDITEM", parts[1], parts[2], parts[3]));
                    return true;

                case "CLEARITEMSTAT":
                    if (parts.Length < 2 || (parts.Length >= 3 && !CheckNewStatName(parts[2], line))) return true;
                    acts.Add(new NPCActions(ActionType.NewStat, "CLEARITEM", parts[1], parts.Length >= 3 ? parts[2] : string.Empty));
                    return true;

                case "GETSTAT":
                    {
                        if (parts.Length < 3 || !CheckNewStatName(parts[1], line)) return true;
                        string spec = NewStatVarSpec(parts, 2, line);
                        if (spec == null) return true;
                        acts.Add(new NPCActions(ActionType.NewStat, "GETSTAT", parts[1], spec));
                        return true;
                    }

                case "GETITEMSTAT":
                    {
                        if (parts.Length < 4 || !CheckNewStatName(parts[2], line)) return true;
                        string spec = NewStatVarSpec(parts, 3, line);
                        if (spec == null) return true;
                        acts.Add(new NPCActions(ActionType.NewStat, "GETITEM", parts[1], parts[2], spec));
                        return true;
                    }

                case "ADDSTATBUFF":
                    if (parts.Length < 3 || !CheckNewStatName(parts[1], line)) return true;
                    acts.Add(new NPCActions(ActionType.NewStat, "BUFF", parts[1], parts[2], parts.Length >= 4 ? parts[3] : "0"));
                    return true;

                case "CLEARSTATBUFF":
                    acts.Add(new NPCActions(ActionType.NewStat, "CLEARBUFF"));
                    return true;
            }
            return false;
        }

        /// <summary>变量写法：U1 这种一个词，或 HUMAN 名字 / GLOBAL 名字 两个词。</summary>
        private string NewStatVarSpec(string[] parts, int index, string line)
        {
            if (parts.Length >= index + 2 && ScriptVars.TryParseScope(parts[index], out _))
                return parts[index].ToUpper() + " " + parts[index + 1];
            if (ScriptVars.TryParseVar(parts[index], out _))
                return parts[index];

            MessageQueue.Enqueue(string.Format("新属性脚本：{0} 不是能写的变量（要写 U1 这种，或 HUMAN 名字）：{1}", parts[index], line));
            return null;
        }

        private bool CheckNewStatName(string name, string line)
        {
            //名字里带变量（%A0、<$...>）的到运行时再认
            if (name.Contains("%") || name.Contains("<$") || NewStatInfo.TryParse(name, out _)) return true;
            MessageQueue.Enqueue(string.Format("新属性脚本：不认识的属性名 {0}：{1}", name, line));
            return false;
        }

        private bool CheckNewStatOp(string op, string line)
        {
            if (ScriptVars.IsCompareOp(op)) return true;
            MessageQueue.Enqueue(string.Format("新属性脚本：比较符 {0} 不对，只能用 = != > < >= <=：{1}", op, line));
            return false;
        }

        private static bool TryNewStatInt(PlayerObject player, string text, out int value)
        {
            string v = ScriptVars.ResolveValue(player, text ?? string.Empty).Trim();
            if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out value)) return true;
            if (long.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out long l))
            {
                value = (int)Math.Max(int.MinValue, Math.Min(int.MaxValue, l));
                return true;
            }
            return false;
        }

        /// <summary>运行 #IF 检查，成立返回 true。</summary>
        private bool RunNewStatCheck(PlayerObject player, IList<string> p)
        {
            if (player == null || p.Count < 4) return false;

            if (p[0] == "STAT")
            {
                if (!NewStatInfo.TryParse(p[1], out Stat stat) || !TryNewStatInt(player, p[3], out int right)) return false;
                return ScriptVars.Compare(p[2], player.Stats[stat], right);
            }

            if (p[0] == "ITEM" && p.Count >= 5)
            {
                if (!NewStatInfo.TryParse(p[2], out Stat stat) || !TryNewStatInt(player, p[4], out int right)) return false;
                int? left = NewStatSystem.GetEquippedStat(player, p[1], stat);
                return left.HasValue && ScriptVars.Compare(p[3], left.Value, right);
            }

            return false;
        }

        /// <summary>运行 #ACT 命令。</summary>
        private void RunNewStatAct(PlayerObject player, IList<string> p)
        {
            if (player == null || p.Count < 1) return;

            switch (p[0])
            {
                case "ADDHUMNEWVALUE":
                    AddEtPlayerElement(player, p);
                    return;

                case "CHANGEHUMNEWVALUE":
                    ChangeEtLegacyPlayerElement(player, p);
                    return;

                case "SETITEM":
                case "ADDITEM":
                    {
                        if (p.Count < 4 || !NewStatInfo.TryParse(p[2], out Stat stat)) return;
                        if (!TryNewStatInt(player, p[3], out int value))
                        {
                            MessageQueue.Enqueue(string.Format("新属性脚本：数值 {0} 不是整数，页面 {1}", p[3], Key));
                            return;
                        }
                        if (!NewStatSystem.SetEquippedStat(player, p[1], stat, value, p[0] == "ADDITEM"))
                            MessageQueue.Enqueue(string.Format("新属性脚本：位置 {0} 没有装备或位置写错，页面 {1}", p[1], Key));
                        return;
                    }

                case "CLEARITEM":
                    {
                        Stat? stat = null;
                        if (p.Count >= 3 && p[2].Length > 0)
                        {
                            if (!NewStatInfo.TryParse(p[2], out Stat s)) return;
                            stat = s;
                        }
                        if (!NewStatSystem.ClearEquippedStat(player, p[1], stat))
                            MessageQueue.Enqueue(string.Format("新属性脚本：位置 {0} 没有装备或位置写错，页面 {1}", p[1], Key));
                        return;
                    }

                case "GETSTAT":
                    {
                        if (p.Count < 3 || !NewStatInfo.TryParse(p[1], out Stat stat)) return;
                        ScriptVars.Act(player, new List<string> { "=", p[2], player.Stats[stat].ToString(CultureInfo.InvariantCulture) }, Key);
                        return;
                    }

                case "GETITEM":
                    {
                        if (p.Count < 4 || !NewStatInfo.TryParse(p[2], out Stat stat)) return;
                        int value = NewStatSystem.GetEquippedStat(player, p[1], stat) ?? -1;
                        ScriptVars.Act(player, new List<string> { "=", p[3], value.ToString(CultureInfo.InvariantCulture) }, Key);
                        return;
                    }

                case "BUFF":
                    {
                        if (p.Count < 4 || !NewStatInfo.TryParse(p[1], out Stat stat)) return;
                        if (!TryNewStatInt(player, p[2], out int value) || !TryNewStatInt(player, p[3], out int seconds))
                        {
                            MessageQueue.Enqueue(string.Format("新属性脚本：ADDSTATBUFF 数值或秒数不是整数，页面 {0}", Key));
                            return;
                        }
                        NewStatSystem.SetBuffStat(player, stat, value, Math.Max(0, seconds));
                        return;
                    }

                case "CLEARBUFF":
                    NewStatSystem.ClearBuff(player);
                    return;
            }
        }
    }
}
