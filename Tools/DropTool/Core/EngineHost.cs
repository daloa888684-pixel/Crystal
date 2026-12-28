// SPDX-License-Identifier: GPL-3.0-only
using System.Reflection;
using System.Text.RegularExpressions;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;

namespace DropTool;

/// <summary>
/// 引擎的入口。引擎按当前文件夹找 Envir、Configs，所以把需要的文件抄进一个临时文件夹给它读，
/// 用户的服务端只读，不会被引擎顺手写进东西。
/// 引擎内部成员改名时这里会直接报出缺了哪一个，跑一遍 Tests 就能发现。
/// </summary>
public static class EngineHost
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly string Temp = Path.Combine(Path.GetTempPath(), "雄哥爆率工具"), Root = Path.Combine(Temp, Guid.NewGuid().ToString("N"));
    private static int _round;
    private static string _home = "";

    public static string Drops => Path.Combine(_home, "Envir", "Drops");

    static EngineHost()
    {
        // 上次被强行关掉时来不及清的临时文件，隔两天顺手清掉
        if (Directory.Exists(Temp))
            foreach (string left in Directory.EnumerateDirectories(Temp).Where(d => Directory.GetLastWriteTimeUtc(d) < DateTime.UtcNow.AddDays(-2)).ToList())
                try { Directory.Delete(left, true); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            try { Environment.CurrentDirectory = Path.GetTempPath(); Directory.Delete(Root, true); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        };
    }

    /// <summary>抄一份服务端的数据给引擎读。返回引擎的提示。</summary>
    public static List<string> Load(string server, ISet<string>? skipped = null)
    {
        string database = Path.Combine(server, "Server.MirDB");
        if (!File.Exists(database)) throw new UserException("这个文件夹里没有 Server.MirDB。请选服务端程序所在的文件夹。");
        string old = _home;
        _home = Path.Combine(Root, (++_round).ToString());
        Directory.CreateDirectory(Path.Combine(_home, "Configs"));
        Directory.CreateDirectory(Path.Combine(_home, "Localization"));
        Directory.CreateDirectory(Drops);
        File.Copy(database, Path.Combine(_home, "Server.MirDB"));
        CopyFolder(Path.Combine(server, "Configs"), Path.Combine(_home, "Configs"), false);
        CopyFolder(Path.Combine(server, "Localization"), Path.Combine(_home, "Localization"), true);
        CopyFolder(Path.Combine(server, "Envir", "Drops"), Drops, true, skipped);
        Environment.CurrentDirectory = _home;
        if (old.Length > 0) try { Directory.Delete(old, true); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }

        Drain();
        // 引擎的 Setup.ini 读取器每个进程只建一次，换服务端时读到的还是上一个，所以这里自己新建一个
        var setup = new InIReader(Path.Combine(Settings.ConfigPath, "Setup.ini"));
        Settings.DropRate = setup.ReadSingle("Game", "DropRate", 1F);
        Settings.LoadMonsterRarity();
        DisplayNames.Load(Path.Combine("Localization", setup.ReadString("General", "Language", "Chinese")));
        Invoke("Server.MirEnvir.GmDatabaseNameAliases", "Load", null, Settings.ConfigPath);
        Invoke("Server.MirEnvir.DropVisibility", "Load", null);
        ScriptVars.LoadConfig(); // 哪个字母是全服变量、哪个是个人变量
        bool loaded;
        try { loaded = (bool)Invoke(typeof(Envir).FullName!, "LoadMergeDatabase", Envir.Main, "Server.MirDB")!; }
        catch (Exception error) when (error is IOException or ArgumentException or FormatException or OverflowException)
        {
            throw new UserException("Server.MirDB 读不出来，可能是别的版本的引擎存的：" + error.Message);
        }
        var said = Drain();
        if (!loaded) throw new UserException("Server.MirDB 读不了：" + string.Join("；", said));
        return said;
    }

    /// <summary>每日限爆表，引擎读出来的样子。</summary>
    public static IReadOnlyDictionary<string, int> DailyLimits() =>
        (Dictionary<string, int>)Member(Member(typeof(Envir).Assembly.GetType("Server.MirEnvir.DropVisibility"), "DropVisibility").GetField("_limits", Any), "DropVisibility._limits").GetValue(null)!;

    /// <summary>这个页名引擎认不认。</summary>
    public static bool IsLabel(string label) => (bool)Invoke("Server.MirEnvir.GameConvenience", "IsLabel", null, label)!;

    private static readonly FieldInfo Sources = Member(typeof(DropRewardInfo).GetField("Sources", Any), "DropRewardInfo.Sources");

    /// <summary>掉出来的每一件是哪一行爆率出的，和 Items 一一对应。</summary>
    public static List<DropInfo> SourcesOf(DropRewardInfo reward) => (List<DropInfo>)Sources.GetValue(reward)!;

    /// <summary>改好的文件也给引擎的那一份换上。</summary>
    public static void Refresh(string name, byte[]? bytes)
    {
        string path = Path.Combine(Drops, name.Replace('/', Path.DirectorySeparatorChar));
        if (bytes == null) { File.Delete(path); return; }
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
    }

    /// <summary>用引擎自己的载入程序读一个爆率文件。</summary>
    public static (List<DropInfo> Drops, List<string> Messages) ReadFile(string name)
    {
        // 引擎按当前文件夹找爆率，打开文件、存文件的对话框会把它换掉，所以每次都换回来
        Environment.CurrentDirectory = _home;
        if (!File.Exists(Path.Combine(Drops, name.Replace('/', Path.DirectorySeparatorChar)))) throw new UserException($"找不到 {name}，点「重新读取」再来。");
        var list = new List<DropInfo>();
        Drain();
        DropInfo.Load(list, "爆率工具", Path.Combine(Settings.DropPath, name.Replace('/', Path.DirectorySeparatorChar)), 0, false);
        return (list, Drain());
    }

    /// <summary>用引擎自己的规则读一行。读不了返回 null。</summary>
    public static DropInfo? ReadLine(string line)
    {
        try { return DropInfo.FromLine(line); }
        catch (Exception error) when (error is ArgumentException or FormatException or IndexOutOfRangeException) { return null; }
    }

    public static List<string> Drain()
    {
        var result = new List<string>();
        while (MessageQueue.Instance.MessageLog.TryDequeue(out var line)) result.Add(Regex.Replace(line, @"^\[[^\]]*\]:\s*", "").Trim());
        return result;
    }

    private static void CopyFolder(string from, string to, bool deep, ISet<string>? skipped = null)
    {
        if (!Directory.Exists(from)) return;
        foreach (string file in Directory.EnumerateFiles(from, "*", deep ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly))
        {
            string target = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            if (skipped == null) File.Copy(file, target, true);
            else if (World.ReadInput(file, File.ReadAllBytes, skipped) is { } bytes)
                File.WriteAllBytes(target, bytes);
        }
    }

    private static T Member<T>(T? found, string name) where T : class =>
        found ?? throw new InvalidOperationException($"这一版引擎里找不到 {name}，工具要跟着引擎重新编译，请把这句话发给 Codex");

    private static object? Invoke(string type, string method, object? target, params object[] args)
    {
        var found = Member(Member(typeof(Envir).Assembly.GetType(type), type).GetMethod(method, Any, args.Select(a => a.GetType()).ToArray()), type + "." + method);
        try { return found.Invoke(target, args); }
        catch (TargetInvocationException error) when (error.InnerException != null) { throw error.InnerException; }
    }
}
