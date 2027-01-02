using System.Globalization;
using System.Text;
using Server.MirEnvir;

namespace Server.MirObjects
{
    /// <summary>
    /// 脚本语言补强（claude/script-lang）：字符串、时间、随机数、变量排序排行。
    /// 结果都写进 PR #10 的持久变量（U/T/G/A 编号变量，或 HUMAN/GLOBAL 命名变量），写法和 MOV 一样「目标变量在前」。
    /// 参数可以写：引号里的文字、编号变量（U1 T1 G1 A1，取它的值）、&lt;$...&gt; 标记、%A0 原版临时变量、直接写的数字或文字。
    /// 完整说明见 脚本语言补强说明.md。
    ///
    /// #IF
    ///   CHKSTR 文字 比较符 文字          = != 包含 不包含 开头是 结尾是 忽略大小写等于 为空 不为空
    ///   CHKSTRLEN 文字 比较符 数字
    ///   CHKTIME 开始 结束                 一天里的时段，"20:00" "21:30"，可跨零点
    ///   CHKDATE 开始 结束                 日期范围，"2026-12-24" "2027-01-03"（两天都算），也可带时间
    ///   CHKWEEKDAY 1 3 5                  今天是不是周一/三/五（7 或 日 = 周日）
    /// #ACT
    ///   STRCAT 目标 值1 值2 …             拼接
    ///   STRLEN 目标 文字                  长度（一个汉字算 1）
    ///   STRSUB 目标 文字 起点 [长度]      截取，起点从 1 数，负数从末尾数
    ///   STRLEFT / STRRIGHT 目标 文字 长度
    ///   STRPOS 目标 文字 要找的 [起点]    位置（从 1 数），找不到是 0
    ///   STRREPLACE 目标 文字 旧 新
    ///   STRTRIM / STRUPPER / STRLOWER 目标 文字
    ///   STRITEM 目标 文字 分隔符 第几段   分割后取一段（从 1 数，负数从末尾数）
    ///   STRSPLIT 计数目标 文字 分隔符 起始变量   分割后依次写进 起始变量、下一个编号…，段数写进计数目标
    ///   NUMTOSTR 目标 数字 [万|千分位]    数字变好看的文字：12.3万 / 1,234,567
    ///   GETTIME 目标 [格式] [时间戳]      取时间（默认时间戳）
    ///   TIMEDIFF 目标 开始 结束 [单位]    相差多少：秒 分 时 天 周 满天
    ///   SECTOSTR 目标 秒数 [钟表]         1天2小时3分 / 1天 02:03:04
    ///   MOVR 目标 N                       0 到 N-1 随机（GOM 写法）；MOVR 目标 最小 最大 = 两头都含
    ///   RANDOMNUM 目标 最小 最大          两头都含
    ///   RANDOMWEIGHT 目标 值:权重 …       按权重抽一个，不写权重 = 1
    ///   SORTVAR 变量 前N名 名字起始变量 值起始变量 [降序|升序] [在线] [计数变量]
    ///   GETRANK 目标 变量 [降序|升序] [在线]     自己的名次，没上榜是 0
    ///   RESETVAR 变量                     清空所有角色（含不在线）的这个个人变量
    /// </summary>
    public partial class NPCSegment
    {
        #region 解析

        /// <summary>按空格拆，引号里的空格不拆，引号保留（执行时靠引号认出“这是文字不是变量”）。</summary>
        private static List<string> ScriptLangTokens(string line)
        {
            var list = new List<string>();
            var sb = new StringBuilder();
            bool quote = false, any = false;

            foreach (char c in line ?? string.Empty)
            {
                if (c == '"')
                {
                    quote = !quote;
                    sb.Append(c);
                    any = true;
                    continue;
                }
                if (!quote && char.IsWhiteSpace(c))
                {
                    if (any) list.Add(sb.ToString());
                    sb.Clear();
                    any = false;
                    continue;
                }
                sb.Append(c);
                any = true;
            }
            if (any) list.Add(sb.ToString());
            return list;
        }

        private static bool IsScriptLangCommand(string cmd, bool check)
        {
            if (check)
            {
                switch (cmd)
                {
                    case "CHKSTR": case "CHECKSTR": case "CHKSTRLEN": case "CHECKSTRLEN":
                    case "CHKTIME": case "CHECKTIMERANGE": case "CHKDATE": case "CHECKDATERANGE": case "CHKWEEKDAY":
                        return true;
                }
                return false;
            }

            switch (cmd)
            {
                case "ETSETINDEXEDTEXT":
                case "STRCAT": case "STRLEN": case "STRSUB": case "STRLEFT": case "STRRIGHT": case "STRPOS":
                case "STRREPLACE": case "STRTRIM": case "STRUPPER": case "STRLOWER": case "STRITEM": case "STRSPLIT":
                case "NUMTOSTR": case "GETTIME": case "TIMEDIFF": case "SECTOSTR":
                case "MOVR": case "RANDOMNUM": case "RANDOMWEIGHT":
                case "SORTVAR": case "GETRANK": case "RESETVAR":
                    return true;
            }
            return false;
        }

        private bool ParseScriptLangCheck(string[] parts, string line)
        {
            string cmd = parts[0].ToUpper();
            if (!IsScriptLangCommand(cmd, true)) return false;

            string[] t = ParseArguments(ScriptLangTokens(line).ToArray());
            string err = null;

            switch (cmd)
            {
                case "CHKSTR":
                case "CHECKSTR":
                    //CHKSTR T1 包含 "沙城"   CHKSTR <$USERNAME> = A1   CHKSTR T1 为空
                    if (t.Length >= 3 && IsNoRightOp(t[2])) { CheckList.Add(new NPCChecks(CheckType.ScriptLang, "STR", t[1], t[2], "\"\"")); return true; }
                    if (t.Length < 4) err = "写法是 CHKSTR 文字 比较符 文字";
                    else if (!ScriptLang.IsStringOp(t[2])) err = "比较符 " + t[2] + " 不对，能用 = != 包含 不包含 开头是 结尾是 忽略大小写等于 为空 不为空";
                    else { CheckList.Add(new NPCChecks(CheckType.ScriptLang, "STR", t[1], t[2], t[3])); return true; }
                    break;

                case "CHKSTRLEN":
                case "CHECKSTRLEN":
                    if (t.Length < 4) err = "写法是 CHKSTRLEN 文字 比较符 数字";
                    else if (!ScriptVars.IsCompareOp(t[2])) err = "比较符 " + t[2] + " 不对，能用 = != > < >= <=";
                    else { CheckList.Add(new NPCChecks(CheckType.ScriptLang, "STRLEN", t[1], t[2], t[3])); return true; }
                    break;

                case "CHKTIME":
                case "CHECKTIMERANGE":
                    if (t.Length < 3) err = "写法是 CHKTIME 开始 结束，比如 CHKTIME 20:00 21:30";
                    else { CheckList.Add(new NPCChecks(CheckType.ScriptLang, "TIME", t[1], t[2])); return true; }
                    break;

                case "CHKDATE":
                case "CHECKDATERANGE":
                    if (t.Length < 3) err = "写法是 CHKDATE 开始 结束，比如 CHKDATE 2026-12-24 2027-01-03";
                    else { CheckList.Add(new NPCChecks(CheckType.ScriptLang, "DATE", t[1], t[2])); return true; }
                    break;

                case "CHKWEEKDAY":
                    {
                        var days = new List<string>();
                        for (int i = 1; i < t.Length; i++)
                            foreach (string d in t[i].Trim('"').Split(new[] { ',', '，', '|', '、' }, StringSplitOptions.RemoveEmptyEntries))
                                days.Add(d);
                        if (days.Count == 0) err = "写法是 CHKWEEKDAY 1 3 5（1=周一 … 7=周日）";
                        else
                        {
                            days.Insert(0, "WEEK");
                            CheckList.Add(new NPCChecks(CheckType.ScriptLang, days.ToArray()));
                            return true;
                        }
                        break;
                    }
            }

            MessageQueue.Enqueue(string.Format("脚本语言：{0}（{1}）", err, line));
            CheckList.Add(new NPCChecks(CheckType.ScriptLang, "FAIL")); //写错了让这条检查不成立，免得条件被跳过
            return true;
        }

        private static bool IsNoRightOp(string op)
        {
            switch ((op ?? string.Empty).ToUpperInvariant())
            {
                case "为空": case "空": case "EMPTY": case "不为空": case "非空": case "NOTEMPTY":
                    return true;
            }
            return false;
        }

        /// <summary>读一个“能写的变量”：U1 这种一个词，或 HUMAN 名字 / GLOBAL 名字 两个词。</summary>
        private static string ScriptLangTarget(string[] t, ref int i)
        {
            if (i >= t.Length) return null;
            if (i + 1 < t.Length && ScriptVars.TryParseScope(t[i], out _))
            {
                string spec = t[i].ToUpper() + " " + t[i + 1];
                i += 2;
                return spec;
            }
            if (ScriptVars.TryParseTarget(t[i], out _))
                return t[i++];
            return null;
        }

        private bool ParseScriptLangAct(List<NPCActions> acts, string[] parts, string line)
        {
            string cmd = parts[0].ToUpper();
            if (!IsScriptLangCommand(cmd, false)) return false;

            if (cmd == "ETSETINDEXEDTEXT")
            {
                if (parts is not [_, var prefix, var index, var source] || !EtTextVariable(prefix, true, out _) ||
                    !EtTextVariable(index, false, out _) || !EtTextVariable(source, true, out _))
                    ScriptPoint.Reject("ETSETINDEXEDTEXT 要写 S$文字前缀 N$整数序号 S$文字来源");
                else
                    acts.Add(new NPCActions(ActionType.ScriptLang, cmd, prefix, index, source));
                return true;
            }

            if (!ScriptVars.Enabled)
            {
                MessageQueue.Enqueue(string.Format("脚本语言：持久变量没开（ScriptVars.ini 的 Enabled），{0} 用不了（{1}）", cmd, line));
                return true;
            }

            string[] t = ParseArguments(ScriptLangTokens(line).ToArray());
            int i = 1;
            string target = ScriptLangTarget(t, ref i);
            if (target == null)
            {
                MessageQueue.Enqueue(string.Format("脚本语言：{0} 后面要先写变量（U1、T1、G1、A1 或 HUMAN 名字 / GLOBAL 名字）（{1}）", cmd, line));
                return true;
            }

            var rest = new List<string>();
            for (; i < t.Length; i++) rest.Add(t[i]);

            int min = 1;
            string usage = null;
            switch (cmd)
            {
                case "STRCAT": min = 1; usage = "STRCAT 目标 值1 值2 …"; break;
                case "STRLEN": case "STRTRIM": case "STRUPPER": case "STRLOWER": min = 1; usage = cmd + " 目标 文字"; break;
                case "STRSUB": min = 2; usage = "STRSUB 目标 文字 起点 [长度]"; break;
                case "STRLEFT": case "STRRIGHT": min = 2; usage = cmd + " 目标 文字 长度"; break;
                case "STRPOS": min = 2; usage = "STRPOS 目标 文字 要找的 [起点]"; break;
                case "STRREPLACE": min = 3; usage = "STRREPLACE 目标 文字 旧 新"; break;
                case "STRITEM": min = 3; usage = "STRITEM 目标 文字 分隔符 第几段"; break;
                case "STRSPLIT": min = 3; usage = "STRSPLIT 计数目标 文字 分隔符 起始变量"; break;
                case "NUMTOSTR": min = 1; usage = "NUMTOSTR 目标 数字 [万|千分位]"; break;
                case "GETTIME": min = 0; usage = "GETTIME 目标 [格式] [时间戳]"; break;
                case "TIMEDIFF": min = 2; usage = "TIMEDIFF 目标 开始 结束 [单位]"; break;
                case "SECTOSTR": min = 1; usage = "SECTOSTR 目标 秒数 [钟表]"; break;
                case "MOVR": min = 1; usage = "MOVR 目标 N  或  MOVR 目标 最小 最大"; break;
                case "RANDOMNUM": min = 2; usage = "RANDOMNUM 目标 最小 最大"; break;
                case "RANDOMWEIGHT": min = 1; usage = "RANDOMWEIGHT 目标 值:权重 值:权重 …"; break;
                case "SORTVAR": min = 3; usage = "SORTVAR 变量 前N名 名字起始变量 值起始变量 [降序|升序] [在线] [计数变量]"; break;
                case "GETRANK": min = 1; usage = "GETRANK 目标 变量 [降序|升序] [在线]"; break;
                case "RESETVAR": min = 0; usage = "RESETVAR 变量"; break;
            }

            if (rest.Count < min)
            {
                MessageQueue.Enqueue(string.Format("脚本语言：写法是 {0}（{1}）", usage, line));
                return true;
            }

            //排行类：被排的变量必须是个人变量
            if (cmd == "SORTVAR" || cmd == "RESETVAR" || cmd == "GETRANK")
            {
                string rankVar = target;
                if (cmd == "GETRANK")
                {
                    int j = 0;
                    string[] r = rest.ToArray();
                    rankVar = ScriptLangTarget(r, ref j);
                    if (rankVar == null)
                    {
                        MessageQueue.Enqueue(string.Format("脚本语言：写法是 {0}（{1}）", usage, line));
                        return true;
                    }
                    rest.RemoveRange(0, j);
                    rest.Insert(0, rankVar);
                }

                if (!IsPlayerScopeSpec(rankVar))
                {
                    MessageQueue.Enqueue(string.Format("脚本语言：{0} 只能用个人变量（U、T 或 HUMAN 名字），{1} 是全服变量（{2}）", cmd, rankVar, line));
                    return true;
                }

                if (cmd == "SORTVAR" && (!ScriptVars.TryParseVar(rest[1], out _) || !ScriptVars.TryParseVar(rest[2], out _)))
                {
                    MessageQueue.Enqueue(string.Format("脚本语言：SORTVAR 的名字起始变量和值起始变量要写编号变量，比如 A100 G100（{0}）", line));
                    return true;
                }
            }

            if (cmd == "STRSPLIT" && !ScriptVars.TryParseVar(rest[2], out _))
            {
                MessageQueue.Enqueue(string.Format("脚本语言：STRSPLIT 的起始变量要写编号变量，比如 T10（{0}）", line));
                return true;
            }

            rest.Insert(0, target);
            rest.Insert(0, cmd);
            acts.Add(new NPCActions(ActionType.ScriptLang, rest.ToArray()));
            return true;
        }

        private static bool IsPlayerScopeSpec(string spec)
        {
            int space = spec.IndexOf(' ');
            if (space > 0 && ScriptVars.TryParseScope(spec.Substring(0, space), out ScriptVars.VarScope scope)) return scope == ScriptVars.VarScope.Player;
            return ScriptVars.TryParseVar(spec, out ScriptVars.VarRef v) && v.Scope == ScriptVars.VarScope.Player;
        }

        #endregion

        #region 执行用的小工具

        private static string SLValue(PlayerObject player, string token) => ScriptVars.ResolveValue(player, token ?? string.Empty);

        private bool SLLong(PlayerObject player, string token, out long value, string what)
        {
            string s = SLValue(player, token).Trim();
            if (long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out value)) return true;
            MessageQueue.Enqueue(string.Format("脚本语言：{0} \"{1}\" 不是整数（页面 {2}）", what, s, Key));
            return false;
        }

        private static bool SLVarRef(PlayerObject player, string spec, out ScriptVars.VarRef var)
        {
            var = default;
            if (string.IsNullOrWhiteSpace(spec)) return false;
            int space = spec.IndexOf(' ');
            if (space > 0 && ScriptVars.TryParseScope(spec.Substring(0, space), out ScriptVars.VarScope scope))
            {
                string name = spec.Substring(space + 1).Trim();
                if (name.Length == 0) return false;
                var = ScriptVars.Named(player, scope, name);
                return true;
            }
            return ScriptVars.TryParseVar(spec, out var);
        }

        /// <summary>放结果的位置。N1、S1 也收；别的位置不收，免得把 D022 这种地图名当成变量。</summary>
        private static bool SLTarget(PlayerObject player, string spec, out ScriptVars.VarRef var) =>
            SLVarRef(player, spec, out var) || ScriptVars.TryParseTarget(spec, out var);

        private void SLSet(PlayerObject player, string spec, string value)
        {
            if (!SLTarget(player, spec, out ScriptVars.VarRef var)) return;
            value ??= string.Empty;
            if (var.Temporary && player == null)
            {
                ScriptPoint.Reject($"这里没有玩家，存不了 {var.Display}，换成 G1、A1 这种全服变量");
                return;
            }

            if (!var.IsString && !long.TryParse(value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out _) && value.Length > 0)
            {
                MessageQueue.Enqueue(string.Format("脚本语言：结果 \"{0}\" 不是整数，写不进整数变量 {1}（要存文字用 T/A 变量，或先 VAR String 声明）（页面 {2}）", value, var.Display, Key));
                return;
            }
            ScriptVars.SetString(player, var, value);
        }

        private void SLSet(PlayerObject player, string spec, long value) => SLSet(player, spec, value.ToString(CultureInfo.InvariantCulture));

        /// <summary>编号变量往后数 n 个：A100 + 2 = A102。超过上限返回 null。</summary>
        private static string SLOffsetVar(string start, int n)
        {
            if (!ScriptVars.TryParseVar(start, out ScriptVars.VarRef v)) return null;
            int index = int.Parse(v.Key.Substring(1), CultureInfo.InvariantCulture) + n;
            if (index > ScriptVars.MaxIndex) return null;
            return v.Key[0] + index.ToString(CultureInfo.InvariantCulture);
        }

        private static string SLSeparator(string sep)
        {
            switch (sep)
            {
                case "空格": case "SPACE": return " ";
                case "逗号": return ",";
                case "竖线": return "|";
                case "TAB": return "\t";
            }
            return sep;
        }

        private static Random SLRandom => RandomProvider.GetThreadRandom();

        #endregion

        #region 检查

        private bool RunScriptLangCheck(PlayerObject player, IList<string> p)
        {
            if (p.Count == 0) return false;

            switch (p[0])
            {
                case "FAIL":
                    return false;

                case "STR":
                    {
                        string left = SLValue(player, p[1]), op = p[2], right = SLValue(player, p[3]);
                        switch (op.ToUpperInvariant())
                        {
                            case "为空": case "空": case "EMPTY": return left.Length == 0;
                            case "不为空": case "非空": case "NOTEMPTY": return left.Length > 0;
                        }
                        return ScriptLang.CompareString(left, op, right);
                    }

                case "STRLEN":
                    {
                        if (!SLLong(player, p[3], out long n, "CHKSTRLEN 的数字")) return false;
                        return ScriptVars.Compare(p[2], SLValue(player, p[1]).Length, n);
                    }

                case "TIME":
                    {
                        string a = SLValue(player, p[1]), b = SLValue(player, p[2]);
                        if (!ScriptLang.TryParseClock(a, out int start) || !ScriptLang.TryParseClock(b, out int end))
                        {
                            MessageQueue.Enqueue(string.Format("脚本语言：CHKTIME 的时间 \"{0}\" \"{1}\" 看不懂，要写 20:00 这种（页面 {2}）", a, b, Key));
                            return false;
                        }
                        int now = (int)ScriptLang.LocalNow.TimeOfDay.TotalSeconds;
                        //开始 <= 现在 < 结束；开始比结束晚 = 跨零点（22:00 到 02:00）
                        return start <= end ? now >= start && now < end : now >= start || now < end;
                    }

                case "DATE":
                    {
                        string a = SLValue(player, p[1]), b = SLValue(player, p[2]);
                        if (!ScriptLang.TryParseDateTime(a, out DateTime start) || !ScriptLang.TryParseDateTime(b, out DateTime end))
                        {
                            MessageQueue.Enqueue(string.Format("脚本语言：CHKDATE 的日期 \"{0}\" \"{1}\" 看不懂，要写 2026-12-24 这种（页面 {2}）", a, b, Key));
                            return false;
                        }
                        //结束只写日期 = 那一天整天都算
                        if (end.TimeOfDay == TimeSpan.Zero && !b.Contains(':')) end = end.AddDays(1).AddTicks(-1);
                        DateTime now = ScriptLang.LocalNow;
                        return now >= start && now <= end;
                    }

                case "WEEK":
                    {
                        int today = ScriptLang.WeekDay(ScriptLang.LocalNow);
                        for (int i = 1; i < p.Count; i++)
                        {
                            int d = ScriptLang.ParseWeekDay(SLValue(player, p[i]));
                            if (d == 0) MessageQueue.Enqueue(string.Format("脚本语言：CHKWEEKDAY 的 \"{0}\" 看不懂，写 1-7（页面 {1}）", p[i], Key));
                            if (d == today) return true;
                        }
                        return false;
                    }
            }
            return false;
        }

        #endregion

        #region 动作

        private static bool EtTextVariable(string name, bool text, out ScriptVars.VarRef variable) =>
            ScriptVars.TryParseVar(name, out variable) &&
            name.StartsWith(text ? "S$" : "N$", StringComparison.OrdinalIgnoreCase);

        private void RunScriptLangAct(PlayerObject player, IList<string> p)
        {
            if (p.Count < 2) return;
            string cmd = p[0], target = p[1];

            switch (cmd)
            {
                #region 字符串
                case "ETSETINDEXEDTEXT":
                    if (player == null)
                    {
                        ScriptPoint.Reject("ETSETINDEXEDTEXT 只能写当前角色的文字变量");
                        return;
                    }
                    if (p.Count != 4 || !EtTextVariable(p[2], false, out var index) || !EtTextVariable(p[3], true, out var source))
                    {
                        ScriptPoint.Reject("ETSETINDEXEDTEXT 的数字序号或文字来源无效");
                        return;
                    }
                    long suffix = ScriptVars.GetInt(player, index);
                    if (suffix < 0 || !EtTextVariable(target + suffix.ToString(CultureInfo.InvariantCulture), true, out var destination))
                    {
                        ScriptPoint.Reject("ETSETINDEXEDTEXT 的序号不能为负数，带序号的变量名最长 64 个字符");
                        return;
                    }
                    ScriptVars.SetString(player, destination, ScriptVars.GetString(player, source));
                    return;

                case "STRCAT":
                    {
                        var sb = new StringBuilder();
                        for (int i = 2; i < p.Count; i++) sb.Append(SLValue(player, p[i]));
                        SLSet(player, target, sb.ToString());
                        return;
                    }
                case "STRLEN":
                    SLSet(player, target, SLValue(player, p[2]).Length);
                    return;
                case "STRTRIM":
                    SLSet(player, target, SLValue(player, p[2]).Trim());
                    return;
                case "STRUPPER":
                    SLSet(player, target, SLValue(player, p[2]).ToUpperInvariant());
                    return;
                case "STRLOWER":
                    SLSet(player, target, SLValue(player, p[2]).ToLowerInvariant());
                    return;
                case "STRSUB":
                    {
                        string s = SLValue(player, p[2]);
                        if (!SLLong(player, p[3], out long start, "STRSUB 的起点")) return;
                        long len = long.MaxValue;
                        if (p.Count >= 5 && !SLLong(player, p[4], out len, "STRSUB 的长度")) return;
                        SLSet(player, target, SLSubstring(s, start, len));
                        return;
                    }
                case "STRLEFT":
                    {
                        string s = SLValue(player, p[2]);
                        if (!SLLong(player, p[3], out long len, cmd + " 的长度")) return;
                        SLSet(player, target, SLSubstring(s, 1, len));
                        return;
                    }
                case "STRRIGHT":
                    {
                        string s = SLValue(player, p[2]);
                        if (!SLLong(player, p[3], out long len, cmd + " 的长度")) return;
                        len = Math.Clamp(len, 0, s.Length);
                        SLSet(player, target, s.Substring(s.Length - (int)len));
                        return;
                    }
                case "STRPOS":
                    {
                        string s = SLValue(player, p[2]), find = SLValue(player, p[3]);
                        long start = 1;
                        if (p.Count >= 5 && !SLLong(player, p[4], out start, "STRPOS 的起点")) return;
                        if (start < 1) start = 1;
                        if (find.Length == 0 || start > s.Length) { SLSet(player, target, 0); return; }
                        SLSet(player, target, s.IndexOf(find, (int)start - 1, StringComparison.Ordinal) + 1);
                        return;
                    }
                case "STRREPLACE":
                    {
                        string s = SLValue(player, p[2]), from = SLValue(player, p[3]), to = p.Count >= 5 ? SLValue(player, p[4]) : string.Empty;
                        SLSet(player, target, from.Length == 0 ? s : s.Replace(from, to, StringComparison.Ordinal));
                        return;
                    }
                case "STRITEM":
                    {
                        string s = SLValue(player, p[2]), sep = SLSeparator(SLValue(player, p[3]));
                        if (!SLLong(player, p[4], out long n, "STRITEM 的第几段")) return;
                        string[] pieces = sep.Length == 0 ? new[] { s } : s.Split(sep);
                        long idx = n > 0 ? n - 1 : pieces.Length + n;
                        SLSet(player, target, idx >= 0 && idx < pieces.Length && n != 0 ? pieces[idx] : string.Empty);
                        return;
                    }
                case "STRSPLIT":
                    {
                        string s = SLValue(player, p[2]), sep = SLSeparator(SLValue(player, p[3]));
                        string[] pieces = s.Length == 0 ? Array.Empty<string>() : sep.Length == 0 ? new[] { s } : s.Split(sep);
                        int written = 0;
                        for (int i = 0; i < pieces.Length; i++)
                        {
                            string v = SLOffsetVar(p[4], i);
                            if (v == null)
                            {
                                MessageQueue.Enqueue(string.Format("脚本语言：STRSPLIT 分出 {0} 段，变量编号超过上限，只写了 {1} 段（页面 {2}）", pieces.Length, written, Key));
                                break;
                            }
                            SLSet(player, v, pieces[i]);
                            written++;
                        }
                        SLSet(player, target, written);
                        return;
                    }
                case "NUMTOSTR":
                    {
                        if (!SLLong(player, p[2], out long n, "NUMTOSTR 的数字")) return;
                        string style = p.Count >= 4 ? SLValue(player, p[3]) : "万";
                        SLSet(player, target, SLNumberText(n, style));
                        return;
                    }
                #endregion

                #region 时间
                case "GETTIME":
                    {
                        string format = p.Count >= 3 ? SLValue(player, p[2]) : string.Empty;
                        long stamp = ScriptLang.NowStamp;
                        if (p.Count >= 4)
                        {
                            string st = SLValue(player, p[3]);
                            if (!ScriptLang.TryParseStamp(st, out stamp))
                            {
                                MessageQueue.Enqueue(string.Format("脚本语言：GETTIME 的时间 \"{0}\" 看不懂（页面 {1}）", st, Key));
                                return;
                            }
                        }
                        if (!ScriptLang.TryFormatTime(stamp, format, out string value))
                        {
                            MessageQueue.Enqueue(string.Format("脚本语言：GETTIME 的格式 \"{0}\" 看不懂（页面 {1}）", format, Key));
                            return;
                        }
                        SLSet(player, target, value);
                        return;
                    }
                case "TIMEDIFF":
                    {
                        string a = SLValue(player, p[2]), b = SLValue(player, p[3]);
                        if (!ScriptLang.TryParseStamp(a, out long start) || !ScriptLang.TryParseStamp(b, out long end))
                        {
                            MessageQueue.Enqueue(string.Format("脚本语言：TIMEDIFF 的时间 \"{0}\" \"{1}\" 看不懂（页面 {2}）", a, b, Key));
                            return;
                        }
                        string unit = p.Count >= 5 ? SLValue(player, p[4]) : string.Empty;
                        if (!ScriptLang.TryDiff(start, end, unit, out long diff))
                        {
                            MessageQueue.Enqueue(string.Format("脚本语言：TIMEDIFF 的单位 \"{0}\" 看不懂，能用 秒 分 时 天 周 满天（页面 {1}）", unit, Key));
                            return;
                        }
                        SLSet(player, target, diff);
                        return;
                    }
                case "SECTOSTR":
                    {
                        if (!SLLong(player, p[2], out long sec, "SECTOSTR 的秒数")) return;
                        SLSet(player, target, ScriptLang.SecondsToText(sec, p.Count >= 4 ? SLValue(player, p[3]) : string.Empty));
                        return;
                    }
                #endregion

                #region 随机
                case "MOVR":
                    {
                        if (p.Count == 3)
                        {
                            //GOM 写法：MOVR U1 100 = 0 到 99
                            if (!SLLong(player, p[2], out long n, "MOVR 的范围")) return;
                            SLSet(player, target, n <= 0 ? 0 : SLRandom.NextInt64(0, n));
                            return;
                        }
                        goto case "RANDOMNUM";
                    }
                case "RANDOMNUM":
                    {
                        if (!SLLong(player, p[2], out long a, cmd + " 的最小值") || !SLLong(player, p[3], out long b, cmd + " 的最大值")) return;
                        if (a > b) (a, b) = (b, a);
                        SLSet(player, target, b == long.MaxValue ? SLRandom.NextInt64(a, b) : SLRandom.NextInt64(a, b + 1));
                        return;
                    }
                case "RANDOMWEIGHT":
                    {
                        var values = new List<string>();
                        var weights = new List<long>();
                        long total = 0;
                        for (int i = 2; i < p.Count && values.Count < ScriptLang.MaxWeightItems; i++)
                        {
                            string item = p[i], val = item;
                            long w = 1;
                            int colon = item.LastIndexOf(':');
                            if (colon < 0) colon = item.LastIndexOf('：');
                            if (colon > 0 && long.TryParse(SLValue(player, item.Substring(colon + 1)), NumberStyles.Integer, CultureInfo.InvariantCulture, out long pw))
                            {
                                val = item.Substring(0, colon);
                                w = pw;
                            }
                            if (w <= 0) continue;
                            values.Add(SLValue(player, val));
                            weights.Add(w);
                            total += w;
                        }
                        if (total <= 0)
                        {
                            MessageQueue.Enqueue(string.Format("脚本语言：RANDOMWEIGHT 没有权重大于 0 的选项（页面 {0}）", Key));
                            return;
                        }
                        long roll = SLRandom.NextInt64(0, total);
                        for (int i = 0; i < values.Count; i++)
                        {
                            if (roll < weights[i]) { SLSet(player, target, values[i]); return; }
                            roll -= weights[i];
                        }
                        SLSet(player, target, values[values.Count - 1]);
                        return;
                    }
                #endregion

                #region 排序排行
                case "SORTVAR":
                    {
                        //p: SORTVAR 变量 前N名 名字起始 值起始 [选项…]
                        if (!SLVarRef(player, target, out ScriptVars.VarRef var)) return;
                        if (!SLLong(player, p[2], out long topN, "SORTVAR 的前N名")) return;
                        if (topN < 1) return;
                        if (topN > ScriptLang.MaxRank)
                        {
                            MessageQueue.Enqueue(string.Format("脚本语言：SORTVAR 前 {0} 名超过上限 {1}（ScriptLang.ini 的 MaxRank），按 {1} 名取（页面 {2}）", topN, ScriptLang.MaxRank, Key));
                            topN = ScriptLang.MaxRank;
                        }

                        string nameStart = p[3], valueStart = p[4], countVar = null;
                        bool asc = false, online = false;
                        for (int i = 5; i < p.Count; i++) SLRankOption(p[i], ref asc, ref online, ref countVar);

                        List<ScriptLang.RankEntry> list = ScriptLang.Rank(var, asc, online);
                        int shown = 0;
                        for (int i = 0; i < topN; i++)
                        {
                            string nv = SLOffsetVar(nameStart, i), vv = SLOffsetVar(valueStart, i);
                            if (nv == null || vv == null)
                            {
                                MessageQueue.Enqueue(string.Format("脚本语言：SORTVAR 变量编号超过上限，只写了前 {0} 名（页面 {1}）", shown, Key));
                                break;
                            }
                            //名次不够的位置清空，免得留着上一次的旧名字
                            SLSet(player, nv, i < list.Count ? list[i].Name : string.Empty);
                            SLSet(player, vv, i < list.Count ? list[i].Value.ToString(CultureInfo.InvariantCulture) : "0");
                            if (i < list.Count) shown++;
                        }
                        if (countVar != null) SLSet(player, countVar, shown);
                        return;
                    }
                case "GETRANK":
                    {
                        //p: GETRANK 目标 变量 [选项…]
                        long rank = 0;
                        if (player?.Info != null && SLVarRef(player, p[2], out ScriptVars.VarRef var))
                        {
                            string unused = null;
                            bool asc = false, online = false;
                            for (int i = 3; i < p.Count; i++) SLRankOption(p[i], ref asc, ref online, ref unused);

                            List<ScriptLang.RankEntry> list = ScriptLang.Rank(var, asc, online);
                            int idx = list.FindIndex(x => x.CharacterIndex == player.Info.Index);
                            rank = idx + 1;
                        }
                        SLSet(player, target, rank);
                        return;
                    }
                case "RESETVAR":
                    {
                        if (!SLVarRef(player, target, out ScriptVars.VarRef var)) return;
                        int n = ScriptVars.ClearAllPlayers(var);
                        MessageQueue.Enqueue(string.Format("脚本语言：RESETVAR 清空了 {0} 个角色的 {1}（页面 {2}）", n, var.Display, Key));
                        return;
                    }
                #endregion
            }
        }

        private static void SLRankOption(string opt, ref bool asc, ref bool online, ref string countVar)
        {
            switch ((opt ?? string.Empty).Trim('"').ToUpperInvariant())
            {
                case "升序": case "ASC": case "从小到大": asc = true; return;
                case "降序": case "DESC": case "从大到小": asc = false; return;
                case "在线": case "ONLINE": online = true; return;
                case "全部": case "ALL": online = false; return;
            }
            if (ScriptVars.TryParseVar(opt, out _)) countVar = opt;
        }

        /// <summary>起点从 1 数，负数从末尾数（-1 = 最后一个字）。</summary>
        private static string SLSubstring(string s, long start, long len)
        {
            if (string.IsNullOrEmpty(s) || len <= 0) return string.Empty;
            long from = start > 0 ? start - 1 : start < 0 ? s.Length + start : 0;
            if (from < 0) from = 0;
            if (from >= s.Length) return string.Empty;
            long count = Math.Min(len, s.Length - from);
            return s.Substring((int)from, (int)count);
        }

        private static string SLNumberText(long n, string style)
        {
            switch ((style ?? string.Empty).Trim().ToUpperInvariant())
            {
                case "千分位": case "逗号": case ",": case "N0":
                    return n.ToString("#,0", CultureInfo.InvariantCulture);
            }

            decimal abs = Math.Abs((decimal)n);
            string sign = n < 0 ? "-" : string.Empty;
            if (abs >= 100000000L) return sign + SLTrimNumber(abs / 100000000m) + "亿";
            if (abs >= 10000L) return sign + SLTrimNumber(abs / 10000m) + "万";
            return n.ToString(CultureInfo.InvariantCulture);
        }

        //保留一位小数，往下取，去掉 .0：12345 → 1.2；120000 → 12
        private static string SLTrimNumber(decimal v)
        {
            decimal f = Math.Floor(v * 10) / 10;
            return f.ToString("0.#", CultureInfo.InvariantCulture);
        }

        #endregion
    }
}
