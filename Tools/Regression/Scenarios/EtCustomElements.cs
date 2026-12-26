using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(214, "ET 九个自定义元素与新属性脚本")]
    public static async Task<string> EtCustomElements(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        const string initial = "4:0:0:0:0:0:0:0:0";
        const string permanent = "104:12:13:14:15:16:17:18:19";
        await using var lab = new Lab(root, Path.Combine(evidence, "ET自定义元素"));
        await lab.Start(port, token, "et-custom-elements");
        ulong id, other;
        using (var a = await Join(1, port, true, token))
        using (var b = await Join(2, port, true, token))
        {
            await Page(a, "@Empty", "MISSING:-1");
            id = await Equip(a);
            other = await Equip(b);
            Check.That(id != other, "两件同模板装备的编号相同");
            await Page(a, "@Read", initial);
            await Page(b, "@Item", "ITEM:9:9:9");
            await Page(b, "@Buff", "BUFF");
            await Page(b, "@Inspect", "CHECK:9:20:20");
            await Page(b, "@Reset", "CLEAR");
            await b.Expect<S.RemoveBuff>(token, p => p.ObjectID == b.ObjectId && p.Type == BuffType.NewStat);
            await Page(b, "@Read", initial);
            await Page(a, "@Permanent", "SET");
            await Page(a, "@Check", "PERMANENT");
            await Page(a, "@Read", permanent);
            await Page(a, "@Timed", "START");
            await Page(a, "@Read", "359:267:13:14:15:16:17:18:19");
            await Task.Delay(2300, token);
            await Page(a, "@Read", permanent);
            await Page(a, "@Online", "ONLINE");
            await Page(a, "@Equipped", "EQUIPPED");
            await Page(a, "@Reject", "UNCHANGED");
            await Page(a, "@Read", "614:15:16:17:18:19:20:21:22");
            await Page(a, "@Check", "PERMANENT");
            int slot = Array.FindIndex(a.InitialInventory, i => i == null);
            await a.Send(new C.RemoveItem { Grid = MirGridType.Inventory, To = slot, UniqueID = id }, token);
            await a.Expect<S.RemoveItem>(token, p => p.Success && p.UniqueID == id);
            await Page(a, "@Read", "255:1:1:1:1:1:1:1:1");
            await a.Send(new C.EquipItem { Grid = MirGridType.Inventory, To = (int)EquipmentSlot.Weapon, UniqueID = id }, token);
            await a.Expect<S.EquipItem>(token, p => p.Success && p.UniqueID == id);
            await Page(a, "@Read", "359:13:14:15:16:17:18:19:20");
            await Page(b, "@Read", initial);
        }

        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using var first = await Join(1, port, false, token);
        using var second = await Join(2, port, false, token);
        var main = first.InitialEquipment[(int)EquipmentSlot.Weapon]!;
        Check.That(main.UniqueID == id && second.InitialEquipment[(int)EquipmentSlot.Weapon]!.UniqueID == other, "重登后装备换号");
        for (int n = 11; n <= 19; n++)
        {
            var stat = (Stat)(130 + n);
            Check.That(NewStatInfo.GetName(stat) == "自定义元素" + n && !NewStatInfo.IsPercent(stat) &&
                main.AddedStats[stat] == (n == 11 ? 100 : n), "元素存档或显示名 " + n);
        }
        await Page(first, "@Read", permanent);
        await Page(first, "@Check", "PERMANENT");
        await Page(second, "@Read", initial);
        return "元素 11 至 19 逐项读写，模板与永久、装备临时、在线分开，边界、到期、卸装、重登、同模板角色隔离及原生属性命令通过";

        async Task<ulong> Equip(Bot bot)
        {
            ulong id = bot.Bag.Values.Single(i => i.ItemIndex == Fixture.Sword).UniqueID;
            await bot.Send(new C.EquipItem { Grid = MirGridType.Inventory, To = (int)EquipmentSlot.Weapon, UniqueID = id }, token);
            await bot.Expect<S.EquipItem>(token, r => r.Success && r.UniqueID == id);
            return id;
        }

        async Task Page(Bot bot, string page, string expected)
        {
            await bot.Select(await OpenGuide(bot, token), page, token);
            var packet = await bot.Expect<S.Chat>(token, p => p.Message.StartsWith("QA-EL:", StringComparison.Ordinal));
            Check.That(packet.Message == "QA-EL:" + expected, $"{bot.Name} {page} 应为 {expected}，实际 {packet.Message}");
            await Task.Delay(100, token);
        }
    }
}
