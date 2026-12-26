using S = ServerPackets;
using C = ClientPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(234, "物品框鉴定标记、随机端点、单清和全清")]
    public static async Task<string> ItemBoxStats(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "物品框附加值边界"));
        await lab.Start(port, token, "box-added");
        ulong first, second;
        int armour;
        using (var a = await Join(1, port, true, token))
        using (var b = await Join(2, port, true, token))
        {
            first = await Open(a);
            second = await Open(b);
            bool otherFlag = b.Bag[second].Identified;
            await Page(a, "@Off", "OFF");
            await a.Expect<S.RefreshItem>(token, x => x.Item.UniqueID == first && !x.Item.Identified);
            await Page(a, "@Bad", "REJECT");
            await a.Ping(token);
            Check.That(!a.Bag[first].Identified && !a.HasBuffered<S.RefreshItem>(x => x.Item.UniqueID == first && x.Item.Identified),
                "负数、超大值或文字错误开启了鉴定");
            await Page(a, "@On", "ON");
            await a.Expect<S.RefreshItem>(token, x => x.Item.UniqueID == first && x.Item.Identified);
            await Page(a, "@Add", "ADD:7:4:2");
            await Page(a, "@One", "ONE:7:0:1");
            await Page(a, "@Clear", "CLEAR:0");
            await Page(a, "@Max", "MAX:25:25:2");
            await Page(a, "@Read", "READ:9:2");
            await Page(a, "@Close", "CLOSED");
            await a.Expect<S.ItemBox>(token, x => x.Mode == 0);
            await Page(a, "@Missing", "MISSING:-1:-1");
            await a.Ping(token);
            armour = a.Bag[first].AddedStats[Stat.MaxAC];
            await b.Ping(token);
            Check.That(armour is >= 2 and <= 6 && a.Bag[first].AddedStats[Stat.MaxDC] == 9 && a.Bag[first].Identified &&
                b.Bag[second].Identified == otherFlag && !b.HasBuffered<S.RefreshItem>(_ => true), "刷新或隔离失败");
        }
        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using var x = await Join(1, port, false, token);
        using var y = await Join(2, port, false, token);
        Check.That(x.Bag[first].AddedStats[Stat.MaxDC] == 9 && x.Bag[first].AddedStats[Stat.MaxAC] == armour &&
            x.Bag[first].Identified && y.Bag[second].AddedStats[Stat.MaxDC] == 0 &&
            x.Bag.Values.Count(i => i.ItemIndex == Fixture.Sword) == 1 &&
            y.Bag.Values.Count(i => i.ItemIndex == Fixture.Sword) == 1 && !x.Bag.ContainsKey(second) && !y.Bag.ContainsKey(first),
            "重启时武器、编号、鉴定或最终值异常");
        return "双角色两把原剑，非法值不启用鉴定，重复属性只加一次，随机端点按配置封顶，复查单清、全清、反向区间、关闭后空位和重启";

        async Task<ulong> Open(Bot actor)
        {
            ulong id = actor.Bag.Values.Single(i => i.ItemIndex == Fixture.Sword).UniqueID;
            await actor.Select(await OpenGuide(actor, token), "@Open", token);
            await actor.Expect<S.ItemBox>(token, x => x.Mode == 1);
            await actor.Send(new C.ItemBoxPut { UniqueID = id }, token);
            await actor.Expect<S.ItemBox>(token, p => p.Mode == 2 && p.UniqueID == id);
            await Message(actor, "WEAPON");
            return id;
        }
        async Task Message(Bot actor, string expected)
        {
            var msg = await actor.Expect<S.Chat>(token, p => p.Message.StartsWith("QA-BOX:", StringComparison.Ordinal));
            Check.That(msg.Message == "QA-BOX:" + expected, $"预期 {expected}，实收 {msg.Message}");
        }
        async Task Page(Bot actor, string page, string expected)
        {
            await Task.Delay(255, token);
            await actor.Select(await OpenGuide(actor, token), page, token);
            await Message(actor, expected);
        }
    }
}
