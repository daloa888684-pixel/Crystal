using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(159, "商城独立说明保存、重启及旧客户端报价")]
    public static async Task<string> ShopDescriptions(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "商城商品说明"));
        await lab.Start(Lab.FirstPort, token, "shop-description");
        using (var first = await Join(1, Lab.FirstPort, true, token, C.ClientVersion.ShopDescriptionUiVersion))
        using (var second = await Join(2, Lab.FirstPort, true, token, C.ClientVersion.ShopQuoteUiVersion))
        {
            await CheckRows(first, "", "");
            await CheckRows(second, "", "");
            await lab.RequestConfiguration(Lab.FirstPort, "shop-description-save", "QA-SHOP-DESCRIPTION-SAVED", token);
        }

        await lab.Stop();
        await lab.Start(Lab.FirstPort, token, "resume-node");
        using var newer = await Join(1, Lab.FirstPort, false, token, C.ClientVersion.ShopDescriptionUiVersion);
        using var older = await Join(2, Lab.FirstPort, false, token, C.ClientVersion.ShopQuoteUiVersion);
        await CheckRows(newer, "甲组药水\n仅比奇活动使用", "乙组药水说明");
        await CheckRows(older, "", "");
        return "默认不发专用说明；整页保存重启后，同一药水的两个商品编号分别读到自己的说明，旧客户端仍按原报价读取";

        async Task CheckRows(Bot bot, string first, string second)
        {
            var row1 = await bot.Expect<S.GameShopInfo>(token, packet => packet.Item.GIndex == 1);
            var row2 = await bot.Expect<S.GameShopInfo>(token, packet => packet.Item.GIndex == 2);
            Check.That(row1.Item.ItemIndex == row2.Item.ItemIndex && row1.Item.GoldPrice == 31 && row2.Item.GoldPrice == 33 &&
                row1.Description == first && row2.Description == second, "商城商品说明或原价读回不正确");
        }
    }
}
