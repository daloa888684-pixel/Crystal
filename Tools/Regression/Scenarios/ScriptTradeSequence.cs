using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    private const string ExchangeCost = "TAKEGOLD 11\nTAKECREDIT 2\nTAKEITEM RegressionSword 1";
    private const string ExchangeValues = "MOV U71 1\nMOV U72 0\n";
    private const string ExchangeItem = "GIVE RegressionPotion <$STR(U71)>\n";

    [Scenario(1445, "脚本多项兑换逐笔核对收取与发放")]
    public static Task<string> ScriptTradeSequence(string root, string evidence, CancellationToken token) =>
        CheckExchange(root, evidence, token, "多项兑换",
        [
            ("Items", ExchangeValues + ExchangeItem + "GIVEITEM RegressionPotion %U72\n" + ExchangeCost, true, 1, 0),
            ("Option", ExchangeValues + ExchangeItem + "GIVEITEM RegressionPotion %U71 BIND=9\n" + ExchangeCost, true, 1, 0),
            ("Pet", ExchangeValues + ExchangeItem + "GIVEPET RegressionHen %U72\n" + ExchangeCost, true, 1, 0),
            ("PetFirst", ExchangeValues + "GIVEPET RegressionHen %U71\nGIVE RegressionPotion %U72\n" + ExchangeCost, true, 0, 1),
            ("Missing", ExchangeValues + ExchangeItem + "GIVEPET QaMissingHen %U71\n" + ExchangeCost, true, 1, 0),
            ("None", ExchangeValues + "GIVE RegressionPotion %U72\n" + ExchangeCost, false, 0, 0)
        ]);

    [Scenario(1446, "脚本兑换宝宝数量沿用发放上限")]
    public static Task<string> ScriptPetTradeLimit(string root, string evidence, CancellationToken token) =>
        CheckExchange(root, evidence, token, "宝宝数量",
        [
            ("More", ExchangeCost + "\nGIVEPET RegressionHen 6", true, 0, 5),
            ("Computed", "MOV U71 300\nGIVEPET RegressionHen <$STR(U71)>\n" + ExchangeCost, true, 0, 5),
            ("Zero", ExchangeCost + "\nGIVEPET RegressionHen 0", false, 0, 0),
            ("Minus", ExchangeCost + "\nGIVEPET RegressionHen -1", false, 0, 0),
            ("Text", ExchangeCost + "\nGIVEPET RegressionHen abc", false, 0, 0)
        ]);

    [Scenario(1447, "脚本兑换逐项核对物品参数")]
    public static Task<string> ScriptTradeOptions(string root, string evidence, CancellationToken token) =>
        CheckExchange(root, evidence, token, "物品参数",
        [
            ("Bind", ExchangeCost + "\nGIVE RegressionPotion 1 BIND=9", false, 0, 0),
            ("Expire", ExchangeCost + "\nGIVEITEM RegressionPotion EXPIRE=0", false, 0, 0),
            ("Stat", ExchangeCost + "\nGIVE RegressionPotion 1 BIND=1 MaxDC=32768", false, 0, 0),
            ("Shape", ExchangeCost + "\nGIVE RegressionPotion 1 MaxDC", false, 0, 0),
            ("Variable", ExchangeCost + "\nGIVE RegressionPotion 1 BIND=<$STR(U73)>", false, 0, 0),
            ("Good", ExchangeCost + "\nGIVEITEM RegressionPotion BIND=1 EXPIRE=20m MaxDC=2", true, 1, 0),
            ("Separate", "MOV U74 1\n" + ExchangeCost + "\nGIVE RegressionPotion 1 BIND=<$STR(U73)>", false, 0, 0),
            ("Amount", "MOV U71 1\n" + ExchangeCost + "\nGIVE RegressionPotion %U71 BIND=9", false, 0, 0),
            ("Updated", "MOV U73 1\n" + ExchangeCost + "\nGIVE RegressionPotion BIND=<$STR(U73)>", true, 1, 0)
        ]);

    private static async Task<string> CheckExchange(string root, string evidence, CancellationToken token, string name,
        (string Key, string Body, bool Charged, int Items, int Pets)[] cases)
    {
        string dir = Path.Combine(evidence, name);
        string script = "[@Main]\n#SAY\n首页内容\n<准备/@Seed>\n" +
            string.Join('\n', cases.Select(c => $"<选/@{c.Key}>")) +
            $"\n\n[@Seed]\n#ACT\nGIVECREDIT 60\nGIVE RegressionSword {cases.Length * 3}\nMOV U73 9\n" +
            string.Concat(cases.Select(c => $"\n[@{c.Key}]\n" +
                (c.Key == "PetFirst" ? "#IF\nLEVEL > 60000\n#ELSEACT\n" : "#ACT\n") + c.Body + "\n"));
        await using var lab = new Lab(root, dir);
        await StartWithScripts(lab, "main", token, node => WriteNpc(node, "RegressionGuide", script));
        using var bot = await Join(1, Lab.FirstPort, true, token);
        await Click("Seed");
        Check.That(bot.Gold == Fixture.StartingGold && bot.Credit == 60 && Ids(Fixture.Sword).Length == cases.Length * 3 + 1,
            "兑换初值不符");
        var errors = new List<string>();
        var rows = new List<string>();
        foreach (var step in cases)
        for (int run = 1; run <= 3; run++)
        {
            uint gold = bot.Gold, credit = bot.Credit;
            int pets = Pets();
            ulong[] paid = Ids(Fixture.Sword), items = Ids(Fixture.Potion);
            await Click(step.Key);
            ulong[] left = Ids(Fixture.Sword), got = Ids(Fixture.Potion);
            int cost = step.Charged ? 1 : 0;
            string row = $"{step.Key} {run} 金币 {gold}→{bot.Gold} 元宝 {credit}→{bot.Credit} 剑 {paid.Length}→{left.Length} " +
                         $"药 {items.Length}→{got.Length} 宝宝 {pets}→{Pets()}";
            rows.Add(row + $" 剑号 {string.Join(',', left)} 药号 {string.Join(',', got)}");
            if (gold - bot.Gold != 11 * cost || credit - bot.Credit != 2 * cost ||
                paid.Length - left.Length != cost || left.Except(paid).Any() ||
                got.Length - items.Length != step.Items || items.Except(got).Any() ||
                Pets() - pets != step.Pets || bot.Bag.Values.Any(i => i.Count != 1))
                errors.Add(row);
            bool stopped = bot.HasBuffered<S.Chat>(Stopped);
            if (stopped) await bot.Expect<S.Chat>(token, Stopped);
            if (stopped == step.Charged || bot.HasBuffered<S.Chat>(Stopped)) errors.Add($"{step.Key} {run} 收取提示不符");
        }

        File.WriteAllLines(Path.Combine(dir, "逐笔核对.txt"), rows);
        await lab.Stop();
        var account = ReadAccounts(lab).Single();
        var saved = account.Characters.Single().Items.OrderBy(i => i.UniqueID);
        if (account.Gold != bot.Gold || account.Credit != bot.Credit ||
            !saved.SequenceEqual(bot.Bag.Values.OrderBy(i => i.UniqueID).Select(i => new SavedItem(i.UniqueID, i.ItemIndex, i.Count))))
            errors.Add("保存的余额、物品编号或数量不符");
        var log = File.ReadAllLines(Path.Combine(dir, $"server-{Lab.FirstPort}-reopen.log"));
        string[] source = script.Split('\n');
        foreach (var step in cases)
        {
            // 多项兑换的最后一条发放应记录错误，前面成功的那条不能误报。
            string[] commands = step.Body.Split('\n');
            int lastGift = Array.FindLastIndex(commands, line => line.StartsWith("GIVE", StringComparison.Ordinal));
            int line = Array.IndexOf(source, $"[@{step.Key}]") + (step.Key == "PetFirst" ? 5 : 3) + lastGift;
            bool invalid = step.Key is not ("More" or "Computed" or "Good" or "Updated");
            var entries = log.Where(row => row.Contains("脚本报错｜") && row.Contains($"页面 [@{step.Key}]")).ToArray();
            string point = $"RegressionGuide.txt｜第 {line} 行｜{commands[lastGift].Split(' ')[0]}｜";
            if (entries.Length != (invalid ? 3 : 0) || entries.Any(row => !row.Contains(point)))
                errors.Add($"{step.Key} 原文件、行号或日志次数不符");
        }
        Check.That(errors.Count == 0, string.Join("；", errors));
        return $"{name} {rows.Count} 笔，金币、元宝、宝宝及物品编号和收取提示相符";

        static bool Stopped(S.Chat chat) => chat.Message.Contains("没有收你的东西") || chat.Message.Contains("后面的收取已停止");
        int Pets() => bot.Monsters.Values.Count(m => m.MasterObjectId == bot.ObjectId && !m.Dead);
        ulong[] Ids(int index) => bot.Bag.Values.Where(i => i.ItemIndex == index).Select(i => i.UniqueID).Order().ToArray();
        async Task Click(string key)
        {
            await bot.Select(await OpenGuide(bot, token), "@" + key, token);
            await bot.Ping(token);
        }
    }
}
