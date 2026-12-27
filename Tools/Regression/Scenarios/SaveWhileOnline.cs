using System.Diagnostics;
using System.Text;
using Server.MirEnvir;
using C = ClientPackets;
using S = ServerPackets;
using Shared;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(262, "补充连接收尾检查")]
    public static async Task<string> SessionShutdown(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        foreach (bool reset in new[] { false, true })
        {
            string path = Path.Combine(evidence, reset ? "断网" : "客户端关闭");
            await using var lab = new Lab(root, path);
            await lab.Start(port, token);
            using var first = await Join(1, port, true, token);
            using var second = await Join(2, port, true, token);
            await Task.WhenAll(first.Ping(token), second.Ping(token));
            first.CloseConnection(reset);
            await second.Ping(token);
            second.CloseConnection(reset);
            await lab.Stop();
            string log = string.Join("\n", Directory.GetFiles(path, "server-*.log").Select(File.ReadAllText));
            Check.That(lab.ExitCode(port) == 0 && !log.Contains("运行异常｜发送数据") &&
                !log.Contains("运行异常｜接收数据") && !log.Contains("运行异常｜开始接收"),
                "连接退出时错误记录了运行异常");
        }
        return "关闭客户端与连接中断均完成下线，旁观角色继续在线";
    }

    [Scenario(261, "补充在线存档与正常收尾检查")]
    public static async Task<string> SaveWhileOnline(string root, string evidence, CancellationToken token)
    {
        string path = Path.Combine(evidence, "在线存盘");
        await using var lab = new Lab(root, path);
        const int port = Lab.FirstPort;
        await lab.Start(port, token, "persist-live");
        string file = Path.Combine(lab.NodeDirectory(port), "Server.MirADB");
        string log = Path.Combine(path, $"server-{port}.log");
        byte[] original = File.ReadAllBytes(file);
        var timings = new List<string>();
        int pings = 0;
        ulong first, second;
        long recovery;
        using (var a = await Join(1, port, true, token))
        using (var b = await Join(2, port, true, token))
        {
            first = a.Bag.Values.Single(i => i.ItemIndex == Fixture.Sword).UniqueID;
            second = b.Bag.Values.Single(i => i.ItemIndex == Fixture.Sword).UniqueID;
            async Task Both()
            {
                await Task.WhenAll(a.Ping(token), b.Ping(token));
                ++pings;
            }
            await Both();
            var clock = Stopwatch.StartNew();
            using (File.Open(file, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                await lab.RequestConfiguration(port, "qa-save", "QA-SAVE-START", token);
                while (clock.Elapsed < TimeSpan.FromSeconds(8))
                {
                    await Both();
                    if (ReadLog().Contains("【存档报警】账号")) break;
                    await Task.Delay(400, token);
                }
                Check.That(ReadLog().Contains("【存档报警】账号"), "服务端没有报告存盘异常");
                await lab.RequestConfiguration(port, "qa-state", "QA-STATE-ALARM", token);
                await Both();
                Check.That(original.SequenceEqual(File.ReadAllBytes(file)), "旧档被意外修改");
                timings.Add($"红字状态及写入标记复位 {clock.ElapsedMilliseconds} 毫秒");
            }
            long unlockedAt = clock.ElapsedMilliseconds;
            while (clock.ElapsedMilliseconds - unlockedAt <= 120_000)
            {
                await Both();
                using (var reader = new BinaryReader(new FileStream(file, FileMode.Open, FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete)))
                {
                    // 只读取隔离区无英雄、无行会样本的版本头和账号数。
                    Check.That(reader.ReadInt32() == Envir.Version && reader.ReadInt32() == Envir.CustomVersion,
                        "主档版本不一致");
                    reader.BaseStream.Position = 36;
                    Check.That(reader.ReadInt32() == 0, "样本含额外角色");
                    int count = reader.ReadInt32();
                    if (count == 2) break;
                    Check.That(count == 0, "主档账号数不完整");
                }
                await Task.Delay(1300, token);
            }
            recovery = clock.ElapsedMilliseconds - unlockedAt;
            Check.That(clock.ElapsedMilliseconds >= 59_000 && recovery <= 120_000, "重试时间不符合要求");
            await lab.RequestConfiguration(port, "qa-state", "QA-STATE-SAVED", token);
            timings.Add($"恢复写入后 {recovery} 毫秒读到两账号，原连接双心跳 {pings} 轮");
            byte[] periodic = File.ReadAllBytes(file);
            uint npc = await OpenGuide(a, token);
            await a.Select(npc, "@BUYSELL", token);
            var goods = await a.Expect<S.NPCGoods>(token);
            var potion = goods.List.Single(i => i.ItemIndex == Fixture.Potion);
            await a.Send(new C.BuyItem { Count = 1, ItemIndex = potion.UniqueID, Type = PanelType.Buy }, token);
            await a.Expect<S.LoseGold>(token, packet => packet.Gold == 2);
            await a.Expect<S.GainedItem>(token, packet => packet.Item.ItemIndex == Fixture.Potion);
            await Both();
            await lab.Stop();
            Check.That(lab.ExitCode(port) == 0 && ReadLog().Contains("QA-STOP-OK") &&
                !periodic.SequenceEqual(File.ReadAllBytes(file)), "停服未完成最后一批写入");
        }
        await lab.Start(port, token, "resume-node");
        using var left = await Join(1, port, false, token);
        using var right = await Join(2, port, false, token);
        Check.That(left.Gold == Fixture.StartingGold - 2 && right.Gold == Fixture.StartingGold &&
            first != second && left.Bag.ContainsKey(first) && right.Bag.ContainsKey(second), "重启后交易或装备编号不符");
        await Task.WhenAll(left.Ping(token), right.Ping(token));
        timings.Add("停服成功，两个原账号重新进图，交易和装备读回一致");
        File.WriteAllLines(Path.Combine(path, "核对.txt"), timings);
        return string.Join("，", timings);

        string ReadLog()
        {
            using var reader = new StreamReader(new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite),
                Encoding.UTF8);
            return reader.ReadToEnd();
        }
    }
}
