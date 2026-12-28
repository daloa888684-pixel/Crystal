using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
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
