using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(215, "ET 防麻痹、防全毒和防冰冻")]
    public static async Task<string> EtStatusResistance(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        const string all = "TRY:31:32:33:34", none = "TRY:0:0:0:0";
        await using var lab = new Lab(root, Path.Combine(evidence, "ET状态抵抗"));
        await lab.Start(port, token, "et-status-elements");
        ulong id;
        using (var a = await Join(1, port, true, token))
        using (var b = await Join(2, port, true, token))
        {
            await Page(a, "@Invalid", "BAD:0:0:0:0");
            await Page(a, "@Totals", "0:0:0");
            await Page(a, "@Attempt", all);
            await Page(a, "@Existing", "KEPT");
            await Page(a, "@Totals", "100:100:100");
            await Page(a, "@Attempt", none);
            await Page(a, "@Slow", "SLOW:21");
            await Page(a, "@Visible", "VISIBLE:0:0");
            await Page(b, "@Visible", "VISIBLE:30:30");
            await b.Expect<S.Poisoned>(token, p => p.Poison.HasFlag(PoisonType.Red | PoisonType.Green));
            await a.Ping(token);
            Check.That(!a.HasBuffered<S.Poisoned>(p => (p.Poison & (PoisonType.Green | PoisonType.Red)) != 0),
                "抵抗后仍收到中毒状态");
            await Page(b, "@Clear", "CLEAR");
            await b.Expect<S.Poisoned>(token, p => p.Poison == PoisonType.None);
            await Page(b, "@Cure", "CURE:0:32:0");
            await Page(b, "@Para", "PARA");
            await Page(b, "@Attempt", "TRY:31:32:33:0");
            await Page(a, "@TurnOff", "OFF");
            await Page(a, "@Timed", "TIMED");
            await Page(a, "@Attempt", "TRY:31:32:0:34");
            await Task.Delay(2300, token);
            await Page(a, "@Attempt", all);
            id = await Equip(a);
            await Page(a, "@Toxin", "TOXIN");
            await Page(a, "@Attempt", "TRY:0:0:33:34");
            await Page(a, "@Equip", "EQUIPPED");
            await Page(a, "@Complete", "COMPLETE");
            await Page(a, "@Totals", "100:100:100");
            await Page(a, "@Attempt", none);
            await Page(b, "@TurnOn", "ON");
            await Page(b, "@Attempt", none);
        }

        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using var first = await Join(1, port, false, token);
        using var second = await Join(2, port, false, token);
        var weapon = first.InitialEquipment[(int)EquipmentSlot.Weapon]!;
        Check.That(weapon.UniqueID == id && weapon.AddedStats[Stat.EtResistParalysis] == 60 &&
            weapon.AddedStats[Stat.EtResistToxins] == 100 && weapon.AddedStats[Stat.EtResistFreeze] == 100, "永久抗性存档不符");
        await Page(first, "@Totals", "60:100:100");
        await Page(first, "@Complete", "COMPLETE");
        await Page(first, "@Attempt", none);
        await Page(second, "@Totals", "0:0:0");
        await Page(second, "@Attempt", all);
        return "麻痹、红绿毒、冰冻分开拦截，保留已有状态，减速不受影响，实测毒状态包、单解与全解、剩余秒数、到期与重启";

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
            var packet = await bot.Expect<S.Chat>(token, p => p.Message.StartsWith("QA-STATUS:", StringComparison.Ordinal));
            Check.That(packet.Message == "QA-STATUS:" + expected, $"{bot.Name} {page} 应为 {expected}，实际 {packet.Message}");
            await Task.Delay(100, token);
        }
    }
}
