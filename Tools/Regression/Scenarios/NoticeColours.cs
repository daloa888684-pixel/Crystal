using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    private static readonly (ChatType Type, string Marker, uint Text, uint Background)[] NoticeSamples =
    [
        (ChatType.System, "QA-NOTICE-SYSTEM", 0xFFA13557, 0xFFFF0000),
        (ChatType.System2, "QA-NOTICE-SYSTEM2", 0xFFA13557, 0xFF8B0000),
        (ChatType.Hint, "QA-NOTICE-HINT", 0xFF006400, 0xFF203040),
        (ChatType.LineMessage, "QA-NOTICE-LINE", 0xFF113355, 0xFF557799),
        (ChatType.Announcement, "QA-NOTICE-ANNOUNCE", 0xFF113355, 0xFF557799),
    ];

    [Scenario(140, "红绿蓝提示配色批量保存和重启回读")]
    public static async Task<string> NoticeColours(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "红绿蓝提示配色"));
        await lab.Start(Lab.FirstPort, token, "chat-notice-style");
        using (var original = await Connect(1, true))
        {
            await CheckSampleMessages(original);
            Check.That(!original.HasBuffered<S.GomClientAction>(IsNoticeStyle), "缺省颜色覆盖了现有提示颜色");
        }

        await lab.RequestConfiguration(Lab.FirstPort, "notice-colours", "QA-NOTICE-COLOURS-SAVED", token);
        var saved = File.ReadAllLines(Path.Combine(lab.NodeDirectory(Lab.FirstPort), "Configs", "Setup.ini"));
        foreach (string key in new[]
        {
            "RedNoticeText=#A13557", "RedNoticeBackground=", "RedNoticeTuning=默认值待调",
            "GreenNoticeText=", "GreenNoticeBackground=#203040", "GreenNoticeTuning=默认值待调",
            "BlueNoticeText=#113355", "BlueNoticeBackground=#557799", "BlueNoticeTuning=默认值待调",
        })
            Check.That(saved.Contains(key), $"保存后的配置缺少 {key}");

        await lab.Stop();
        await lab.Start(Lab.FirstPort, token, "resume-node");
        using var first = await Connect(1, false);
        using var second = await Connect(2, true);
        foreach (var bot in new[] { first, second })
        {
            foreach (var sample in NoticeSamples)
            {
                var style = await bot.Expect<S.GomClientAction>(token,
                    packet => IsNoticeStyle(packet) && packet.ChatType == sample.Type);
                Check.That((uint)style.Foreground == sample.Text && (uint)style.Background == sample.Background,
                    $"重启后 {bot.Name} 的 {sample.Type} 颜色未按保存值及原色读回");
            }

            await CheckSampleMessages(bot);
        }
        return "五个实际消息类型以原频道送达，缺省不覆盖颜色，三组保存后两端重登读回，部分留空沿用各频道原色";

        async Task<Bot> Connect(int id, bool create)
        {
            var bot = new Bot();
            try
            {
                await bot.Open(Lab.FirstPort, token);
                await bot.Send(new C.GomMessagesReady { SupportsStyledChat = true }, token);
                await bot.Enter($"QaAccount{id:D3}", Lab.Password, $"QaRole{id:D3}", create, token);
                return bot;
            }
            catch { bot.Dispose(); throw; }
        }

        async Task CheckSampleMessages(Bot bot)
        {
            var guide = await OpenGuide(bot, token);
            await bot.Select(guide, "@QaNoticeColours", token);
            foreach (var sample in NoticeSamples)
                await bot.Expect<S.Chat>(token, packet => packet.Type == sample.Type && packet.Message == sample.Marker);
            await bot.Ping(token);
        }
    }

    private static bool IsNoticeStyle(S.GomClientAction packet) =>
        packet.Kind == GomClientActionKind.ChatColour && NoticeSamples.Any(sample => sample.Type == packet.ChatType);
}
