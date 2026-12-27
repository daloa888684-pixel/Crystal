using System.Text.Json;
using Server;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1011, "脚本里的数和按数量结算")]
    public static async Task<string> ScriptNumbers(string root, string evidence, CancellationToken token)
    {
        // 每页先算，再说一句话。算不出来的停在算的那一行，后面的话不会出现。
        (string Name, bool Goes, string Lines)[] cases =
        [
            ("IncTop", false, "MOV U71 9223372036854775807\nINC U71 1"),
            ("DecTop", false, "MOV U71 -9223372036854775807\nDEC U71 5"),
            ("Mul", false, "MUL U71 9223372036854775807 2"),
            ("Calc", false, "MOV C1 100000\nCALC C1 * 100000"),
            ("CalcBig", false, "MOV C1 3000000000\nCALC C1 + 1"),
            ("CalcOk", true, "MOV C1 40000\nCALC C1 * 50000"),
            ("CalcText", true, "MOV C1 甲\nCALC C1 + 乙"),
            ("DivZero", false, "MOV U71 0\nDIV U72 100 <$STR(U71)>"),
            ("FormulaZero", true, "MOV U71 0\nMOV U72 5\nFORMULATION 100/U71 U72\n#IF\nEQUAL U72 0\n#ACT"),
            ("FormulaBig", false, "FORMULATION 9223372036854775807*1 U72"),
            ("IncOk", true, "MOV U71 5\nINC U71 7"),
        ];
        (string Count, int Times)[] loops = [(" 0", 0), (" -3", 0), ("", 1), (" 3", 3)];
        var pages = cases.Select(x => $"[@{x.Name}]\n#ACT\n{x.Lines}\nLOCALMESSAGE \"QA-NUM:{x.Name}\" System\n").ToList();
        for (int i = 0; i < loops.Length; i++)
            pages.Add($"[@Loop{i}]\n#ACT\nMOV U71 0\nLOOPGOTO @Turn{loops[i].Count}\nLOCALMESSAGE \"QA-NUM:<$STR(U71)>\" System\n");
        pages.Add("[@Pk]\n#ACT\nSETPKPOINT -5\nLOCALMESSAGE \"QA-NUM:<$PKPOINT>\" System\nINCREASEPKPOINT -10\nLOCALMESSAGE \"QA-NUM:<$PKPOINT>\" System\nINCREASEPKPOINT 7\nLOCALMESSAGE \"QA-NUM:<$PKPOINT>\" System\nREDUCEPKPOINT 7\n");
        pages.Add("[@Stack]\n#ACT\nGIVEITEM RegressionPotion 10\nLOCALMESSAGE \"QA-NUM:STACK\" System\n");
        string links = string.Join("\n", pages.Select(page => $"<选/{page[1..page.IndexOf(']')]}>"));
        pages.Add("[@Turn]\n#ACT\nINC U71 1\n");

        await using (var lab = new Lab(root, Path.Combine(evidence, "算数")))
        {
            await StartWithScripts(lab, "et-queries", token, node =>
            {
                WriteNpc(node, "RegressionGuide", "[@Main]\n#SAY\n首页内容\n" + links + "\n\n" + string.Join("\n", pages));
                File.WriteAllText(Path.Combine(node, "Configs", "RecycleSystem.ini"), "[General]\nTypes=Potion\nSkipBound=False\nSkipShopItem=False\n[Grade_None]\nGoldRate=100\n[Grade_Common]\nGoldRate=100\n");
            });
            using var bot = await Join(1, Lab.FirstPort, true, token);
            uint npc = await OpenGuide(bot, token);
            foreach (var x in cases)
            {
                string said = await Say(x.Name);
                Check.That(x.Goes == (said == "QA-NUM:" + x.Name), $"{x.Name} 应当{(x.Goes ? "往下走" : "停住")}，实际「{said}」");
            }
            for (int i = 0; i < loops.Length; i++)
            {
                string said = await Say("Loop" + i);
                Check.That(said == "QA-NUM:" + loops[i].Times, $"LOOPGOTO 次数「{loops[i].Count}」应跑 {loops[i].Times} 次，实际「{said}」");
            }
            string points = await Say("Pk") + await Next() + await Next();
            Check.That(points == "QA-NUM:0QA-NUM:0QA-NUM:7", $"PK 点不对：{points}");

            await Say("Stack");
            await bot.Ping(token);
            uint gold = bot.Gold;
            int pieces = bot.Bag.Values.Where(item => item.ItemIndex == Fixture.Potion).Sum(item => item.Count);
            Check.That(pieces >= 10, $"药水只有 {pieces} 瓶");
            await bot.Send(new C.Recycle { Options = new RecycleOptions { GradeMask = 0x3F, TypeMask = 0x1FF }, Execute = true }, token);
            await bot.Expect<S.GainedGold>(token);
            await bot.Ping(token);
            Check.That(bot.Gold - gold == pieces * 2, $"{pieces} 瓶单价 2 的药水回收得了 {bot.Gold - gold} 金币");

            async Task<string> Say(string key)
            {
                await bot.Call(npc, token);
                await bot.Expect<S.NPCResponse>(token, response => response.Page.Count > 0);
                await bot.Select(npc, "@" + key, token);
                return await Next();
            }
            async Task<string> Next() => (await bot.Expect<S.Chat>(token, x => x.Message.StartsWith("QA-NUM:", StringComparison.Ordinal) ||
                x.Message.Contains("本段操作已停止", StringComparison.Ordinal) || x.Message.Contains("没有执行完", StringComparison.Ordinal))).Message;
        }

        await using (var lab = new Lab(root, Path.Combine(evidence, "门票")))
        {
            await StartWithScripts(lab, "et-routes", token, node =>
            {
                WriteNpc(node, "RegressionGuide", """
                    [@Main]
                    #SAY
                    首页内容
                    <出发/@Go>

                    [@Go]
                    #ACT
                    MOVE regression-route 10 10
                    HUMANHP = 0
                    """);
                WriteNpc(node, Settings.DefaultNPCFilename, """
                    [@RevivalBefore]
                    #ACT
                    TAKEGOLD 500
                    LOCALMESSAGE "QA-TICKET" System
                    """);
                string file = Path.Combine(node, "Configs", "MapParameters.json");
                File.WriteAllText(file, JsonSerializer.Serialize(new Dictionary<string, object>
                {
                    ["regression"] = new { Currency = "金币", CurrencyAmount = 600, SpendCurrency = true }
                }));
            });
            using var bot = await Join(1, Lab.FirstPort, true, token);
            Check.That(bot.Gold == Fixture.StartingGold, $"起始金币 {bot.Gold}");
            uint npc = await OpenGuide(bot, token);
            await bot.Select(npc, "@Go", token);
            await bot.Expect<S.MapChanged>(token, map => map.FileName == "regression-route");
            await bot.Expect<S.Death>(token);
            await bot.Send(new C.TownRevive(), token);
            await bot.Expect<S.Chat>(token, x => x.Message == "QA-TICKET");
            await bot.Ping(token);
            Check.That(bot.Gold == Fixture.StartingGold - 500 && !bot.HasBuffered<S.MapChanged>(_ => true),
                $"门票钱不够还是进了图，金币 {bot.Gold}");
        }
        return $"{cases.Length} 种算法、{loops.Length} 种循环次数、PK 点、整叠回收和复活门票都按写的数结算，算不出来的停在那一行";
    }
}
