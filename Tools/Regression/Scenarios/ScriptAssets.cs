using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(55, "脚本金库上下限和道具结算")]
    public static async Task<string> ScriptAssetLimits(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "脚本资产"));
        await lab.Start(Lab.FirstPort, token, "asset-limits");
        using var first = await Join(1, Lab.FirstPort, true, token);
        using var second = await Join(2, Lab.FirstPort, true, token);
        await first.Chat("@CREATEGUILD QaAssetGuild", token);
        await first.Expect<S.GuildStatus>(token, packet => packet.GuildName == "QaAssetGuild");
        await ReadPage(first, "@Controls", "QA-ASSET-CONTROL");
        await first.Until(() => first.Gold == Fixture.StartingGold + 7 && first.Credit == 3 &&
            first.Bag.Values.Count(item => item.ItemIndex == Fixture.Potion) == 2, token);

        for (int attempt = 0; attempt < 3; attempt++)
        {
            foreach (string page in new[] { "@InvalidGold", "@InvalidCredit", "@InvalidTake", "@Empty", "@InvalidItemQuantity", "@OverflowItemQuantity", "@InvalidNamedQuantity" })
            {
                await ReadPage(first, page, "QA-ASSET-INVALID");
                await first.Ping(token);
            }
            await second.Ping(token);
            Check.That(first.Gold == Fixture.StartingGold + 7 && first.Credit == 3 &&
                first.Bag.Values.Count(item => item.ItemIndex == Fixture.Potion) == 2 &&
                second.Gold == Fixture.StartingGold && second.Credit == 0 &&
                second.Bag.Values.Count(item => item.ItemIndex == Fixture.Potion) == 1,
                "拒绝无效脚本参数后角色资产发生变化");
        }

        await ReadPage(first, "@NamedValid", "QA-ASSET-NAMED");
        await second.Until(() => second.Bag.Values.Count(item => item.ItemIndex == Fixture.Potion) == 2, token);
        await ReadPage(second, "@TakePotion", "QA-ASSET-POTION");
        await second.Until(() => second.Bag.Values.Count(item => item.ItemIndex == Fixture.Potion) == 1, token);

        await ReadPage(second, "@GuildNoMembership", "QA-ASSET-NO-GUILD");
        await ReadPage(first, "@GuildSeed", "QA-ASSET-GUILD-SEED");
        await ReadPage(first, "@GuildCeiling", "QA-ASSET-GUILD-LIMIT");
        await first.Expect<S.GuildStorageGoldChange>(token, packet => packet.Type == 3 && packet.Amount == 1);
        await ReadPage(first, "@GuildEmpty", "QA-ASSET-GUILD-EMPTY");
        await first.Expect<S.GuildStorageGoldChange>(token, packet => packet.Type == 2 && packet.Amount == uint.MaxValue);

        await ReadPage(first, "@Take", "QA-ASSET-TAKE");
        await first.Until(() => first.Gold == Fixture.StartingGold && first.Credit == 0 &&
            first.Bag.Values.Count(item => item.ItemIndex == Fixture.Potion) == 1, token);
        first.Dispose();
        second.Dispose();
        await lab.Stop();
        var state = ReadAccounts(lab);
        Check.That(state.Length == 2 && state.All(account => account.Gold == Fixture.StartingGold && account.Credit == 0),
            "对照脚本执行后金币或元宝存档不符");
        var items = state.SelectMany(account => account.Characters).SelectMany(role => role.Items).ToArray();
        Check.That(items.All(item => item.UniqueID > 0) && items.Select(item => item.UniqueID).Distinct().Count() == items.Length &&
            items.Count(item => item.ItemIndex == Fixture.Sword) == 2 && items.Count(item => item.ItemIndex == Fixture.Potion) == 2,
            "脚本发放与收回道具后的存档数量或唯一编号不符");
        return "脚本金库和币额检查通过，省略数量按一件处理，显式非法数量不发放，指定角色获得唯一物品";

        async Task ReadPage(Bot bot, string page, string expected)
        {
            await Task.Delay(500, token);
            uint guide = await OpenGuide(bot, token, Fixture.AssetGuide);
            await ScriptMessage(bot, guide, page, expected, token);
        }
    }
}

