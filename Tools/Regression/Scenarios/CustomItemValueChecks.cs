using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1727, "比较物品框中的自定义装备值")]
    public static async Task<string> CustomItemValueChecks(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "自定义装备值"));
        await lab.Start(port, token, "box-added");
        await lab.Stop();
        string script = Path.Combine(lab.NodeDirectory(port), "Envir", "NPCs", "RegressionGuide.txt");
        File.WriteAllText(script, """
            [@Main]
            #SAY
            <摆物品/@Open> <读判断/@Compare> <清空/@Close> <核对空框/@Empty> <核对非法行/@Bad>

            [@Open]
            #ACT
            OPENITEMBOX @Ready 试验 选择武器

            [@Ready]
            #ACT
            SETCUSTOMITEMLINE BOX1 0 6 250 0 0 验收行
            LOCALMESSAGE "QA-CUSTOM:READY" System

            [@Compare]
            #IF
            CHECKCUSTOMITEMVALUE -1 0 = 6
            CHECKCUSTOMITEMVALUE BOX1 0 > 5
            NOT CHECKCUSTOMITEMVALUE BOX1 0 < 3
            CHECKCUSTOMITEMVALUE BOX1 9 = 0
            #ACT
            LOCALMESSAGE "QA-CUSTOM:PASS" System
            #ELSEACT
            LOCALMESSAGE "QA-CUSTOM:WRONG" System

            [@Close]
            #ACT
            CLOSEITEMBOX

            [@Empty]
            #IF
            NOT CHECKCUSTOMITEMVALUE -1 0 = 6
            #ACT
            LOCALMESSAGE "QA-CUSTOM:WRONG" System
            #ELSEACT
            LOCALMESSAGE "QA-CUSTOM:EMPTY" System

            [@Bad]
            #IF
            NOT CHECKCUSTOMITEMVALUE -1 10 = 0
            #ACT
            TAKEGOLD 1
            #ELSEACT
            LOCALMESSAGE "QA-CUSTOM:BAD" System
            """);
        await lab.Start(port, token, "resume-node");
        using var actor = await Join(1, port, true, token, customTooltip: true);
        ulong id = actor.Bag.Values.Single(i => i.ItemIndex == Fixture.Sword).UniqueID;
        await actor.Select(await OpenGuide(actor, token), "@Open", token);
        await actor.Expect<S.ItemBox>(token, x => x.Mode == 1);
        await actor.Send(new C.ItemBoxPut { UniqueID = id }, token);
        await actor.Expect<S.ItemBox>(token, x => x.Mode == 2 && x.UniqueID == id);
        await Message("READY");
        uint gold = actor.Gold;
        var bag = actor.Bag.Values.OrderBy(i => i.UniqueID).Select(i => (i.UniqueID, i.ItemIndex, i.Count)).ToArray();
        await actor.Select(await OpenGuide(actor, token), "@Compare", token);
        await Message("PASS");
        await actor.Select(await OpenGuide(actor, token), "@Close", token);
        await actor.Expect<S.ItemBox>(token, x => x.Mode == 0);
        await actor.Select(await OpenGuide(actor, token), "@Empty", token);
        await Message("EMPTY");
        await actor.Select(await OpenGuide(actor, token), "@Bad", token);
        await Message("BAD");
        await actor.Ping(token);
        Check.That(actor.Gold == gold && actor.Bag.Values.OrderBy(i => i.UniqueID)
            .Select(i => (i.UniqueID, i.ItemIndex, i.Count)).SequenceEqual(bag), "判断分支改变了金币或背包");
        await actor.Send(new C.RequestCustomItemTooltip { ItemId = id }, token);
        var tooltip = await actor.Expect<S.CustomItemTooltipInfo>(token, p => p.ItemId == id);
        Check.That(tooltip.Tooltip.Lines.Single().Value == 6, "比较改动了原自定义行");
        return "相等、大于、反向、小于、不存在的行和空框判定符合预期，金币、物品和自定义数值对账通过";

        async Task Message(string expected)
        {
            var chat = await actor.Expect<S.Chat>(token, p => p.Message.StartsWith("QA-CUSTOM:", StringComparison.Ordinal));
            Check.That(chat.Message == "QA-CUSTOM:" + expected, "判断执行了错误分支");
        }
    }
}