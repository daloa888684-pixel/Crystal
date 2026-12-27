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

        private static bool CheckHour;
        private static bool CheckMinute;
        private static DateTime NextCheck;
        private static readonly List<Robot> Robots = new List<Robot>();

        private static void SetNextCheck()
        {
            var next = Envir.Now;
            next = next.AddSeconds(-next.Second);
            next = next.AddMinutes(1);

            if (!CheckMinute)
            {
                next = next.AddMinutes(-next.Minute);
                next = next.AddHours(1);

                if (!CheckHour)
                {
                    next = next.AddHours(-next.Hour);
                    next = next.AddDays(1);
                }
            }

            NextCheck = next;
        }

        public static void Clear()
        {
            Robots.Clear();
            CheckHour = CheckMinute = false;
        }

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
            if (NextCheck > Envir.Now)
            {
                return;
            }

            // 名单和下一次的时间先定下来。页里重读脚本或出错，都不影响同一时刻的其他页，也不会再跑一遍。
            DateTime now = Envir.Now;
            var matches = Robots.Where(x => x.IsMatch(now)).ToList();
            SetNextCheck();

            foreach (var match in matches)
                RuntimeGuard.Run("机器人脚本", match, robot => script.Call(robot.Page));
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
                if (!Enum.TryParse<DayOfWeek>(values[4], true, out var parsed) || !Enum.IsDefined(parsed)) return false;
                weekday = parsed;
            }
            rule = new Robot { Page = page, Month = month, Day = day, Hour = hour, Minute = minute, DayOfWeek = weekday };
            return true;
        }

        internal static void Register(Robot rule)
        {
            CheckHour |= rule.Hour.HasValue;
            CheckMinute |= rule.Minute.HasValue;
            Robots.Add(rule);
        }
    }
}
