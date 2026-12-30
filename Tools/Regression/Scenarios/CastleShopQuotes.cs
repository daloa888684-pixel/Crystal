using Client.MirScenes;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal abstract class CastleQuoteProfile(string name, uint daily) : FixtureProfile
{
    public override string Name => name;
    public override void Config()
    {
        File.WriteAllText("Configs/CastleFinance.ini", $"[Gold]\nDailyTaxLimit={daily}\n");
        if (Name == "quote-town")
            File.AppendAllText("Configs/Setup.ini", "\n[Optional]\nNormalRepairLosesDurability=False\n");
    }

    public override void World(Envir world)
    {
        var sword = world.GetItemInfo(Fixture.Sword);
        bool example = Name is "quote-zero" or "quote-town";
        sword.Price = example ? 10000u : 300u;
        if (example) sword.Durability = 5000;
        var role = Role(world, 1, false, 10, sword, sword);
        if (example) role.AccountInfo.Gold = 20000;
        role.Inventory[0].CurrentDura = role.Inventory[1].CurrentDura = example ? (ushort)247 : (ushort)1000;
        var potion = world.GetItemInfo(Fixture.Potion);
        potion.Price = 40;
        potion.StackSize = 10;
        var npc = world.NPCInfoList.Single(n => n.FileName == "RegressionGuide");
        if (Name == "quote-town")
        {
            npc.Rate = 110; // 普通商店自己加价
            return;
        }
        npc.Conquest = 1;
        world.ConquestInfoList.Add(new ConquestInfo { Index = 1, Name = "验收城堡", MapIndex = npc.MapIndex,
            PalaceIndex = npc.MapIndex, FullMap = true, Type = ConquestType.Request });
        Directory.CreateDirectory(Settings.ConquestsPath);
        using var writer = new BinaryWriter(File.Create(Path.Combine(Settings.ConquestsPath, "1.mcd")));
        new ConquestGuildInfo { Owner = 1, NPCRate = (byte)(Name == "quote-zero" ? 0 : 10), AttackerID = -1 }.Save(writer);
    }

    public override void Scripts() => GuideScript("""
        [@Main]
        #SAY
        <商店/@BuySell> <普通修理/@Repair> <特修/@SRepair>

        [@BuySell]
        #SAY
        验收商店

        [@Repair]
        #SAY
        验收普修

        [@SRepair]
        #SAY
        验收特修

        [Trade]
        RegressionPotion 1
        RegressionPotion 5
        RegressionPotion 10
        """);
}

internal sealed class QuoteUnlimited() : CastleQuoteProfile("quote-unlimited", 0);
internal sealed class QuoteLimited() : CastleQuoteProfile("quote-limited", 5);
internal sealed class QuoteNoTax() : CastleQuoteProfile("quote-zero", 5);
internal sealed class QuoteTown() : CastleQuoteProfile("quote-town", 5);

internal static partial class Scenarios
{
    [Scenario(1576, "城堡商店、普通修理和特修的报价与实扣")]
    public static async Task<string> CastleShopQuotes(string root, string evidence, CancellationToken token)
    {
        var issues = new List<string>();
        var rows = new List<string>();
        await Run("quote-unlimited", "商店");
        await Run("quote-limited", "商店");
        await Run("quote-limited", "普修");
        await Run("quote-limited", "特修");
        await Run("quote-zero", "商店");
        await Run("quote-town", "商店");
        File.WriteAllLines(Path.Combine(evidence, "报价核对.txt"), rows);
        Check.That(issues.Count == 0, string.Join("；", issues.Distinct()));
        return "逐笔核对不限额、只余一金币、满额、零税和普通店的报价、实扣与城库记录";

        async Task Run(string profile, string second)
        {
            bool capped = profile == "quote-limited";
            uint income = 0;
            await using var lab = new Lab(root, Path.Combine(evidence, profile + second));
            await lab.Start(Lab.FirstPort, token, profile);
            using var player = await Join(1, Lab.FirstPort, false, token);
            var swords = new Queue<UserItem>(player.Bag.Values.Where(i => i.ItemIndex == Fixture.Sword));
            foreach (var kind in new[] { "商店", second, "商店", "普修", "特修" }.Where((k, i) => i < 3 || k != second))
            {
                bool full = capped && income == 5;
                float rate = full || profile == "quote-zero" ? 1F : 1.1F;
                uint before = player.Gold;
                var page = kind switch { "商店" => "@BuySell", "普修" => "@Repair", _ => "@SRepair" };
                await player.Select(await OpenGuide(player, token), page, token);
                var reply = await player.Expect<S.NPCResponse>(token, r => r.Page.Contains("验收" + kind));
                var expected = new List<string> { "验收" + kind };
                if (capped) expected.Add("税满时会少扣");
                if (!reply.Page.SequenceEqual(expected)) issues.Add(profile + kind + "提示不符");
                uint basis, quote, target;
                if (kind == "商店")
                {
                    var goods = await player.Expect<S.NPCGoods>(token);
                    var potions = goods.List.Where(i => i.ItemIndex == Fixture.Potion).OrderBy(i => i.Count).ToArray();
                    foreach (var item in potions) item.Info = player.Items[Fixture.Potion];
                    var labels = potions.Select(i => (uint)(i.Price() * goods.Rate)).ToArray();
                    if (!labels.SequenceEqual(rate == 1F ? new uint[] { 40, 200, 400 } : new uint[] { 44, 220, 440 }))
                        issues.Add(profile + "商店报价 " + string.Join("/", labels));
                    basis = 40;
                    quote = labels[0];
                    target = (uint)(basis * rate);
                    await player.Send(new C.BuyItem { ItemIndex = potions[0].UniqueID, Count = 1, Type = PanelType.Buy }, token);
                }
                else
                {
                    var sword = swords.Dequeue();
                    sword.Info = player.Items[Fixture.Sword];
                    ushort oldMax = sword.MaxDura;
                    string preview = "";
                    if (kind == "普修")
                    {
                        var repair = await player.Expect<S.NPCRepair>(token);
                        Check.That(repair.LosesDurability == (profile != "quote-town"), profile + " 普修报价没有带实际开关");
                        preview = ClientRules.RepairPreview(PanelType.Repair, sword, repair.LosesDurability);
                        basis = sword.RepairPrice();
                        quote = ClientRules.ServicePrice(basis, repair.Rate);
                        target = ClientRules.ServicePrice(basis, rate);
                        await player.Send(new C.RepairItem { UniqueID = sword.UniqueID }, token);
                    }
                    else
                    {
                        var repair = await player.Expect<S.NPCSRepair>(token);
                        preview = ClientRules.RepairPreview(PanelType.SpecialRepair, sword, true);
                        basis = sword.SpecialRepairPrice(1F, repair.Multiplier);
                        quote = sword.SpecialRepairPrice(repair.Rate, repair.Multiplier);
                        target = sword.SpecialRepairPrice(rate, repair.Multiplier);
                        await player.Send(new C.SRepairItem { UniqueID = sword.UniqueID }, token);
                    }
                    var fixedItem = await player.Expect<S.ItemRepaired>(token, p => p.UniqueID == sword.UniqueID && p.CurrentDura == p.MaxDura);
                    int loss = oldMax - fixedItem.MaxDura;
                    int difference = oldMax / 1000 - fixedItem.MaxDura / 1000;
                    string expectedPreview = kind == "特修" ? "" : $"修后 {fixedItem.CurrentDura / 1000}/{fixedItem.MaxDura / 1000}，" +
                        (loss == 0 ? "上限不变" : difference == 0 ? "上限略降" : $"上限少 {difference}");
                    Check.That(preview == expectedPreview && (kind == "普修" || loss == 0), $"{profile} {kind} {preview} 与实际 {expectedPreview} 不一致");
                    if (kind == "普修" && profile == "quote-zero")
                        Check.That(quote == 2377 && preview == "修后 4/4，上限少 1", $"普修 {quote} {preview}");
                    if (kind == "普修" && profile == "quote-town")
                        Check.That(preview == "修后 5/5，上限不变", "关闭普修损耗后预览不符");
                    rows.Add($"{profile} {kind} 预览 {preview} 实际 {fixedItem.CurrentDura}/{fixedItem.MaxDura}");
                }
                uint paid = (await player.Expect<S.LoseGold>(token)).Gold;
                if (kind == "商店") await player.Expect<S.GainedItem>(token, p => p.Item.ItemIndex == Fixture.Potion);
                uint due = capped ? basis + Math.Min(5 - income, target - basis) : target;
                rows.Add($"{profile} {kind} 入账前 {income} 报价 {quote} 应扣 {due} 实扣 {paid}");
                if (quote != target) issues.Add($"{profile}{kind}报价 {quote} 应为 {target}");
                Check.That(paid == due && player.Gold == before - paid && basis > 0, rows[^1]);
                income += paid - basis;
            }
            await lab.Stop();
            if (profile == "quote-town") return;
            using var reader = new BinaryReader(File.OpenRead(Path.Combine(lab.NodeDirectory(Lab.FirstPort), "Conquests", "1.mcd")));
            var saved = new ConquestGuildInfo(reader);
            Check.That(saved.TodayIncome == income && saved.GoldStorage == income, "城库或当日入账和实扣不符");
        }
    }
}
