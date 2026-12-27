using System.Globalization;
using Server.MirEnvir;

namespace Server.MirObjects
{
    //老 GOM 命令：会员名单、到期时间、会员类型和等级
    public partial class NPCSegment
    {
        /// <summary>名单里的一行：谁、什么时间、是不是 ADDUSERDATE 写的加入日期。</summary>
        private readonly record struct MemberLine(int Row, string Who, DateTime Time, bool Joined);

        private const string MemberJoined = "加入";

        private static bool OpenMemberList(string path, out string full, out List<string> lines)
        {
            lines = null;
            if (!GomTextFiles.TryResolve(path, out full, out string error) || (lines = GomTextFiles.ReadLines(full, out error)) == null)
                return ScriptPoint.Reject(error);
            return true;
        }

        private static void SaveMemberList(string full, List<string> lines)
        {
            if (!GomTextFiles.WriteLines(full, lines, out string error)) ScriptPoint.Reject(error);
        }

        private const string AccountMark = "账号:";

        /// <summary>
        /// 一行写 名字、时间，中间用 | 或制表符或空格隔开。只认角色名；要按账号认就明写 账号:xxx。
        /// 账号和角色名是两回事，混着认会让账号恰好同名的人拿到别人的会员。
        /// </summary>
        private static MemberLine? FindMember(PlayerObject player, List<string> lines)
        {
            MemberLine? byAccount = null;
            for (int i = 0; i < lines.Count; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0 || GomTextFiles.IsComment(line)) continue;
                char mark = line.Contains('|') ? '|' : line.Contains('\t') ? '\t' : ' ';
                string[] c = line.Split(mark, mark == ' ' ? 2 : 3, StringSplitOptions.TrimEntries);
                bool name = c[0].Equals(player.Name, StringComparison.OrdinalIgnoreCase);
                if (!name && (byAccount != null || !IsAccountLine(c[0], player))) continue;
                if (c.Length < 2 || !ScriptLang.TryParseDateTime(c[1], out DateTime time))
                {
                    ScriptPoint.Reject($"名单第 {i + 1} 行的时间看不懂，要写成 2026-12-31 或 2026-12-31 20:00");
                    continue;
                }
                var found = new MemberLine(i, c[0], time, c.Length > 2 && c[2] == MemberJoined);
                if (name) return found;
                byAccount = found;
            }
            return byAccount;
        }

        private static bool IsAccountLine(string who, PlayerObject player) =>
            who.Replace('：', ':').StartsWith(AccountMark, StringComparison.Ordinal) && player.Account != null &&
            who[AccountMark.Length..].Trim().Equals(player.Account.AccountID, StringComparison.OrdinalIgnoreCase);

        /// <summary>把结果写进脚本里写的变量。认 U1、S$名字、P0、N1，也认 &lt;$STR(S$1)&gt; 这种写法。</summary>
        private void SetOldGomResult(PlayerObject player, string target, string value)
        {
            target = target.Trim().Trim('"').TrimStart('%');
            if (target.StartsWith("<$STR(", StringComparison.OrdinalIgnoreCase) && target.EndsWith(")>", StringComparison.Ordinal)) target = target[6..^2];
            if (SLVarRef(player, target, out _)) SLSet(player, target, value);
            else if (target.Length > 1 && char.IsAsciiLetter(target[0]) && target.AsSpan(1).IndexOfAnyExceptInRange('0', '9') < 0) AddVariable(player, target, value);
            else ScriptPoint.Reject($"“{target}”不是能写入的变量");
        }

        private static string Whole(double value) => ((long)value).ToString(CultureInfo.InvariantCulture);

        [OldGomCommand("ADDUSERDATE", 1, 1, "ADDUSERDATE 名单")]
        private void OldGomAddUserDate(PlayerObject player, string[] p, string[] raw)
        {
            if (!OpenMemberList(p[1], out string full, out var lines)) return;
            string who = player.Name;
            if (FindMember(player, lines) is { } old) //再加一次就从今天重新算
            {
                who = old.Who;
                lines.RemoveAt(old.Row);
            }
            lines.RemoveAll(string.IsNullOrWhiteSpace);
            lines.Add($"{who}|{ScriptLang.LocalNow:yyyy-MM-dd}|{MemberJoined}");
            SaveMemberList(full, lines);
        }

        [OldGomCommand("DELUSERDATE", 1, 1, "DELUSERDATE 名单")]
        [OldGomCommand("DELNAMEDATELIST", 1, 1, "DELNAMEDATELIST 名单")]
        private void OldGomDelUserDate(PlayerObject player, string[] p, string[] raw)
        {
            if (!OpenMemberList(p[1], out string full, out var lines) || FindMember(player, lines) is not { } old) return;
            lines.RemoveAt(old.Row);
            SaveMemberList(full, lines);
        }

        [OldGomCommand("ADDNAMEDATETIMELIST", 4, 4, "ADDNAMEDATETIMELIST 名单 天 时 分")]
        private void OldGomAddNameDateTime(PlayerObject player, string[] p, string[] raw)
        {
            if (!int.TryParse(p[2], NumberStyles.None, CultureInfo.InvariantCulture, out int days) || days > 36500 ||
                !int.TryParse(p[3], NumberStyles.None, CultureInfo.InvariantCulture, out int hours) || hours > 876000 ||
                !int.TryParse(p[4], NumberStyles.None, CultureInfo.InvariantCulture, out int minutes))
            {
                ScriptPoint.Reject("天、时、分要写不小于 0 的整数，最多 100 年");
                return;
            }
            if (!OpenMemberList(p[1], out string full, out var lines)) return;
            DateTime from = ScriptLang.LocalNow;
            string who = player.Name;
            if (FindMember(player, lines) is { } old)
            {
                if (!old.Joined && old.Time > from) from = old.Time; //没到期的往后接
                who = old.Who; //按账号写的那行，续完还是按账号
                lines.RemoveAt(old.Row);
            }
            DateTime last = ScriptLang.LocalNow.AddYears(100);
            DateTime until = from > last ? from : from.AddDays(days).AddHours(hours).AddMinutes(minutes);
            if (until > last)
            {
                ScriptPoint.Reject("加完超过 100 年了，这一次没有加");
                return;
            }
            lines.RemoveAll(string.IsNullOrWhiteSpace);
            lines.Add($"{who}|{until:yyyy-MM-dd HH:mm:ss}");
            SaveMemberList(full, lines);
        }

        [OldGomCommand("CHECKUSERDATE", 3, 6, "CHECKUSERDATE 名单 比较符 天数 [已用天数变量] [剩余天数变量]")]
        private bool OldGomCheckUserDate(PlayerObject player, string[] p, string[] raw)
        {
            if (!GomIsOp(p[2]) || !int.TryParse(p[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int limit))
                return ScriptPoint.Reject("要写成 CHECKUSERDATE 名单 < 30 P0 P1");
            if (!OpenMemberList(p[1], out _, out var lines)) return false;
            var member = FindMember(player, lines);

            //只写到天数、名单又不是 ADDUSERDATE 加的：引擎原来的用法，比的是到期前还剩几天
            if (p.Length == 4 && member is not { Joined: true })
            {
                if (member is { } past && past.Time < ScriptLang.LocalNow && p[2].StartsWith('<'))
                    ScriptPoint.Current.Report($"名单里“{player.Name}”的日期已经过了，按“还剩几天”算永远小于 {limit}，会一直成立。" +
                        "名单要是写的加入日期，请改成 CHECKUSERDATE 名单 < 天数 P0 P1，或者在那一行后面加上 |加入");
                return TryMemberDays(player, p[1], out long left) && GomCompare(p[2], left, limit);
            }

            int used = member is { } line ? Math.Max(0, (ScriptLang.LocalNow.Date - line.Time.Date).Days) : 0;
            if (raw.Length > 4) SetOldGomResult(player, raw[4], Whole(used));
            if (raw.Length > 5) SetOldGomResult(player, raw[5], Whole(member == null ? 0 : Math.Max(0, limit - used)));
            return member != null && GomCompare(p[2], used, limit);
        }

        [OldGomCommand("CHECKNAMEDATETIMELIST", 6, 6, "CHECKNAMEDATETIMELIST 名单 过期是否删除 到期变量 天变量 时变量 分变量", Shared = true)]
        private bool OldGomCheckNameDateTime(PlayerObject player, string[] p, string[] raw)
        {
            if (p[2] is not ("0" or "1")) return ScriptPoint.Reject($"过期是否删除要写 0 或 1，现在是“{p[2]}”");
            if (!OpenMemberList(p[1], out string full, out var lines)) return false;
            var member = FindMember(player, lines);
            TimeSpan left = member is { } line ? line.Time - ScriptLang.LocalNow : TimeSpan.Zero;
            bool valid = left > TimeSpan.Zero;
            if (!valid) left = TimeSpan.Zero;

            SetOldGomResult(player, raw[3], member?.Time.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) ?? string.Empty);
            SetOldGomResult(player, raw[4], Whole(left.Days));
            SetOldGomResult(player, raw[5], Whole(left.Hours));
            SetOldGomResult(player, raw[6], Whole(left.Minutes));

            if (member is { } ended && !valid && p[2] == "1")
            {
                lines.RemoveAt(ended.Row);
                SaveMemberList(full, lines);
            }
            return valid;
        }

        #region 会员类型和等级，和 CHECKMEMBERLEVEL、CHECKMEMBERTYPE 用同一份变量

        private static ScriptVars.VarRef MemberVar(bool type) =>
            ScriptVars.Named(null, ScriptVars.VarScope.Player, type ? "会员类型" : "会员等级", type);

        private static long MemberNumber(PlayerObject player, bool type) => !type ? ScriptVars.GetInt(player, MemberVar(false)) :
            long.TryParse(ScriptVars.GetString(player, MemberVar(true)), NumberStyles.Integer, CultureInfo.InvariantCulture, out long number) ? number : 0;

        [OldGomCommand("SETMEMBERTYPE", 2, 2, "SETMEMBERTYPE =|+|- 数值")]
        [OldGomCommand("SETMEMBERLEVEL", 2, 2, "SETMEMBERLEVEL =|+|- 数值")]
        private void OldGomSetMember(PlayerObject player, string[] p, string[] raw)
        {
            bool type = p[0] == "SETMEMBERTYPE";
            if (!ScriptVars.Enabled)
                ScriptPoint.Reject("需要启用脚本变量");
            else if (p[1] is not ("=" or "+" or "-") || !ushort.TryParse(p[2], NumberStyles.None, CultureInfo.InvariantCulture, out ushort value))
                ScriptPoint.Reject("要写成 = 5、+ 1 或 - 1，数值 0 到 65535");
            else
            {
                long now = MemberNumber(player, type);
                now = Math.Clamp(p[1] switch { "+" => now + value, "-" => now - value, _ => value }, 0, ushort.MaxValue);
                ScriptVars.SetString(player, MemberVar(type), now.ToString(CultureInfo.InvariantCulture));
            }
        }

        [OldGomCommand("CHECKMEMBERTYPE", 2, 2, "CHECKMEMBERTYPE =|>|< 数值", Shared = true)]
        private bool OldGomCheckMemberType(PlayerObject player, string[] p, string[] raw)
        {
            if (!GomIsOp(p[1]) || !long.TryParse(p[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out long value))
                return ScriptPoint.Reject("要写成 CHECKMEMBERTYPE = 5");
            return ScriptVars.Enabled && GomCompare(p[1], MemberNumber(player, true), value);
        }

        #endregion
    }
}
