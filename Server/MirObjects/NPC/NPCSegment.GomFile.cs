using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Server.MirEnvir;

namespace Server.MirObjects
{
    /// <summary>
    /// 新 GOM 写法的文本读写、ini 读写、IP / 账号名单，以及两个触发页面专用命令（claude/gom-file-triggers）。
    /// 文件都在服务端 Envir 目录里（..\QuestDiary\a.txt = Envir\QuestDiary\a.txt），规则见 GomTextFiles.cs。
    /// 存结果的变量用 PR #10 的持久变量（U1 T1 G1 A1，或 HUMAN 名字 / GLOBAL 名字），GOM 的 &lt;$STR(变量)&gt; 包着写也认。
    /// 完整说明见 GOM文本名单和触发点说明.md。
    ///
    /// #IF
    ///   CHECKTEXTLIST 文件 文字 [文字2]          有一行和文字相同（忽略大小写）；两个文字 = 一行的前两段分别相同（区分大小写）
    ///   CHECKCONTAINSTEXTLIST 文件 文字          有一行包含这个文字
    ///   CHECKCONTAINSTEXTLISTEX 文件 文字        这个文字包含文件里某一行（文件里放关键字）
    ///   GETSTRINGPOSEX 文件 文字 行号变量 [整行变量]   有一行包含文字就成立，并把行号（从 0 数）和那一行存进变量
    ///   CHECKIPLIST 文件 / CHECKACCOUNTLIST 文件 自己的登录 IP / 账号在名单里
    ///   CHECKNAMEIPLIST 文件 / CHECKACCOUNTIPLIST 文件  名单里有一行 “角色名(账号) IP” 和自己对得上
    /// #ACT
    ///   ADDTEXTLIST 文件 文字… / DELTEXTLIST 文件 文字…   加一行（已有就不加）/ 删掉相同的行
    ///   ADDTEXTLISTEX 文件 文字… 行号            写到第几行（从 0 数），那行原来的字盖掉
    ///   DELTEXT 文件 行号 [0|1]                   删一行；1 = 留成空行，后面的行号不变
    ///   GETLISTSTRING 文件 行号 变量1 [变量2]     读一行；写了变量2 时按 “名字:值” 拆开
    ///   GETTEXTLINECOUNT 文件 变量                文件有几行
    ///   GETSTRINGPOS 文件 文字 变量               文字在第几行（从 0 数），没有 = 9999999
    ///   WRITECONFIGFILEITEM 文件 区段 键 值… [FAST]   写 ini
    ///   READCONFIGFILEITEM 文件 区段 键 变量 [FAST]    读 ini，没有这项 = 空
    ///   DELCONFIGFILEITEM 文件 区段 键 [FAST] / DELCONFIGFILESECTION 文件 区段 [FAST]
    ///   ADDIPLIST / DELIPLIST / ADDACCOUNTLIST / DELACCOUNTLIST 文件    把自己的 IP / 账号加进或移出名单
    ///   CHANGEGETEXP 数值|+数值|-数值|百分比%    只在 [@GetExp] 页面里有效：改这次得的经验
    ///   STOPITEMDROP / H.STOPITEMDROP             只在丢物品前页面里有效：不让丢
    /// </summary>
    public partial class NPCSegment
    {
        private const string GomFileTag = "文本名单";
        private const string GomNotFound = "9999999";

        private static readonly Regex GomStrWrap = new Regex(@"^<\$STR\((.+)\)>$", RegexOptions.IgnoreCase);

        #region 解析

        private static bool IsGomFileCommand(string cmd, bool check)
        {
            if (check)
            {
                switch (cmd)
                {
                    case "CHECKTEXTLIST": case "CHECKCONTAINSTEXTLIST": case "CHECKCONTAINSTEXTLISTEX": case "GETSTRINGPOSEX":
                    case "CHECKIPLIST": case "CHECKACCOUNTLIST": case "CHECKNAMEIPLIST": case "CHECKACCOUNTIPLIST":
                    case "CHECKGUILDLIST": case "CHECKOFGUILD":
                    case "GOMHASHTABLECONTAINSKEY":
                    case "CHECKMIRRORMAP":
                        return true;
                }
                return false;
            }

            switch (cmd)
            {
                case "ADDTEXTLIST": case "DELTEXTLIST": case "ADDTEXTLISTEX": case "DELTEXT":
                case "GETLISTSTRING": case "GETTEXTLINECOUNT": case "GETSTRINGPOS":
                case "SORTVARTOLIST":
                case "WRITECONFIGFILEITEM": case "READCONFIGFILEITEM": case "DELCONFIGFILEITEM": case "DELCONFIGFILESECTION":
                case "ADDIPLIST": case "DELIPLIST": case "ADDACCOUNTLIST": case "DELACCOUNTLIST":
                case "ADDGUILDLIST": case "DELGUILDLIST":
                case "CHANGEGETEXP": case "STOPITEMDROP": case "H.STOPITEMDROP":
                case "GOMHASHTABLECREATE": case "GOMHASHTABLEGET": case "GOMHASHTABLEREMOVE":
                case "GOMHASHTABLECLEAR": case "GOMHASHTABLELOAD": case "GOMHASHTABLELOADEX":
                    return true;
            }
            return false;
        }

        /// <summary>拆参数：引号里的空格不拆；&lt;$STR(T1)&gt; 这种 GOM 包法在“存结果的变量”位置上会去掉。</summary>
        private string[] GomFileTokens(string line)
        {
            return ParseArguments(ScriptLangTokens(line).ToArray());
        }

        /// <summary>读一个存结果的变量：U1 / T1 / G1 / A1，或 HUMAN 名字 / GLOBAL 名字，或 &lt;$STR(T1)&gt;。读不出返回 null。</summary>
        private static string GomFileTarget(string[] t, ref int i)
        {
            if (i >= t.Length) return null;
            string first = t[i];
            Match m = GomStrWrap.Match(first);
            if (m.Success)
            {
                var copy = (string[])t.Clone();
                copy[i] = m.Groups[1].Value.Trim();
                return ScriptLangTarget(copy, ref i);
            }
            return ScriptLangTarget(t, ref i);
        }

        /// <summary>FAST、OLDMODE 是 GOM 的速度选项，我们读写都带缓存，直接去掉。</summary>
        private static List<string> GomStripMode(string[] t, int from)
        {
            var list = new List<string>();
            for (int i = from; i < t.Length; i++) list.Add(t[i]);
            while (list.Count > 0)
            {
                string last = list[list.Count - 1].ToUpperInvariant();
                if (last == "FAST" || last == "OLDMODE") list.RemoveAt(list.Count - 1);
                else break;
            }
            return list;
        }

        /// <summary>开服时就能看出的路径错误先提示一次（路径里有变量的到执行时再查）。</summary>
        private void GomCheckPathAtLoad(string path, string line)
        {
            if (string.IsNullOrEmpty(path) || path.Contains("<$") || ScriptVars.TryParseVar(path, out _)) return;
            if (!GomTextFiles.TryResolve(path, out _, out string error))
                MessageQueue.Enqueue(string.Format("{0}：{1}（{2}，页面 {3}）", GomFileTag, error, line, Key));
        }

        private bool GomNeedVars(string cmd, string line)
        {
            if (ScriptVars.Enabled) return true;
            MessageQueue.Enqueue(string.Format("{0}：持久变量没开（ScriptVars.ini 的 Enabled），{1} 存不了结果（{2}）", GomFileTag, cmd, line));
            return false;
        }

        private bool ParseGomFileCheck(string[] parts, string line)
        {
            string cmd = parts[0].ToUpperInvariant();
            if (!IsGomFileCommand(cmd, true)) return false;

            string[] t = GomFileTokens(line);
            string err = null;

            switch (cmd)
            {
                case "CHECKMIRRORMAP":
                    if (t.Length != 2) { err = "写法是 CHECKMIRRORMAP 镜像编号"; break; }
                    CheckList.Add(new NPCChecks(CheckType.GomFile, cmd, t[1]));
                    return true;

                case "GOMHASHTABLECONTAINSKEY":
                    if (t.Length != 2) { err = "写法是 GOMHashTableContainsKey 键"; break; }
                    CheckList.Add(new NPCChecks(CheckType.GomFile, cmd, t[1]));
                    return true;

                case "CHECKOFGUILD":
                    if (t.Length != 2) { err = "写法是 CHECKOFGUILD 行会名"; break; }
                    CheckList.Add(new NPCChecks(CheckType.GomFile, cmd, t[1]));
                    return true;

                case "CHECKGUILDLIST":
                    if (t.Length != 2) { err = "写法是 CHECKGUILDLIST 文件"; break; }
                    GomCheckPathAtLoad(t[1], line);
                    CheckList.Add(new NPCChecks(CheckType.GomFile, cmd, t[1]));
                    return true;

                case "CHECKTEXTLIST":
                    if (t.Length < 3) { err = "写法是 CHECKTEXTLIST 文件 文字 [文字2]"; break; }
                    GomCheckPathAtLoad(t[1], line);
                    CheckList.Add(new NPCChecks(CheckType.GomFile, t.Length >= 4 ? new[] { "TEXTLIST", t[1], t[2], t[3] } : new[] { "TEXTLIST", t[1], t[2] }));
                    return true;

                case "CHECKCONTAINSTEXTLIST":
                case "CHECKCONTAINSTEXTLISTEX":
                    if (t.Length < 3) { err = "写法是 " + cmd + " 文件 文字"; break; }
                    GomCheckPathAtLoad(t[1], line);
                    CheckList.Add(new NPCChecks(CheckType.GomFile, cmd == "CHECKCONTAINSTEXTLIST" ? "CONTAINS" : "CONTAINSEX", t[1], string.Join(" ", t.Skip(2))));
                    return true;

                case "GETSTRINGPOSEX":
                    {
                        if (t.Length < 4) { err = "写法是 GETSTRINGPOSEX 文件 文字 行号变量 [整行变量]"; break; }
                        if (!GomNeedVars(cmd, line)) { err = "持久变量没开"; break; }
                        int i = 3;
                        string rowVar = GomFileTarget(t, ref i);
                        string lineVar = i < t.Length ? GomFileTarget(t, ref i) : string.Empty;
                        if (rowVar == null || lineVar == null) { err = "存结果的变量要写 U1、T1、G1、A1 或 HUMAN 名字 / GLOBAL 名字（GOM 的 N$、S$ 变量我们没有）"; break; }
                        GomCheckPathAtLoad(t[1], line);
                        CheckList.Add(new NPCChecks(CheckType.GomFile, "POSEX", t[1], t[2], rowVar, lineVar));
                        return true;
                    }

                case "CHECKIPLIST":
                case "CHECKACCOUNTLIST":
                case "CHECKNAMEIPLIST":
                case "CHECKACCOUNTIPLIST":
                    if (t.Length < 2) { err = "写法是 " + cmd + " 文件"; break; }
                    GomCheckPathAtLoad(t[1], line);
                    CheckList.Add(new NPCChecks(CheckType.GomFile, cmd, t[1]));
                    return true;
            }

            MessageQueue.Enqueue(string.Format("{0}：{1}（{2}，页面 {3}）", GomFileTag, err, line, Key));
            CheckList.Add(new NPCChecks(CheckType.GomFile, "FAIL")); //写错了让这条判断不成立，免得条件被跳过
            return true;
        }

        private bool ParseGomFileAct(List<NPCActions> acts, string[] parts, string line)
        {
            string cmd = parts[0].ToUpperInvariant();
            if (ParseMirrorAction(acts, parts, line)) return true;
            if (!IsGomFileCommand(cmd, false)) return false;

            string[] t = GomFileTokens(line);
            if (cmd.StartsWith("GOMHASHTABLE", StringComparison.Ordinal))
            {
                ParseGomHashTableAct(acts, cmd, t, line);
                return true;
            }

            string usage = null;

            switch (cmd)
            {
                case "SORTVARTOLIST":
                    if (t.Length != 6) { usage = "SORTVARTOLIST 变量名 来源文件 输出文件 排序模式 输出格式"; break; }
                    GomCheckPathAtLoad(t[2], line);
                    GomCheckPathAtLoad(t[3], line);
                    acts.Add(new NPCActions(ActionType.GomFile, cmd, t[1], t[2], t[3], t[4], t[5]));
                    return true;
                case "STOPITEMDROP":
                case "H.STOPITEMDROP":
                    acts.Add(new NPCActions(ActionType.GomFile, "STOPITEMDROP"));
                    return true;

                case "CHANGEGETEXP":
                    if (t.Length < 2) { usage = "CHANGEGETEXP 数值（也可 +数值、-数值、百分比%）"; break; }
                    acts.Add(new NPCActions(ActionType.GomFile, "CHANGEGETEXP", t[1]));
                    return true;

                case "ADDTEXTLIST":
                case "DELTEXTLIST":
                    {
                        if (t.Length < 3) { usage = cmd + " 文件 文字"; break; }
                        GomCheckPathAtLoad(t[1], line);
                        var p = new List<string> { cmd, t[1] };
                        p.AddRange(t.Skip(2));
                        acts.Add(new NPCActions(ActionType.GomFile, p.ToArray()));
                        return true;
                    }

                case "ADDTEXTLISTEX":
                    {
                        if (t.Length < 4) { usage = "ADDTEXTLISTEX 文件 文字 行号"; break; }
                        GomCheckPathAtLoad(t[1], line);
                        var p = new List<string> { cmd, t[1], t[t.Length - 1] }; //行号放前面，后面全是要写的文字
                        p.AddRange(t.Skip(2).Take(t.Length - 3));
                        acts.Add(new NPCActions(ActionType.GomFile, p.ToArray()));
                        return true;
                    }

                case "DELTEXT":
                    if (t.Length < 3) { usage = "DELTEXT 文件 行号 [0=不留空行|1=留空行]"; break; }
                    GomCheckPathAtLoad(t[1], line);
                    acts.Add(new NPCActions(ActionType.GomFile, cmd, t[1], t[2], t.Length >= 4 ? t[3] : "0"));
                    return true;

                case "GETLISTSTRING":
                    {
                        if (t.Length < 4) { usage = "GETLISTSTRING 文件 行号 变量1 [变量2]"; break; }
                        if (!GomNeedVars(cmd, line)) return true;
                        int i = 3;
                        string v1 = GomFileTarget(t, ref i);
                        string v2 = i < t.Length ? GomFileTarget(t, ref i) : string.Empty;
                        if (v1 == null || v2 == null) { usage = "GETLISTSTRING 文件 行号 变量1 [变量2]（变量写 U1、T1、G1、A1 或 HUMAN 名字 / GLOBAL 名字）"; break; }
                        GomCheckPathAtLoad(t[1], line);
                        acts.Add(new NPCActions(ActionType.GomFile, cmd, t[1], t[2], v1, v2));
                        return true;
                    }

                case "GETTEXTLINECOUNT":
                    {
                        if (t.Length < 3) { usage = "GETTEXTLINECOUNT 文件 变量"; break; }
                        if (!GomNeedVars(cmd, line)) return true;
                        int i = 2;
                        string v = GomFileTarget(t, ref i);
                        if (v == null) { usage = "GETTEXTLINECOUNT 文件 变量（变量写 U1、G1 或 HUMAN 名字 / GLOBAL 名字）"; break; }
                        GomCheckPathAtLoad(t[1], line);
                        acts.Add(new NPCActions(ActionType.GomFile, cmd, t[1], v));
                        return true;
                    }

                case "GETSTRINGPOS":
                    {
                        if (t.Length < 3) { usage = "GETSTRINGPOS 文件 文字 变量"; break; }
                        if (!GomNeedVars(cmd, line)) return true;
                        int i = t.Length - 1;
                        if (t.Length >= 5 && ScriptVars.TryParseScope(t[t.Length - 2], out _)) i = t.Length - 2; //HUMAN 名字 / GLOBAL 名字
                        int start = i;
                        string v = t.Length >= 4 ? GomFileTarget(t, ref i) : null;
                        if (v == null || i != t.Length || start < 3)
                        {
                            usage = "GETSTRINGPOS 文件 文字 变量（GOM 原写法把结果放 N0，我们没有 N 变量，最后要多写一个存结果的变量，比如 U1）";
                            break;
                        }
                        GomCheckPathAtLoad(t[1], line);
                        acts.Add(new NPCActions(ActionType.GomFile, cmd, t[1], v, string.Join(" ", t.Skip(2).Take(start - 2))));
                        return true;
                    }

                case "WRITECONFIGFILEITEM":
                    {
                        var r = GomStripMode(t, 1);
                        if (r.Count < 4) { usage = "WRITECONFIGFILEITEM 文件 区段 键 值"; break; }
                        GomCheckPathAtLoad(r[0], line);
                        var p = new List<string> { cmd };
                        p.AddRange(r);
                        acts.Add(new NPCActions(ActionType.GomFile, p.ToArray()));
                        return true;
                    }

                case "READCONFIGFILEITEM":
                    {
                        var r = GomStripMode(t, 1);
                        if (r.Count < 4) { usage = "READCONFIGFILEITEM 文件 区段 键 变量"; break; }
                        if (!GomNeedVars(cmd, line)) return true;
                        string[] ra = r.ToArray();
                        int i = 3;
                        string v = GomFileTarget(ra, ref i);
                        if (v == null) { usage = "READCONFIGFILEITEM 文件 区段 键 变量（变量写 T1、A1 或 HUMAN 名字 / GLOBAL 名字）"; break; }
                        GomCheckPathAtLoad(r[0], line);
                        acts.Add(new NPCActions(ActionType.GomFile, cmd, r[0], r[1], r[2], v));
                        return true;
                    }

                case "DELCONFIGFILEITEM":
                    {
                        var r = GomStripMode(t, 1);
                        if (r.Count < 3) { usage = "DELCONFIGFILEITEM 文件 区段 键"; break; }
                        GomCheckPathAtLoad(r[0], line);
                        acts.Add(new NPCActions(ActionType.GomFile, cmd, r[0], r[1], r[2]));
                        return true;
                    }

                case "DELCONFIGFILESECTION":
                    {
                        var r = GomStripMode(t, 1);
                        if (r.Count < 2) { usage = "DELCONFIGFILESECTION 文件 区段"; break; }
                        GomCheckPathAtLoad(r[0], line);
                        acts.Add(new NPCActions(ActionType.GomFile, cmd, r[0], r[1]));
                        return true;
                    }

                case "ADDIPLIST":
                case "DELIPLIST":
                case "ADDACCOUNTLIST":
                case "DELACCOUNTLIST":
                    if (t.Length < 2) { usage = cmd + " 文件"; break; }
                    GomCheckPathAtLoad(t[1], line);
                    acts.Add(new NPCActions(ActionType.GomFile, cmd, t[1]));
                    return true;

                case "ADDGUILDLIST":
                case "DELGUILDLIST":
                    if (t.Length != 2) { usage = cmd + " 文件"; break; }
                    GomCheckPathAtLoad(t[1], line);
                    acts.Add(new NPCActions(ActionType.GomFile, cmd, t[1]));
                    return true;
            }

            MessageQueue.Enqueue(string.Format("{0}：写法是 {1}（{2}，页面 {3}）", GomFileTag, usage, line, Key));
            return true;
        }

        #endregion

        #region 执行

        private static readonly Dictionary<string, long> _gomWarned = new Dictionary<string, long>();

        /// <summary>执行时的错误提示，同一句一分钟最多提示一次，防止刷屏。</summary>
        private void GomWarn(string text)
        {
            string msg = string.Format("{0}：{1}（页面 {2}）", GomFileTag, text, Key);
            long now = Environment.TickCount64;
            lock (_gomWarned)
            {
                if (_gomWarned.TryGetValue(msg, out long last) && now - last < 60000) return;
                if (_gomWarned.Count > 500) _gomWarned.Clear();
                _gomWarned[msg] = now;
            }
            MessageQueue.Enqueue(msg);
        }

        private bool GomPath(PlayerObject player, string token, out string full)
        {
            if (GomTextFiles.TryResolve(SLValue(player, token), out full, out string error)) return true;
            GomWarn(error);
            return false;
        }

        private static string GomJoin(PlayerObject player, IList<string> p, int from, int count = int.MaxValue)
        {
            var sb = new StringBuilder();
            for (int i = from; i < p.Count && count > 0; i++, count--)
            {
                if (sb.Length > 0) sb.Append(' ');
                sb.Append(SLValue(player, p[i]));
            }
            return sb.ToString();
        }

        private bool GomInt(PlayerObject player, string token, out int value, string what)
        {
            string s = SLValue(player, token).Trim();
            if (int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out value) && value >= 0) return true;
            GomWarn(string.Format("{0} \"{1}\" 不是 0 或正整数", what, s));
            return false;
        }

        private void GomSet(PlayerObject player, string spec, string value)
        {
            if (string.IsNullOrEmpty(spec)) return;
            if (player == null && IsPlayerScopeSpec(spec))
            {
                GomWarn("这里没有玩家（开服、定时脚本），存不了个人变量 " + spec + "，用 G / A 全服变量");
                return;
            }
            SLSet(player, spec, value);
        }

        private bool RunGomFileCheck(PlayerObject player, IList<string> p)
        {
            if (p.Count == 0) return false;
            string cmd = p[0];
            if (cmd == "FAIL") return false;
            if (cmd == "GOMHASHTABLECONTAINSKEY")
                return GomScriptHashTable.Contains(SLValue(player, p[1]));
            if (cmd == "CHECKMIRRORMAP") return GomMirrorMaps.Find(SLValue(player, p[1])) != null;
            if (cmd == "CHECKOFGUILD")
                return player?.MyGuild is { } guild && GomTextFiles.SameLine(guild.Name, SLValue(player, p[1]));
            if (p.Count < 2 || !GomPath(player, p[1], out string full)) return false;

            var lines = GomTextFiles.PeekLines(full, out string error);
            if (lines == null)
            {
                GomWarn(error);
                return false;
            }

            switch (cmd)
            {
                case "CHECKGUILDLIST":
                    return player?.MyGuild is { } memberGuild && GomTextFiles.ContainsLine(lines, memberGuild.Name, null);

                case "TEXTLIST":
                    return GomTextFiles.ContainsLine(lines, SLValue(player, p[2]), p.Count >= 4 ? SLValue(player, p[3]) : null);

                case "CONTAINS":
                    {
                        string s = SLValue(player, p[2]);
                        if (s.Length == 0) return false;
                        return lines.Any(l => !GomTextFiles.IsComment(l) && l.IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0);
                    }

                case "CONTAINSEX":
                    {
                        string s = SLValue(player, p[2]);
                        if (s.Length == 0) return false;
                        return lines.Any(l => !GomTextFiles.IsComment(l) && l.Trim().Length > 0 && s.IndexOf(l.Trim(), StringComparison.OrdinalIgnoreCase) >= 0);
                    }

                case "POSEX":
                    {
                        string s = SLValue(player, p[2]);
                        if (s.Length == 0) return false;
                        for (int i = 0; i < lines.Count; i++)
                        {
                            if (GomTextFiles.IsComment(lines[i]) || lines[i].IndexOf(s, StringComparison.OrdinalIgnoreCase) < 0) continue;
                            GomSet(player, p[3], i.ToString(CultureInfo.InvariantCulture));
                            if (p.Count >= 5 && p[4].Length > 0) GomSet(player, p[4], lines[i]);
                            return true;
                        }
                        return false;
                    }

                case "CHECKIPLIST":
                case "CHECKACCOUNTLIST":
                case "CHECKNAMEIPLIST":
                case "CHECKACCOUNTIPLIST":
                    {
                        if (player == null)
                        {
                            GomWarn(cmd + " 要有玩家才能判断");
                            return false;
                        }
                        string ip = GomTextFiles.PlayerIP(player);
                        string account = GomTextFiles.PlayerAccount(player);
                        switch (cmd)
                        {
                            case "CHECKIPLIST": return GomTextFiles.ListHasValue(lines, ip, true);
                            case "CHECKACCOUNTLIST": return GomTextFiles.ListHasValue(lines, account, false);
                            case "CHECKNAMEIPLIST": return GomTextFiles.ListHasPair(lines, player.Name, ip);
                            default: return GomTextFiles.ListHasPair(lines, account, ip);
                        }
                    }
            }
            return false;
        }

        private void RunGomFileAct(PlayerObject player, IList<string> p)
        {
            if (p.Count == 0) return;
            string cmd = p[0];
            if (cmd.StartsWith("GOMHASHTABLE", StringComparison.Ordinal))
            {
                RunGomHashTableAct(player, p);
                return;
            }

            switch (cmd)
            {
                case "ADDMIRRORMAP":
                case "DELMIRRORMAP":
                case "MIRRORMAPTIME":
                    RunMirrorAction(player, p);
                    return;

                case "SORTVARTOLIST":
                    if (!GomPath(player, p[2], out string source) || !GomPath(player, p[3], out string destination)) return;
                    string order = SLValue(player, p[4]);
                    string format = SLValue(player, p[5]);
                    if (order is not ("0" or "1") || format is not ("0" or "1"))
                    {
                        GomWarn("SORTVARTOLIST 的排序模式及输出格式应为 0 或 1。");
                        return;
                    }
                    if (!GomVariableRanking.Export(p[1], source, destination, order == "1", format == "1", out string rankError))
                        GomWarn(rankError);
                    return;

                case "STOPITEMDROP":
                    if (ScriptTriggers.TryGetInterceptArgs(player, out var dropArgs) && dropArgs.ContainsKey("CURITEMMAKEINDEX"))
                        dropArgs[ScriptTriggers.CancelMark] = "1";
                    return;

                case "CHANGEGETEXP":
                    {
                        if (!ScriptTriggers.TryGetExpArgs(player, out var expArgs)) return; //不在 [@GetExp] 页面里，不起作用
                        long.TryParse(expArgs["GETEXP"], out long cur);
                        string s = SLValue(player, p[1]).Trim();
                        long value;
                        if (s.EndsWith("%") && long.TryParse(s.TrimEnd('%'), NumberStyles.Integer, CultureInfo.InvariantCulture, out long pct)) value = cur * pct / 100;
                        else if ((s.StartsWith("+") || s.StartsWith("-")) && long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out long delta)) value = cur + delta;
                        else if (long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out long set)) value = set;
                        else
                        {
                            GomWarn("CHANGEGETEXP 的值 \"" + s + "\" 不对，写数字、+数字、-数字或百分比%");
                            return;
                        }
                        expArgs["GETEXP"] = Math.Max(0, value).ToString(CultureInfo.InvariantCulture);
                        return;
                    }
            }

            if (p.Count < 2 || !GomPath(player, p[1], out string full)) return;
            string error = null;
            bool ok = true;

            switch (cmd)
            {
                case "ADDGUILDLIST":
                case "DELGUILDLIST":
                    string guild = player?.MyGuild?.Name;
                    if (string.IsNullOrWhiteSpace(guild)) return;
                    ok = cmd == "ADDGUILDLIST"
                        ? GomTextFiles.AddLine(full, guild, out error, atomic: true)
                        : GomTextFiles.DelLine(full, guild, out error, atomic: true);
                    break;

                case "ADDTEXTLIST":
                    ok = GomTextFiles.AddLine(full, GomJoin(player, p, 2), out error);
                    break;

                case "DELTEXTLIST":
                    ok = GomTextFiles.DelLine(full, GomJoin(player, p, 2), out error);
                    break;

                case "ADDTEXTLISTEX":
                    {
                        if (!GomInt(player, p[2], out int row, "行号")) return;
                        if (row > 65535) { GomWarn("ADDTEXTLISTEX 行号最大 65535"); return; }
                        ok = GomTextFiles.SetLine(full, GomJoin(player, p, 3), row, out error);
                        break;
                    }

                case "DELTEXT":
                    {
                        if (!GomInt(player, p[2], out int row, "行号")) return;
                        ok = GomTextFiles.DelRow(full, row, SLValue(player, p[3]).Trim() == "1", out error);
                        break;
                    }

                case "GETLISTSTRING":
                    {
                        if (!GomInt(player, p[2], out int row, "行号")) return;
                        var lines = GomTextFiles.PeekLines(full, out error);
                        if (lines == null) { ok = false; break; }
                        string text = row < lines.Count ? lines[row] : string.Empty;
                        if (p[4].Length > 0)
                        {
                            int colon = text.IndexOf(':');
                            if (colon < 0) colon = text.IndexOf('：'); //中文冒号也认
                            GomSet(player, p[3], colon >= 0 ? text.Substring(0, colon).Trim() : text.Trim());
                            GomSet(player, p[4], colon >= 0 ? text.Substring(colon + 1).Trim() : string.Empty);
                        }
                        else GomSet(player, p[3], text);
                        break;
                    }

                case "GETTEXTLINECOUNT":
                    {
                        var lines = GomTextFiles.PeekLines(full, out error);
                        if (lines == null) { ok = false; break; }
                        GomSet(player, p[2], lines.Count.ToString(CultureInfo.InvariantCulture));
                        break;
                    }

                case "GETSTRINGPOS":
                    {
                        var lines = GomTextFiles.PeekLines(full, out error);
                        if (lines == null) { ok = false; break; }
                        string s = GomJoin(player, new[] { p[3] }, 0);
                        string result = GomNotFound;
                        for (int i = 0; i < lines.Count; i++)
                        {
                            if (!GomTextFiles.SameLine(lines[i], s)) continue;
                            result = i.ToString(CultureInfo.InvariantCulture);
                            break;
                        }
                        GomSet(player, p[2], result);
                        break;
                    }

                case "WRITECONFIGFILEITEM":
                    ok = GomTextFiles.IniWrite(full, SLValue(player, p[2]), SLValue(player, p[3]), GomJoin(player, p, 4), out error);
                    break;

                case "READCONFIGFILEITEM":
                    {
                        ok = GomTextFiles.IniRead(full, SLValue(player, p[2]), SLValue(player, p[3]), out string value, out error);
                        if (ok) GomSet(player, p[4], value ?? string.Empty);
                        break;
                    }

                case "DELCONFIGFILEITEM":
                    ok = GomTextFiles.IniDeleteKey(full, SLValue(player, p[2]), SLValue(player, p[3]), out error);
                    break;

                case "DELCONFIGFILESECTION":
                    ok = GomTextFiles.IniDeleteSection(full, SLValue(player, p[2]), out error);
                    break;

                case "ADDIPLIST":
                case "DELIPLIST":
                case "ADDACCOUNTLIST":
                case "DELACCOUNTLIST":
                    {
                        if (player == null) { GomWarn(cmd + " 要有玩家才能用"); return; }
                        bool ipList = cmd.EndsWith("IPLIST");
                        string value = ipList ? GomTextFiles.PlayerIP(player) : GomTextFiles.PlayerAccount(player);
                        if (string.IsNullOrWhiteSpace(value)) { GomWarn(cmd + " 读不到这个玩家的" + (ipList ? " IP" : "账号")); return; }
                        ok = cmd.StartsWith("ADD") ? GomTextFiles.AddLine(full, value, out error) : GomTextFiles.DelLine(full, value, out error);
                        break;
                    }
            }

            if (!ok && !string.IsNullOrEmpty(error)) GomWarn(error);
        }

        #endregion
    }
}
