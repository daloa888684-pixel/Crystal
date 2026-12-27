using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using S = ServerPackets;

namespace Regression;

/// <summary>卖东西的 NPC 归城堡管，税率 50%，金库里先放一些钱。</summary>
internal abstract class ClassicGomTaxProfile(string part, uint stored, uint limit) : FixtureProfile
{
    public override string Name => "classic-gom-" + part;

    public override void Config() => File.WriteAllText("Configs/CastleFinance.ini", $"[Gold]\nTreasuryLimit={limit}\nDailyTaxLimit=0\n");

    public override void World(Envir world)
    {
        int map = world.MapInfoList[0].Index;
        world.NPCInfoList.First(npc => npc.FileName == "RegressionGuide").Conquest = 1;
        world.ConquestInfoList.Add(new ConquestInfo { Index = 1, Name = "验收城堡", MapIndex = map, PalaceIndex = map, FullMap = true, Type = ConquestType.Request });
        Directory.CreateDirectory(Settings.ConquestsPath);
        using var writer = new BinaryWriter(File.Create(Path.Combine(Settings.ConquestsPath, "1.mcd")));
        new ConquestGuildInfo { Owner = 1, GoldStorage = stored, NPCRate = 50, AttackerID = -1 }.Save(writer);
    }

    public override void Scripts() => GuideScript(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ClassicGomTax.txt")));
}

internal sealed class ClassicGomTaxLimitProfile() : ClassicGomTaxProfile("TaxLimit", 1, 4);
internal sealed class ClassicGomTaxFullProfile() : ClassicGomTaxProfile("TaxFull", uint.MaxValue - 3, 0);
internal sealed class ClassicGomTaxFreeProfile() : ClassicGomTaxProfile("TaxFree", 1, 0);

internal static partial class Scenarios
{
    [Scenario(914, "老 GOM 身上特修的城堡税守金库上限")]
    public static async Task<string> ClassicGomRepairTax(string root, string evidence, CancellationToken token)
    {
        // 没设上限：每次全收。设了 4，已有 1：第一次只收 3，第二次不收。快到最大数了：也只收 3，不会从头数起。
        var (full, basis) = await Run("TaxFree", null);
        uint tax = full - basis;
        Check.That(tax > 3, $"税太少，测不出上限，原价 {basis}，付 {full}");
        await Run("TaxLimit", basis);
        await Run("TaxFull", basis);
        return $"原价 {basis}，带税 {full}；金库到上限后只付原价，金库停在上限；接近最大数时不会变成零头；存盘的数一样";

        async Task<(uint First, uint Basis)> Run(string part, uint? known)
        {
            uint stored = part == "TaxFull" ? uint.MaxValue - 3 : 1, first, second;
            await using var lab = new Lab(Path.Combine(root, part), Path.Combine(evidence, part));
            await lab.Start(Lab.FirstPort, token, "classic-gom-" + part);
            using (var bot = await Join(1, Lab.FirstPort, true, token))
            {
                await bot.Until(() => bot.Bag.Values.Any(item => item.ItemIndex == Fixture.Sword), token);
                await ClassicGomPage(bot, "@Wear", token, "穿了");
                first = await Repair(bot);
                second = await Repair(bot);
            }
            await lab.Stop();
            using var reader = new BinaryReader(File.OpenRead(Path.Combine(lab.NodeDirectory(Lab.FirstPort), "Conquests", "1.mcd")));
            var saved = new ConquestGuildInfo(reader);
            if (known is not { } plain)
            {
                Check.That(first == second && first > 0, $"没设上限，两次价钱不一样 {first} {second}");
                uint taken = (saved.GoldStorage - stored) / 2;
                Check.That(taken > 0 && saved.TodayIncome == taken * 2, $"金库多了 {saved.GoldStorage - stored}，今天入账 {saved.TodayIncome}");
                return (first, first - taken);
            }
            Check.That(first == plain + 3 && second == plain, $"{part}：原价 {plain}，第一次付 {first}，第二次付 {second}");
            Check.That(saved.GoldStorage == stored + 3 && saved.TodayIncome == 3, $"{part}：金库 {saved.GoldStorage}，今天入账 {saved.TodayIncome}");
            return (first, plain);
        }

        async Task<uint> Repair(Bot bot)
        {
            await ClassicGomPage(bot, "@Break", token, "坏了");
            await ClassicGomPage(bot, "@Repair", token, "修好");
            return (await bot.Expect<S.LoseGold>(token)).Gold;
        }
    }
}
