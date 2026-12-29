using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1426, "脚本兑换按实际数量核对收发")]
    public static async Task<string> ScriptTradeAmounts(string root, string evidence, CancellationToken token)
    {
        const string charge = "TAKEGOLD 11\nTAKECREDIT 2\nTAKEITEM RegressionSword 1";
        const string tip = "要给你的东西现在给不出来，没有收你的东西";
        (string Key, string Gift)[] rejected =
        [
            ("Var", "GIVE RegressionPotion <$STR(U71)>"),
            ("Short", "GIVEITEM RegressionPotion %U71"),
            ("Text", "GIVEITEM RegressionPotion abc"),
            ("Else", "GIVE RegressionPotion 65536"),
            ("Limit", "GIVEITEM RegressionPotion 501"),
            ("Pet", "GIVEPET RegressionHen <$STR(U71)>"),
            ("PetMinus", "GIVEPET RegressionHen -1"),
            ("Literal", "GIVEITEM RegressionPotion 0"),
            ("Minus", "GIVE RegressionPotion -1"),
            ("Unrelated", "MOV U72 3\nGIVE RegressionPotion <$STR(U71)>"),
            ("After", "GIVE RegressionPotion %U71\nMOV U71 0"),
            ("VariableName", "GIVEITEM <$STR(T72)> 0"),
            ("PetText", "GIVEPET RegressionHen abc"),
        ];
        var actions = new Dictionary<string, string>
        {
            ["Seed"] = "GIVECREDIT 40\nGIVE RegressionSword 14\nMOV U71 0\nMOV T72 RegressionPotion",
            ["Now"] = "TAKEGOLD 1\nMOV U71 2\nGIVEITEM RegressionPotion <$STR(U71)>",
            ["Value"] = "TAKEGOLD 1\nGIVE RegressionPotion %U71",
            ["PetValue"] = "TAKEGOLD 1\nGIVEPET RegressionHen <$STR(U71)>",
            ["Late"] = "TAKEGOLD 1\nMOV U71 0\nGIVE RegressionPotion <$STR(U71)>\n" + charge,
            ["PetLate"] = "MOV U71 0\nGIVEPET RegressionHen %U71\n" + charge,
            ["Several"] = "GIVEITEM RegressionPotion 0\nTAKEGOLD 1\nGIVE RegressionPotion 1",
            ["One"] = "TAKEGOLD 1\nGIVE RegressionPotion\nGIVEITEM RegressionPotion BIND=1",
            ["Other"] = "TAKEGOLD 3\nGIVEITEM RegressionPotion 0\nGIVEGOLD 2\nSET [187] 1",
            ["PetOne"] = "TAKEGOLD 1\nGIVEPET RegressionHen"
        };
        foreach (var test in rejected) actions.Add(test.Key, charge + "\n" + test.Gift);
        string script = "[@Main]\n#SAY\n首页内容\n" + string.Join('\n', actions.Keys.Select(k => $"<选/@{k}>")) +
            string.Concat(actions.Select(kv => $"\n\n[@{kv.Key}]\n" +
                (kv.Key == "Else" ? "#IF\nLEVEL > 60000\n#ELSEACT\n" : "#ACT\n") + kv.Value)) + "\n";

        string dir = Path.Combine(evidence, "兑换");
        await using var lab = new Lab(root, dir);
        await StartWithScripts(lab, "main", token, node => WriteNpc(node, "RegressionGuide", script));
        using var bot = await Join(1, Lab.FirstPort, true, token);
        var errors = new List<string>();
        await Click("Seed");
        var original = Bag();
        Check.That(bot.Gold == Fixture.StartingGold && bot.Credit == 40 && Count(Fixture.Sword) == 15, "兑换初值不对");
        foreach (var test in rejected)
        {
            var before = Bag();
            uint gold = bot.Gold, credit = bot.Credit;
            await Click(test.Key);
            if (!before.SequenceEqual(Bag()) || gold != bot.Gold || credit != bot.Credit || Pets() != 0)
                errors.Add($"{test.Key} 金币 {gold}→{bot.Gold}，元宝 {credit}→{bot.Credit}，背包 {before.Length}→{bot.Bag.Count}，宝宝 {Pets()}");
            if (bot.HasBuffered<S.Chat>(NoCharge)) await bot.Expect<S.Chat>(token, NoCharge);
            else errors.Add($"{test.Key} 没提示不收");
            if (bot.HasBuffered<S.Chat>(NoCharge)) errors.Add($"{test.Key} 重复提示");
        }
        if (!original.SequenceEqual(Bag())) errors.Add("原有物品编号或件数变了");
        await Verify("Now", 1, 2);
        await Verify("Value", 1, 2);
        await Verify("PetValue", 1, 0);
        if (Pets() != 2) errors.Add("按变量给的宝宝数量不对");
        await Verify("Late", 1, 0);
        await Verify("PetLate", 0, 0);
        await Verify("Several", 1, 1);
        await Verify("One", 1, 2);
        await Verify("Other", 1, 0);
        await Verify("PetOne", 1, 0);
        if (Pets() != 3) errors.Add($"共应有三只宝宝，实有 {Pets()} 只");

        await lab.Stop();
        var account = ReadAccounts(lab).Single(a => a.Characters.Any(c => c.Name == bot.Name));
        var saved = account.Characters.Single(c => c.Name == bot.Name).Items.OrderBy(i => i.UniqueID).ToArray();
        if (account.Gold != Fixture.StartingGold - 8 || account.Credit != 40 || !saved.SequenceEqual(Bag()) ||
            saved.Sum(i => i.Count) != original.Sum(i => i.Count) + 7) errors.Add("服务端保存的余额、编号或件数不符");
        string[] log = File.ReadAllLines(Path.Combine(dir, $"server-{Lab.FirstPort}-reopen.log"));
        string[] rows = script.Split('\n');
        foreach (string key in rejected.Select(x => x.Key).Append("Late").Append("PetLate"))
        {
            int pos = Array.FindIndex(rows, Array.IndexOf(rows, $"[@{key}]"), line => line.StartsWith("GIVE", StringComparison.Ordinal));
            string location = $"RegressionGuide.txt｜第 {pos + 1} 行｜{rows[pos].Split(' ')[0]}｜";
            if (log.Count(line => line.Contains(location) && (line.Contains("数量") || line.Contains("格"))) != 1)
                errors.Add($"{key} 日志缺少原文件、行号、原因或重复");
        }
        Check.That(errors.Count == 0, string.Join("；", errors));
        return "物品和宝宝兑换逐笔核对通过，金币、元宝、背包编号与落盘一致，提示和原脚本行号正确";

        static bool NoCharge(S.Chat chat) => chat.Message.Contains(tip, StringComparison.Ordinal);
        int Pets() => bot.Monsters.Values.Count(m => m.MasterObjectId == bot.ObjectId && !m.Dead);
        int Count(int index) => bot.Bag.Values.Where(i => i.ItemIndex == index).Sum(i => i.Count);
        SavedItem[] Bag() => bot.Bag.Values.OrderBy(i => i.UniqueID).Select(i => new SavedItem(i.UniqueID, i.ItemIndex, i.Count)).ToArray();

        async Task Click(string key)
        {
            await bot.Select(await OpenGuide(bot, token), "@" + key, token);
            await bot.Ping(token);
        }

        async Task Verify(string key, uint cost, int amount)
        {
            uint gold = bot.Gold, credit = bot.Credit;
            int swords = Count(Fixture.Sword), potions = Count(Fixture.Potion);
            await Click(key);
            if (bot.Gold != gold - cost || bot.Credit != credit || Count(Fixture.Sword) != swords ||
                Count(Fixture.Potion) != potions + amount || bot.HasBuffered<S.Chat>(NoCharge))
                errors.Add($"{key} 收发或提示不符，金币 {gold}→{bot.Gold}，元宝 {credit}→{bot.Credit}，药水 {potions}→{Count(Fixture.Potion)}");
        }
    }
}
