using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1007, "价钱为 0 时照常往下走")]
    public static async Task<string> NpcFreePrice(string root, string evidence, CancellationToken token)
    {
        string[] costs =
        [
            "TAKEGOLD", "TAKECREDIT", "TAKEPEARLS", "TAKEGUILDGOLD", "TAKEITEM RegressionSword", "TAKE RegressionSword",
            "TAKEITEM RegressionSw*", "TAKESTORAGEITEM RegressionSword", "CHANGEEXP -", "TAKECURRENCY CREDITPOINT",
            "CREDITPOINT -", "GAMEPOINT -", "GAMEGIRD -", "GAMEDIAMOND -", "GAMEGLORY -", "GAMETOKEN -",
        ];
        var pages = new List<string>();
        void Add(string key, string cost) => pages.Add($"[@{key}]\n#ACT\nMOV U71 0\n{cost}\nLOCALMESSAGE \"QA-FREE:{key}\" System\n");
        for (int i = 0; i < costs.Length; i++)
        {
            Add("Free" + i, costs[i] + " 0");
            Add("Text" + i, costs[i] + " <$STR(U71)>");
            Add("Minus" + i, costs[i] + " -1");
            Add("Word" + i, costs[i] + " abc");
        }
        Add("Unknown", "TAKEITEM NoSuchThing 0");
        string links = string.Join("\n", pages.Select(page => $"<选/{page[1..page.IndexOf(']')]}>"));

        await using var lab = new Lab(root, Path.Combine(evidence, "免费"));
        await StartWithScripts(lab, "main", token, node =>
            WriteNpc(node, "RegressionGuide", "[@Main]\n#SAY\n首页内容\n" + links + "\n\n" + string.Join("\n", pages)));
        using var bot = await Join(1, Lab.FirstPort, true, token);
        uint npc = await OpenGuide(bot, token), gold = bot.Gold, credit = bot.Credit;
        for (int i = 0; i < costs.Length; i++)
        {
            Check.That(await Goes("Free" + i), $"{costs[i]} 0 停住了");
            Check.That(await Goes("Text" + i), $"{costs[i]} 变量 0 停住了");
            Check.That(!await Goes("Minus" + i), $"{costs[i]} 负数没有拦");
            Check.That(!await Goes("Word" + i), $"{costs[i]} 写错的数没有拦");
        }
        Check.That(!await Goes("Unknown"), "没有这样的物品，应当拦住");
        await bot.Ping(token);
        Check.That(bot.Gold == gold && bot.Credit == credit, "金币或元宝变了");
        return $"{costs.Length} 种扣法，数量写 0 或变量为 0 都照常往下走，负数、写错的数和不存在的物品照旧拦住，钱没变";

        async Task<bool> Goes(string key)
        {
            await bot.Call(npc, token);
            await bot.Expect<S.NPCResponse>(token, response => response.Page.Count > 0);
            await bot.Select(npc, "@" + key, token);
            var chat = await bot.Expect<S.Chat>(token, x => x.Message == "QA-FREE:" + key || x.Message.Contains("收取失败", StringComparison.Ordinal));
            return !chat.Message.Contains("收取失败", StringComparison.Ordinal);
        }
    }
}
