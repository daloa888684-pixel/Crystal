namespace Server.MirEnvir;

// 各功能自己读的配置文件里，有一项读不懂时报出文件、行号和写法，再用默认值。格式和 InIReader 的提示一样，不抄出原值。
internal static class ConfigReport
{
    public const string Switch = "开关只能填 1 或 0（True、False 也行）";
    public const string Integer = "需要填整数";
    public const string Number = "需要填数字";

    public static T Bad<T>(string path, string section, string key, string rule, T fallback)
    {
        string file = Path.GetRelativePath(Environment.CurrentDirectory, Path.GetFullPath(path));
        MessageQueue.Instance.Enqueue($"配置报错｜{file}｜第 {Line(path, section, key)} 行｜" +
            (section == null ? "" : $"[{section}] ") + $"{key}｜{rule}，这一项已按 {fallback} 处理");
        return fallback;
    }

    // 同一项写了几次时，这些文件以最后一次为准。
    private static int Line(string path, string section, string key)
    {
        int found = 0, row = 0;
        bool inside = section == null;
        foreach (string raw in File.ReadLines(path))
        {
            row++;
            string line = raw.Trim();
            if (line.StartsWith('[') && line.EndsWith(']'))
                inside = section == null || line[1..^1].Trim().Equals(section, StringComparison.OrdinalIgnoreCase);
            else if (inside && line.IndexOf('=') is > 0 and var split &&
                line[..split].Trim().Equals(key, StringComparison.OrdinalIgnoreCase)) found = row;
        }
        return found;
    }
}
