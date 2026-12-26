using System.Drawing;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Server.MirDatabase;
using Server.MirEnvir;

namespace Server.MirObjects
{
    /// <summary>
    /// 取数到变量 + 读写别人的变量（claude/gom-vars-fetch，新 GOM 对照第 5、6 项）。命令名照新 GOM 写。
    /// 结果写进 PR #10 的持久变量（U/T/G/A 编号变量，或 HUMAN/GLOBAL 命名变量），参数写法和脚本语言补强（#22）一样：
    /// 引号里的文字、编号变量（取它的值）、&lt;$...&gt; 标记、直接写的数字或文字都行。完整说明见 取数到变量和读写别人变量说明.md。
    ///
    /// #IF
    ///   CHECKMOD 被除数 除数 余数                 （CHECKCMOD 同）余数对得上就成立
    ///   DAYOFMONTH 日 [日]                        今天是不是几号（或几号到几号之间）
    ///   MONTHOFYEAR 月 [月]                       现在是不是几月（或几月到几月）
    ///   CHECKRANGEHUMCOUNT 地图 X Y 范围 比较符 数量
    ///   CHECKRANGEMONCOUNT 地图 X Y 范围 比较符 数量
    ///   CHECKRANGEMONCOUNTEX 地图 怪物名 X Y 范围 比较符 数量
    ///   CHECKMAPSAMEMONCOUNT 地图 怪物名 比较符 数量 [1=不管名字后面的数字]
    ///   CHECKGUILDMEMBERCOUNT 比较符 数量 [1=只算在线]
    ///   CHECKONLINE [名字]   名字.CHECKONLINE   T1.CHECKONLINE   H.CHECKONLINE（英雄）
    ///   ONLINELONGMIN 比较符 分钟                 这次上线多久了
    /// #ACT
    ///   MUL 目标 A B   DIV 目标 A B   PERCENT 目标 A B（=A*100/B）   CALCPER 数值 百分比 目标
    ///   CALCUMOD 被除数 除数 商目标 余数目标
    ///   FORMULATION 公式 目标                     + - * / % ^ ( ) 和 trunc round floor ceil abs mod min max sqrt power
    ///   GETITEMSNUMBER 物品名 目标               背包里有几个
    ///   GETITEMCOUNT 位置 物品名 目标            0背包 1装备 2首饰 4仓库
    ///   GETMAPHUMCOUNT 地图 是否含假人 目标       GETMAPMONCOUNT 地图 是否排除宝宝 目标
    ///   GETRANGEHUMCOUNT 地图 X Y 范围 目标       GETRANGEMONCOUNT 地图 X Y 范围 目标 [怪物名]（雄哥引擎加的）
    ///   GETGUILDMEMBERCOUNT 行会名 目标 [1=在线]  （GETGUILDHUM 同）
    ///   GETHUMVAR 对方名字 对方变量 自己变量      对方变量可以是 U/T/HUMAN 名字，也可以是 &lt;$LEVEL&gt; 这种（按对方算，要在线）
    ///   SETHUMVAR 对方名字 对方变量 值
    ///   CALCHUMVAR 对方名字 对方变量 运算符 值    （雄哥引擎加的，转账用：CALCHUMVAR 张三 U10 + 100）
    /// 对方不在线也能读写 U/T/HUMAN 变量（存档按角色存）。
    /// </summary>
    public partial class NPCSegment
    {
        /// <summary>GETHUMVAR 的“对方变量”里的 &lt; 先换成这个字符，免得执行前被按自己算掉，执行时再换回来按对方算。</summary>
        private const char VFEscape = '\u0001';

        #region 解析

        private static bool IsVarsFetchCommand(string cmd, bool check)
        {
            if (check)
            {
                switch (cmd)
                {
                    case "CHECKMOD": case "CHECKCMOD": case "DAYOFMONTH": case "MONTHOFYEAR":
                    case "CHECKRANGEHUMCOUNT": case "CHECKRANGEMONCOUNT": case "CHECKRANGEMONCOUNTEX": case "CHECKMAPSAMEMONCOUNT":
                    case "CHECKGUILDMEMBERCOUNT": case "CHECKONLINE": case "ONLINELONGMIN":
                        return true;
                }
                return cmd.EndsWith(".CHECKONLINE", StringComparison.Ordinal) && cmd.Length > ".CHECKONLINE".Length;
            }

            switch (cmd)
            {
                case "MUL": case "DIV": case "PERCENT": case "CALCPER": case "CALCUMOD": case "FORMULATION":
                case "GETITEMSNUMBER": case "GETITEMCOUNT":
                case "GETMAPHUMCOUNT": case "GETMAPMONCOUNT": case "GETRANGEHUMCOUNT": case "GETRANGEMONCOUNT":
                case "GETGUILDMEMBERCOUNT": case "GETGUILDHUM":
                case "GETHUMVAR": case "SETHUMVAR": case "CALCHUMVAR":
                    return true;
            }
            return false;
        }

        private bool ParseVarsFetchCheck(string[] parts, string line)
        {
            string cmd = parts[0].ToUpper();
            if (!IsVarsFetchCommand(cmd, true)) return false;

            string[] t = ParseArguments(ScriptLangTokens(line).ToArray());
            string err = null;

            if (cmd.EndsWith(".CHECKONLINE", StringComparison.Ordinal))
            {
                //张三.CHECKONLINE   T1.CHECKONLINE   H.CHECKONLINE
                string who = t[0].Substring(0, t[0].Length - ".CHECKONLINE".Length);
                CheckList.Add(new NPCChecks(CheckType.VarsFetch, "ONLINE", who));
                return true;
            }

            switch (cmd)
            {
                case "CHECKMOD":
                case "CHECKCMOD":
                    if (t.Length < 4) err = "写法是 CHECKMOD 被除数 除数 余数";
                    else { CheckList.Add(new NPCChecks(CheckType.VarsFetch, "MOD", t[1], t[2], t[3])); return true; }
                    break;

                case "DAYOFMONTH":
                case "MONTHOFYEAR":
                    if (t.Length < 2) err = cmd == "DAYOFMONTH" ? "写法是 DAYOFMONTH 1 10（1~31）" : "写法是 MONTHOFYEAR 7 8（1~12）";
                    else { CheckList.Add(new NPCChecks(CheckType.VarsFetch, cmd == "DAYOFMONTH" ? "DAY" : "MONTH", t[1], t.Length >= 3 ? t[2] : t[1])); return true; }
                    break;

                case "CHECKRANGEHUMCOUNT":
                case "CHECKRANGEMONCOUNT":
                    if (t.Length < 7) err = "写法是 " + cmd + " 地图 X Y 范围 比较符 数量";
                    else if (!VFIsOp(t[5])) err = "比较符 " + t[5] + " 不对，能用 = != > < >= <=";
                    else
                    {
                        CheckList.Add(new NPCChecks(CheckType.VarsFetch, cmd == "CHECKRANGEHUMCOUNT" ? "RANGEHUM" : "RANGEMON", t[1], t[2], t[3], t[4], t[5], t[6], string.Empty));
                        return true;
                    }
                    break;

                case "CHECKRANGEMONCOUNTEX":
                    //说明书的参数表有怪物名，例子里没写：7 个参数当没写怪物名
                    if (t.Length == 7 && VFIsOp(t[5]))
                    {
                        CheckList.Add(new NPCChecks(CheckType.VarsFetch, "RANGEMON", t[1], t[2], t[3], t[4], t[5], t[6], string.Empty));
                        return true;
                    }
                    if (t.Length < 8) err = "写法是 CHECKRANGEMONCOUNTEX 地图 怪物名 X Y 范围 比较符 数量";
                    else if (!VFIsOp(t[6])) err = "比较符 " + t[6] + " 不对，能用 = != > < >= <=";
                    else { CheckList.Add(new NPCChecks(CheckType.VarsFetch, "RANGEMON", t[1], t[3], t[4], t[5], t[6], t[7], t[2])); return true; }
                    break;

                case "CHECKMAPSAMEMONCOUNT":
                    if (t.Length < 5) err = "写法是 CHECKMAPSAMEMONCOUNT 地图 怪物名 比较符 数量 [是否不管名字后面的数字]";
                    else if (!VFIsOp(t[3])) err = "比较符 " + t[3] + " 不对，能用 = != > < >= <=";
                    else { CheckList.Add(new NPCChecks(CheckType.VarsFetch, "MAPSAMEMON", t[1], t[2], t[3], t[4], t.Length >= 6 ? t[5] : "0")); return true; }
                    break;

                case "CHECKGUILDMEMBERCOUNT":
                    if (t.Length < 3) err = "写法是 CHECKGUILDMEMBERCOUNT 比较符 数量";
                    else if (!VFIsOp(t[1])) err = "比较符 " + t[1] + " 不对，能用 = != > < >= <=";
                    else { CheckList.Add(new NPCChecks(CheckType.VarsFetch, "GUILDCOUNT", t[1], t[2], t.Length >= 4 ? t[3] : "0")); return true; }
                    break;

                case "CHECKONLINE":
                    CheckList.Add(new NPCChecks(CheckType.VarsFetch, "ONLINE", t.Length >= 2 ? t[1] : string.Empty));
                    return true;

                case "ONLINELONGMIN":
                    if (t.Length >= 3 && VFIsOp(t[1])) { CheckList.Add(new NPCChecks(CheckType.VarsFetch, "ONLINELONG", t[1], t[2])); return true; }
                    if (t.Length == 2 && !VFIsOp(t[1])) { CheckList.Add(new NPCChecks(CheckType.VarsFetch, "ONLINELONG", ">=", t[1])); return true; }
                    err = "写法是 ONLINELONGMIN 比较符 分钟，比如 ONLINELONGMIN > 10";
                    break;
            }

            MessageQueue.Enqueue(string.Format("取数到变量：{0}（{1}）", err, line));
            CheckList.Add(new NPCChecks(CheckType.VarsFetch, "FAIL")); //写错了让这条检查不成立
            return true;
        }

        private static bool VFIsOp(string op) => ScriptVars.IsCompareOp(op ?? string.Empty);

        private bool ParseVarsFetchAct(List<NPCActions> acts, string[] parts, string line)
        {
            string cmd = parts[0].ToUpper();
            if (ParseGomItemAct(acts, cmd, line) || ParseEtHumanVarAct(acts, cmd, line) || ParseEtFormulaAct(acts, cmd, line)) return true;
            if (!IsVarsFetchCommand(cmd, false)) return false;

            if (!ScriptVars.Enabled)
            {
                MessageQueue.Enqueue(string.Format("取数到变量：持久变量没开（ScriptVars.ini 的 Enabled），{0} 用不了（{1}）", cmd, line));
                return true;
            }

            string[] t = ParseArguments(ScriptLangTokens(line).ToArray());
            string usage = VFUsage(cmd);
            string[] stored = null;
            int i;

            switch (cmd)
            {
                case "MUL":
                case "DIV":
                case "PERCENT":
                    {
                        //目标在前：MUL U1 U2 U3 = U1 = U2 * U3
                        i = 1;
                        string target = ScriptLangTarget(t, ref i);
                        if (target != null && t.Length - i >= 2) stored = new[] { cmd, target, t[i], t[i + 1] };
                        break;
                    }

                case "CALCPER":
                    {
                        //CALCPER 300 15 U1（取 300 的 15%）
                        i = 3;
                        string target = t.Length > 3 ? ScriptLangTarget(t, ref i) : null;
                        if (target != null) stored = new[] { cmd, target, t[1], t[2] };
                        break;
                    }

                case "CALCUMOD":
                    {
                        //CALCUMOD 11 2 U1 U2（商写 U1，余数写 U2）
                        i = 3;
                        string q = t.Length > 3 ? ScriptLangTarget(t, ref i) : null;
                        string r = q != null ? ScriptLangTarget(t, ref i) : null;
                        if (r != null) stored = new[] { cmd, q, r, t[1], t[2] };
                        break;
                    }

                case "FORMULATION":
                    {
                        //FORMULATION 公式 目标：目标在最后，可以是一个词（U1）或两个词（HUMAN 名字）
                        if (t.Length < 3) break;
                        int start = t.Length - 1;
                        if (t.Length >= 4 && ScriptVars.TryParseScope(t[t.Length - 2], out _)) start = t.Length - 2;
                        int j = start;
                        string target = ScriptLangTarget(t, ref j);
                        if (target == null || j != t.Length || start < 2) break;
                        var sb = new StringBuilder();
                        for (int k = 1; k < start; k++) sb.Append(t[k].Trim('"'));
                        stored = new[] { cmd, target, sb.ToString() };
                        break;
                    }

                case "GETITEMSNUMBER":
                    {
                        i = 2;
                        string target = t.Length > 2 ? ScriptLangTarget(t, ref i) : null;
                        if (target != null) stored = new[] { cmd, target, t[1] };
                        break;
                    }

                case "GETITEMCOUNT":
                    {
                        i = 3;
                        string target = t.Length > 3 ? ScriptLangTarget(t, ref i) : null;
                        if (target != null)
                        {
                            stored = new[] { cmd, target, t[1], t[2] };
                            if (t[1] == "3" || t[1] == "5" || t[1] == "6")
                                MessageQueue.Enqueue(string.Format("取数到变量：GETITEMCOUNT 位置 {0}（神佑/无限仓/摆摊）雄哥引擎没有，永远取到 0（{1}）", t[1], line));
                        }
                        break;
                    }

                case "GETMAPHUMCOUNT":
                case "GETMAPMONCOUNT":
                    {
                        i = 3;
                        string target = t.Length > 3 ? ScriptLangTarget(t, ref i) : null;
                        if (target != null) stored = new[] { cmd, target, t[1], t[2] };
                        break;
                    }

                case "GETRANGEHUMCOUNT":
                case "GETRANGEMONCOUNT":
                    {
                        i = 5;
                        string target = t.Length > 5 ? ScriptLangTarget(t, ref i) : null;
                        if (target != null) stored = new[] { cmd, target, t[1], t[2], t[3], t[4], i < t.Length ? t[i] : string.Empty };
                        break;
                    }

                case "GETGUILDMEMBERCOUNT":
                case "GETGUILDHUM":
                    {
                        i = 2;
                        string target = t.Length > 2 ? ScriptLangTarget(t, ref i) : null;
                        if (target != null) stored = new[] { "GETGUILDMEMBERCOUNT", target, t[1], i < t.Length ? t[i] : "0" };
                        break;
                    }

                case "GETHUMVAR":
                    {
                        //GETHUMVAR 对方名字 对方变量 自己变量
                        if (t.Length < 4) break;
                        i = 2;
                        string other;
                        if (i + 1 < t.Length && ScriptVars.TryParseScope(t[i], out _)) { other = t[i].ToUpper() + " " + t[i + 1]; i += 2; }
                        else other = t[i++];

                        if (!ScriptVars.TryParseVar(other, out _) && other.IndexOf(' ') < 0 && other.IndexOf("<$", StringComparison.Ordinal) < 0)
                        {
                            MessageQueue.Enqueue(string.Format("取数到变量：GETHUMVAR 的对方变量要写 U1、T1、HUMAN 名字 或 <$LEVEL> 这种（{0}）", line));
                            return true;
                        }

                        string target = ScriptLangTarget(t, ref i);
                        if (target != null) stored = new[] { cmd, target, t[1], other.Replace('<', VFEscape) };
                        break;
                    }

                case "SETHUMVAR":
                case "CALCHUMVAR":
                    {
                        //SETHUMVAR 对方名字 对方变量 值      CALCHUMVAR 对方名字 对方变量 运算符 值
                        if (t.Length < 4) break;
                        i = 2;
                        string other = ScriptLangTarget(t, ref i);
                        if (other == null || !IsPlayerScopeSpec(other))
                        {
                            MessageQueue.Enqueue(string.Format("取数到变量：{0} 的对方变量要写个人变量（U1、T1 或 HUMAN 名字）（{1}）", cmd, line));
                            return true;
                        }

                        if (cmd == "SETHUMVAR")
                        {
                            if (i < t.Length) stored = new[] { cmd, other, t[1], t[i] };
                        }
                        else if (i + 1 < t.Length)
                        {
                            if (!VFIsCalcOp(t[i]))
                            {
                                MessageQueue.Enqueue(string.Format("取数到变量：运算符 {0} 不对，只能用 + - * / % =（{1}）", t[i], line));
                                return true;
                            }
                            stored = new[] { cmd, other, t[1], t[i], t[i + 1] };
                        }
                        break;
                    }
            }

            if (stored == null)
            {
                MessageQueue.Enqueue(string.Format("取数到变量：写法是 {0}（目标写 U1、T1、G1、A1 或 HUMAN 名字 / GLOBAL 名字）（{1}）", usage, line));
                return true;
            }

            acts.Add(new NPCActions(ActionType.VarsFetch, stored));
            return true;
        }

        private static bool VFIsCalcOp(string op)
        {
            switch (op)
            {
                case "+": case "-": case "*": case "/": case "%": case "=":
                    return true;
            }
            return false;
        }

        private static string VFUsage(string cmd)
        {
            switch (cmd)
            {
                case "MUL": return "MUL 目标 数1 数2（目标 = 数1 × 数2）";
                case "DIV": return "DIV 目标 数1 数2（目标 = 数1 ÷ 数2，取整）";
                case "PERCENT": return "PERCENT 目标 数1 数2（目标 = 数1 × 100 ÷ 数2）";
                case "CALCPER": return "CALCPER 数值 百分比 目标";
                case "CALCUMOD": return "CALCUMOD 被除数 除数 商目标 余数目标";
                case "FORMULATION": return "FORMULATION 公式 目标";
                case "GETITEMSNUMBER": return "GETITEMSNUMBER 物品名 目标";
                case "GETITEMCOUNT": return "GETITEMCOUNT 位置 物品名 目标";
                case "GETMAPHUMCOUNT": return "GETMAPHUMCOUNT 地图 是否含假人(0/1) 目标";
                case "GETMAPMONCOUNT": return "GETMAPMONCOUNT 地图 是否排除宝宝(0/1) 目标";
                case "GETRANGEHUMCOUNT": return "GETRANGEHUMCOUNT 地图 X Y 范围 目标";
                case "GETRANGEMONCOUNT": return "GETRANGEMONCOUNT 地图 X Y 范围 目标 [怪物名]";
                case "GETGUILDMEMBERCOUNT": case "GETGUILDHUM": return cmd + " 行会名 目标 [0总人数|1在线]";
                case "GETHUMVAR": return "GETHUMVAR 对方名字 对方变量 自己变量";
                case "SETHUMVAR": return "SETHUMVAR 对方名字 对方变量 值";
                case "CALCHUMVAR": return "CALCHUMVAR 对方名字 对方变量 运算符 值";
            }
            return cmd;
        }

        #endregion

        #region 检查

        private bool RunVarsFetchCheck(PlayerObject player, IList<string> p)
        {
            if (p.Count == 0) return false;

            try
            {
                switch (p[0])
                {
                    case "FAIL":
                        return false;

                    case "MOD":
                        {
                            if (!SLLong(player, p[1], out long a, "CHECKMOD 被除数") || !SLLong(player, p[2], out long b, "CHECKMOD 除数") || !SLLong(player, p[3], out long r, "CHECKMOD 余数")) return false;
                            if (b == 0) return false;
                            return a % b == r;
                        }

                    case "DAY":
                    case "MONTH":
                        {
                            if (!SLLong(player, p[1], out long a, p[0] == "DAY" ? "DAYOFMONTH" : "MONTHOFYEAR") || !SLLong(player, p[2], out long b, p[0] == "DAY" ? "DAYOFMONTH" : "MONTHOFYEAR")) return false;
                            DateTime now = ScriptLang.LocalNow;
                            long v = p[0] == "DAY" ? now.Day : now.Month;
                            return v >= Math.Min(a, b) && v <= Math.Max(a, b);
                        }

                    case "RANGEHUM":
                    case "RANGEMON":
                        {
                            //地图 X Y 范围 比较符 数量 怪物名
                            if (!VFRange(player, p[1], p[2], p[3], p[4], out Map map, out Point center, out int range)) return false;
                            if (!SLLong(player, p[6], out long n, "数量")) return false;
                            long count = p[0] == "RANGEHUM" ? VFCountRange(map, center, range, true, null, false) : VFCountRange(map, center, range, false, SLValue(player, p[7]), false);
                            return ScriptVars.Compare(p[5], count, n);
                        }

                    case "MAPSAMEMON":
                        {
                            Map map = VFMap(player, SLValue(player, p[1]));
                            if (map == null) return false;
                            if (!SLLong(player, p[4], out long n, "数量")) return false;
                            bool ignoreDigits = SLValue(player, p[5]).Trim() == "1";
                            return ScriptVars.Compare(p[3], VFCountMapMonsters(map, true, SLValue(player, p[2]), ignoreDigits), n);
                        }

                    case "GUILDCOUNT":
                        {
                            if (player?.MyGuild == null) return false;
                            if (!SLLong(player, p[2], out long n, "数量")) return false;
                            return ScriptVars.Compare(p[1], VFGuildCount(player.MyGuild, SLValue(player, p[3]).Trim() == "1"), n);
                        }

                    case "ONLINE":
                        {
                            string who = p.Count >= 2 ? p[1] : string.Empty;
                            if (string.IsNullOrWhiteSpace(who)) return player != null;
                            if (string.Equals(who.Trim(), "H", StringComparison.OrdinalIgnoreCase)) return player != null && player.HeroSpawned;
                            string name = SLValue(player, who).Trim();
                            return name.Length > 0 && Envir.GetPlayer(name) != null;
                        }

                    case "ONLINELONG":
                        {
                            if (player?.Info == null) return false;
                            if (!SLLong(player, p[2], out long n, "ONLINELONGMIN 分钟")) return false;
                            long minutes = (long)Math.Max(0, (Envir.Now - player.Info.LastLoginDate).TotalMinutes);
                            return ScriptVars.Compare(p[1], minutes, n);
                        }
                }
            }
            catch (Exception ex)
            {
                MessageQueue.Enqueue(string.Format("取数到变量：检查出错 {0}（页面 {1}）", ex.Message, Key));
            }
            return false;
        }

        #endregion

        #region 动作

        private void RunVarsFetchAct(PlayerObject player, IList<string> p)
        {
            if (p.Count > 0 && RunGomItemAct(player, p)) return;
            if (p.Count < 2 || !ScriptVars.Enabled) return;
            if (player != null && (RunEtHumanVarAct(player, p) || RunEtFormulaAct(player, p))) return;

            string cmd = p[0];
            string target = p[1];

            try
            {
                switch (cmd)
                {
                    case "MUL":
                        {
                            if (!SLLong(player, p[2], out long a, "MUL 数1") || !SLLong(player, p[3], out long b, "MUL 数2")) return;
                            SLSet(player, target, checked(a * b));
                            return;
                        }

                    case "DIV":
                        {
                            if (!SLLong(player, p[2], out long a, "DIV 数1") || !SLLong(player, p[3], out long b, "DIV 数2")) return;
                            if (b == 0) { MessageQueue.Enqueue(string.Format("取数到变量：DIV 除以 0（页面 {0}）", Key)); return; }
                            SLSet(player, target, a / b);
                            return;
                        }

                    case "PERCENT":
                        {
                            if (!SLLong(player, p[2], out long a, "PERCENT 数1") || !SLLong(player, p[3], out long b, "PERCENT 数2")) return;
                            if (b == 0) { MessageQueue.Enqueue(string.Format("取数到变量：PERCENT 除以 0（页面 {0}）", Key)); return; }
                            SLSet(player, target, checked(a * 100) / b);
                            return;
                        }

                    case "CALCPER":
                        {
                            if (!SLLong(player, p[2], out long a, "CALCPER 数值") || !SLLong(player, p[3], out long b, "CALCPER 百分比")) return;
                            SLSet(player, target, checked(a * b) / 100);
                            return;
                        }

                    case "CALCUMOD":
                        {
                            //p: CALCUMOD 商目标 余数目标 被除数 除数
                            if (!SLLong(player, p[3], out long a, "CALCUMOD 被除数") || !SLLong(player, p[4], out long b, "CALCUMOD 除数")) return;
                            if (b == 0) { MessageQueue.Enqueue(string.Format("取数到变量：CALCUMOD 除以 0（页面 {0}）", Key)); return; }
                            SLSet(player, target, a / b);
                            SLSet(player, p[2], a % b);
                            return;
                        }

                    case "FORMULATION":
                        {
                            string formula = p[2];
                            if (formula.IndexOf("<$", StringComparison.Ordinal) >= 0)
                            {
                                MessageQueue.Enqueue(string.Format("取数到变量：FORMULATION 公式里有没认出来的 <$...>：{0}（页面 {1}）", formula, Key));
                                return;
                            }

                            double result;
                            try
                            {
                                result = VFFormula.Evaluate(formula, name => ScriptVars.TryParseVar(name, out ScriptVars.VarRef v) ? ScriptVars.GetString(player, v) : null);
                            }
                            catch (DivideByZeroException)
                            {
                                //GOM：被除数为 0 时结果是 0
                                MessageQueue.Enqueue(string.Format("取数到变量：FORMULATION 除以 0，结果记 0：{0}（页面 {1}）", formula, Key));
                                result = 0;
                            }
                            catch (FormatException ex)
                            {
                                MessageQueue.Enqueue(string.Format("取数到变量：FORMULATION 公式看不懂（{0}）：{1}（页面 {2}）", ex.Message, formula, Key));
                                return;
                            }

                            if (SLVarRef(player, target, out ScriptVars.VarRef tv) && tv.IsString)
                                SLSet(player, target, VFFormula.Format(result));
                            else
                                SLSet(player, target, VFFormula.ToLong(result));
                            return;
                        }

                    case "GETITEMSNUMBER":
                        SLSet(player, target, VFItemCount(player, "0", SLValue(player, p[2])));
                        return;

                    case "GETITEMCOUNT":
                        SLSet(player, target, VFItemCount(player, SLValue(player, p[2]).Trim(), SLValue(player, p[3])));
                        return;

                    case "GETMAPHUMCOUNT":
                        {
                            Map map = VFMap(player, SLValue(player, p[2]));
                            SLSet(player, target, map == null ? 0 : map.Players.Count); //雄哥引擎没有假人，第二个参数不管
                            return;
                        }

                    case "GETMAPMONCOUNT":
                        {
                            Map map = VFMap(player, SLValue(player, p[2]));
                            bool excludePets = SLValue(player, p[3]).Trim() == "1";
                            SLSet(player, target, map == null ? 0 : VFCountMapMonsters(map, excludePets, null, false));
                            return;
                        }

                    case "GETRANGEHUMCOUNT":
                    case "GETRANGEMONCOUNT":
                        {
                            //p: cmd 目标 地图 X Y 范围 [怪物名]
                            if (!VFRange(player, p[2], p[3], p[4], p[5], out Map map, out Point center, out int range)) { SLSet(player, target, 0); return; }
                            long count = cmd == "GETRANGEHUMCOUNT" ? VFCountRange(map, center, range, true, null, false) : VFCountRange(map, center, range, false, SLValue(player, p[6]), false);
                            SLSet(player, target, count);
                            return;
                        }

                    case "GETGUILDMEMBERCOUNT":
                        {
                            GuildObject guild = VFGuild(player, SLValue(player, p[2]));
                            SLSet(player, target, guild == null ? 0 : VFGuildCount(guild, SLValue(player, p[3]).Trim() == "1"));
                            return;
                        }

                    case "GETHUMVAR":
                        {
                            //p: GETHUMVAR 自己变量 对方名字 对方变量（< 已换成 VFEscape）
                            string name = SLValue(player, p[2]).Trim();
                            CharacterInfo info = VFFindCharacter(name, out PlayerObject other);
                            string spec = p[3].Replace(VFEscape, '<');
                            string value = string.Empty;

                            if (info != null)
                            {
                                if (spec.IndexOf("<$", StringComparison.Ordinal) >= 0)
                                {
                                    //<$LEVEL> 这种按对方算，对方要在线
                                    if (other != null) value = ReplaceValue(other, spec);
                                }
                                else if (ScriptVars.TryGetOtherVar(info.Index, spec, out ScriptVars.VarRef ov))
                                {
                                    value = ScriptVars.GetStringByIndex(info.Index, ov);
                                }
                            }

                            //找不到人：自己变量写成空（整数变量就是 0），免得留着上次的值
                            if (SLVarRef(player, target, out ScriptVars.VarRef tv) && !tv.IsString && !long.TryParse(value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out _) && value.Length > 0)
                            {
                                MessageQueue.Enqueue(string.Format("取数到变量：GETHUMVAR 取到的 \"{0}\" 不是整数，写不进 {1}（要存文字用 T/A 变量）（页面 {2}）", value, tv.Display, Key));
                                return;
                            }
                            SLSet(player, target, value);
                            return;
                        }

                    case "SETHUMVAR":
                    case "CALCHUMVAR":
                        {
                            //p: SETHUMVAR 对方变量 对方名字 值     CALCHUMVAR 对方变量 对方名字 运算符 值
                            string name = SLValue(player, p[2]).Trim();
                            CharacterInfo info = VFFindCharacter(name, out _);
                            if (info == null)
                            {
                                MessageQueue.Enqueue(string.Format("取数到变量：{0} 找不到角色 \"{1}\"（页面 {2}）", cmd, name, Key));
                                return;
                            }
                            if (!ScriptVars.TryGetOtherVar(info.Index, target, out ScriptVars.VarRef ov)) return;

                            string value;
                            if (cmd == "SETHUMVAR")
                            {
                                value = SLValue(player, p[3]);
                            }
                            else
                            {
                                string op = p[3];
                                string right = SLValue(player, p[4]);
                                string current = ScriptVars.GetStringByIndex(info.Index, ov);

                                if (op == "=") value = right;
                                else if ((current.Length == 0 || long.TryParse(current.Trim(), out _)) && long.TryParse(right.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long r))
                                {
                                    long.TryParse(current.Trim(), out long l);
                                    if ((op == "/" || op == "%") && r == 0)
                                    {
                                        MessageQueue.Enqueue(string.Format("取数到变量：CALCHUMVAR 除以 0（页面 {0}）", Key));
                                        return;
                                    }
                                    value = checked(ScriptVars.Calculate(op, l, r)).ToString(CultureInfo.InvariantCulture);
                                }
                                else if (op == "+" && ov.IsString) value = current + right;
                                else
                                {
                                    MessageQueue.Enqueue(string.Format("取数到变量：CALCHUMVAR {0} 的 {1} 里不是数字，不能做 {2} 运算（页面 {3}）", name, ov.Display, op, Key));
                                    return;
                                }
                            }

                            if (!ScriptVars.SetStringByIndex(info.Index, ov, value))
                                MessageQueue.Enqueue(string.Format("取数到变量：给 {0} 的整数变量 {1} 的值 \"{2}\" 不是整数（页面 {3}）", name, ov.Display, value, Key));
                            return;
                        }
                }
            }
            catch (OverflowException)
            {
                MessageQueue.Enqueue(string.Format("取数到变量：{0} 算出来的数太大了（页面 {1}）", cmd, Key));
            }
            catch (Exception ex)
            {
                MessageQueue.Enqueue(string.Format("取数到变量：{0} 出错 {1}（页面 {2}）", cmd, ex.Message, Key));
            }
        }

        #endregion

        #region 小工具

        /// <summary>按名字找角色：先找在线的，再找存档里的（删掉的角色不算）。</summary>
        private static CharacterInfo VFFindCharacter(string name, out PlayerObject online)
        {
            online = null;
            if (string.IsNullOrWhiteSpace(name)) return null;

            online = Envir.GetPlayer(name);
            if (online?.Info != null) return online.Info;

            CharacterInfo info = Envir.GetCharacterInfo(name);
            return info == null || info.Deleted ? null : info;
        }

        /// <summary>地图：SELF/自己/当前 = 当前地图；否则按地图文件名（和 MOVE 一样），再按地图标题、中文名。</summary>
        private static Map VFMap(PlayerObject player, string name)
        {
            name = (name ?? string.Empty).Trim().Trim('"');
            if (name.Length == 0) return null;

            switch (name.ToUpperInvariant())
            {
                case "SELF": case "自己": case "当前": case "当前地图":
                    return player?.CurrentMap;
            }

            Map map = Envir.GetMapByNameAndInstance(name) ?? Envir.GetMap(name);
            if (map != null) return map;

            foreach (Map m in Envir.MapList)
                if (m?.Info != null && string.Equals(DisplayNames.Map(m.Info.FileName, m.Info.Title), name, StringComparison.OrdinalIgnoreCase))
                    return m;
            return null;
        }

        /// <summary>地图 X Y 范围。X、Y 写 0 = 自己现在的坐标。</summary>
        private bool VFRange(PlayerObject player, string mapToken, string xToken, string yToken, string rangeToken, out Map map, out Point center, out int range)
        {
            center = Point.Empty;
            range = 0;
            map = VFMap(player, SLValue(player, mapToken));
            if (map == null) return false;
            if (!SLLong(player, xToken, out long x, "X 坐标") || !SLLong(player, yToken, out long y, "Y 坐标") || !SLLong(player, rangeToken, out long r, "范围")) return false;

            if (x == 0 && player != null) x = player.CurrentLocation.X;
            if (y == 0 && player != null) y = player.CurrentLocation.Y;
            center = new Point((int)x, (int)y);
            range = (int)Math.Max(0, Math.Min(r, 1000));
            return true;
        }

        /// <summary>坐标为中心、方圆 range 格（正方形，和原版 CHECKRANGE 一样）里的人数或怪数。怪物不算宝宝、不算死的；人物死了也算。</summary>
        private static long VFCountRange(Map map, Point center, int range, bool humans, string monName, bool ignoreDigits)
        {
            long count = 0;
            int x0 = Math.Max(0, center.X - range), x1 = Math.Min(map.Width - 1, center.X + range);
            int y0 = Math.Max(0, center.Y - range), y1 = Math.Min(map.Height - 1, center.Y + range);

            for (int x = x0; x <= x1; x++)
            {
                for (int y = y0; y <= y1; y++)
                {
                    Cell cell = map.GetCell(x, y);
                    if (cell?.Objects == null) continue;
                    foreach (MapObject ob in cell.Objects)
                    {
                        if (humans)
                        {
                            if (ob.Race == ObjectType.Player) count++;
                        }
                        else if (ob.Race == ObjectType.Monster && !ob.Dead && ob.Master == null && VFMonsterMatch(ob, monName, ignoreDigits))
                        {
                            count++;
                        }
                    }
                }
            }
            return count;
        }

        private static long VFCountMapMonsters(Map map, bool excludePets, string monName, bool ignoreDigits)
        {
            long count = 0;
            foreach (MapObject ob in Envir.Objects)
            {
                if (ob.CurrentMap != map || ob.Race != ObjectType.Monster || ob.Dead) continue;
                if (excludePets && ob.Master != null) continue;
                if (!VFMonsterMatch(ob, monName, ignoreDigits)) continue;
                count++;
            }
            return count;
        }

        private static readonly Regex VFTrailingDigits = new Regex(@"\d+$", RegexOptions.Compiled);

        /// <summary>怪物名：认数据库名（去不去空格都行）、游戏里显示的名字、底板汉化的中文名。不写名字 = 全部算。</summary>
        private static bool VFMonsterMatch(MapObject ob, string name, bool ignoreDigits)
        {
            name = (name ?? string.Empty).Trim().Trim('"');
            if (name.Length == 0) return true;
            if (ob is not MonsterObject mon || mon.Info == null) return string.Equals(ob.Name, name, StringComparison.OrdinalIgnoreCase);

            if (ignoreDigits) name = VFTrailingDigits.Replace(name, string.Empty);

            foreach (string candidate in new[] { mon.Info.Name, mon.Info.Name.Replace(" ", ""), mon.Info.GameName, mon.Info.BaseGameName, mon.EscapeName })
            {
                if (string.IsNullOrEmpty(candidate)) continue;
                string c = ignoreDigits ? VFTrailingDigits.Replace(candidate, string.Empty) : candidate;
                if (string.Equals(c, name, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        /// <summary>物品名：认数据库名（去不去空格都行）、显示名、底板汉化的中文名。</summary>
        private static bool VFItemMatch(UserItem item, string name)
        {
            if (item?.Info == null) return false;
            name = (name ?? string.Empty).Trim().Trim('"');
            if (name.Length == 0) return false;

            ItemInfo info = item.Info;
            return string.Equals(info.Name, name, StringComparison.OrdinalIgnoreCase)
                || string.Equals(info.Name.Replace(" ", ""), name, StringComparison.OrdinalIgnoreCase)
                || string.Equals(info.FriendlyName, name, StringComparison.OrdinalIgnoreCase)
                || string.Equals(DisplayNames.Item(info.Name, info.BaseName), name, StringComparison.OrdinalIgnoreCase);
        }

        private static readonly EquipmentSlot[] VFJewelrySlots =
        {
            EquipmentSlot.Necklace, EquipmentSlot.BraceletL, EquipmentSlot.BraceletR, EquipmentSlot.RingL, EquipmentSlot.RingR
        };

        /// <summary>GOM 的位置号：0背包 1装备（全部装备位，含扩展装备位） 2首饰（项链、手镯、戒指） 4仓库。3/5/6 雄哥引擎没有，取 0。叠加的物品按叠了几个算。</summary>
        private static long VFItemCount(PlayerObject player, string position, string name)
        {
            if (player?.Info == null) return 0;

            IEnumerable<UserItem> items;
            switch (position)
            {
                case "0": case "背包": items = player.Info.Inventory; break;
                case "1": case "装备": items = player.Info.Equipment; break;
                case "2": case "首饰": items = VFJewelrySlots.Select(s => (int)s < player.Info.Equipment.Length ? player.Info.Equipment[(int)s] : null); break;
                case "4": case "仓库": items = player.Info.AccountInfo?.Storage ?? Array.Empty<UserItem>(); break;
                default: return 0;
            }

            long count = 0;
            foreach (UserItem item in items)
                if (VFItemMatch(item, name)) count += Math.Max((ushort)1, item.Count);
            return count;
        }

        /// <summary>行会：SELF/自己 = 自己的行会。&lt;$GUILDNAME&gt; 后面带“行会”字样时也认得。</summary>
        private static GuildObject VFGuild(PlayerObject player, string name)
        {
            name = (name ?? string.Empty).Trim().Trim('"');
            if (name.Length == 0) return null;

            switch (name.ToUpperInvariant())
            {
                case "SELF": case "自己": return player?.MyGuild;
            }

            GuildObject guild = Envir.GetGuild(name);
            if (guild == null)
            {
                int space = name.IndexOf(' ');
                if (space > 0) guild = Envir.GetGuild(name.Substring(0, space));
            }
            return guild;
        }

        private static long VFGuildCount(GuildObject guild, bool onlineOnly)
        {
            long count = 0;
            foreach (GuildRank rank in guild.Ranks)
            {
                if (rank?.Members == null) continue;
                foreach (GuildMember member in rank.Members)
                    if (member != null && (!onlineOnly || member.Online)) count++;
            }
            return count;
        }

        #endregion
    }

    /// <summary>FORMULATION 用的小算式解析：+ - * / % ^ 括号，函数 trunc int round floor ceil abs sqrt mod min max power pow。</summary>
    public static class VFFormula
    {
        public static double Evaluate(string text, Func<string, string> variable) => Evaluate(text, variable, etSyntax: false);

        internal static double EvaluateEt(string text, Func<string, string> variable)
        {
            if (text.Length > 512) throw new FormatException("ET 算式超过 512 字");
            return Evaluate(text, variable, etSyntax: true);
        }

        private static double Evaluate(string text, Func<string, string> variable, bool etSyntax)
        {
            var parser = new Parser(Normalize(text), variable, etSyntax);
            double v = parser.ParseExpression();
            parser.SkipSpace();
            if (!parser.End) throw new FormatException("第 " + (parser.Pos + 1) + " 个字附近多了东西");
            if (double.IsNaN(v) || double.IsInfinity(v)) throw new FormatException("结果不是数字");
            return v;
        }

        private static string Normalize(string s)
        {
            return (s ?? string.Empty).Replace('×', '*').Replace('÷', '/').Replace('（', '(').Replace('）', ')').Replace('，', ',').Replace('％', '%');
        }

        /// <summary>存进整数变量：去掉小数（0.29*100 这种浮点误差先补一点再去）。</summary>
        public static long ToLong(double v)
        {
            double t = Math.Truncate(v + Math.Sign(v) * 1e-9);
            if (t > long.MaxValue || t < long.MinValue) throw new OverflowException();
            return (long)t;
        }

        /// <summary>存进字符串变量：最多 4 位小数。</summary>
        public static string Format(double v) => Math.Round(v, 4).ToString("0.####", CultureInfo.InvariantCulture);

        private sealed class Parser
        {
            private readonly string _s;
            private readonly Func<string, string> _var;
            private readonly bool _etSyntax;
            public int Pos;

            public Parser(string s, Func<string, string> variable, bool etSyntax)
            {
                _s = s;
                _var = variable;
                _etSyntax = etSyntax;
            }

            public bool End => Pos >= _s.Length;

            public void SkipSpace()
            {
                while (Pos < _s.Length && char.IsWhiteSpace(_s[Pos])) Pos++;
            }

            private bool Eat(char c)
            {
                SkipSpace();
                if (Pos < _s.Length && _s[Pos] == c) { Pos++; return true; }
                return false;
            }

            private bool EatEtModulo()
            {
                SkipSpace();
                if (!_s.AsSpan(Pos).StartsWith("MOD", StringComparison.OrdinalIgnoreCase) ||
                    (Pos + 3 < _s.Length && char.IsLetter(_s[Pos + 3]))) return false;
                Pos += 3;
                return true;
            }

            public double ParseExpression()
            {
                double v = ParseTerm();
                while (true)
                {
                    if (Eat('+')) v += ParseTerm();
                    else if (Eat('-')) v -= ParseTerm();
                    else return v;
                }
            }

            private double ParseTerm()
            {
                double v = ParseUnary();
                while (true)
                {
                    if (Eat('*')) v *= ParseUnary(allowPercent: _etSyntax);
                    else if (Eat('/'))
                    {
                        double d = ParseUnary();
                        if (d == 0) throw new DivideByZeroException();
                        v /= d;
                    }
                    else if (_etSyntax && Eat('\\'))
                    {
                        double d = ParseUnary();
                        if (d == 0) throw new DivideByZeroException();
                        v = Math.Truncate(v / d);
                    }
                    else if (_etSyntax ? EatEtModulo() : Eat('%'))
                    {
                        double d = ParseUnary();
                        if (d == 0) throw new DivideByZeroException();
                        v %= d;
                    }
                    else return v;
                }
            }

            private double ParseUnary(bool allowPercent = false)
            {
                if (Eat('-')) return -ParseUnary(allowPercent);
                if (Eat('+')) return ParseUnary(allowPercent);
                double v = ParsePrimary(allowPercent);
                if (Eat('^')) v = Math.Pow(v, ParseUnary());
                return v;
            }

            private double ParsePrimary(bool allowPercent)
            {
                SkipSpace();
                if (End) throw new FormatException("公式没写完");

                if (Eat('('))
                {
                    double v = ParseExpression();
                    if (!Eat(')')) throw new FormatException("括号没配对");
                    return v;
                }

                char c = _s[Pos];
                if (char.IsDigit(c) || c == '.')
                {
                    int start = Pos;
                    while (Pos < _s.Length && (char.IsDigit(_s[Pos]) || _s[Pos] == '.')) Pos++;
                    if (!double.TryParse(_s.Substring(start, Pos - start), NumberStyles.Float, CultureInfo.InvariantCulture, out double n))
                        throw new FormatException("数字 " + _s.Substring(start, Pos - start) + " 不对");
                    return allowPercent && Eat('%') ? n / 100 : n;
                }

                if (char.IsLetter(c))
                {
                    int start = Pos;
                    while (Pos < _s.Length && char.IsLetterOrDigit(_s[Pos])) Pos++;
                    string name = _s.Substring(start, Pos - start);

                    if (Eat('('))
                    {
                        var args = new List<double>();
                        if (!Eat(')'))
                        {
                            do args.Add(ParseExpression()); while (Eat(','));
                            if (!Eat(')')) throw new FormatException(name + " 的括号没配对");
                        }
                        return Call(name, args);
                    }

                    //U1、G2 这种编号变量直接取值
                    string value = _var?.Invoke(name);
                    if (value == null) throw new FormatException("不认识 " + name);
                    if (!double.TryParse(value.Trim().Length == 0 ? "0" : value.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double vv))
                        throw new FormatException(name + " 里不是数字");
                    return vv;
                }

                throw new FormatException("看不懂 " + c);
            }

            private static double Call(string name, List<double> a)
            {
                void Need(int n)
                {
                    if (a.Count != n) throw new FormatException(name + " 要 " + n + " 个参数");
                }

                switch (name.ToLowerInvariant())
                {
                    case "trunc": case "int": Need(1); return Math.Truncate(a[0] + Math.Sign(a[0]) * 1e-9);
                    case "round": Need(1); return Math.Round(a[0], MidpointRounding.AwayFromZero);
                    case "floor": Need(1); return Math.Floor(a[0] + 1e-9);
                    case "ceil": Need(1); return Math.Ceiling(a[0] - 1e-9);
                    case "abs": Need(1); return Math.Abs(a[0]);
                    case "sqrt": Need(1); return Math.Sqrt(a[0]);
                    case "mod":
                        Need(2);
                        if (a[1] == 0) throw new DivideByZeroException();
                        return a[0] % a[1];
                    case "power": case "pow": Need(2); return Math.Pow(a[0], a[1]);
                    case "min": if (a.Count == 0) throw new FormatException("min 至少 1 个参数"); return a.Min();
                    case "max": if (a.Count == 0) throw new FormatException("max 至少 1 个参数"); return a.Max();
                }
                throw new FormatException("不认识的函数 " + name);
            }
        }
    }
}
