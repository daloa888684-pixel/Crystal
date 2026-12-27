using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(961, "扩展位死亡保护、副本断电和宝宝、保护符同材料与物品框新装备")]
    public static async Task<string> EarlyFeatures(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        const int hat = 40, medal = 41;
        await using var lab = new Lab(root, Path.Combine(evidence, "早期功能"));
        await lab.Start(port, token, "early-features");
        using var a = await Join(1, port, true, token, multiItemBox: true);
        ulong hatId = a.Bag.Values.Single(item => item.ItemIndex == hat).UniqueID;
        ulong medalId = a.Bag.Values.Single(item => item.ItemIndex == medal).UniqueID;

        // 物品框认得新装备类型。
        await a.Select(await OpenGuide(a, token), "@Box", token);
        await a.Expect<S.ItemBox>(token, p => p.Mode == 1);
        await a.Send(new C.ItemBoxPut { UniqueID = hatId }, token);
        await Said(a, "KIND:斗笠");

        // 保护符和材料是同一种：只有 1 个不能开始，2 个才能护住，并且两个都扣掉。
        ulong sword = a.Bag.Values.First(item => item.ItemIndex == Fixture.Sword).UniqueID;
        await Page(a, "@Stone", "STONE");
        await a.Send(new C.StrengthenItem { UniqueID = sword, UseProtect = true }, token);
        var refused = await a.Expect<S.StrengthenResult>(token);
        await a.Ping(token);
        Check.That(refused.Result == StrengthenResultType.Error && refused.Message.Contains("2 个", StringComparison.Ordinal),
            $"只有 1 个也开始强化 {refused.Result} {refused.Message}");
        await Page(a, "@Stones", "STONES:SOME");
        await Page(a, "@Stone", "STONE");
        await a.Send(new C.StrengthenItem { UniqueID = sword, UseProtect = true }, token);
        var kept = await a.Expect<S.StrengthenResult>(token);
        await a.Ping(token);
        Check.That(kept.Result == StrengthenResultType.Protected && a.Bag.ContainsKey(sword), "保护符没有护住 " + kept.Result);
        await Page(a, "@Stones", "STONES:NONE");

        // 副本到点送出和自己离开，宝宝都跟着出来。
        foreach (bool win in new[] { true, false })
        {
            await Page(a, "@Enter", "ENTER");
            await Task.Delay(1500, token);
            await Page(a, "@Pets", "PETS:IN", "PETS:TWO");
            if (win) await Page(a, "@Win", "WIN");
            else await Page(a, "@Exit", "EXIT");
            await a.Expect<S.DungeonTimer>(token, p => !p.Show, seconds: 10);
            await Task.Delay(2500, token);
            await Page(a, "@Pets", "PETS:OUT", "PETS:TWO");
        }

        // 红名死亡：设了不掉的扩展位留在身上，设了会掉的照掉。
        await a.Send(new C.EquipItem { Grid = MirGridType.Inventory, UniqueID = hatId, To = 14 }, token);
        await a.Expect<S.EquipItem>(token, p => p.UniqueID == hatId && p.Success);
        await a.Send(new C.EquipItem { Grid = MirGridType.Inventory, UniqueID = medalId, To = 15 }, token);
        await a.Expect<S.EquipItem>(token, p => p.UniqueID == medalId && p.Success);
        await Page(a, "@Red", "RED:300");
        await a.Chat("@DIE", token);
        await a.Expect<S.Death>(token);
        await a.Expect<S.DeleteItem>(token, p => p.UniqueID == medalId);
        await a.Ping(token);
        Check.That(!a.HasBuffered<S.DeleteItem>(p => p.UniqueID == hatId), "设了死亡不掉的扩展位，红名死亡仍然掉了");

        // 在副本里自动存档后突然断电，再开服人在出口。
        using (var b = await Join(2, port, true, token))
        {
            await Page(b, "@Enter", "ENTER");
            await lab.Crash(port, "early-crash", token);
        }
        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using var back = await Join(2, port, false, token);
        Check.That(back.Location == new System.Drawing.Point(20, 20), $"断电后不在副本出口 {back.Location}");
        return "断电重开回到副本出口；物品框认出斗笠；保护符与材料同一种时要 2 个且扣 2 个；副本通关送出与主动离开两只宝宝都跟出；红名死亡只掉设了会掉的扩展位";

        async Task Page(Bot who, string page, params string[] expected)
        {
            await Task.Delay(275, token);
            await who.Select(await OpenGuide(who, token), page, token);
            foreach (string text in expected) await Said(who, text);
        }

        async Task Said(Bot who, string text)
        {
            var message = await who.Expect<S.Chat>(token, p => p.Message.StartsWith("QA-EARLY:", StringComparison.Ordinal));
            Check.That(message.Message == "QA-EARLY:" + text, $"应为 {text}，实际 {message.Message}");
        }
    }
}
