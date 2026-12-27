using System.Reflection;
using Server;
using Server.MirEnvir;

namespace Regression;

// 设置类场景共用的隔离宿主。每项检查写在自己的场景文件里，按名字找到，不再往 Lab.cs 里加分支。
internal static class SettingsProbe
{
    private const string Prefix = "storage-settings-";

    public static bool Handles(string profile) => profile.StartsWith(Prefix, StringComparison.Ordinal);

    public static void Run(Envir world, string report, string profile, int port)
    {
        var probe = typeof(Scenarios).GetMethod("Settings_" + profile[Prefix.Length..], BindingFlags.Static | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("没有登记的设置检查 " + profile);
        var rows = new List<string>();
        void Track(string title, Func<bool> check)
        {
            try { rows.Add((check() ? "通过 " : "失败 ") + title); }
            catch (Exception error) { rows.Add($"失败 {title} {(error.InnerException ?? error).GetType().Name}"); }
        }
        try { probe.Invoke(null, [world, port, (Action<string, Func<bool>>)Track]); }
        finally { File.WriteAllLines(Path.Combine(report, "本机.txt"), rows); }
    }

    // 相当于关掉程序、改完配置再打开。返回读取时报出来的话。
    public static string[] Reload(string section, params (string Key, string Value)[] values)
    {
        const string path = "Configs/Setup.ini";
        var file = new InIReader(path);
        foreach (var (key, value) in values) file.Write(section, key, value);
        var reader = typeof(Settings).GetField("Reader", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!.GetValue(null)!;
        var reload = typeof(InIReader).GetMethod("Reload");
        void Fill<T>(string name, IEnumerable<T> rows)
        {
            var list = (List<T>)typeof(InIReader).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(reader)!;
            list.Clear();
            list.AddRange(rows);
        }
        if (reload != null) reload.Invoke(reader, null);
        else
        {
            string[] lines = File.ReadAllLines(path);
            Fill("_contents", lines);
            Fill("_lines", Enumerable.Range(1, lines.Length));
            ((HashSet<int>)typeof(InIReader).GetField("_reported", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(reader)!).Clear();
        }
        var messages = MessageQueue.Instance.MessageLog;
        messages.Clear();
        typeof(Settings).GetMethod("LoadSetup", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!.Invoke(null, null);
        return messages.ToArray();
    }

    public static async Task<string> Check(string root, string evidence, string name, int expected, CancellationToken token)
    {
        string folder = Path.Combine(evidence, "设置_" + name);
        await using var lab = new Lab(root, folder);
        await lab.Start(Lab.FirstPort, token, Prefix + name);
        string[] rows = File.ReadAllLines(Path.Combine(folder, "本机.txt"));
        string[] bad = rows.Where(row => !row.StartsWith("通过 ", StringComparison.Ordinal)).ToArray();
        Regression.Check.That(bad.Length == 0 && rows.Length == expected,
            $"{rows.Length} 项中 {bad.Length} 项失败：{string.Join("；", bad)}");
        return $"{rows.Length} 项通过";
    }
}
