using Server;
using Server.MirDatabase;
using Server.MirEnvir;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1415, "商店买入卖出倍率不倒挂")]
    public static async Task<string> ShopResale(string root, string evidence, CancellationToken token)
    {
        string report = Path.Combine(evidence, "商店倍率");
        await using (var sample = new Lab(root, report))
            await sample.Start(Lab.FirstPort, token, "storage-ShopResale");
        string[] rows = await File.ReadAllLinesAsync(Path.Combine(report, "倍率.txt"), token);
        Check.That(rows.Length == 4 && rows.All(row => row.StartsWith("通过 ", StringComparison.Ordinal)), string.Join("；", rows));
        return "卖出倍率超过买入两倍时按两倍算并写日志，买了马上卖最多保本；平常的倍率原样使用";
    }

    internal static void RulesShopResale(Envir world, string report)
    {
        var rows = new List<string>();
        var item = world.CreateFreshItem(new ItemInfo { Index = 995, Name = "QaResale", Type = ItemType.Potion, Price = 1000, StackSize = 1, Durability = 1 });
        foreach (var (buy, sell, used) in new[] { (100u, 100u, 100u), (40u, 80u, 80u), (30u, 100u, 60u), (1u, 1000u, 2u) })
            RecordContinuity(rows, $"买 {buy} 卖 {sell}", () =>
            {
                File.WriteAllText(Path.Combine(Settings.ConfigPath, "GoodsSystem.ini"), $"[Goods]\nBuyPercent={buy}\nSellPercent={sell}\n");
                Settings.ReloadGoodsPrices();
                Check.That(Settings.GoodsBuyPercent == buy && Settings.GoodsSellPercent == used, $"卖出按 {Settings.GoodsSellPercent}% 算");
                Check.That(item.ShopSellPrice(Settings.GoodsSellPercent) <= item.Price() * (ulong)Settings.GoodsBuyPercent / 100, "买了马上卖还能赚钱");
                Check.That(MessageQueue.Instance.MessageLog.Any(line => line.Contains("【商店价格】") && line.Contains($"买入 {buy}%、卖出 {sell}%")) == (used != sell), "日志不符");
            });
        File.WriteAllLines(Path.Combine(report, "倍率.txt"), rows);
    }
}
