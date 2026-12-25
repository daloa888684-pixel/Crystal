using System.Globalization;
using Server.MirEnvir;

namespace Server.MirObjects
{
    /// <summary>
    /// 拦截触发点的脚本命令（claude/script-triggers，见 ScriptTriggers.Intercept.cs）。只在拦截页面里有效。
    /// 动作（#ACT）：
    ///   CANCELTRIGGER          拦截（也可写 拦截 / 取消触发）：不掉血、不放技能、不掉东西、穿脱不了
    ///   SETDAMAGE 数值         把这次掉血量改成这个数（0 = 不掉血）。也可写 设置伤害
    ///   ADDDAMAGE 数值         掉血量加上这个数，可以是负数。也可写 增加伤害
    ///   DAMAGERATE 百分比      掉血量乘以 百分比/100，150 = 1.5 倍，50 = 一半。也可写 伤害倍率
    /// 检查（#IF）：
    ///   CHECKDAMAGE 比较符 数值          当前掉血量（已包含前面命令改过的）。也可写 检查伤害
    ///   CHECKARG 参数名 比较符 值        检查任意触发参数，比如 CHECKARG ATTACKERTYPE = 玩家、CHECKARG MAGICLEVEL >= 3。也可写 检查参数
    ///                                    两边都是整数按数字比，否则按文字比（只能用 = == != &lt;&gt;）
    /// 数值都可以写变量：SETDAMAGE &lt;$STR(U1)&gt;。
    /// </summary>
    public partial class NPCSegment
    {
        private bool ParseInterceptAct(List<NPCActions> acts, string[] parts)
        {
            string cmd = parts[0].ToUpper();
            string[] p;

            switch (cmd)
            {
                case "CANCELTRIGGER": case "拦截": case "取消触发":
                    p = new[] { "CANCEL" };
                    break;
                case "STOP":
                    p = new[] { "BEFOREEATSTOP" };
                    break;
                case "CREATEGROUPFAIL":
                    p = new[] { "GROUPCREATEFAIL" };
                    break;
                case "STOPTELEPORT":
                    if (parts.Length != 1) return BadIntercept(parts);
                    p = new[] { "STOPTELEPORT" };
                    break;
                case "ETALLOWTAG":
                    if (parts.Length != 2) return BadIntercept(parts);
                    p = new[] { "ETALLOWTAG", parts[1] };
                    break;
                case "SETUPGRADEFAIL":
                    if (parts.Length != 1) return BadIntercept(parts);
                    p = new[] { "SETUPGRADEFAIL" };
                    break;
                case "ETDIETAG":
                    if (parts.Length != 1) return BadIntercept(parts);
                    p = new[] { "ETDIETAG" };
                    break;
                case "ETTAKEALLOWTAG":
                    if (parts.Length != 2) return BadIntercept(parts);
                    p = new[] { "ETTAKEALLOWTAG", parts[1] };
                    break;
                case "CONFIRMGUILDADDMEMBER":
                    if (parts.Length != 2) return BadIntercept(parts);
                    p = new[] { "GUILDADMISSION", parts[1] };
                    break;
                case "SETDAMAGE": case "设置伤害":
                    if (parts.Length < 2) return BadIntercept(parts);
                    p = new[] { "SET", parts[1] };
                    break;
                case "ADDDAMAGE": case "增加伤害":
                    if (parts.Length < 2) return BadIntercept(parts);
                    p = new[] { "ADD", parts[1] };
                    break;
                case "DAMAGERATE": case "伤害倍率":
                    if (parts.Length < 2) return BadIntercept(parts);
                    p = new[] { "RATE", parts[1] };
                    break;
                default:
                    return false;
            }

            acts.Add(new NPCActions(ActionType.Intercept, p));
            return true;
        }

        private bool ParseInterceptCheck(string[] parts)
        {
            string cmd = parts[0].ToUpper();
            string[] p;

            switch (cmd)
            {
                case "CHECKDAMAGE": case "检查伤害":
                    if (parts.Length < 3) return BadIntercept(parts);
                    p = new[] { "DAMAGE", parts[1], parts[2] };
                    break;
                case "CHECKUPGRADEITEMNAME":
                    if (parts.Length != 3) return BadIntercept(parts);
                    p = new[] { "CHECKUPGRADEITEMNAME", parts[1], parts[2] };
                    break;
                case "CHECKARG": case "检查参数":
                    if (parts.Length < 4) return BadIntercept(parts);
                    p = new[] { parts[1].Trim('<', '>', '$').ToUpperInvariant(), parts[2], parts[3] };
                    break;
                default:
                    return false;
            }

            CheckList.Add(new NPCChecks(CheckType.Intercept, p));
            return true;
        }

        private static bool BadIntercept(string[] parts)
        {
            MessageQueue.Enqueue(string.Format("拦截触发命令参数不够：{0}", string.Join(" ", parts)));
            return true;
        }

        private void RunInterceptAct(PlayerObject player, List<string> param)
        {
            if (!ScriptTriggers.TryGetInterceptArgs(player, out var args))
            {
                MessageQueue.Enqueue(string.Format("页面 {0}：{1} 只能写在拦截触发页面里（[@_AttackDamage] [@_BeginMagic] 等）", Key, param.Count > 0 ? param[0] : string.Empty));
                return;
            }

            switch (param[0])
            {
                case "CANCEL":
                    args[ScriptTriggers.CancelMark] = "1";
                    return;
                case "STOPTELEPORT":
                    if (args.ContainsKey(ScriptTriggers.EtTeleportRingMark))
                        args[ScriptTriggers.CancelMark] = "1";
                    return;
                case "ETALLOWTAG":
                    if (args.ContainsKey(ScriptTriggers.EtTeleportMark) && !args.ContainsKey(ScriptTriggers.EtTeleportRingMark))
                    {
                        if (param[1] == "0") args[ScriptTriggers.EtTeleportBlocked] = "1";
                        if (param[1] == "1") args.Remove(ScriptTriggers.EtTeleportBlocked);
                    }
                    return;
                case "SETUPGRADEFAIL":
                    if (args.ContainsKey(ScriptTriggers.EtUpgradeCheckMark))
                        args[ScriptTriggers.CancelMark] = "1";
                    return;
                case "ETDIETAG":
                    if (args.ContainsKey(ScriptTriggers.EtDeathBeforeMark))
                        args[ScriptTriggers.CancelMark] = "1";
                    return;
                case "ETTAKEALLOWTAG":
                    if (args.ContainsKey(ScriptTriggers.EtWearCheckMark))
                    {
                        if (param[1] == "1") args[ScriptTriggers.EtWearBlockMark] = "1";
                        else if (param[1] == "0") args.Remove(ScriptTriggers.EtWearBlockMark);
                    }
                    return;
                case "BEFOREEATSTOP":
                    if (args.ContainsKey(ScriptTriggers.BeforeEatItemMark))
                        args[ScriptTriggers.CancelMark] = "1";
                    return;
            }

            if (param[0] == "GROUPCREATEFAIL")
            {
                if (args.ContainsKey(ScriptTriggers.GroupCreationMark))
                    args[ScriptTriggers.CancelMark] = "1";
                return;
            }

            if (param[0] == "GUILDADMISSION")
            {
                if (args.ContainsKey(ScriptTriggers.GuildAdmissionMark))
                {
                    if (param[1] == "1") args[ScriptTriggers.GuildAdmissionBlocked] = "1";
                    else if (param[1] == "0") args.Remove(ScriptTriggers.GuildAdmissionBlocked);
                }
                return;
            }

            if (!args.ContainsKey("DAMAGE"))
            {
                MessageQueue.Enqueue(string.Format("页面 {0}：改伤害的命令只能写在 [@_AttackDamage] / [@_StruckDamage] 里", Key));
                return;
            }

            if (param.Count < 2 || !long.TryParse(param[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long value))
            {
                MessageQueue.Enqueue(string.Format("页面 {0}：伤害数值不是整数：{1}", Key, param.Count > 1 ? param[1] : string.Empty));
                return;
            }

            long.TryParse(args["DAMAGE"], out long damage);

            switch (param[0])
            {
                case "SET":
                    damage = value;
                    break;
                case "ADD":
                    damage += value;
                    break;
                case "RATE":
                    damage = (long)Math.Round(damage * (value / 100.0));
                    break;
            }

            damage = Math.Max(0, Math.Min(int.MaxValue, damage));
            args["DAMAGE"] = damage.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>param：[0] 参数名，[1] 比较符，[2] 值。不在拦截页面里一律不成立。</summary>
        private bool RunInterceptCheck(PlayerObject player, List<string> param)
        {
            if (!ScriptTriggers.TryGetInterceptArgs(player, out var args)) return false;
            if (param.Count < 3) return false;

            string name = param[0];
            string op = param[1] == "=" ? "==" : param[1];
            string right = param[2] ?? string.Empty;

            if (name == "CHECKUPGRADEITEMNAME")
            {
                if (!args.ContainsKey(ScriptTriggers.EtUpgradeCheckMark) || op is not ("0" or "1") ||
                    string.IsNullOrWhiteSpace(right)) return false;
                string field = op == "0" ? "ETUPGRADEITEM" : "ETUPGRADEMATERIAL";
                return string.Equals(args[field], right, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(args[field + "CODE"], right, StringComparison.OrdinalIgnoreCase);
            }

            if (name == "TRIGGERNAME")
            {
                ScriptTriggers.TryGetArg(player, name, out string trig);
                return CompareText(op, trig ?? string.Empty, right);
            }

            if (!args.TryGetValue(name, out string left))
            {
                if (name == "DAMAGE") return false; //不在伤害页面里
                left = string.Empty;
            }

            if (long.TryParse(left, out long l) && long.TryParse(right, out long r))
            {
                try { return Compare(op, l, r); }
                catch (ArgumentException)
                {
                    MessageQueue.Enqueue(string.Format("页面 {0}：比较符写错了：{1}", Key, param[1]));
                    return false;
                }
            }

            return CompareText(op, left, right);
        }

        private bool CompareText(string op, string left, string right)
        {
            switch (op)
            {
                case "==": return string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
                case "!=": case "<>": return !string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
            }
            MessageQueue.Enqueue(string.Format("页面 {0}：文字只能用 = 或 != 比较（{1} {2} {3}）", Key, left, op, right));
            return false;
        }
    }
}
