using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(158, "ET 发物品来源、叠加持久及发放关联")]
    public static async Task<string> EtGiveOrigins(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "ET来源物品"));
        await lab.Start(Lab.FirstPort, token, "et-give-origin");
        using var first = await Join(1, Lab.FirstPort, true, token);
        using var second = await Join(2, Lab.FirstPort, true, token);

        uint guide = await OpenGuide(first, token);
        await first.Select(guide, "@GiftSource", token);
        var firstSword = await first.Expect<S.GainedItem>(token, packet => packet.Item.ItemIndex == Fixture.Sword);
        var secondSword = await first.Expect<S.GainedItem>(token, packet => packet.Item.ItemIndex == Fixture.Sword);
        Check.That(firstSword.Item.UniqueID != secondSword.Item.UniqueID && secondSword.Item.CurrentDura == 3000,
            "物品编号或原始持久不符");
        await Source(first, firstSword.Item.UniqueID, "QaHistory 在 比奇省 击杀 半兽人，2026-03-01 11:02:03");
        await Source(first, secondSword.Item.UniqueID, "NPC制造 · 比奇省 · QaRole001 · 签到奖励");
        await first.Expect<S.Chat>(token, packet => packet.Message == "QA-ET-GIFT-RegressionSword");
        await first.Expect<S.Chat>(token, packet => packet.Message == "QA-ET-GIFT-RegressionSword");

        guide = await OpenGuide(second, token);
        await second.Select(guide, "@GiftStack", token);
        var stack = await second.Expect<S.GainedItem>(token, packet => packet.Item.ItemIndex == Fixture.Potion);
        Check.That(stack.Item.Count == 3, "脚本指定的叠加数量不符");
        await second.Expect<S.ItemInstanceDetails>(token, packet => packet.ItemId == stack.Item.UniqueID &&
            packet.DropSource.Contains("活动药水", StringComparison.Ordinal));
        var chest = await second.Expect<S.GainedItem>(token, packet => packet.Item.ItemIndex == Fixture.Sword);
        await Source(second, chest.Item.UniqueID, "宝箱 · 比奇省 · QaRole002 · 青铜宝箱");
        await second.Expect<S.Chat>(token, packet => packet.Message == "QA-ET-GIFT-RegressionSword");
        await second.Ping(token);
        Check.That(!second.HasBuffered<S.Chat>(packet => packet.Message.StartsWith("QA-ET-GIFT-", StringComparison.Ordinal)),
            "叠加物品触发了装备发放回调");

        guide = await OpenGuide(second, token);
        await second.Select(guide, "@GiftPlain", token);
        var old = await second.Expect<S.GainedItem>(token, packet => packet.Item.ItemIndex == Fixture.Sword);
        await Source(second, old.Item.UniqueID, "");
        await second.Expect<S.Chat>(token, packet => packet.Message == "QA-ET-GIFT-RegressionSword");

        guide = await OpenGuide(second, token);
        await second.Select(guide, "@GiftInvalid", token);
        await second.Expect<S.Chat>(token, packet => packet.Message == "QA-ET-GIVE-INVALID");
        await second.Ping(token);
        Check.That(!second.HasBuffered<S.GainedItem>(_ => true), "非法来源或负数量仍然发放");
        await lab.Stop();
        using var saved = System.Text.Json.JsonDocument.Parse(
            File.ReadAllText(Path.Combine(lab.NodeDirectory(Lab.FirstPort), "Server.MirItemDetails.json")));
        string id = firstSword.Item.UniqueID.ToString(System.Globalization.CultureInfo.InvariantCulture);
        Check.That(saved.RootElement.GetProperty(id).GetProperty("DropOrigin").GetProperty("Player").GetString() == "QaHistory",
            "停服后物品来源没有写入实例数据");
        return "两个角色核对指定和默认来源、独立编号、当前持久、叠加数量、普通发放回调和非法输入拒绝，关联仅改目标物品";

        Task<S.ItemInstanceDetails> Source(Bot bot, ulong id, string prefix) =>
            bot.Expect<S.ItemInstanceDetails>(token, packet => packet.ItemId == id &&
                packet.DisplayName == "验收来源木剑" && packet.DropSource.StartsWith(prefix, StringComparison.Ordinal));
    }
}
