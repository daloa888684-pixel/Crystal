using System.Diagnostics;
using System.Text;
using System.Text.Json;
using GomImportCheck.Import;
using Regression;

namespace GomImportCheck.Tests;

internal static class RealmServerChecks
{
    public static async Task<int> Run(string source, string output, (string File, string[] Args) self)
    {
        using var job = QuickFolders.Open(source, output, false);
        job.State.Attempt = job.State.Batch = 1;
        var moved = Importer.RunFresh(Scanner.Scan(source), job.CopyRoot, _ => { });
        if (moved.TestServer != job.Server) throw new InvalidOperationException("隔离库未生成。");
        string configs = Directory.CreateDirectory(Path.Combine(job.Server, "Configs")).FullName;
        File.WriteAllText(Path.Combine(configs, "Recharge.ini"), "[General]\r\nEnabled=False\r\n");
        File.WriteAllText(Path.Combine(configs, "CrossSiege.ini"), "[CrossSiege]\r\nEnabled=False\r\n");

        foreach (string expected in new[] { "gom-test", "", "gom-test" })
        {
            // Reuse a single playable fixture. It has only one listener, assigned by the OS, per run.
            File.WriteAllText(Path.Combine(configs, "Setup.ini"),
                $"[Network]\r\nIPAddress=127.0.0.47\r\nPort=0\r\nStartHTTPService=False\r\nClientResourceVersion={expected}\r\n[General]\r\nTestServer=True\r\n");
            job.State.Step = QuickStep.Start;
            job.State.Seal = QuickFolders.Stamp(job.Server, true);
            job.Save();
            var start = new ProcessStartInfo(self.File)
            {
                WorkingDirectory = job.Server, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardOutput = true,
                StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = new UTF8Encoding(false)
            };
            foreach (string arg in self.Args) start.ArgumentList.Add(arg);
            start.ArgumentList.Add(QuickHost.Argument);
            using var child = Process.Start(start) ?? throw new InvalidOperationException("隔离服没启动。");
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(75));
            try
            {
                await child.StandardInput.WriteLineAsync(job.State.Id);
                string line = await child.StandardOutput.ReadLineAsync(timeout.Token) ?? throw new IOException("没有试开回复。");
                var ready = JsonSerializer.Deserialize<QuickHost.Reply>(line) ?? throw new IOException("没有隔离服端口。");
                if (ready.Error.Length > 0) throw new IOException(ready.Error);
                Packet.IsServer = false;
                using var bot = new Bot();
                await LabPorts.Connect(bot, ready.Port, timeout.Token);
                if (bot.ResourceVersion != expected) throw new IOException("服务端声明与本次区配置不符。");
                string random = Guid.NewGuid().ToString("N")[..8];
                await bot.Enter("R" + random, "p" + random, "T" + random, true, timeout.Token);
                Console.WriteLine($"{(expected.Length == 0 ? "自带区" : expected)}：环回端口 {ready.Port}，实际进图 {bot.MapTitle}");
            }
            finally
            {
                child.StandardInput.Close();
                using var stopping = new CancellationTokenSource(TimeSpan.FromSeconds(75));
                await child.WaitForExitAsync(stopping.Token);
                if (child.ExitCode != 0) throw new IOException($"隔离服结束状态 {child.ExitCode}。");
            }
        }
        return 0;
    }
}