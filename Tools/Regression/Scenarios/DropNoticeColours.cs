using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(134, "掉落提示配色、重启回读和旧客户端")]
    public static async Task<string> DropNoticeColours(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "掉落配色"));
        await lab.Start(Lab.FirstPort, token, "drop-chat-style");
        using (var player = await Join(1, Lab.FirstPort, true, token))
        {
            await player.Send(new C.GomMessagesReady { SupportsStyledChat = true }, token);
            await player.Ping(token);
            await DefeatFixtureChicken(player, token);
            Check.That(!(await LinkedDrop(player, token)).HasStyle, "留空的颜色覆盖了原色");
        }

        await lab.RequestConfiguration(Lab.FirstPort, "drop-hint-colour", "QA-DROP-COLOUR-SAVED", token);
        string config = File.ReadAllText(Path.Combine(lab.NodeDirectory(Lab.FirstPort), "Configs", "Setup.ini"));
        Check.That(config.Contains("DropNoticeText=#A13557") && config.Contains("DropNoticeBackground=#203040") &&
            config.Contains("DropNoticeTuning=默认值待调"), "配置没有保存颜色或默认值标注");
        await lab.Stop();
        await lab.Start(Lab.FirstPort, token, "resume-node");
        using var styled = await Join(1, Lab.FirstPort, false, token);
        using var legacy = await Join(2, Lab.FirstPort, true, token);
        await styled.Send(new C.GomMessagesReady { SupportsStyledChat = true }, token);
        await legacy.Send(new C.GomMessagesReady(), token);
        await styled.Ping(token);
        await legacy.Ping(token);
        await DefeatFixtureChicken(styled, token);
        var updated = await LinkedDrop(styled, token);
        var unchanged = await LinkedDrop(legacy, token);
        Check.That(updated.ForegroundArgb == unchecked((int)0xFFA13557) &&
            updated.BackgroundArgb == unchecked((int)0xFF203040), "重启后实际掉落没有带回所保存的颜色");
        Check.That(!unchanged.HasStyle && updated.Message == unchanged.Message,
            "旧客户端没有收到同一条原色掉落链接");
        return "默认留空沿用原色，保存重启后新端收到定制配色，旧端仍收到同一件物品的原色链接";
    }

    private static async Task<S.Chat> LinkedDrop(Bot bot, CancellationToken token)
    {
        var item = await bot.Expect<S.NewChatItem>(token, packet => packet.Item.ItemIndex == Fixture.Potion);
        Check.That(item.Item.UniqueID > 0, "掉落链接没有真实物品编号");
        return await bot.Expect<S.Chat>(token, packet => packet.Type == ChatType.Announcement &&
            packet.Message.Contains($"/{item.Item.UniqueID}>", StringComparison.Ordinal));
    }
}
