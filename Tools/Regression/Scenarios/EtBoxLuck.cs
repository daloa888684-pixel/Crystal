// SPDX-License-Identifier: GPL-3.0-only
using Server.MirEnvir;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal sealed class EtBoxLuckFixture : FixtureProfile
{
    public override string Name => "et-box-luck";

    public override void World(Envir world)
    {
        var luck = Item(world, "验收项链甲", ItemType.Necklace, i => i.Stats[Stat.Luck] = 4);
        var agility = Item(world, "验收项链乙", ItemType.Necklace);
        var unmapped = Item(world, "验收项链丙", ItemType.Necklace);
        var first = Role(world, 1, false, 44, luck, luck, agility, unmapped);
        var shortOfFee = Role(world, 2, false, 44, luck);
        first.AccountInfo.Credit = 7;
        shortOfFee.AccountInfo.Credit = 6;
        File.WriteAllLines("Configs/EtNecklaceTypes.txt",
            [$"{luck.Index}\t19\t{luck.Name}", $"{agility.Index}\t20\t{agility.Name}", $"{unmapped.Index}\t19\t别的物品"]);
        ItemBoxSystem.Load();
        world.SaveAccounts();
    }

    public override void Scripts() => GuideScript(OldGomPages.Script(
        ("开框", "", "OPENITEMBOX @放好", "完成"),
        ("放好", "", "", "完成"),
        ("核对附加", "ETCHECKBOXLUCK 0 = 0", "", ""),
        ("混合费用", "", "TAKECREDIT 1\nETCHANGEBOXLUCK 0 0 1 7", "完成"),
        ("费用写错", "", "TAKECREDIT 1\nETCHANGEBOXLUCK 0 0 1 ?", "完成"),
        ("改幸运", "", "ETCHANGEBOXLUCK 0 0 1 7", "完成")));
}

internal static partial class Scenarios
{
    [Scenario(1631, "ET 幸运项链框内实例、元宝与重登")]
    public static async Task<string> EtBoxLuck(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "幸运项链"));
        await lab.Start(port, token, "et-box-luck");
        ulong target, sameName;
        using (var owner = await Join(1, port, false, token))
        {
            target = owner.InitialInventory[0]!.UniqueID;
            sameName = owner.InitialInventory[1]!.UniqueID;
            await OldGomPages.Stops(owner, "改幸运", token);
            foreach (int index in new[] { 2, 3 })
            {
                await Put(owner, owner.InitialInventory[index]!.UniqueID);
                await OldGomPages.Page(owner, "核对附加", "N", token);
                await OldGomPages.Stops(owner, "改幸运", token);
                Check.That(owner.Credit == 7, "错类型或原名不匹配时扣了元宝");
            }

            await Put(owner, target);
            await OldGomPages.Page(owner, "核对附加", "Y", token);
            await OldGomPages.Stops(owner, "混合费用", token);
            await OldGomPages.Stops(owner, "费用写错", token);
            Check.That(owner.Credit == 7 && owner.Bag[target].AddedStats[Stat.Luck] == 0, "混合收取段没有整体停下");
            await OldGomPages.Page(owner, "改幸运", "完成", token);
            Check.That(owner.Credit == 0 && owner.Bag[target].AddedStats[Stat.Luck] == 1 &&
                owner.Bag[sameName].AddedStats[Stat.Luck] == 0, "元宝、框内实例或同名另一件不符");
            await OldGomPages.Stops(owner, "改幸运", token);
        }

        using (var shortOfFee = await Join(2, port, false, token))
        {
            ulong id = shortOfFee.InitialInventory[0]!.UniqueID;
            await Put(shortOfFee, id);
            await OldGomPages.Stops(shortOfFee, "改幸运", token);
            Check.That(shortOfFee.Credit == 6 && shortOfFee.Bag[id].AddedStats[Stat.Luck] == 0, "差一元宝仍收取或改动");
        }

        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using var reopened = await Join(1, port, false, token);
        Check.That(reopened.Credit == 0 && reopened.Bag[target].AddedStats[Stat.Luck] == 1 &&
            reopened.Bag[sameName].AddedStats[Stat.Luck] == 0, "重登后元宝或附加幸运不符");
        return "类型19只改框内实物的附加幸运，类型20、同编号错名、空框、余额差一、混合扣款和重复点击不动资产，重登数值一致";

        async Task Put(Bot player, ulong id)
        {
            await OldGomPages.Page(player, "开框", "完成", token);
            await player.Expect<S.ItemBox>(token, packet => packet.Mode == 1);
            await player.Send(new C.ItemBoxPut { UniqueID = id }, token);
            await player.Expect<S.ItemBox>(token, packet => packet.Mode == 2 && packet.UniqueID == id);
            await player.Expect<S.Chat>(token, packet => packet.Message == "QA-放好-完成");
            await Task.Delay(260, token);
        }
    }
}
