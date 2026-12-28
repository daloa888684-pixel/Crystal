using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1565, "配方金币、工具和材料与文件一致")]
    public static async Task<string> RecipeFields(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "字段"));
        await StartWithScripts(lab, "early-features", token, node =>
        {
            string folder = Path.Combine(node, "Envir", "Recipe");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "RegressionSword.txt"),
                "[Recipe]\n\tAmount\t2\nChance\t  85\nGold\t\t700\n[Tools]\n\tQaEarlyHat\n" +
                "[Ingredients]\n; 说明\n\t# 备注\n// 说明\nQaEarlyStone\t\t 4\t21 ; 材料\n");
        });
        using var bot = await Join(1, Lab.FirstPort, true, token);
        var info = (await bot.Expect<S.NewRecipeInfo>(token)).Info;
        Check.That(info.Gold == 700 && info.Chance == 85 && info.Item.Count == 2 &&
            info.Tools.Count == 1 && info.Tools[0].ItemIndex == 40 && info.Ingredients.Count == 1 &&
            info.Ingredients[0].ItemIndex == 42 && info.Ingredients[0].Count == 4 && info.Ingredients[0].CurrentDura == 21,
            $"金币 {info.Gold}，成功率 {info.Chance}，数量 {info.Item.Count}，工具 {info.Tools.Count}，材料 {info.Ingredients.Count}");
        return "成品数量、成功率、金币、工具、材料数量和持久都与文件一致";
    }

    [Scenario(1566, "配方逐份核对材料并记录原行")]
    public static async Task<string> RecipeMaterials(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "核对材料"));
        await StartWithScripts(lab, "early-features", token, node =>
        {
            string folder = Path.Combine(node, "Envir", "Recipe");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "QaEarlyMedal.txt"), "[Recipe]\nGold\t-5\n[Ingredients]\nQaEarlyStone 2\n");
            File.WriteAllText(Path.Combine(folder, "QaEarlyHat.txt"),
                "[Recipe]\nGold 800\n[Ingredients]\nQaEarlyStone 2\n\n缺失的材料 5\n");
            File.WriteAllText(Path.Combine(folder, "RegressionSword.txt"), "[Recipe]\nGold 300\n[Ingredients]\nQaEarlyStone 3\n");
        });
        using var bot = await Join(1, Lab.FirstPort, true, token);
        var info = (await bot.Expect<S.NewRecipeInfo>(token)).Info;
        await bot.Ping(token);
        bool onlyValid = info.Item.ItemIndex == Fixture.Sword && info.Gold == 300 && info.Ingredients.Single().Count == 3 &&
            !bot.HasBuffered<S.NewRecipeInfo>(_ => true);
        await lab.Stop();
        string log = string.Join('\n', Directory.GetFiles(evidence, "*.log", SearchOption.AllDirectories).Select(File.ReadAllText));
        bool recorded = log.Contains("配方 QaEarlyHat.txt 没有加载：第 6 行的材料「缺失的材料」在物品表里找不到", StringComparison.Ordinal) &&
            log.Contains("配方 QaEarlyMedal.txt 没有加载：第 2 行的金币「-5」", StringComparison.Ordinal);
        Check.That(onlyValid && recorded, $"只发完整配方 {onlyValid}，日志标明文件、行号和材料名 {recorded}");
        return "只发送材料和金额正确的配方，另外两份按原文件和行号写明材料名或金额";
    }

    [Scenario(1567, "逐份核对配方工具并记录原行")]
    public static async Task<string> RecipeTools(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "核对工具"));
        await StartWithScripts(lab, "early-features", token, node =>
        {
            string folder = Path.Combine(node, "Envir", "Recipe");
            Directory.CreateDirectory(folder);
            const string materials = "[Ingredients]\nQaEarlyStone 2\n";
            File.WriteAllText(Path.Combine(folder, "QaEarlyHat.txt"),
                materials + "[Tools]\n\t缺失的锤子 ; 备注\n");
            File.WriteAllText(Path.Combine(folder, "QaEarlyMedal.txt"),
                materials + "[Tools]\nQaEarlyHat\n\n; 另一件工具\n\t缺失的钳子\n");
            File.WriteAllText(Path.Combine(folder, "RegressionSword.txt"),
                materials + "[Tools]\nQaEarlyHat\n");
        });

        using var bot = await Join(1, Lab.FirstPort, true, token);
        var info = (await bot.Expect<S.NewRecipeInfo>(token)).Info;
        await bot.Ping(token);
        bool onlyValid = info.Item.ItemIndex == Fixture.Sword && info.Tools.Single().ItemIndex == 40 &&
            info.Ingredients.Single().Count == 2 && !bot.HasBuffered<S.NewRecipeInfo>(_ => true);
        await lab.Stop();
        string log = string.Join('\n', Directory.GetFiles(evidence, "*.log", SearchOption.AllDirectories).Select(File.ReadAllText));
        bool recorded = log.Contains("配方 QaEarlyHat.txt 没有加载：第 4 行的工具「缺失的锤子」在物品表里找不到", StringComparison.Ordinal) &&
            log.Contains("配方 QaEarlyMedal.txt 没有加载：第 7 行的工具「缺失的钳子」在物品表里找不到", StringComparison.Ordinal);
        Check.That(onlyValid && recorded, $"只发完整配方 {onlyValid}，日志标明文件、行号和工具名 {recorded}");
        return "只有工具齐全的配方发给玩家，另两份分别标明原文件、行号和工具名";
    }

    [Scenario(1564, "写坏的配方不影响开服和进游戏")]
    public static async Task<string> RecipeFiles(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "配方"));
        const string materials = "\n[Ingredients]\nRegressionPotion 2\n";
        var broken = new (string File, string Text, string Reason)[]
        {
            ("NewRecipe", "[Recipe]\n\n[Tools]\n\n[Ingredients]\n", "物品表里没有「NewRecipe」"),
            ("RegressionPotion", "[Recipe]\nChance abc\n" + materials, "第 2 行的成功率「abc」"),
            ("QaEarlyHat", "[Recipe]\nAmount 0\n" + materials, "第 2 行的成品数量「0」"),
            ("QaEarlyMedal", "[Recipe]\nChance 50\nGold -5\n" + materials, "第 3 行的金币「-5」"),
            ("QaEarlyStone", "[Recipe]\nChance 50\n[Ingredients]\nRegressionPotion x\n", "第 4 行的材料数量「x」"),
        };
        await StartWithScripts(lab, "early-features", token, node =>
        {
            string folder = Path.Combine(node, "Envir", "Recipe");
            Directory.CreateDirectory(folder);
            foreach (var (file, text, _) in broken) File.WriteAllText(Path.Combine(folder, file + ".txt"), text);
            File.WriteAllText(Path.Combine(folder, "RegressionSword.txt"),
                "[Recipe]\nAmount 1\nChance 60\nGold 500\n   \n[\n[Tools]\n \n[Ingredients]\nRegressionPotion 1 ; 备注\n");
        });
        using var bot = await Join(1, Lab.FirstPort, true, token);
        var sent = await bot.Expect<S.NewRecipeInfo>(token);
        Check.That(sent.Info.Gold == 500 && sent.Info.Chance == 60 && sent.Info.Ingredients.Single().Count == 1, $"好的那份配方读错了：金币 {sent.Info.Gold} 成功率 {sent.Info.Chance} 材料 {string.Join("、", sent.Info.Ingredients.Select(item => item.Count))}");
        await bot.Ping(token);
        Check.That(!bot.HasBuffered<S.NewRecipeInfo>(_ => true), "写坏的配方也发给玩家了");

        await lab.Stop();
        string log = string.Join('\n', Directory.GetFiles(evidence, "*.log", SearchOption.AllDirectories).Select(File.ReadAllText));
        foreach (var (file, _, reason) in broken)
            Check.That(log.Contains($"配方 {file}.txt 没有加载：{reason}", StringComparison.Ordinal), $"日志里没有写 {file} 哪里不对");
        return $"{broken.Length} 份写坏的配方都跳过并写明原因，好的那份照常加载，角色能进游戏";
    }
}
