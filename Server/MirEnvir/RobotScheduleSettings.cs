using System.Globalization;
using System.Text;

namespace Server.MirEnvir;

public sealed record RobotScheduleSettings(bool Enabled, string Script)
{
    private const string Header = ";!RobotSchedulesEnabled=";
    private const string Example = "; #AutoRun NPC SEC 30 @公告\n; [@公告]\n; #ACT\n; GLOBALMESSAGE \"欢迎来到本区。\" System\n";
    internal static string FileName => Path.Combine(Settings.EnvirPath, "Robot_def", "RobotManage.txt");

    public static RobotScheduleSettings Read()
    {
        if (!File.Exists(FileName)) return new(false, Example);
        string text = File.ReadAllText(FileName).ReplaceLineEndings("\n");
        if (!text.StartsWith(Header, StringComparison.OrdinalIgnoreCase)) return new(false, text);
        int end = text.IndexOf('\n');
        string value = end < 0 ? text[Header.Length..] : text[Header.Length..end];
        if (!bool.TryParse(value, out bool enabled)) throw new FormatException("Robot 定时总开关应为 True 或 False。");
        return new(enabled, end < 0 ? "" : text[(end + 1)..]);
    }

    public void Save()
    {
        ReadRules();
        string path = FileName;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string pending = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(pending, $"{Header}{Enabled}\n{Script}", new UTF8Encoding(false));
            File.Move(pending, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(pending)) File.Delete(pending);
        }
    }

    internal sealed record Rule(string Page, TimeSpan Interval, DayOfWeek? Day, TimeOnly Time)
    {
        internal DateTime NextAfter(DateTime now)
        {
            if (Interval > TimeSpan.Zero) return now + Interval;
            if (!Day.HasValue)
            {
                DateTime today = now.Date.Add(Time.ToTimeSpan());
                return today <= now ? today.AddDays(1) : today;
            }
            int until = ((int)Day.Value - (int)now.DayOfWeek + 7) % 7;
            DateTime next = now.Date.AddDays(until).Add(Time.ToTimeSpan());
            return next <= now ? next.AddDays(7) : next;
        }
    }

    internal List<Rule> ReadRules()
    {
        string[] lines = Script.ReplaceLineEndings("\n").Split('\n');
        var labels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var rules = new HashSet<Rule>();
        for (int index = 0; index < lines.Length; index++)
        {
            string line = lines[index].Trim();
            if (line.StartsWith("[@", StringComparison.Ordinal) && line.EndsWith(']') &&
                !labels.Add(line))
                throw new FormatException($"Robot 第 {index + 1} 行的页面重复。");
            if (!line.StartsWith("#AutoRun", StringComparison.OrdinalIgnoreCase)) continue;
            string[] columns = line.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (columns.Length != 5 || !columns[0].Equals("#AutoRun", StringComparison.OrdinalIgnoreCase) ||
                !columns[1].Equals("NPC", StringComparison.OrdinalIgnoreCase) || !GameConvenience.IsLabel(columns[4]))
                throw new FormatException($"Robot 第 {index + 1} 行格式应为 #AutoRun NPC 周期 时间 @页面。");
            var rule = ParseRule($"[{columns[4].ToUpperInvariant()}]", columns[2].ToUpperInvariant(), columns[3], index + 1);
            if (!rules.Add(rule))
                throw new FormatException($"Robot 第 {index + 1} 行的定时任务重复。");
        }
        foreach (Rule rule in rules)
            if (!labels.Contains(rule.Page)) throw new FormatException($"Robot 找不到任务页 {rule.Page}。");
        return rules.ToList();
    }

    private static Rule ParseRule(string page, string unit, string raw, int row)
    {
        if (unit == "RUNONDAY")
        {
            if (TimeOnly.TryParseExact(raw, ["H:mm", "HH:mm"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var daily))
                return new(page, TimeSpan.Zero, null, daily);
        }
        else if (unit == "RUNONWEEK")
        {
            int separator = raw.IndexOf(':');
            if (separator > 0 && int.TryParse(raw.AsSpan(0, separator), NumberStyles.None, CultureInfo.InvariantCulture, out int day) &&
                day is >= 1 and <= 7 &&
                TimeOnly.TryParseExact(raw[(separator + 1)..], ["H:mm", "HH:mm"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var at))
                return new(page, TimeSpan.Zero, (DayOfWeek)(day % 7), at);
        }
        else
        {
            int seconds = unit switch { "SEC" => 1, "MIN" => 60, "HOUR" => 3600, "DAY" => 86400, _ => 0 };
            if (seconds > 0 && int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out int count) &&
                count > 0 && (long)count * seconds <= 365L * 86400)
                return new(page, TimeSpan.FromSeconds((long)count * seconds), null, default);
        }
        throw new FormatException($"Robot 第 {row} 行时间无效。周期最长 365 天，每天用 RUNONDAY 小时:分，每周用 RUNONWEEK 星期 1–7:小时:分。");
    }
}
