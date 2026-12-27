// SPDX-License-Identifier: GPL-3.0-only
using System.Reflection;
using System.Text.RegularExpressions;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;

namespace StatTool;

/// <summary>给用户看的错误，直接显示原话。</summary>
public sealed class UserException(string message) : Exception(message);

/// <summary>
/// 引擎的入口。引擎按当前文件夹找 Configs 和数据库，还会顺手往里面补东西，
/// 所以先把需要的文件抄进一个临时文件夹给它读，用户的服务端不会被引擎碰到。
/// 引擎的设置每个进程只读一次，所以一个进程只管一个服务端，窗口程序每做一件事就另开一个进程。
/// 引擎内部成员改名时这里会直接报出缺了哪一个，跑一遍 Tests 就能发现。
/// </summary>
public static class EngineHost
{
    internal const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly string Temp = Path.Combine(Path.GetTempPath(), "雄哥数值表工具"), Home = Path.Combine(Temp, Guid.NewGuid().ToString("N"));
    public const string Database = "Server.MirDB";

    /// <summary>抄一份服务端的数据给引擎，照开服的顺序读设置和数据库。返回数据库和经验表的原始内容。</summary>
    public static (byte[] Database, byte[] Exp) Start(string server)
    {
        if (Directory.Exists(Home)) throw new InvalidOperationException("一个进程只能读一个服务端");
        // 上次被强行关掉时来不及清的临时文件，隔两天顺手清掉
        if (Directory.Exists(Temp))
            foreach (string left in Directory.EnumerateDirectories(Temp).Where(d => Directory.GetLastWriteTimeUtc(d) < DateTime.UtcNow.AddDays(-2)).ToList())
                try { Directory.Delete(left, true); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            try { Environment.CurrentDirectory = Path.GetTempPath(); Directory.Delete(Home, true); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        };

        Directory.CreateDirectory(Home);
        CopyFolder(Path.Combine(server, "Configs"), Path.Combine(Home, "Configs"));
        CopyFolder(Path.Combine(server, "Localization"), Path.Combine(Home, "Localization"));
        byte[] database = ReadShared(Path.Combine(server, Database));
        string expFile = Path.Combine(server, "Configs", ExpFile.Name);
        byte[] exp = File.Exists(expFile) ? ReadShared(expFile) : [];
        Environment.CurrentDirectory = Home;

        Settings.Load();
        Settings.Multithreaded = false; // 只有一只怪，不用分线程管
        // 引擎里写死的是 Windows 的路径写法，这里再读一次，别的系统上也有中文名
        DisplayNames.Load(Path.Combine("Localization", Settings.Language));
        Load(database);
        Envir.Main.BuffInfoList.Clear();
        Envir.Main.BuffInfoList.AddRange(BuffInfo.Load());
        return (database, exp);
    }

    /// <summary>用引擎读一份数据库。</summary>
    public static void Load(byte[] database)
    {
        File.WriteAllBytes(Database, database);
        Envir.Main.MagicInfoList.Clear(); // 引擎读数据库时不清技能表，不清的话旧的会留着
        Drain();
        bool loaded;
        try { loaded = Envir.Main.LoadDB(); }
        catch (Exception error) when (error is IOException or ArgumentException or FormatException or OverflowException or OutOfMemoryException)
        {
            throw new UserException("Server.MirDB 读不出来，文件可能坏了，或者是别的引擎存的：" + error.Message);
        }
        var said = Drain();
        if (!loaded) throw new UserException("Server.MirDB 读不了：" + string.Join("；", said) + "　服务端比这个工具新的话，双击「编译.cmd」重新编译工具。");
    }

    /// <summary>用引擎把内存里的数据库存成文件，返回内容。</summary>
    public static byte[] Save()
    {
        Envir.Main.SaveDB();
        return File.ReadAllBytes(Database);
    }

    /// <summary>用引擎的载入程序读一份经验表。</summary>
    public static List<long> ReadExp(byte[] bytes)
    {
        File.WriteAllBytes(Path.Combine(Settings.ConfigPath, ExpFile.Name), bytes);
        foreach (var list in new[] { Settings.ExperienceList, Settings.OrbsExpList, Settings.OrbsDefList, Settings.OrbsDmgList }) list.Clear();
        Settings.LoadEXP();
        return [.. Settings.ExperienceList];
    }

    public static List<string> Drain()
    {
        var result = new List<string>();
        while (MessageQueue.Instance.MessageLog.TryDequeue(out var line)) result.Add(Regex.Replace(line, @"^\[[^\]]*\]:\s*", "").Trim());
        return result;
    }

    public static byte[] ReadShared(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            byte[] bytes = new byte[stream.Length];
            stream.ReadExactly(bytes);
            return bytes;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { throw new UserException($"{Path.GetFileName(path)} 打不开：{error.Message}"); }
    }

    internal static void CopyFolder(string from, string to)
    {
        Directory.CreateDirectory(to);
        if (!Directory.Exists(from)) return;
        foreach (string file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            string target = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, true);
        }
    }

    internal static T Member<T>(T? found, string name) where T : class =>
        found ?? throw new InvalidOperationException($"这一版引擎里找不到 {name}，工具要跟着引擎重新编译，请把这句话发给 Codex");
}
