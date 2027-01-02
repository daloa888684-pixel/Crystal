using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1593, "ET 第二页仓库存取和回读")]
    public static async Task<string> EtSecondStoragePage(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "第二页仓库"));
        const int port = Lab.FirstPort;
        const int slot = Globals.StorageGridSize;
        await StartWithScripts(lab, "main", token, node => WriteNpc(node, "RegressionGuide", """
            [@Main]
            #SAY
            <仓库/@Storage> <开第二页/@Second>

            [@Storage]
            #SAY
            验收仓库。

            [@Second]
            #ACT
            SETSTORAGEOPEN 2 1
            """));

        ulong sword;
        int bagSlot;
        using (var bot = await Join(1, port, true, token))
        {
            sword = bot.Bag.Values.Single(item => item.ItemIndex == Fixture.Sword).UniqueID;
            bagSlot = Array.FindIndex(bot.InitialInventory, item => item?.UniqueID == sword);
            Check.That(bagSlot >= 0, "没有定位到样例装备的背包位置");
            var initial = await OpenStorage(bot, token);
            Check.That(initial.Length == slot, "角色领取前已经有第二页");

            for (int i = 0; i < 2; i++)
            {
                await bot.Select(await OpenGuide(bot, token), "@Second", token);
                await bot.Expect<S.ResizeStorage>(token, packet =>
                    packet.Size == slot * 2 && packet.HasExpandedStorage && packet.ExpiryTime.Year == 2999);
            }

            await bot.Select(await OpenGuide(bot, token), "@Storage", token);
            await bot.Expect<S.NPCStorage>(token);
            await bot.Send(new C.StoreItem { From = bagSlot, To = slot }, token);
            await bot.Expect<S.StoreItem>(token, packet => packet.Success && packet.To == slot);
        }

        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using (var bot = await Join(1, port, false, token))
        {
            var stored = await OpenStorage(bot, token);
            Check.That(stored.Length == slot * 2 && stored[slot]?.UniqueID == sword && !bot.Bag.ContainsKey(sword),
                "重启后第二页、存入编号或背包归属不符");
            await bot.Send(new C.TakeBackItem { From = slot, To = bagSlot }, token);
            await bot.Expect<S.TakeBackItem>(token, packet => packet.Success && packet.From == slot);
        }

        await lab.Stop();
        var saved = ReadAccounts(lab).Single();
        Check.That(saved.Storage.All(item => item.UniqueID != sword) &&
            saved.Characters.Single().Items.Count(item => item.UniqueID == sword) == 1 &&
            saved.Gold == Fixture.StartingGold && saved.Credit == 0, "取回后物品或钱包不符");
        return "仓库 80→160 格，重复开启格数相同，第二页实物同编号跨停服存取，钱包一致";
    }
}
