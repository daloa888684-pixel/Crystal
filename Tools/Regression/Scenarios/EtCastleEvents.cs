using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(177, "ET 本区攻城阶段、范围及真实归属回调")]
    public static async Task<string> EtCastleEvents(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "ET本区攻城事件"));
        const int port = Lab.FirstPort;
        await lab.Start(port, token, "et-castle-events");
        using var first = await Join(1, port, true, token);
        using var second = await Join(2, port, true, token);
        await first.Chat("@CREATEGUILD QACastle", token);
        await first.Expect<S.GuildStatus>(token, packet => packet.GuildName == "QACastle");

        await Reply(first, "@CheckWar", "QA-ET-CASTLE-PEACE");
        await Reply(first, "@CheckArea", "QA-ET-CASTLE-AREA");
        await Reply(first, "@CheckMissing", "QA-ET-CASTLE-NO-ID");
        await Place(second, 20, 15, token);
        await Reply(second, "@CheckArea", "QA-ET-CASTLE-OUTSIDE");
        await Select(first, "@StartWar");

        await Receive(first, "QA-CASTLE-OLD:ET验收沙城");
        await Receive(second, "QA-CASTLE-OLD:ET验收沙城");
        await Receive(first, "QA-CASTLE-BEGIN:ET验收沙城:::0");
        await Receive(first, "QA-CASTLE-HINT:ET验收沙城:5");
        await Reply(second, "@CheckWar", "QA-ET-CASTLE-ACTIVE");
        await Place(first, 23, 15, token);
        for (int attempt = 0; attempt < 5 && first.MapFile != "regression-palace"; attempt++)
        {
            await first.Walk(MirDirection.Right, token);
            await first.Ping(token);
            if (first.MapFile == "regression-palace") break;
            await Task.Delay(350, token);
        }
        Check.That(first.MapFile == "regression-palace", $"未实际进入皇宫，地图 {first.MapFile}，坐标 {first.Location}");

        string ownership = $"ET验收沙城:{first.Name}:QACastle:1";
        await Receive(first, "QA-CASTLE-TAKEN:" + ownership);
        await Receive(first, "QA-CASTLE-GET0:ET验收沙城:QACastle");
        await Receive(first, "QA-CASTLE-END:" + ownership);
        await Reply(first, "@CheckArea", "QA-ET-CASTLE-AREA");
        await Reply(second, "@CheckWar", "QA-ET-CASTLE-PEACE");
        await first.Ping(token);
        await second.Ping(token);
        Check.That(!first.HasBuffered<S.Chat>(p => IsEtEvent(p.Message)) &&
            !second.HasBuffered<S.Chat>(p => IsEtEvent(p.Message)), "ET 攻城阶段事件重复执行");

        await lab.Stop();
        using var stored = new BinaryReader(File.OpenRead(Path.Combine(lab.NodeDirectory(port), "Conquests", "3.mcd")));
        Check.That(new Server.MirDatabase.ConquestGuildInfo(stored).Owner > 0, "城堡最终归属未写入本区存档");
        return "双开验证攻城前后、无效序号和区域边界，真实入宫占领并核对原有页及 ET 阶段、分城页、掌门与人数各一次，停服归属写入";

        static bool IsEtEvent(string message) => message.StartsWith("QA-CASTLE-", StringComparison.Ordinal) &&
            !message.StartsWith("QA-CASTLE-OLD:", StringComparison.Ordinal);

        async Task Receive(Bot player, string text) =>
            await player.Expect<S.Chat>(token, packet => packet.Message == text);

        async Task Select(Bot player, string page)
        {
            uint npc = await OpenGuide(player, token);
            await player.Select(npc, page, token);
        }

        async Task Reply(Bot player, string page, string text)
        {
            await Select(player, page);
            await Receive(player, text);
        }
    }
}
