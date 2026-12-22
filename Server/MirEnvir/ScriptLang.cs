using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Server.MirDatabase;
using Server.MirObjects;

namespace Server.MirEnvir
{
    /// <summary>
    /// 脚本语言补强（claude/script-lang）：字符串、时间、随机数、变量排序排行。
    /// 命令解析和执行在 NPCSegment.ScriptLang.cs，这里放配置、时间换算、排行计算这些不依赖 NPC 的部分。
    /// 配置文件 Configs\ScriptLang.ini，第一次开服自动生成。
    /// </summary>
    public static class ScriptLang
    {
        private static MessageQueue MessageQueue => MessageQueue.Instance;

        public static string ConfigFile => Path.Combine(Settings.ConfigPath, "ScriptLang.ini");

        public const double DefaultUtcOffset = 8;

        /// <summary>脚本用的时区（小时）。null = 用服务器电脑自己的时区。</summary>
        public static double? UtcOffset = DefaultUtcOffset;
        /// <summary>SORTVAR 一次最多取多少名。</summary>
        public static int MaxRank = 100;
        /// <summary>RANDOMWEIGHT 最多多少个选项。</summary>
        public static int MaxWeightItems = 100;

        private static readonly Regex TokenRegex = new Regex(@"<\$TIME\(([^()<>]*)\)>", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        #region 配置

        public static void Load()
        {
            try
            {
                if (!File.Exists(ConfigFile)) WriteDefaultConfig();

                var reader = new InIReader(ConfigFile);
                string offset = (reader.ReadString("Time", "UtcOffset", string.Empty) ?? string.Empty).Trim();
                if (offset.Length == 0) UtcOffset = DefaultUtcOffset;
                else if (offset.Equals("Local", StringComparison.OrdinalIgnoreCase)) UtcOffset = null;
                else if (double.TryParse(offset, NumberStyles.Float, CultureInfo.InvariantCulture, out double o) && o >= -14 && o <= 14) UtcOffset = o;
                else
                {
                    UtcOffset = DefaultUtcOffset;
                    MessageQueue.Enqueue($"ScriptLang.ini：UtcOffset={offset} 无效，已使用默认 UTC+{DefaultUtcOffset}。");
                }

                MaxRank = Math.Clamp(reader.ReadInt32("Rank", "MaxRank", 100), 1, 1000);
                MaxWeightItems = Math.Clamp(reader.ReadInt32("Random", "MaxWeightItems", 100), 2, 1000);
            }
            catch (Exception ex)
            {
                MessageQueue.Enqueue("读取 ScriptLang.ini 失败：" + ex.Message);
            }
        }

        private static void WriteDefaultConfig()
        {
            Directory.CreateDirectory(Settings.ConfigPath);
            File.WriteAllLines(ConfigFile, new[]
            {
                "; 脚本语言补强（字符串、时间、随机、排序）配置。改完重启服务端生效。说明见 脚本语言补强说明.md",
                "; [Time] UtcOffset = 脚本里的时间按哪个时区算，单位小时。",
                ";   默认 8（北京时间），留空也使用 8。填写 Local 可使用服务器电脑的时区。填写 0 则使用 UTC。",
                ";   只影响本功能的 GETTIME / CHKTIME / CHKDATE / CHKWEEKDAY / <$TIME(...)> 等；原版 HOUR / MIN / DAYOFWEEK 检查不受影响（原版按 UTC 算）。",
                ";   时间戳（GETTIME 目标 时间戳）是全球统一的秒数，不受时区影响。",
                "; [Rank] MaxRank = SORTVAR 一次最多取多少名（1-1000）。",
                "; [Random] MaxWeightItems = RANDOMWEIGHT 一行最多多少个选项。",
                "[Time]",
                "UtcOffset=" + DefaultUtcOffset.ToString(CultureInfo.InvariantCulture),
                "[Rank]",
                "MaxRank=100",
                "[Random]",
                "MaxWeightItems=100",
            }, new UTF8Encoding(false));
        }

        #endregion

        #region 时间

        /// <summary>现在的 UTC 时间（用游戏主循环的时钟，和原版一致）。</summary>
        public static DateTime UtcNow => DateTime.SpecifyKind(Envir.Main.Now, DateTimeKind.Utc);

        public static DateTime ToLocal(DateTime utc)
        {
            utc = DateTime.SpecifyKind(utc, DateTimeKind.Utc);
            if (UtcOffset.HasValue) return DateTime.SpecifyKind(utc.AddHours(UtcOffset.Value), DateTimeKind.Unspecified);
            return DateTime.SpecifyKind(TimeZoneInfo.ConvertTimeFromUtc(utc, TimeZoneInfo.Local), DateTimeKind.Unspecified);
        }

        public static DateTime ToUtc(DateTime local)
        {
            local = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
            if (UtcOffset.HasValue) return DateTime.SpecifyKind(local.AddHours(-UtcOffset.Value), DateTimeKind.Utc);
            try { return TimeZoneInfo.ConvertTimeToUtc(local, TimeZoneInfo.Local); }
            catch (ArgumentException) { return TimeZoneInfo.ConvertTimeToUtc(local.AddHours(1), TimeZoneInfo.Local); } //夏令时跳过的那一小时
        }

        public static DateTime LocalNow => ToLocal(UtcNow);

        public static long NowStamp => new DateTimeOffset(UtcNow).ToUnixTimeSeconds();

        public static DateTime StampToLocal(long stamp)
        {
            stamp = Math.Clamp(stamp, -62135596800L, 253402300799L);
            return ToLocal(DateTimeOffset.FromUnixTimeSeconds(stamp).UtcDateTime);
        }

        public static long LocalToStamp(DateTime local) => new DateTimeOffset(ToUtc(local)).ToUnixTimeSeconds();

        /// <summary>时间戳写法：数字，或 现在/NOW，或 "2026-12-24 20:00" 这种日期时间。</summary>
        public static bool TryParseStamp(string text, out long stamp)
        {
            stamp = 0;
            text = (text ?? string.Empty).Trim();
            if (text.Length == 0) return false;

            switch (text.ToUpperInvariant())
            {
                case "现在":
                case "NOW":
                    stamp = NowStamp;
                    return true;
                case "今天":
                case "TODAY":
                    stamp = LocalToStamp(LocalNow.Date);
                    return true;
            }

            if (long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out stamp)) return true;

            if (TryParseDateTime(text, out DateTime dt))
            {
                stamp = LocalToStamp(dt);
                return true;
            }
            return false;
        }

        private static readonly string[] DateFormats =
        {
            "yyyy-M-d", "yyyy/M/d", "yyyy.M.d", "yyyyMMdd",
            "yyyy-M-d H:m", "yyyy/M/d H:m", "yyyy.M.d H:m",
            "yyyy-M-d H:m:s", "yyyy/M/d H:m:s", "yyyy.M.d H:m:s",
        };

        public static bool TryParseDateTime(string text, out DateTime dt)
        {
            text = (text ?? string.Empty).Trim().Replace("年", "-").Replace("月", "-").Replace("日", " ").Replace("号", " ").Trim();
            while (text.Contains("  ")) text = text.Replace("  ", " ");
            return DateTime.TryParseExact(text, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out dt);
        }

        /// <summary>"20:00" / "20:00:30" / "20" → 一天中的秒数。</summary>
        public static bool TryParseClock(string text, out int seconds)
        {
            seconds = 0;
            text = (text ?? string.Empty).Trim().Replace("：", ":").Replace("点", ":").Replace("时", ":").Replace("分", ":").Replace("秒", "").TrimEnd(':');
            string[] p = text.Split(':');
            if (p.Length < 1 || p.Length > 3) return false;

            int[] v = new int[3];
            for (int i = 0; i < p.Length; i++)
                if (!int.TryParse(p[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out v[i]) || v[i] < 0) return false;

            if (v[0] > 24 || v[1] > 59 || v[2] > 59) return false;
            seconds = v[0] * 3600 + v[1] * 60 + v[2];
            return seconds <= 24 * 3600;
        }

        /// <summary>星期：1=周一 … 7=周日。</summary>
        public static int WeekDay(DateTime local) => local.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)local.DayOfWeek;

        /// <summary>"1" "一" "周一" "星期一" "MON" "日" "天" → 1-7，看不懂返回 0。</summary>
        public static int ParseWeekDay(string text)
        {
            text = (text ?? string.Empty).Trim().ToUpperInvariant().Replace("星期", "").Replace("周", "").Replace("礼拜", "");
            switch (text)
            {
                case "1": case "一": case "MON": case "MONDAY": return 1;
                case "2": case "二": case "TUE": case "TUESDAY": return 2;
                case "3": case "三": case "WED": case "WEDNESDAY": return 3;
                case "4": case "四": case "THU": case "THURSDAY": return 4;
                case "5": case "五": case "FRI": case "FRIDAY": return 5;
                case "6": case "六": case "SAT": case "SATURDAY": return 6;
                case "7": case "0": case "日": case "天": case "末": case "SUN": case "SUNDAY": return 7;
            }
            return 0;
        }

        private static readonly string[] WeekNames = { "", "一", "二", "三", "四", "五", "六", "日" };

        /// <summary>按格式取一个时间的值。格式见说明；不是关键字时按 .NET 格式串（yyyy-MM-dd 这种）处理。</summary>
        public static bool TryFormatTime(long stamp, string format, out string value)
        {
            DateTime t = StampToLocal(stamp);
            value = string.Empty;
            string f = (format ?? string.Empty).Trim();

            switch (f.ToUpperInvariant())
            {
                case "":
                case "时间戳":
                case "STAMP":
                case "TIMESTAMP":
                    value = stamp.ToString(CultureInfo.InvariantCulture); return true;
                case "年": case "YEAR": value = t.Year.ToString(CultureInfo.InvariantCulture); return true;
                case "月": case "MONTH": value = t.Month.ToString(CultureInfo.InvariantCulture); return true;
                case "日": case "DAY": value = t.Day.ToString(CultureInfo.InvariantCulture); return true;
                case "时": case "小时": case "HOUR": value = t.Hour.ToString(CultureInfo.InvariantCulture); return true;
                case "分": case "分钟": case "MIN": case "MINUTE": value = t.Minute.ToString(CultureInfo.InvariantCulture); return true;
                case "秒": case "SEC": case "SECOND": value = t.Second.ToString(CultureInfo.InvariantCulture); return true;
                case "星期": case "周": case "WEEK": case "WEEKDAY": value = WeekDay(t).ToString(CultureInfo.InvariantCulture); return true;
                case "星期几": case "WEEKNAME": value = "星期" + WeekNames[WeekDay(t)]; return true;
                case "日期": case "DATE": value = t.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); return true;
                case "时间": case "TIME": value = t.ToString("HH:mm:ss", CultureInfo.InvariantCulture); return true;
                case "日期时间": case "DATETIME": value = t.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture); return true;
                case "今天": case "今日": case "TODAY": value = t.ToString("yyyyMMdd", CultureInfo.InvariantCulture); return true;
                case "本周": case "周号": case "WEEKNO":
                    value = (ISOWeek.GetYear(t) * 100 + ISOWeek.GetWeekOfYear(t)).ToString(CultureInfo.InvariantCulture); return true;
                case "本月": case "月号": case "MONTHNO": value = t.ToString("yyyyMM", CultureInfo.InvariantCulture); return true;
                case "今天秒": case "当天秒数": case "DAYSEC": value = ((int)t.TimeOfDay.TotalSeconds).ToString(CultureInfo.InvariantCulture); return true;
                case "今天零点": case "零点": case "DAYSTART": value = LocalToStamp(t.Date).ToString(CultureInfo.InvariantCulture); return true;
            }

            try
            {
                value = t.ToString(f, CultureInfo.InvariantCulture);
                return true;
            }
            catch (FormatException)
            {
                return false;
            }
        }

        /// <summary>两个时间戳相差多少（结束 - 开始）。天 = 按日历日算（跨过零点就算一天）。</summary>
        public static bool TryDiff(long start, long end, string unit, out long value)
        {
            value = 0;
            switch ((unit ?? string.Empty).Trim().ToUpperInvariant())
            {
                case "":
                case "秒": case "SEC": case "SECOND": case "S": value = end - start; return true;
                case "分": case "分钟": case "MIN": case "MINUTE": case "M": value = (end - start) / 60; return true;
                case "时": case "小时": case "HOUR": case "H": value = (end - start) / 3600; return true;
                case "天": case "日": case "DAY": case "D":
                    value = (long)(StampToLocal(end).Date - StampToLocal(start).Date).TotalDays; return true;
                case "周": case "WEEK": case "W":
                    {
                        DateTime a = StampToLocal(start).Date, b = StampToLocal(end).Date;
                        a = a.AddDays(1 - WeekDay(a));
                        b = b.AddDays(1 - WeekDay(b));
                        value = (long)(b - a).TotalDays / 7; return true;
                    }
                case "满天": case "FULLDAY": value = (end - start) / 86400; return true;
            }
            return false;
        }

        /// <summary>秒数 → "1天2小时3分4秒"，或钟表样式 "1天 02:03:04"。</summary>
        public static string SecondsToText(long seconds, string style)
        {
            bool neg = seconds < 0;
            if (neg) seconds = -seconds;

            long d = seconds / 86400, h = seconds % 86400 / 3600, m = seconds % 3600 / 60, s = seconds % 60;
            string st = (style ?? string.Empty).Trim().ToUpperInvariant();
            string text;

            if (st == "钟表" || st == "CLOCK")
            {
                text = (d > 0 ? d + "天 " : string.Empty) + string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}:{2:00}", h, m, s);
            }
            else
            {
                var sb = new StringBuilder();
                if (d > 0) sb.Append(d).Append('天');
                if (h > 0) sb.Append(h).Append("小时");
                if (m > 0) sb.Append(m).Append('分');
                if (s > 0 || sb.Length == 0) sb.Append(s).Append('秒');
                text = sb.ToString();
            }
            return neg ? "-" + text : text;
        }

        /// <summary>文字里的 &lt;$TIME(格式)&gt; 换成现在的时间。NPCSegment.ReplaceValue 调用。</summary>
        public static string ReplaceTokens(string text)
        {
            if (string.IsNullOrEmpty(text) || text.IndexOf("<$", StringComparison.Ordinal) < 0) return text;
            return TokenRegex.Replace(text, m => TryFormatTime(NowStamp, m.Groups[1].Value, out string v) ? v : m.Value);
        }

        #endregion

        #region 字符串比较

        public static bool IsStringOp(string op) => NormalizeStringOp(op) != null;

        public static string NormalizeStringOp(string op)
        {
            switch ((op ?? string.Empty).Trim().ToUpperInvariant())
            {
                case "=": case "==": return "=";
                case "!=": case "<>": return "!=";
                case "包含": case "CONTAINS": case "HAS": return "HAS";
                case "不包含": case "NOTCONTAINS": case "NOTHAS": return "NOTHAS";
                case "开头是": case "开头": case "STARTS": case "STARTSWITH": return "STARTS";
                case "结尾是": case "结尾": case "ENDS": case "ENDSWITH": return "ENDS";
                case "忽略大小写等于": case "=~": case "IEQUAL": return "IEQUAL";
            }
            return null;
        }

        public static bool CompareString(string left, string op, string right)
        {
            left ??= string.Empty;
            right ??= string.Empty;
            switch (NormalizeStringOp(op))
            {
                case "=": return string.Equals(left, right, StringComparison.Ordinal);
                case "!=": return !string.Equals(left, right, StringComparison.Ordinal);
                case "HAS": return left.Contains(right, StringComparison.Ordinal);
                case "NOTHAS": return !left.Contains(right, StringComparison.Ordinal);
                case "STARTS": return left.StartsWith(right, StringComparison.Ordinal);
                case "ENDS": return left.EndsWith(right, StringComparison.Ordinal);
                case "IEQUAL": return string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
            }
            return false;
        }

        #endregion

        #region 排行

        public class RankEntry
        {
            public int CharacterIndex;
            public string Name;
            public long Value;
        }

        /// <summary>
        /// 一个个人变量在所有角色里的排行（不在线的也算，值为 0 或没值的不上榜，已删除的角色不算）。
        /// 降序 = 值大的在前；值一样时老角色（编号小）在前。
        /// </summary>
        public static List<RankEntry> Rank(ScriptVars.VarRef var, bool ascending, bool onlineOnly)
        {
            var list = new List<RankEntry>();
            HashSet<int> online = null;
            if (onlineOnly)
            {
                online = new HashSet<int>();
                foreach (var p in Envir.Main.Players)
                    if (p?.Info != null) online.Add(p.Info.Index);
            }

            foreach (var pair in ScriptVars.PlayerNumericValues(var))
            {
                if (online != null && !online.Contains(pair.Key)) continue;
                CharacterInfo info = Envir.Main.GetCharacterInfo(pair.Key);
                if (info == null || info.Deleted) continue;
                list.Add(new RankEntry { CharacterIndex = pair.Key, Name = info.Name, Value = pair.Value });
            }

            list.Sort((a, b) =>
            {
                int c = ascending ? a.Value.CompareTo(b.Value) : b.Value.CompareTo(a.Value);
                return c != 0 ? c : a.CharacterIndex.CompareTo(b.CharacterIndex);
            });
            return list;
        }

        #endregion
    }
}
