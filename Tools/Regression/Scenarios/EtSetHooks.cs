using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(153, "ET 套装三组旧别名、生效和失效回调")]
    public static async Task<string> EtSetHooks(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "套装回调"));
        await lab.Start(Lab.FirstPort, token, "equipment-sets-et");
        using var player = await Join(1, Lab.FirstPort, false, token);
        using var observer = await Join(2, Lab.FirstPort, false, token);
        await player.Ping(token);
        Check.That(!player.HasBuffered<S.Chat>(IsSetEvent), "登录时重复触发已有套装");

        var sets = new[]
        {
            (EquipmentSlot.Helmet, Set: ItemSet.Mundane, Id: 101),
            (EquipmentSlot.Necklace, Set: ItemSet.TaoProtect, Id: 102),
            (EquipmentSlot.RingL, Set: ItemSet.WhiteGold, Id: 103),
        };
        for (int alias = 0; alias < sets.Length; alias++)
        {
            var (slot, set, id) = sets[alias];
            var item = player.InitialEquipment[(int)slot];
            Check.That(item != null, $"隔离角色缺少 {slot} 装备");
            await player.Send(new C.RemoveItem { Grid = MirGridType.Inventory, To = 0, UniqueID = item!.UniqueID }, token);
            await player.Expect<S.RemoveItem>(token, packet => packet.UniqueID == item.UniqueID && packet.Success);
            await player.Expect<S.Chat>(token, packet => packet.Message == $"QA-SET-OFF-{id}-{set}");

            await player.Send(new C.EquipItem { Grid = MirGridType.Inventory, To = (int)slot, UniqueID = item.UniqueID }, token);
            await player.Expect<S.EquipItem>(token, packet => packet.UniqueID == item.UniqueID && packet.Success);
            await player.Expect<S.Chat>(token, packet => packet.Message == $"QA-LEGACY-{alias}");
            await player.Expect<S.Chat>(token, packet => packet.Message == $"QA-SET-ON-{id}-{set}");
            await player.Ping(token);
            Check.That(!player.HasBuffered<S.Chat>(IsSetEvent), "同一套装切换重复触发");
        }

        await observer.Ping(token);
        Check.That(!observer.HasBuffered<S.Chat>(IsSetEvent), "旁观者收到另一个角色的套装回调");
        return "三个设定编号真实脱穿，验证 GROUPITEM0/1/2 和 ON/OFF 页各一次、初始登录和他人无重复回调";

        static bool IsSetEvent(S.Chat packet) =>
            packet.Message.StartsWith("QA-SET-", StringComparison.Ordinal) ||
            packet.Message.StartsWith("QA-LEGACY-", StringComparison.Ordinal);
    }
}
