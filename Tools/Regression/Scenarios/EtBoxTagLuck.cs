// SPDX-License-Identifier: GPL-3.0-only
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1596, "ET 放入标签框只读原物幸运")]
    public static async Task<string> EtBoxTagLuck(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        const byte slot = 3;
        await using var lab = new Lab(root, Path.Combine(evidence, "放入标签框"));
        await StartWithScripts(lab, "et-box-luck", token, node => WriteNpc(node, "RegressionGuide", """
            [@Main]
            #SAY
            <ITEMBOX:3:0:47:50:30:36:15:19:251#样例项链>

            [@ItemIntoBox3]
            #IF
            #ACT
            SETUPGRADEITEM 3
            #IF
            ETCHECKBOXLUCK 3 = 0
            #ACT
            LOCALMESSAGE "QA-TAG-LUCK:zero" System
            #ELSEACT
            LOCALMESSAGE "QA-TAG-LUCK:unconfirmed" System
            """));
        using var owner = await Join(1, port, false, token, multiItemBox: true);
        ulong item = owner.InitialInventory[0]!.UniqueID;
        ulong other = owner.InitialInventory[1]!.UniqueID;
        ulong wrong = owner.InitialInventory[2]!.UniqueID;
        ulong unmapped = owner.InitialInventory[3]!.UniqueID;
        var ids = owner.Bag.Keys.Order().ToArray();
        uint gold = owner.Gold, credit = owner.Credit;

        await OpenGuide(owner, token);
        await owner.Expect<S.ItemBoxSlots>(token, packet => packet.Mode == 1 && packet.Items.Length == 4);
        await owner.Send(new C.ItemBoxSlotPut { Slot = slot, UniqueID = wrong }, token);
        await owner.Expect<S.ItemBoxSlots>(token, packet => packet.Mode == 2 && packet.Items[slot] == 0 && !string.IsNullOrWhiteSpace(packet.Message));
        await Put(unmapped, "unconfirmed");
        await owner.Send(new C.ItemBoxSlotPut { Slot = slot, UniqueID = 0 }, token);
        await owner.Expect<S.ItemBoxSlots>(token, packet => packet.Mode == 2 && packet.Items[slot] == 0);
        await Put(item, "zero");
        Check.That(owner.Gold == gold && owner.Credit == credit && ids.SequenceEqual(owner.Bag.Keys.Order()) &&
            owner.Bag[item].AddedStats[Stat.Luck] == 0 && owner.Bag[other].AddedStats[Stat.Luck] == 0,
            "读值改变了原件、同名物品或钱包");
        return "实放同一标签框，20 类拒放，原名无对照不成立，确认类型的附加幸运读零，两个原件和钱包未变";

        async Task Put(ulong id, string expected)
        {
            await owner.Send(new C.ItemBoxSlotPut { Slot = slot, UniqueID = id }, token);
            await owner.Expect<S.ItemBoxSlots>(token, packet => packet.Mode == 2 && packet.Items[slot] == id);
            await owner.Expect<S.Chat>(token, packet => packet.Message == "QA-TAG-LUCK:" + expected);
        }
    }
}
