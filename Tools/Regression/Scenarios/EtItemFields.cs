using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(171, "ET 物品字段按数据库和实例实际读取")]
    public static async Task<string> EtItemFields(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "ET物品字段"));
        const int port = Lab.FirstPort;
        await lab.Start(port, token, "et-item-fields");
        using var first = await Join(1, port, true, token);
        using var second = await Join(2, port, true, token);
        await CheckRole(first);
        await CheckRole(second);
        return "双账号分别读取中文和英文模板、IDX、装备位、固定背包格和真实物品框，未知项清空，旧命令结果和唯一编号一致";

        async Task CheckRole(Bot player)
        {
            var sword = player.Bag.Values.Single(item => item.ItemIndex == Fixture.Sword);
            var initial = player.InitialInventory[0]?.UniqueID;
            uint npc = await OpenGuide(player, token);
            await player.Select(npc, "@Fields", token);
            await Confirm(player, "QA-FIELDS:", $"1:9:5:320:::{initial}::0");

            npc = await OpenGuide(player, token);
            await player.Select(npc, "@Box", token);
            await player.Expect<S.ItemBox>(token, p => p.Mode == 1);
            await player.Send(new C.ItemBoxPut { UniqueID = sword.UniqueID }, token);
            await player.Expect<S.ItemBox>(token, p => p.Mode == 2 && p.UniqueID == sword.UniqueID);
            await Confirm(player, "QA-FIELDS-BOX:", $"{sword.UniqueID}:验收木剑:");
            Check.That(player.Bag.ContainsKey(sword.UniqueID), "物品框读取从玩家背包移除了原件");

            npc = await OpenGuide(player, token);
            await player.Send(new C.EquipItem
            {
                Grid = MirGridType.Inventory, To = (int)EquipmentSlot.Weapon, UniqueID = sword.UniqueID
            }, token);
            await player.Expect<S.EquipItem>(token, p => p.Success && p.UniqueID == sword.UniqueID);
            await player.Select(npc, "@Fields", token);
            ulong? after = initial == sword.UniqueID ? null : initial;
            await Confirm(player, "QA-FIELDS:", $"1:9:5:320:{sword.UniqueID}:验收木剑:{after}::0");
            npc = await OpenGuide(player, token);
            await player.Select(npc, "@Legacy", token);
            await Confirm(player, "QA-FIELDS-LEGACY:", $"1:{after}:{sword.UniqueID}");
        }

        async Task Confirm(Bot player, string prefix, string value)
        {
            var packet = await player.Expect<S.Chat>(token, message => message.Message.StartsWith(prefix, StringComparison.Ordinal));
            Check.That(packet.Message == prefix + value, $"预期 {prefix + value}，实际 {packet.Message}");
        }
    }
}
