using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(185, "ET 回收资格、预设 0/99 与重启结算")]
    public static async Task<string> EtRecyclePresets(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "ET回收预设"));
        const int port = Lab.FirstPort;
        await lab.Start(port, token, "et-recycle-presets");
        ulong sword;
        ulong protectedHelm;
        ulong secondSword;

        using (var first = await Join(1, port, true, token))
        using (var second = await Join(2, port, true, token))
        {
            ulong startingSword = first.Bag.Values.Single(item => item.ItemIndex == Fixture.Sword).UniqueID;
            secondSword = second.Bag.Values.Single(item => item.ItemIndex == Fixture.Sword).UniqueID;
            await Reply(first, "@Helmet", "HELMET");
            ulong helm = (await first.Expect<S.GainedItem>(token, packet => packet.Item.ItemIndex == 36)).Item.UniqueID;
            await Reply(first, "@Preset", "PRESELECTED");
            await first.Expect<S.RecycleInfo>(token, packet => !packet.AutoAllowed);
            await Reply(first, "@Grant", "GRANTED");
            await first.Expect<S.RecycleInfo>(token, packet => packet.AutoAllowed && !packet.Options.Auto);
            Check.That(first.Bag.ContainsKey(startingSword) && first.Bag.ContainsKey(helm) &&
                first.Gold == Fixture.StartingGold, "未获资格或未开启个人自动回收时结算了物品");

            await first.Send(new C.Recycle { Options = new RecycleOptions { Auto = true } }, token);
            await first.Expect<S.RecycleInfo>(token, packet => packet.AutoAllowed && packet.Options.Auto);
            await Reply(first, "@Collect", "COLLECT");
            await first.Expect<S.DeleteItem>(token, packet => packet.UniqueID == startingSword);
            await first.Until(() => first.Gold == Fixture.StartingGold + 11 && first.Credit == 2, token);
            Check.That(first.Bag.ContainsKey(helm), "未激活 99 时回收了头盔");

            await Reply(first, "@Activate", "ACTIVATED");
            await first.Send(new C.DropItem { UniqueID = helm, Count = 1 }, token);
            await first.Expect<S.DropItem>(token, packet => packet.UniqueID == helm && packet.Success);
            var ground = await first.Expect<S.ObjectItem>(token, packet => packet.Name == "QaRecycleHelm");
            await Place(first, ground.Location.X, ground.Location.Y, token);
            await first.PickUp(token);
            await first.Expect<S.GainedItem>(token, packet => packet.Item.UniqueID == helm);
            await first.Expect<S.DeleteItem>(token, packet => packet.UniqueID == helm);
            await first.Until(() => first.Gold == Fixture.StartingGold + 28 && first.Credit == 5, token);

            await Reply(first, "@Disable", "DISABLED");
            await first.Expect<S.RecycleInfo>(token, packet => !packet.AutoAllowed);
            await Reply(first, "@Sword", "SWORD");
            sword = (await first.Expect<S.GainedItem>(token, packet => packet.Item.ItemIndex == Fixture.Sword)).Item.UniqueID;
            await Reply(first, "@Helmet", "HELMET");
            protectedHelm = (await first.Expect<S.GainedItem>(token, packet => packet.Item.ItemIndex == 36)).Item.UniqueID;
            await Reply(first, "@Collect", "COLLECT");
            Check.That(first.Bag.ContainsKey(sword) && first.Bag.ContainsKey(protectedHelm), "撤销资格后仍可回收");
            await second.Ping(token);
            Check.That(second.Gold == Fixture.StartingGold && second.Bag.ContainsKey(secondSword), "另一角色被错误回收");
        }

        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using (var first = await Join(1, port, false, token))
        using (var second = await Join(2, port, false, token))
        {
            await Reply(first, "@Collect", "COLLECT");
            Check.That(first.Bag.ContainsKey(sword), "撤销资格没有保存");
            await Reply(first, "@Grant", "GRANTED");
            await first.Expect<S.DeleteItem>(token, packet => packet.UniqueID == sword);
            await first.Until(() => first.Gold == Fixture.StartingGold + 39 && first.Credit == 7, token);
            Check.That(first.Bag.ContainsKey(protectedHelm), "重启后关闭的 99 号预设被重新激活");
            await second.Ping(token);
            Check.That(second.Gold == Fixture.StartingGold && second.Credit == 0 && second.Bag.ContainsKey(secondSword),
                "另一角色的装备或币额发生变化");
        }

        return "预选不等于授权、保留个人开关、0 与 99 分别手动和拾取回收，撤销和预设重启读回，双账户金币元宝按唯一件数结算";

        async Task Reply(Bot client, string page, string step)
        {
            uint npc = await OpenGuide(client, token);
            await client.Select(npc, page, token);
            await client.Expect<S.Chat>(token, packet => packet.Message == "QA-PRESET-" + step);
        }
    }
}
