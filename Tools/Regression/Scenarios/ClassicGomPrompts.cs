using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(335, "老 GOM 骰子动画和结果页顺序")]
    public static async Task<string> ClassicDiceWindow(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "骰子"));
        await lab.Start(Lab.FirstPort, token, "classic-gom-Player");
        using var bot = await Join(1, Lab.FirstPort, true, token);
        uint guide = await OpenGuide(bot, token);
        await bot.Select(guide, "@Dice", token);
        // 客户端收到无文字的对话会关闭旧窗口，之后才应看到这次骰子。
        var first = await bot.Expect<Packet>(token, p => p is S.NPCResponse or S.Roll);
        var second = await bot.Expect<Packet>(token, p => p is S.NPCResponse or S.Roll);
        Check.That(first is S.NPCResponse { Page.Count: 0 } &&
            second is S.Roll { Type: 0, AutoRoll: true, Result: 4, Page: "@DiceEnd" },
            $"对话和骰子的顺序或内容不符，收到 {first.GetType().Name}、{second.GetType().Name}");
        await bot.Ping(token);
        Check.That(!bot.HasBuffered<S.NPCResponse>(_ => true) && !bot.HasBuffered<S.Roll>(_ => true), "同一页重复发了窗口");
        await Task.Delay(300, token);
        await bot.Select(guide, "@DiceEnd", token);
        await bot.Expect<S.Chat>(token, p => p.Message == "QA-OLD:4:4");
        await Task.Delay(300, token);
        await bot.Select(guide, "@DiceEnd", token);
        await bot.Ping(token);
        Check.That(!bot.HasBuffered<S.Chat>(p => p.Message == "QA-OLD:4:4"), "结果页重复执行");
        return "旧窗口先收起，骰子照脚本演 4 点，结果页只走一次";
    }

    [Scenario(336, "离线挂机和管理下线分别提示")]
    public static async Task<string> OfflinePlayNotices(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "下线提示"));
        await StartWithScripts(lab, "main", token, node => WriteNpc(node, "RegressionGuide", """
            [@Main]
            #SAY
            <按分钟/@Minutes> <按间隔/@Interval> <管理下线/@Admin>

            [@Minutes]
            #ACT
            OFFLINEPLAY 5 1000

            [@Interval]
            #ACT
            OFFLINE 60 1000

            [@Admin]
            #ACT
            KICK
            """));
        byte? minutes = await Leave(1, "@Minutes");
        byte? interval = await Leave(2, "@Interval");
        byte? admin = await Leave(3, "@Admin");
        Check.That(minutes == 7 && interval == 7 && admin == 4,
            $"下线原因，按分钟 {minutes}，按间隔 {interval}，管理下线 {admin}");
        await lab.Stop();
        string[] log = Directory.GetFiles(evidence, "server-*.log", SearchOption.AllDirectories)
            .SelectMany(File.ReadAllLines).Where(line => line.Contains("已下线，开始离线挂机。")).ToArray();
        Check.That(log.Length == 2 && log.Any(line => line.Contains("QaRole001")) && log.Any(line => line.Contains("QaRole002")),
            "离线挂机日志和实际下线的人不符");
        return "两种离线挂机通知下次登录结算，管理下线仍用原提示";

        async Task<byte?> Leave(int id, string page)
        {
            using var bot = await Join(id, Lab.FirstPort, true, token);
            await bot.Select(await OpenGuide(bot, token), page, token);
            try { await bot.Expect<S.Chat>(token, _ => false); }
            catch (EndOfStreamException) when (bot.ClosedReason.HasValue) { return bot.ClosedReason; }
            throw new InvalidOperationException(page + " 没有收到下线通知");
        }
    }
}
