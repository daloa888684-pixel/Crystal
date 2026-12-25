using System.Text;

namespace Server.MirEnvir;

public sealed record QuestMissionSettings(bool Enabled, string Pages, string Script)
{
    internal const string LoginPage = "[@Login]";
    private const string EnabledLine = ";!QMissionEnabled=";
    private const string PagesLine = ";!QMissionPages=";
    private const string Example = "[@Login]\n; 登录时执行，可留空。\n\n[@主线任务]\n#SAY\n欢迎查看主线任务。\n";
    internal static string FileName => Path.Combine(Settings.EnvirPath, "Market_Def", "QMission-0.txt");

    public static QuestMissionSettings Read()
    {
        if (!File.Exists(FileName)) return new(false, "", Example);
        bool enabled = false;
        string pages = "";
        var script = new StringBuilder();
        foreach (string line in File.ReadLines(FileName))
        {
            if (line.StartsWith(EnabledLine, StringComparison.OrdinalIgnoreCase))
            {
                if (!bool.TryParse(line[EnabledLine.Length..], out enabled))
                    throw new FormatException("QMissionEnabled 应为 True 或 False。");
            }
            else if (line.StartsWith(PagesLine, StringComparison.OrdinalIgnoreCase))
                pages = line[PagesLine.Length..];
            else
                script.AppendLine(line);
        }
        return new(enabled, pages, script.ToString());
    }

    public void Save()
    {
        string[] entries = EntryLabels();
        foreach (string line in ReadLines(Script))
        {
            if (line.StartsWith(EnabledLine, StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith(PagesLine, StringComparison.OrdinalIgnoreCase))
                throw new FormatException("请用页面上方的开关和任务页字段设置入口。");
        }
        if (Enabled)
        {
            var labels = ReadLines(Script).Select(line => line.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (entries.Any(entry => !labels.Contains(entry)))
                throw new FormatException("公开任务页必须在脚本中有对应的 [@页名]。");
        }

        string path = FileName;
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string pending = path + ".tmp";
        try
        {
            File.WriteAllText(pending, $"{EnabledLine}{Enabled}\n{PagesLine}{string.Join(",", entries.Select(entry => entry[2..^1]))}\n{Script}");
            File.Move(pending, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(pending)) File.Delete(pending);
        }
    }

    internal string[] EntryLabels()
    {
        string[] names = Pages.Length == 0 ? [] : Pages.Split([',', '，'], StringSplitOptions.TrimEntries);
        if (names.Any(name => !GameConvenience.IsLabel("@" + name) || name.Equals("Login", StringComparison.OrdinalIgnoreCase)) ||
            names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Length)
            throw new FormatException("公开任务页需为不重复的名称，不能使用登录页 Login。");
        return names.Select(name => $"[@{name}]").ToArray();
    }

    private static IEnumerable<string> ReadLines(string value)
    {
        using var reader = new StringReader(value);
        while (reader.ReadLine() is string line) yield return line;
    }
}
