// SPDX-License-Identifier: GPL-3.0-only
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1670, "第三页仓库按客户端版本存取并回读")]
    public static async Task<string> EtThirdStoragePage(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "第三页仓库"));
        const int port = Lab.FirstPort;
        const int slot = Globals.StorageGridSize * 2;
        const byte supported = C.ClientVersion.ThirdStoragePageVersion;
        await StartWithScripts(lab, "main", token, node => WriteNpc(node, "RegressionGuide", """
            [@Main]
            #SAY
            <仓库/@Storage> <单开第三页/@Third>

            [@Storage]
            #IF
            LEVEL > 0
            #ACT
            SETSTORAGEOPEN 2 1
            SETSTORAGEOPEN 3 1
            BREAK
            #IF
            #ACT

            [@Third]
            #ACT
            SETSTORAGEOPEN 3 1
            """));

        ulong sword;
        int bagSlot;
        using (var current = await Join(1, port, true, token, uiVersion: supported))
        {
            sword = current.Bag.Values.Single(item => item.ItemIndex == Fixture.Sword).UniqueID;
            bagSlot = Array.FindIndex(current.InitialInventory, item => item?.UniqueID == sword);
            await current.Select(await OpenGuide(current, token), "@Third", token);
            await current.Ping(token);
            Check.That(!current.HasBuffered<S.ResizeStorage>(_ => true), "单开第三页改变了未扩张仓库");

            await current.Select(await OpenGuide(current, token), "@Storage", token);
            await current.Expect<S.ResizeStorage>(token, packet => packet.Size == slot);
            await current.Expect<S.ResizeStorage>(token, packet => packet.Size == slot + Globals.StorageGridSize &&
                packet.HasExpandedStorage && packet.ExpiryTime.Year == 2999);
            var opened = await current.Expect<S.UserStorage>(token);
            Check.That(opened.Storage.Length == slot + Globals.StorageGridSize, "原仓库入口的容量回包不对");
            await current.Expect<S.NPCStorage>(token);
            await current.Send(new C.StoreItem { From = bagSlot, To = slot }, token);
            await current.Expect<S.StoreItem>(token, packet => packet.To == slot && packet.Success);
            await current.Select(await OpenGuide(current, token), "@Storage", token);
            await current.Expect<S.ResizeStorage>(token, packet => packet.Size == slot + Globals.StorageGridSize);
        }

        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using (var older = await Join(1, port, false, token, uiVersion: C.ClientVersion.EightItemBoxVersion))
        {
            var visible = await OpenStorage(older, token);
            Check.That(visible.Length == slot && visible.All(item => item?.UniqueID != sword), "旧端收到了第三页存档");
            await older.Send(new C.TakeBackItem { From = slot, To = bagSlot }, token);
            await older.Expect<S.TakeBackItem>(token, packet => packet.From == slot && !packet.Success);
        }

        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using (var current = await Join(1, port, false, token, uiVersion: supported))
        {
            var stored = await OpenStorage(current, token);
            Check.That(stored.Length == slot + Globals.StorageGridSize && stored[slot]?.UniqueID == sword &&
                !current.Bag.ContainsKey(sword), "第三页的物品重开后丢失或重复");
            await current.Send(new C.TakeBackItem { From = slot, To = bagSlot }, token);
            await current.Expect<S.TakeBackItem>(token, packet => packet.Success && packet.From == slot);
        }

        await lab.Stop();
        var saved = ReadAccounts(lab).Single();
        Check.That(saved.Storage.All(item => item.UniqueID != sword) &&
            saved.Characters.Single().Items.Count(item => item.UniqueID == sword) == 1 &&
            saved.Gold == Fixture.StartingGold && saved.Credit == 0, "取回实物或余额不一致");
        return "80→160→240 格，旧端仍可读前两页，第三页原编号停开后可取，钱物一致";
    }
}
