using Server;
using S = ServerPackets;
using C = ClientPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1025, "脚本段中途停下的处理")]
    public static async Task<string> ScriptStopRules(string root, string evidence, CancellationToken token)
    {
        const string poor = "TAKEGOLD 4000000000";
        // 名字、内容、点完应当依次出现的话
        (string Page, string Act, string Seen)[] cases =
        [
            ("Goto", $"GOTO @Next\n{poor}", ""),
            ("Random", $"RANDOMGOTO 1 1:@Next\n{poor}", ""),
            ("Delay", $"DELAYGOTO 1 @Next\n{poor}", ""),
            ("Item", "GOTO @Next\nTAKEITEM RegressionSword 60", ""),
            ("Call", $"CALL \"QaStopCall\"\n{poor}", ""),
            ("Paid", "TAKEGOLD 0\nGOTO @Next", "排好的页"),
            ("PaidLater", "TAKEGOLD 0\nDELAYGOTO 1 @Next", "排好的页"),
            ("Twice", $"GOTO @Next\n\n#IF\n#ACT\nGOTO @Other\n{poor}", "排好的页"),
            ("Trade", "TAKEGOLD 10\nGIVEITEM QaNoSuchThing 1\nBREAK", ""),
            ("Pet", "TAKEGOLD 10\nGIVEPET QaNoSuchBeast 1", ""),
            ("Zero", "TAKEGOLD 10\nGIVEITEM RegressionPotion 0", ""),
            ("Notice", $"SENDDELAYMSG 倒数%s 1 251 0 @Next\n{poor}", ""),
            ("PaidNotice", "TAKEGOLD 0\nSENDDELAYMSG 倒数%s 1 251 0 @Next", "排好的页"),
            ("Inner", "GOTO @Other\nCALLEX @Sub", "另一页"),
            ("Mixed", "TAKEGOLD 10\nGIVEITEM QaNoSuchThing 1\nGIVEITEM RegressionPotion 1", ""),
            ("Quest", "TAKEGOLD 10\nGIVEITEM QaNoSuchThing 1\nSET [100] 1", ""),
        ];
        await using var lab = new Lab(root, Path.Combine(evidence, "停下"));
        await StartWithScripts(lab, "main", token, node =>
        {
            WriteNpc(node, "RegressionGuide", "[@Main]\n#SAY\n首页内容\n" +
                string.Concat(cases.Select(x => $"<{x.Page}/@{x.Page}>\n")) + "<框/@Box> <触发/@Arm> <完/@End> <队/@Team> <队付/@TeamPaid>\n" +
                string.Concat(cases.Select(x => $"\n[@{x.Page}]\n#ACT\n{x.Act}\n")) + """

                [@Next]
                #ACT
                LOCALMESSAGE "QA-STOP:排好的页" System

                [@Other]
                #ACT
                LOCALMESSAGE "QA-STOP:另一页" System

                [@Sub]
                #ACT
                GOTO @Next
                TAKEGOLD 4000000000

                [@Team]
                #ACT
                GROUPGOTO @Next
                TAKEGOLD 4000000000

                [@TeamPaid]
                #ACT
                TAKEGOLD 0
                GROUPGOTO @Next

                [@End]
                #ACT
                LOCALMESSAGE "QA-END:<$GOLDCOUNT>" System

                [@Arm]
                #ACT
                MOV U71 1

                [@Box]
                #ACT
                GIVEITEM RegressionPotion 1
                #SAY
                框在这里
                <ITEMBOX:0:2:117:20:10:76:76:*><ITEMBOX:1:2:117:96:10:76:76:*>

                [@ItemIntoBox0]
                #ACT
                GOTO @Next
                LOCALMESSAGE "QA-BOX" System
                MOV C1 5
                CALC C1 / 0
                """);
            WriteNpc(node, "QaStopCall", "[@Main]\n#ACT\nLOCALMESSAGE \"QA-STOP:别的脚本\" System\n");
            WriteNpc(node, Settings.DefaultNPCFilename, """
                [@ClickNPC]
                #IF
                EQUAL <$STR(U71)> 1
                #ACT
                MOV U71 0
                GOTO @TrigNext
                LOCALMESSAGE "QA-TRIG" System
                MOV C1 5
                CALC C1 / 0

                [@TrigNext]
                #ACT
                LOCALMESSAGE "QA-STOP:触发后的页" System
                """);
        });
        using var bot = await Join(1, Lab.FirstPort, true, token, multiItemBox: true);
        uint npc = await OpenGuide(bot, token);
        var wrong = new List<string>();
        string gold = (await Ended()).Gold;
        foreach (var item in cases)
        {
            await Click(item.Page);
            if (item.Act.Contains("DELAY", StringComparison.Ordinal)) await Task.Delay(1800, token);
            else await Task.Delay(250, token);
            var end = await Ended();
            if (end.Seen != item.Seen) wrong.Add($"{item.Page} 点完出现「{end.Seen}」，应当是「{item.Seen}」");
            if (item.Page is "Mixed" or "Quest") gold = (uint.Parse(gold) - 10).ToString();
            if (end.Gold != gold) { wrong.Add($"{item.Page} 点完金币 {end.Gold}，应当是 {gold}"); gold = end.Gold; }
        }

        await Click("Arm");
        await bot.Call(npc, token);
        await bot.Expect<S.Chat>(token, chat => chat.Message == "QA-TRIG");
        await Task.Delay(300, token);
        if ((await Ended()).Seen != "") wrong.Add("触发页出错以后，排好的页还是跑了");

        await Click("Box");
        await bot.Expect<S.ItemBoxSlots>(token, packet => packet.Mode == 1);
        ulong potion = bot.Bag.Values.First().UniqueID;
        await Task.Delay(200, token);
        await bot.Send(new C.ItemBoxSlotPut { Slot = 0, UniqueID = potion }, token);
        await bot.Expect<S.Chat>(token, chat => chat.Message == "QA-BOX");
        await Task.Delay(300, token);
        if ((await Ended()).Seen != "") wrong.Add("物品框页出错以后，排好的页还是跑了");

        using var mate = await Join(2, Lab.FirstPort, true, token);
        foreach (Bot one in new[] { bot, mate }) await one.Send(new C.SwitchGroup { AllowGroup = true }, token);
        await mate.Expect<S.SwitchGroup>(token, reply => reply.AllowGroup);
        await bot.Send(new C.AddMember { Name = mate.Name }, token);
        await mate.Expect<S.GroupInvite>(token, invite => invite.Name == bot.Name);
        await mate.Send(new C.GroupInvite { AcceptInvite = true }, token);
        await bot.Expect<S.AddMember>(token, member => member.Name == mate.Name);
        await Click("Team");
        await Task.Delay(500, token);
        await mate.Ping(token);
        if ((await Ended()).Seen != "" || mate.HasBuffered<S.Chat>(chat => chat.Message.StartsWith("QA-STOP:", StringComparison.Ordinal))) wrong.Add("排给全队的页还是跑了");
        await Click("TeamPaid");
        await mate.Expect<S.Chat>(token, chat => chat.Message == "QA-STOP:排好的页");
        if ((await Ended()).Seen != "排好的页") wrong.Add("排给全队的页没有跑");

        Check.That(wrong.Count == 0, string.Join("；", wrong));
        return $"{cases.Length} 种写法、触发页和物品框页逐个点过，停下以后该跑的跑，不该跑的不跑，金币对得上";

        async Task Click(string key)
        {
            await bot.Call(npc, token);
            await bot.Expect<S.NPCResponse>(token, response => response.Page.Any(row => row.Contains("首页内容", StringComparison.Ordinal)));
            await bot.Select(npc, "@" + key, token);
        }

        async Task<(string Seen, string Gold)> Ended()
        {
            await Click("End");
            var seen = new List<string>();
            while (true)
            {
                string text = (await bot.Expect<S.Chat>(token, chat => chat.Message.StartsWith("QA-STOP:", StringComparison.Ordinal) ||
                    chat.Message.StartsWith("QA-END:", StringComparison.Ordinal))).Message;
                if (text.StartsWith("QA-END:", StringComparison.Ordinal)) return (string.Join(",", seen), text[7..]);
                seen.Add(text[8..]);
            }
        }
    }
}
