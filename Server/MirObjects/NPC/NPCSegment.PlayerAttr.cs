using System.Globalization;
using Server.MirEnvir;

namespace Server.MirObjects
{
    /// <summary>
    /// 人物属性读写 + 自定义 BUFF 的脚本命令（claude/player-attr-buff）。逻辑在 Server\MirEnvir\PlayerAttrSystem.cs。
    /// BUFF 写编号或 CustomBuffs.ini 里的名称；属性名和 GETSTAT 一样（中文名或 Stat 英文名）；
    /// 来源是自己起的名字（修炼、丹药、VIP……），同一来源的属性可以一起清掉。数值、秒数都可以写变量（U1、%A0）。
    ///
    /// #IF
    ///   CHECKCUSTOMBUFF 编号                        身上有这个 BUFF
    ///   CHECKCUSTOMBUFFLAYER 编号 比较符 层数        没有这个 BUFF 时层数按 0 算
    ///   CHECKCUSTOMBUFFTIME 编号 比较符 秒数         剩余秒数；没有 = 0，永久 = 999999999
    ///   CHECKHUMSTAT 来源 属性 比较符 数值           脚本加的某来源属性；来源写 * = 所有来源合计
    /// #ACT
    ///   ADDCUSTOMBUFF 编号 [秒数] [层数]             秒数不写/0 = 配置时长，-1 = 永久；层数不写 = 1
    ///   DELCUSTOMBUFF 编号|ALL                       删 BUFF（会跑 [@_BuffEnd]）
    ///   DELCUSTOMBUFFLAYER 编号 [层数]               减层，减到 0 删掉
    ///   SETCUSTOMBUFFSTAT 编号 属性 数值             单独改身上这个 BUFF 的一项属性（不乘层数，写 0 去掉），比如按等级给不同加成
    ///   GETCUSTOMBUFFTIME 编号 变量                  剩余秒数写进变量
    ///   GETCUSTOMBUFFLAYER 编号 变量                 层数写进变量
    ///   ADDHUMSTAT 来源 属性 数值                    人物属性加减（永久，存档）；防御/魔御/攻击/魔法/道术 可写 下限-上限
    ///   SETHUMSTAT 来源 属性 数值                    人物属性设成这个数（0 = 去掉）
    ///   CLEARHUMSTAT 来源 [属性]                     清掉这个来源（或其中一项）；来源写 * = 所有来源
    ///   GETHUMSTAT 来源 属性 变量                    读某来源属性写进变量
    /// 人物合计属性读写用已有的 GETSTAT / CHECKSTAT（claude/new-stats）。
    /// </summary>
    public partial class NPCSegment
    {
        private static bool TryPlayerAttrInt(PlayerObject player, string text, out int value) =>
            int.TryParse(ScriptVars.ResolveValue(player, text ?? string.Empty), NumberStyles.Integer, CultureInfo.InvariantCulture, out value);

        private bool ParsePlayerAttrCheck(string[] parts, string line)
        {
            switch (parts[0].ToUpper())
            {
                case "CHECKCUSTOMBUFF":
                    if (parts.Length < 2) return FailPlayerAttrCheck(line);
                    CheckList.Add(new NPCChecks(CheckType.PlayerAttr, "HAS", parts[1]));
                    return true;

                case "CHECKCUSTOMBUFFLAYER":
                case "CHECKCUSTOMBUFFTIME":
                    if (parts.Length < 4 || !CheckNewStatOp(parts[2], line)) return FailPlayerAttrCheck(line);
                    CheckList.Add(new NPCChecks(CheckType.PlayerAttr, parts[0].ToUpper() == "CHECKCUSTOMBUFFLAYER" ? "LAYER" : "TIME", parts[1], parts[2], parts[3]));
                    return true;

                case "CHECKHUMSTAT":
                    if (parts.Length < 5 || !CheckNewStatName(parts[2], line) || !CheckNewStatOp(parts[3], line)) return FailPlayerAttrCheck(line);
                    CheckList.Add(new NPCChecks(CheckType.PlayerAttr, "HUMSTAT", parts[1], parts[2], parts[3], parts[4]));
                    return true;
            }
            return false;
        }

        /// <summary>写错的检查让它不成立，免得条件被跳过。</summary>
        private bool FailPlayerAttrCheck(string line)
        {
            MessageQueue.Enqueue("人物属性/自定义BUFF脚本：检查写错了：" + line);
            CheckList.Add(new NPCChecks(CheckType.PlayerAttr, "FAIL"));
            return true;
        }

        private bool ParsePlayerAttrAct(List<NPCActions> acts, string[] parts, string line)
        {
            string cmd = parts[0].ToUpper();
            switch (cmd)
            {
                case "ADDCUSTOMBUFF":
                    if (parts.Length < 2) return BadPlayerAttrAct(line);
                    acts.Add(new NPCActions(ActionType.PlayerAttr, "ADD", parts[1], parts.Length >= 3 ? parts[2] : "0", parts.Length >= 4 ? parts[3] : "1"));
                    return true;

                case "DELCUSTOMBUFF":
                    if (parts.Length < 2) return BadPlayerAttrAct(line);
                    acts.Add(new NPCActions(ActionType.PlayerAttr, "DEL", parts[1]));
                    return true;

                case "DELCUSTOMBUFFLAYER":
                    if (parts.Length < 2) return BadPlayerAttrAct(line);
                    acts.Add(new NPCActions(ActionType.PlayerAttr, "DELLAYER", parts[1], parts.Length >= 3 ? parts[2] : "1"));
                    return true;

                case "SETCUSTOMBUFFSTAT":
                    if (parts.Length < 4 || !CheckNewStatName(parts[2], line)) return BadPlayerAttrAct(line);
                    acts.Add(new NPCActions(ActionType.PlayerAttr, "BUFFSTAT", parts[1], parts[2], parts[3]));
                    return true;

                case "GETCUSTOMBUFFTIME":
                case "GETCUSTOMBUFFLAYER":
                    {
                        if (parts.Length < 3) return BadPlayerAttrAct(line);
                        string spec = NewStatVarSpec(parts, 2, line);
                        if (spec == null) return true;
                        acts.Add(new NPCActions(ActionType.PlayerAttr, cmd == "GETCUSTOMBUFFTIME" ? "GETTIME" : "GETLAYER", parts[1], spec));
                        return true;
                    }

                case "ADDHUMSTAT":
                case "SETHUMSTAT":
                    if (parts.Length < 4 || !CheckNewStatName(parts[2], line)) return BadPlayerAttrAct(line);
                    acts.Add(new NPCActions(ActionType.PlayerAttr, cmd == "ADDHUMSTAT" ? "ADDHUM" : "SETHUM", parts[1], parts[2], parts[3]));
                    return true;

                case "CLEARHUMSTAT":
                    if (parts.Length < 2 || (parts.Length >= 3 && !CheckNewStatName(parts[2], line))) return BadPlayerAttrAct(line);
                    acts.Add(new NPCActions(ActionType.PlayerAttr, "CLEARHUM", parts[1], parts.Length >= 3 ? parts[2] : string.Empty));
                    return true;

                case "GETHUMSTAT":
                    {
                        if (parts.Length < 4 || !CheckNewStatName(parts[2], line)) return BadPlayerAttrAct(line);
                        string spec = NewStatVarSpec(parts, 3, line);
                        if (spec == null) return true;
                        acts.Add(new NPCActions(ActionType.PlayerAttr, "GETHUM", parts[1], parts[2], spec));
                        return true;
                    }
            }
            return false;
        }

        private bool BadPlayerAttrAct(string line)
        {
            MessageQueue.Enqueue("人物属性/自定义BUFF脚本：命令写错了，已跳过：" + line);
            return true;
        }

        private bool RunPlayerAttrCheck(PlayerObject player, IList<string> p)
        {
            if (player == null || p.Count < 2) return false;

            switch (p[0])
            {
                case "HAS":
                    return PlayerAttrSystem.HasBuff(player, p[1]);

                case "LAYER":
                case "TIME":
                    {
                        if (p.Count < 4 || !long.TryParse(ScriptVars.ResolveValue(player, p[3]).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long right)) return false;
                        long left = p[0] == "LAYER" ? PlayerAttrSystem.GetLayers(player, p[1]) : PlayerAttrSystem.GetRemainSeconds(player, p[1]);
                        return ScriptVars.Compare(p[2], left, right);
                    }

                case "HUMSTAT":
                    {
                        if (p.Count < 5 || !NewStatInfo.TryParse(p[2], out Stat stat) || !TryPlayerAttrInt(player, p[4], out int right)) return false;
                        return ScriptVars.Compare(p[3], PlayerAttrSystem.GetSource(player, p[1], stat), right);
                    }
            }
            return false;
        }

        private void RunPlayerAttrAct(PlayerObject player, IList<string> p)
        {
            if (player == null || p.Count < 2) return;

            switch (p[0])
            {
                case "ADD":
                    {
                        if (!TryPlayerAttrInt(player, p[2], out int seconds) || !TryPlayerAttrInt(player, p[3], out int layers))
                        {
                            MessageQueue.Enqueue(string.Format("ADDCUSTOMBUFF：秒数或层数不是整数，页面 {0}", Key));
                            return;
                        }
                        string err = PlayerAttrSystem.AddBuff(player, p[1], seconds, layers);
                        if (err != null && !err.StartsWith("已经有")) MessageQueue.Enqueue(string.Format("ADDCUSTOMBUFF {0}：{1}，页面 {2}", p[1], err, Key));
                        return;
                    }

                case "DEL":
                    PlayerAttrSystem.RemoveBuff(player, p[1]);
                    return;

                case "DELLAYER":
                    {
                        if (!TryPlayerAttrInt(player, p[2], out int count)) return;
                        PlayerAttrSystem.RemoveLayers(player, p[1], count);
                        return;
                    }

                case "BUFFSTAT":
                    {
                        if (p.Count < 4 || !NewStatInfo.TryParse(p[2], out Stat stat) || !TryPlayerAttrInt(player, p[3], out int value)) return;
                        PlayerAttrSystem.SetBuffExtra(player, p[1], stat, value);
                        return;
                    }

                case "GETTIME":
                case "GETLAYER":
                    {
                        if (p.Count < 3) return;
                        long value = p[0] == "GETTIME" ? PlayerAttrSystem.GetRemainSeconds(player, p[1]) : PlayerAttrSystem.GetLayers(player, p[1]);
                        ScriptVars.Act(player, new List<string> { "=", p[2], value.ToString(CultureInfo.InvariantCulture) }, Key);
                        return;
                    }

                case "ADDHUM":
                case "SETHUM":
                    {
                        if (p.Count < 4) return;
                        bool add = p[0] == "ADDHUM";
                        string value = ScriptVars.ResolveValue(player, p[3]).Trim();
                        string err;

                        if (PlayerAttrSystem.TryGetRange(p[2], out Stat min, out Stat max) && PlayerAttrSystem.TryParseRangeValue(value, out int vMin, out int vMax))
                        {
                            err = PlayerAttrSystem.ChangeSource(player, p[1], min, vMin, add)
                               ?? PlayerAttrSystem.ChangeSource(player, p[1], max, vMax, add);
                        }
                        else if (NewStatInfo.TryParse(p[2], out Stat stat) && int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v))
                        {
                            err = PlayerAttrSystem.ChangeSource(player, p[1], stat, v, add);
                        }
                        else
                        {
                            err = "属性名或数值不对（" + p[2] + " " + p[3] + "）";
                        }

                        if (err != null) MessageQueue.Enqueue(string.Format("{0}：{1}，页面 {2}", add ? "ADDHUMSTAT" : "SETHUMSTAT", err, Key));
                        return;
                    }

                case "CLEARHUM":
                    {
                        Stat? stat = null;
                        if (p.Count >= 3 && p[2].Length > 0)
                        {
                            if (PlayerAttrSystem.TryGetRange(p[2], out Stat min, out Stat max))
                            {
                                //“攻击”这类写法把上下限都清掉
                                PlayerAttrSystem.ClearSource(player, p[1], min);
                                PlayerAttrSystem.ClearSource(player, p[1], max);
                                return;
                            }
                            if (!NewStatInfo.TryParse(p[2], out Stat s)) return;
                            stat = s;
                        }
                        PlayerAttrSystem.ClearSource(player, p[1], stat);
                        return;
                    }

                case "GETHUM":
                    {
                        if (p.Count < 4 || !NewStatInfo.TryParse(p[2], out Stat stat)) return;
                        int value = PlayerAttrSystem.GetSource(player, p[1], stat);
                        ScriptVars.Act(player, new List<string> { "=", p[3], value.ToString(CultureInfo.InvariantCulture) }, Key);
                        return;
                    }
            }
        }
    }
}
