using Server.MirObjects;
using System.Text.RegularExpressions;

namespace Server.MirEnvir
{
    public class Robot
    {
        protected static Envir Envir
        {
            get { return Envir.Main; }
        }

        public int? Month;
        public int? Day;
        public int? Hour;
        public int? Minute;
        public DayOfWeek? DayOfWeek;
        private string Page;

        private const int CatchUpMinutes = 10;
        private static DateTime Checked; // 已经查到哪一分钟
        private static readonly List<Robot> Robots = new List<Robot>();

        public static void Clear() => Robots.Clear();

        private bool IsMatch(DateTime date)
        {
            if (Month != null && date.Month != Month) return false;
            if (Day != null && date.Day != Day) return false;
            if (Hour != null && date.Hour != Hour) return false;
            if (Minute != null && date.Minute != Minute) return false;
            if (DayOfWeek != null && date.DayOfWeek != DayOfWeek) return false;

            return true;
        }

        public static void Process(NPCScript script)
        {
            // 名单和查到哪一分钟先定下来。页里重读脚本或出错，都不影响同一时刻的其他页，也不会再跑一遍。
            foreach (var match in Due(Envir.Now))
                RuntimeGuard.Run("机器人脚本", match, robot => script.Call(robot.Page));
        }

        /// <summary>从上次查到的那一分钟往后逐分钟查，卡住或休眠漏掉的补上，最多补 10 分钟。同一页一次只跑一遍。</summary>
        private static List<Robot> Due(DateTime time)
        {
            DateTime now = time.Date.AddMinutes((int)time.TimeOfDay.TotalMinutes);
            if (Checked == default) Checked = now.AddMinutes(-1); // 开服这一分钟也算
            if (Checked >= now)
            {
                if (Checked > now.AddMinutes(1)) Checked = now; // 电脑时间往回调了
                return [];
            }
            if (Checked < now.AddMinutes(-CatchUpMinutes)) Checked = now.AddMinutes(-CatchUpMinutes);

            var minutes = new List<DateTime>();
            for (DateTime minute = Checked.AddMinutes(1); minute <= now; minute = minute.AddMinutes(1)) minutes.Add(minute);
            Checked = now;
            return Robots.Where(robot => minutes.Any(robot.IsMatch)).ToList();
        }

        public static void AddRobot(string page)
        {
            if (TryRead(page, out var rule)) Register(rule);
            else MessageQueue.Instance.Enqueue($"脚本报错｜{Settings.RobotNPCFilename}.txt｜定时页格式或范围不正确：{page}");
        }

        internal static bool TryRead(string page, out Robot rule)
        {
            rule = null;
            var match = Regex.Match(page, @"\(([^()]*)\)");
            if (!match.Success) return false;
            string[] values = match.Groups[1].Value.Split(',', StringSplitOptions.TrimEntries);
            if (values.Length != 5) return false;

            bool Wildcard(string field) => field is "#" or "##" or "*";
            bool Number(string field, int min, int max, out int? value)
            {
                value = null;
                if (Wildcard(field)) return true;
                if (!int.TryParse(field, out int n) || n < min || n > max) return false;
                value = n;
                return true;
            }

            if (!Number(values[0], 1, 12, out var month) || !Number(values[1], 1, 31, out var day) ||
                !Number(values[2], 0, 23, out var hour) || !Number(values[3], 0, 59, out var minute)) return false;
            DayOfWeek? weekday = null;
            if (!Wildcard(values[4]))
            {
                int name = values[4].Length == 3 && values[4].StartsWith("星期", StringComparison.Ordinal)
                    ? "日一二三四五六".IndexOf(values[4][2] == '天' ? '日' : values[4][2]) : -1;
                if (name >= 0) weekday = (DayOfWeek)name;
                else if (Enum.TryParse<DayOfWeek>(values[4], true, out var parsed) && Enum.IsDefined(parsed)) weekday = parsed;
                else return false;
            }
            // 只写到小时，就是那个小时的 0 分。只写月、日、星期，就是当天 0 点 0 分。五项都不限才是每分钟。
            bool everyMinute = month == null && day == null && hour == null && weekday == null;
            if (minute == null && !everyMinute)
            {
                minute = 0;
                hour ??= 0;
            }
            rule = new Robot { Page = page, Month = month, Day = day, Hour = hour, Minute = minute, DayOfWeek = weekday };
            return true;
        }

        internal static void Register(Robot rule)
        {
            Robots.Add(rule);
        }
    }
}
