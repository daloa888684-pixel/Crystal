using C = ClientPackets;
using S = ServerPackets;
using Server.MirEnvir;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(249, "城堡运行概况、独立资金上限、税率和提取")]
    public static async Task<string> CastleRuntimePage(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "M2城堡运行"));
        await lab.Start(port, token, "castle-overview");
        using (var a = await Join(1, port, true, token))
        using (var b = await Join(2, port, true, token))
        {
            await a.Chat("@CREATEGUILD QaFort", token);
            await a.Expect<S.GuildStatus>(token, p => p.GuildName == "QaFort");
            await Reply(a, "@Test", "OWNER");
            await Reply(a, "@Apply", "OPEN");
            await Reply(b, "@Test", "OUT");
            await Reply(b, "@Apply", "BLOCK");
            await Reply(b, "@Rate", "RATE");
            await Select(b, "@Withdraw");
            await Reply(a, "@Cash", "C:0:1:50%:0");
            await Reply(a, "@Rate", "RATE");
            await Reply(a, "@Invalid", "MISSING");
            await Reply(b, "@Cash", "C:0:1:100%:0");
            await Select(b, "@BUYSELL");
            var shop = await b.Expect<S.NPCGoods>(token);
            ulong product = shop.List.Single(item => item.ItemIndex == Fixture.Potion).UniqueID;
            foreach (uint cost in new uint[] { 3, 2 })
            {
                await b.Send(new C.BuyItem { ItemIndex = product, Count = 1, Type = PanelType.Buy }, token);
                var paid = await b.Expect<S.LoseGold>(token);
                Check.That(paid.Gold == cost, $"应扣 {cost} 实扣 {paid.Gold}");
                await b.Expect<S.GainedItem>(token, x => x.Item.ItemIndex == Fixture.Potion);
            }
            Check.That(b.Gold == Fixture.StartingGold - 5, "资金上限外税额实扣");
            await lab.RequestConfiguration(port, "castle-overview-save", "QA-CASTLE-VIEW-CHECKED", token);
            await Reply(a, "@Cash", "C:7:2:100%:0");
            await Reply(a, "@Guild", "NOTYET");
            await Select(a, "@Withdraw");
            await a.Expect<S.GuildStorageGoldChange>(token, p => p.Type == 3 && p.Amount == 2);
            await Select(a, "@Withdraw");
            await Reply(a, "@Guild", "PAID");
            await Reply(b, "@Cash", "C:7:0:100%:0");
            await Reply(b, "@None", "NONE");
            await Reply(a, "@WrongGold", "BADGOLD");
            await Reply(a, "@WrongId", "BADID");
            await Reply(a, "@WrongCheck", "BADCHECK");
            await Reply(a, "@WrongRate", "BADRATE");
        }
        await lab.Stop();
        var source = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory,"Fixtures","CastleOverview.txt"));
        var logs = File.ReadAllLines(Path.Combine(evidence, "M2城堡运行", $"server-{port}.log"));
        void ErrorAt(string file, int row, string why)
        {
            var messages = logs.Where(l => l.Contains($"{file}｜第 {row} 行｜")).ToList();
            Check.That(row > 0 && messages.Count == 1 && messages[0].Contains(why), $"{file} 第 {row} 行未单次报错 {why}，实报 {messages.Count} 条");
        }
        void Script(string command, string why) =>
            ErrorAt("RegressionGuide.txt", Array.IndexOf(source,command)+1, why);
        Script("CHECKCONQUEST 99999","找不到");
        Script("SETCONQUESTRATE 1 256","税率");
        Script("NOT CHECKGUILDGOLD = -1","行会金币");
        Script("NOT CONQUESTAVAILABLE -1","城堡编号");
        Script("NOT CONQUESTOWNER","参数数量");
        Script("SETCONQUESTRATE 1","参数数量");
        ErrorAt("CastleFinance.ini",5,"越界");
        ErrorAt("CastleLevels.ini",7,"城堡等级");
        Check.That(!logs.Any(l=>l.Contains($"RegressionGuide.txt｜第 {Array.IndexOf(source,"CHECKGUILDGOLD >= 0")+1} 行｜")), "无行会误报为脚本错误");
        await lab.Start(port, token, "resume-node");
        using var owner = await Join(1, port, false, token);
        using var buyer = await Join(2, port, false, token);
        await Reply(owner, "@Guild", "PAID");
        await Reply(buyer, "@Cash", "C:7:0:100%:0");
        await lab.RequestConfiguration(port, "castle-overview-reopen", "QA-CASTLE-VIEW-CHECKED", token);
        await Reply(owner, "@Cash", "C:0:0:100%:0");
        await Reply(buyer, "@None", "NONE");
        return "城库限 2、日收入不限，双开商店实扣 3/2，城库提取 2 一次。非城主拒绝、同日收入保留、城堡等级和开关跨重启一致";

        async Task Select(Bot bot, string key)
        {
            await bot.Select(await OpenGuide(bot, token), key, token);
            await Task.Delay(200, token);
        }
        async Task Reply(Bot bot, string key, string expected)
        {
            await Select(bot, key);
            var msg = await bot.Expect<S.Chat>(token, x => x.Message.StartsWith("QA-FORT:", StringComparison.Ordinal));
            Check.That(msg.Message == "QA-FORT:" + expected, $"{bot.Name} {key} 要 {expected} 实际 {msg.Message}");
        }
    }

    internal static async Task VerifyCastleOverview(Envir world, bool reopen)
    {
        var state = (await world.ReadCastleOverviewAsync()).Single();
        Check.That(CastleFinance.TreasuryLimit == 2 && CastleFinance.DailyTaxLimit == 0 &&
            CastleLevel.Read(3) == new CastleLevel() && CastleFinance.EnergyPerRepair == 1 &&
            state.Gold == (reopen ? 0 : 2) && state.TodayIncome == 1 && state.TaxRate == 100 &&
            state.TodayEnergy == 0 && state.DailyEnergy == 0 && state.Level.ActiveLevel == (reopen ? 7 : 0),
            $"城堡读回不符 {state}");
        var next = new CastleLevel(!reopen, 7);
        CastleLevel.Save(1, state.Level, next);
        bool rejected = false;
        try { CastleLevel.Save(1, state.Level, new(true, 8)); }
        catch (InvalidOperationException) { rejected = true; }
        Check.That(rejected && CastleLevel.Read(1) == next && CastleLevel.Read(2).ActiveLevel == 12 &&
            (await world.ReadCastleOverviewAsync()).Single().Level == next, "对其他城堡、过期修改或实际读值处理错误");
    }
}
