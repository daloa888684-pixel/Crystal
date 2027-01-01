
using System.Diagnostics;
using System.Text;
using GomImportCheck.Import;
using Regression;
using Server.MirEnvir;
using S = ServerPackets;

namespace GomImportCheck.Tests;

internal static class BracketSafetyTests
{
    public const string HostArgument = "--别名领奖试开";

    public static async Task<int> Run(string work, (string File, string[] Arguments) self)
    {
        string version = QuickTrialTests.Version(work);
        string npcFile = Path.Combine(version, "Mir200", "Envir", "Market_Def", "样例店-3.txt");
        File.WriteAllText(npcFile, """
            #DEFINE $(领奖次数) U6
            #DEFINE $(测试数量) U8
            #DEFINE $(冲突次数) U9
            #DEFINE $(冲突次数) U10
            [@main]
            #ACT
            MOV $(测试数量) 3
            #SAY
            样例对账 <$STR($(领奖次数))>
            <状态/@非零> <领取/@领一次> <冲突/@冲突>
            [@领一次]
            #IF
            CHECKVAR HUMAN $(领奖次数) < 1
            #ACT
            INC $(领奖次数) 1
            GIVE 金币 $(测试数量)
            GIVE 样例药 $(测试数量)
            #SAY
            首次到账 <$STR($(领奖次数))>
            #ELSEACT
            LOCALMESSAGE "已经领取" Hint
            [@非零]
            #IF
            CHECKVAR HUMAN $(领奖次数) != 0
            SMALL $(领奖次数) 2
            LARGE $(领奖次数) 0
            EQUAL $(领奖次数) 1
            #ACT
            LOCALMESSAGE "次数已变化" Hint
            #ELSEACT
            LOCALMESSAGE "次数还是零" Hint
            [@冲突]
            #IF
            CHECKVAR HUMAN $(冲突次数) = 0
            #ACT
            TAKE 金币 $(测试数量)
            GIVE 样例药 $(测试数量)
            #SAY
            不应成交
            """, Samples.Gbk);

        var scan = Scanner.Scan(version);
        string converted = scan.Output["Envir/NPCs/样例店-3.txt"];
        string[] active = converted.Split('\n').Select(l => l.Trim()).Where(l => !l.StartsWith(';')).ToArray();
        Require(active.All(l => !l.Contains("$(")) && active.Contains("CHECKVAR U6 < 1") && active.Contains("CHECKVAR U6 != 0"),
            "判断和显示应读取真实变量，执行行不能留下括号别名");
        Require(scan.Stopped.Any(p => p.Page == "[@冲突]" && p.How == Stopping.Whole) &&
            !active.Any(l => l.StartsWith("TAKEGOLD")), "冲突应连同扣费整页停用");

        var moved = Importer.RunFresh(scan, Path.Combine(work, "入库"), _ => { });
        Require(moved.TestServer.Length > 0, "没有生成本轮隔离服");
        File.WriteAllText(Path.Combine(moved.TestServer, "Configs", "CrossSiege.ini"), "[CrossSiege]\nEnabled=False\n");
        File.WriteAllText(Path.Combine(moved.TestServer, "Configs", "Recharge.ini"), "[General]\nEnabled=False\n");
        int item = moved.Items.Single(i => i.Name == "样例药").Index;
        var start = new ProcessStartInfo(self.File)
        {
            WorkingDirectory = moved.TestServer, UseShellExecute = false,
            RedirectStandardInput = true, RedirectStandardOutput = true,
            StandardOutputEncoding = Encoding.UTF8
        };
        foreach (string arg in self.Arguments.Append(HostArgument)) start.ArgumentList.Add(arg);
        using var host = Process.Start(start)!;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var token = timeout.Token;
        try
        {
            string? portLine = await host.StandardOutput.ReadLineAsync(token);
            if (!int.TryParse(portLine, out int port) || port is < 1 or > 65535)
                throw new InvalidOperationException("隔离服没有正常开起：" + portLine);

            Packet.IsServer = false;
            using var bot = new Bot();
            await LabPorts.Connect(bot, port, token);
            string suffix = Guid.NewGuid().ToString("N")[..8];
            await bot.Enter("Alias" + suffix, Guid.NewGuid().ToString("N")[..12], "A" + suffix, true, token);
            await bot.Until(() => bot.Npcs.Values.Any(n => n.Name == "样例掌柜"), token);
            var npc = bot.Npcs.Values.Single(n => n.Name == "样例掌柜");
            await bot.Call(npc.ObjectID, token);
            await bot.Expect<S.NPCResponse>(token, r => r.Page.Any(l => l.Contains("样例对账 0")), 6);
            var before = await Ledger();
            await Click("@非零", "次数还是零");
            await Click("@领一次", "首次到账 1", dialog: true);
            var first = await Ledger();
            Require(first.Gold == before.Gold + 3 && first.Count == before.Count + 3, "首次应只到账 3 金币和 3 件样例物品");
            await Click("@非零", "次数已变化");
            await Click("@领一次", "已经领取");
            Require(await Ledger() == first, "第二次点击不能重复收发");
            await Click("@冲突", ScriptConverter.StoppedMessage);
            Require(await Ledger() == first, "冲突页不能扣费或发放");
            Console.WriteLine("正常领奖仅到账一次，不等于判断随次数变化，冲突页整页停用。金币和物品对账一致。");

            async Task Click(string page, string message, bool dialog = false)
            {
                await bot.Call(npc.ObjectID, token);
                await bot.Expect<S.NPCResponse>(token, r => r.Page.Any(l => l.Contains("样例对账")), 6);
                await bot.Select(npc.ObjectID, page, token);
                if (dialog)
                    await bot.Expect<S.NPCResponse>(token, r => r.Page.Any(l => l.Contains(message)), 6);
                else
                    await bot.Expect<S.Chat>(token, r => r.Message.Contains(message), 6);
            }

            async Task<(long Gold, long Count)> Ledger()
            {
                await host.StandardInput.WriteLineAsync(item.ToString());
                string row = await host.StandardOutput.ReadLineAsync(token) ?? "";
                string[] fields = row.Split(' ');
                if (fields is not [var gold, var count]) throw new InvalidOperationException("没有拿到账本：" + row);
                return (long.Parse(gold), long.Parse(count));
            }
        }
        finally
        {
            host.StandardInput.Close();
            using var shutdown = new CancellationTokenSource(TimeSpan.FromSeconds(25));
            try { await host.WaitForExitAsync(shutdown.Token); }
            catch (OperationCanceledException) { if (!host.HasExited) host.Kill(); await host.WaitForExitAsync(); throw; }
        }

        return host.ExitCode;
    }

    public static int Host()
    {
        Console.OutputEncoding = Encoding.UTF8;
        try
        {
            var started = TrialStart.Load(0, out var address, true);
            if (!started.Started) throw new InvalidOperationException(string.Join("；", started.Problems));
            Console.WriteLine(address.Port);
            while (int.TryParse(Console.ReadLine(), out int item))
            {
                Envir.Main.RunOnMainLoop(() =>
                {
                    var player = Envir.Main.Players.Single();
                    long count = player.Info.Inventory.Where(i => i?.ItemIndex == item).Sum(i => (long)i.Count);
                    Console.WriteLine($"{player.Account.Gold} {count}");
                }).GetAwaiter().GetResult();
            }
            return 0;
        }
        finally { Envir.Main.Stop(); }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
