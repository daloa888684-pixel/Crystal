using System.Diagnostics;
using System.Drawing;
using System.Text;
using System.Text.Json;
using Server;
using Server.MirEnvir;
using Server.MirEnvir.Recharge;
using Server.MirObjects;

namespace GomImportCheck.Import;

/// <summary>新进程只接受父进程交给它的这次试跑。引擎和模拟客户端不能共用 Packet.IsServer。</summary>
internal static class QuickHost
{
    internal const string Argument = "--一键本机试开";
    private static readonly Encoding Wire = new UTF8Encoding(false);

    internal sealed record Reply(string Error = "", int Port = 0, uint Target = 0, uint Gold = 0,
        long Count = 0, string Note = "", int[]? Goods = null);

    internal delegate Task WalkCheck(Regression.Bot bot, Func<string, CancellationToken, Task<Reply>> ask,
        Action<string> report, CancellationToken token);

    internal static async Task Visit(QuickFolders job, Action<string> report, WalkCheck? verify)
    {
        var state = job.State;
        var child = new ProcessStartInfo(Environment.ProcessPath!)
        {
            WorkingDirectory = job.Server, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true,
            StandardInputEncoding = Wire, StandardOutputEncoding = Wire
        };
        if (Path.GetFileNameWithoutExtension(child.FileName).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            child.ArgumentList.Add(System.Reflection.Assembly.GetEntryAssembly()!.Location);
        child.ArgumentList.Add(Argument);
        using var process = Process.Start(child) ?? throw new UserException("没能启动本机试开进程。");
        async Task<Reply> Ask(string command, CancellationToken token)
        {
            await process.StandardInput.WriteLineAsync(command.AsMemory(), token);
            string? line = await process.StandardOutput.ReadLineAsync(token);
            if (line == null || JsonSerializer.Deserialize<Reply>(line) is not { } answer)
                throw new UserException("本机试开提前结束了，请看试开目录里的日志。");
            if (answer.Error.Length > 0) throw new UserException(answer.Error);
            return answer;
        }

        bool walked = false;
        try
        {
            using var opening = new CancellationTokenSource(TimeSpan.FromMinutes(11));
            var ready = await Ask(state.Id, opening.Token);
            if (ready.Port is < 1 or > 65535) throw new UserException("没有拿到本机试开的端口。");
            report(ready.Note);
            state.Step = QuickStep.Play;
            job.Save();
            using var playing = new CancellationTokenSource(TimeSpan.FromSeconds(120));
            await TrialRobot.Play(ready.Port, Ask, report, playing.Token, verify);
            walked = true;
        }
        finally
        {
            // 关闭管道即通知子进程收尾。只等自己启动的那个进程，不按名称寻找或结束别的服。
            try { process.StandardInput.Close(); } catch (IOException) { }
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(75));
            try { await process.WaitForExitAsync(limit.Token); }
            catch (OperationCanceledException)
            {
                if (!process.HasExited) process.Kill();
                await process.WaitForExitAsync();
                throw new UserException("试开进程没有正常收尾，已停止本次试跑。请检查本次目录。");
            }
            if (process.ExitCode == 3 || walked && process.ExitCode != 0)
                throw new UserException("未确认正常停服，请检查本次试开日志。");
            if (process.ExitCode is 0 or 1)
            {
                report(process.ExitCode == 0 ? "已正常停服，本次试开的端口已释放。" : "本次试开进程已退出。");
                state.Seal = QuickFolders.Stamp(job.Server, true);
            }
        }
    }

    internal static int Serve()
    {
        using var input = new StreamReader(Console.OpenStandardInput(), Wire);
        using var output = new StreamWriter(Console.OpenStandardOutput(), Wire) { AutoFlush = true };
        void Send(Reply answer) => output.WriteLine(JsonSerializer.Serialize(answer));
        bool attempted = false;
        int code = 0;
        try
        {
            string? id = input.ReadLine();
            if (!QuickFolders.OwnsServer(id)) return 2;
            // 先确认两项接口都关闭，再允许引擎读取配置和启动监听。
            foreach (var (file, section) in new[] { ("Recharge.ini", "General"), ("CrossSiege.ini", "CrossSiege") })
            {
                string config = Path.Combine("Configs", file);
                if (!File.Exists(config) || new InIReader(config).ReadBoolean(section, "Enabled", true, false))
                    throw new UserException($"{file} 没有明确关闭，取消试开。");
            }
            attempted = true;
            var start = TrialStart.Load(0, out var endpoint, true);
            if (!start.Started || start.Maps == 0 || start.StartPoints == 0)
                throw new UserException("试开没通过。" + (start.Problems.FirstOrDefault(p => !p.StartsWith("Envir Stop", StringComparison.OrdinalIgnoreCase)) ?? "请核对地图和出生点。"));
            if (Settings.StartHTTPService || RechargeConfig.Enabled)
                throw new UserException("外部服务未关闭，试开已停止。");
            Send(new(Port: endpoint.Port, Note: $"仅在 {endpoint} 试开，地图 {start.Maps} 张，出生点 {start.StartPoints} 处，NPC {start.Npcs} 个，刷怪 {start.Monsters} 只。"));
            while (input.ReadLine() is { Length: > 0 } command)
            {
                Reply? answer = null;
                Envir.Main.RunOnMainLoop(() => answer = Inspect(command)).WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();
                Send(answer ?? new("本机试开没有回话。"));
            }
        }
        catch (Exception error)
        {
            code = 1;
            try { Send(new(error.Message)); } catch (IOException) { }
        }
        finally
        {
            if (attempted)
            {
                try
                {
                    var world = Envir.Main;
                    world.Stop();
                    if (world.Running || world.NetworkListening) code = 3;
                }
                catch { code = 3; }
            }
        }
        return code;
    }

    // 所有读账和试走准备都在本次隔离引擎的主循环上完成。买卖和战斗只能由机器人发包。
    private static Reply Inspect(string command)
    {
        var world = Envir.Main;
        if (world.Players.Count != 1) return new("请核对新角色是否已经进图。");
        var player = world.Players.Single();
        if (int.TryParse(command, out int index))
            return new(Gold: player.Account.Gold, Count: player.Info.Inventory.Where(i => i?.ItemIndex == index).Sum(i => (long)i.Count));
        if (command == "店")
        {
            foreach (var npc in world.MapList.SelectMany(m => m.NPCs).OrderBy(n => n.CurrentMap != player.CurrentMap)
                .ThenBy(n => Functions.MaxDistance(n.CurrentLocation, player.CurrentLocation)))
            {
                if (!world.Scripts.TryGetValue(npc.ScriptID, out var script) || script.Goods.Count == 0) continue;
                var goods = script.Goods.Where(g => g.Info != null && script.Types.Contains(g.Info.Type)).Select(g => g.ItemIndex).ToArray();
                if (goods.Length > 0 && Approach(npc)) return new(Target: npc.ObjectID, Goods: goods);
            }
            return new("请补一家能买也能卖的商店，核对掌柜的位置、货物和回收类别。");
        }
        if (command == "怪")
        {
            foreach (var mob in world.Objects.OfType<MonsterObject>().Where(m => m.Respawn != null && !m.Dead &&
                m.CurrentMap != null && m.Master == null && m.IsAttackTarget(player)).OrderBy(m => m.Info.Level)
                .ThenBy(m => m.CurrentMap != player.CurrentMap).ThenBy(m => Functions.MaxDistance(m.CurrentLocation, player.CurrentLocation)))
                if (Approach(mob)) return new(Target: mob.ObjectID);
            return new("没找到能打的普通怪。请检查刷怪表、怪物名和可站位置。");
        }
        return new("试走步骤不认识。");

        bool Approach(MapObject target)
        {
            var map = target.CurrentMap;
            if (map == null) return false;
            if (player.CurrentMap == map && Functions.MaxDistance(player.CurrentLocation, target.CurrentLocation) <= 3) return true;
            for (int radius = 2; radius >= 1; radius--)
                for (int d = 0; d < 8; d++)
                {
                    Point at = Functions.PointMove(target.CurrentLocation, (MirDirection)d, radius);
                    if (map.ValidPoint(at) && !map.GetCell(at).Objects.Any(o => o.Blocking) && player.Teleport(map, at, false))
                        return true;
                }
            return false;
        }
    }
}