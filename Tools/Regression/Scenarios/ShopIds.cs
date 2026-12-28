using Server;
using Server.MirEnvir;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1566, "M2 商城商品编号唯一并延续原计数")]
    public static async Task<string> ShopIds(string root, string evidence, CancellationToken token)
    {
        string report = Path.Combine(evidence, "商城编号");
        await using var lab = new Lab(root, report);
        await lab.Start(Lab.FirstPort, token, "storage-ShopIds");
        return File.ReadAllText(Path.Combine(report, "检查.txt"));
    }

    internal static void RulesShopIds(Envir world, string report)
    {
        var log = MessageQueue.Instance.MessageLog;
        foreach (int counter in new[] { 1, 20 })
        {
            world.GameShopList.Clear();
            world.GameshopIndex = counter;
            int next = Math.Max(counter, 8) + 1;
            int[] numbers = { 7, 7, 8, 7 };
            int[] templates = world.ItemInfoList.Take(2).Select(item => item.Index).ToArray();
            for (int i = 0; i < numbers.Length; i++)
                world.GameShopList.Add(new GameShopItem
                {
                    ItemIndex = templates[i % 2], GIndex = numbers[i],
                    CreditPrice = (uint)(11 + i), GoldPrice = (uint)(200 + i), Stock = 30 + i
                });

            world.SaveDB();
            log.Clear();
            Check.That(world.LoadDB(), "商城库读取失败");
            var items = world.GameShopList;
            Check.That(items.Select(item => item.GIndex).SequenceEqual(new[] { 7, next, 8, next + 1 })
                && world.GameshopIndex == next + 1, "商品编号和计数应保留原顺序并各自唯一");
            for (int i = 0; i < items.Count; i++)
                Check.That(items[i].Info.Index == templates[i % 2] && items[i].CreditPrice == 11 + i
                    && items[i].GoldPrice == 200 + i && items[i].Stock == 30 + i, "商品内容发生变化");
            Check.That(log.Count(line => line.Contains("商城商品编号 7 重复")) == 2, "缺少编号调整记录");

            world.Remove(items[^1]);
            world.SaveDB();
            log.Clear();
            Check.That(world.LoadDB() && world.GameshopIndex == next + 1
                && log.All(line => !line.Contains("商城商品编号")), "重开后计数或记录不一致");
            world.AddToGameShop(world.ItemInfoList[0]);
            world.SaveDB();
            Check.That(world.LoadDB() && world.GameShopList.Select(item => item.GIndex)
                .SequenceEqual(new[] { 7, next, 8, next + 2 }), "新增编号没有接续已保存的计数");
        }
        File.WriteAllText(Path.Combine(report, "检查.txt"), "旧库商品、价格、库存、编号、调整日志和保存重开均已核对");
    }
}
