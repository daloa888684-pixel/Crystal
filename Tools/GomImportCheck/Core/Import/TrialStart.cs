using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Server;
using Server.MirEnvir;

namespace GomImportCheck.Import;

/// <summary>测试服不开窗口载入一次的结果。</summary>
public sealed record TrialStart(bool Started, double Seconds, int Maps, int Npcs, int Monsters, int ExpectedMonsters, int StartPoints, int Items, List<string> Problems)
{
    public const string Argument = "--试开服";
    public bool Playable => Started && Maps > 0 && StartPoints > 0;
    public int Shop { get; init; }
    public int Recipes { get; init; }
    public int Castles { get; init; }
    /// <summary>站在城堡里的城门、城墙、弓箭手。</summary>
    public int CastleUnits { get; init; }

    /// <summary>另开一个进程跑，因为引擎的全局状态一个进程只能有一份，而且它认当前目录。</summary>
    /// <param name="command">自己这个程序，加上要传在前面的参数（用 dotnet 跑测试时是 dll 的位置）。</param>
    public static TrialStart Run(string server, (string File, string[] Arguments) command, Action<string> progress, int limitSeconds = 600)
    {
        string report = Path.Combine(Path.GetTempPath(), $"GomImportStart_{Guid.NewGuid():N}.json");
        var start = new ProcessStartInfo(command.File) { WorkingDirectory = server, UseShellExecute = false, CreateNoWindow = true };
        foreach (string argument in command.Arguments.Concat([Argument, server, report])) start.ArgumentList.Add(argument);
        try
        {
            using var process = Process.Start(start) ?? throw new InvalidOperationException("没启动");
            var watch = Stopwatch.StartNew();
            while (!process.WaitForExit(1000))
            {
                progress($"用测试服试开一次… {watch.Elapsed.TotalSeconds:0} 秒");
                if (watch.Elapsed.TotalSeconds < limitSeconds) continue;
                process.Kill(true);
                return Failed($"{limitSeconds} 秒还没开起来，停掉了");
            }
            return File.Exists(report) && JsonSerializer.Deserialize<TrialStart>(File.ReadAllText(report)) is { } result ? result : Failed($"服务端中途退出了（{process.ExitCode}）");
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or IOException or JsonException or InvalidOperationException) { return Failed("试开服没跑成：" + error.Message); }
        finally { if (File.Exists(report)) File.Delete(report); }
    }

    private static TrialStart Failed(string why) => new(false, 0, 0, 0, 0, 0, 0, 0, [why]);

    /// <summary>子进程里：在测试服文件夹里用引擎的无界面方式开服，数一数，然后退出，不存盘。</summary>
    public static int Host(string server, string report)
    {
        Environment.CurrentDirectory = server;
        TrialStart result;
        try { result = Load(null, out _); }
        catch (Exception error) { result = Failed("服务端报错：" + error.Message); }
        File.WriteAllText(report, JsonSerializer.Serialize(result), new UTF8Encoding(false));
        return result.Playable ? 0 : 1;
    }

    /// <param name="port">空的话随便找一个空闲端口。</param>
    public static TrialStart Load(int? port, out IPEndPoint address) => Load(port, out address, false);

    internal static TrialStart Load(int? port, out IPEndPoint address, bool isolated)
    {
        var watch = Stopwatch.StartNew();
        Packet.IsServer = true;
        Settings.Load();
        // 只在本机一个单独的地址上听，不和正在开的正式服抢端口，外面也连不进来
        var local = IPAddress.Parse("127.0.0.47");
        if (port == null)
        {
            using var probe = new TcpListener(local, 0);
            probe.Start();
            port = ((IPEndPoint)probe.LocalEndpoint).Port;
        }
        address = new(local, port.Value);
        Settings.IPAddress = local.ToString();
        Settings.Port = (ushort)port.Value;
        Settings.StartHTTPService = false;
        Settings.CheckVersion = false;
        var problems = new List<string>();
        var last = new Queue<string>();
        var world = Envir.Main;
        if (isolated)
        {
            // 试走不占用固定的状态端口。游戏端口交给操作系统在绑定时分配。
            const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            (typeof(Envir).GetField("StatusPortEnabled", hidden) ?? throw new MissingFieldException("StatusPortEnabled")).SetValue(world, false);
            // 与搬入自检的精简底板相同，只在试跑进程中不要求集齐原版所有召唤怪和精炼矿。
            // 出生点、地图、数据库读取和实际进服仍由引擎检查。不要改写用户底板的开关。
            Settings.EnforceDBChecks = false;
            Settings.TestServer = true;
            Settings.TestStartLevel = 30;
            Settings.TestStartGold = 100000;
            Settings.AllowNewAccount = Settings.AllowNewCharacter = Settings.AllowStartGame = true;
        }
        world.Start();
        // 引擎的提示最多排 100 条，要一直取走
        while (watch.Elapsed.TotalSeconds < 600)
        {
            Take();
            if (world.NetworkListening) break;
            if (!world.Running) { Thread.Sleep(300); Take(); break; }
            Thread.Sleep(50);
        }
        bool started = world.NetworkListening;
        if (isolated && started)
        {
            var endpoints = world.GetActiveEndpoints();
            if (!IPEndPoint.TryParse(endpoints.Game, out var actual) || !actual.Address.Equals(local) ||
                actual.Port == 0 || IPEndPoint.TryParse(endpoints.Status, out _))
                throw new UserException("试开地址不符，已停止。");
            address = actual;
        }
        // 没开起来的话，最后几句就是原因
        if (!started) problems.InsertRange(0, last.Reverse());
        int expected = world.MapList.Sum(m => m.Respawns.Sum(r => (int)r.Info.Count));
        // 刷怪是开服后一点点刷的，等到数量不再涨
        for (int previous = -1, same = 0, i = 0; started && i < 200 && same < 10; i++)
        {
            Thread.Sleep(100);
            Take();
            int now = world.MapList.Sum(m => m.Respawns.Sum(r => r.Count));
            same = now == previous && (now > 0 || i > 40) ? same + 1 : 0;
            previous = now;
        }
        return new(started, watch.Elapsed.TotalSeconds, world.MapList.Count, world.MapList.Sum(m => m.NPCs.Count), world.MapList.Sum(m => m.Respawns.Sum(r => r.Count)), expected, world.StartPoints.Count, world.ItemInfoList.Count, problems.Distinct().ToList())
        {
            Shop = world.GameShopList.Count, Recipes = world.RecipeInfoList.Count(r => r.Item != null && r.Ingredients is { Count: > 0 }), Castles = world.Conquests.Count,
            CastleUnits = world.Conquests.Sum(c => c.GateList.Count(g => g.Gate is { Dead: false }) + c.WallList.Count(w => w.Wall is { Dead: false }) + c.ArcherList.Count(a => a.ArcherMonster is { Dead: false })),
        };

        void Take()
        {
            while (MessageQueue.Instance.MessageLog.TryDequeue(out string? text))
            {
                text = Regex.Replace(text.Trim(), @"^\[[^\]]*\]:\s*", "");
                last.Enqueue(text);
                if (last.Count > (isolated ? 12 : 3)) last.Dequeue();
                if (Regex.IsMatch(text, "失败|错误|无法|找不到|不存在|缺少|无效|未找到|Error|Exception|Could not|Failed|not found", RegexOptions.IgnoreCase) && !Regex.IsMatch(text, @"失败 0|错误 0") && problems.Count < 500) problems.Add(text);
            }
        }
    }
}
