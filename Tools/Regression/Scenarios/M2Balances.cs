using Server.MirEnvir;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(246, "M2 普通数据页五种余额、只读、冲突与重启")]
    public static async Task<string> M2Balances(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "M2普通数据"));
        await lab.Start(port, token, "m2-character-balances");
        using (var a = await Join(1, port, true, token))
        using (var b = await Join(2, port, true, token))
        {
            await Page(a, "@Init", "INIT");
            await Page(b, "@Other", "OTHER");
            await Page(a, "@Read", "1:2:3:4:5");
            await Page(b, "@Read", "0:20:0:0:0");
            await lab.RequestConfiguration(port, "balance-edit", "QA-BALANCE-EDITED", token);
            await a.Expect<S.CurrencyDisplay>(token, packet =>
                packet.Entries.Select(x => x.Balance).SequenceEqual(new long[] { 10, 0, 8, 7, 6 }));
            await Verify(a, b);
        }
        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using (var a = await Join(1, port, false, token))
        using (var b = await Join(2, port, false, token))
        {
            await Verify(a, b);
            await lab.RequestConfiguration(port, "balance-restore", "QA-BALANCE-REOPENED", token);
            await Verify(a, b);
        }
        await lab.Stop();
        var ini = new InIReader(Path.Combine(lab.NodeDirectory(port), "Configs", "CharacterPanel.ini"));
        Check.That(!ini.ReadBoolean("BalanceEditing", "Honour", true, false) &&
            ini.ReadString("Other", "Keep", "", false) == "原值", "撤销权限或保留原配置失败");
        return "双开实测声望、泡点、灵符、金刚石、荣誉即时同步及持久化，五项权限默认关，跨角色、重复、余额变化与越界整批拒绝";

        async Task Page(Bot bot, string page, string expected)
        {
            await bot.Select(await OpenGuide(bot, token), page, token);
            var p = await bot.Expect<S.Chat>(token, m => m.Message.StartsWith("QA-BAL:", StringComparison.Ordinal));
            Check.That(p.Message == "QA-BAL:" + expected, $"{page} 预期 {expected} 实际 {p.Message}");
            await Task.Delay(180, token);
        }

        async Task Verify(Bot a, Bot b)
        {
            await Page(a, "@Read", "10:0:8:7:6");
            await Page(b, "@Read", "0:20:0:0:0");
            Check.That(a.Gold == Fixture.StartingGold && b.Gold == Fixture.StartingGold && a.Credit == 0 && b.Credit == 0,
                "改动扩展余额影响了金币或元宝");
        }
    }

    internal static async Task VerifyBalanceEditor(Envir world, bool restore)
    {
        var paper = new Server.MirDatabase.CharacterInfo { Level = 10, Name = "QaRole", PKPoints = 0, AccountInfo = new Server.MirDatabase.AccountInfo() };
        M2BasicProfile.Apply(paper, "QaOld", "500", "25", "100", "77");
        Check.That(paper.Level == 500 && paper.Name == "QaOld" && paper.PKPoints == 25 && paper.AccountInfo.Gold == 100 &&
            paper.AccountInfo.Credit == 77, "人物普通数据整组读写");
        foreach (var invalid in new[] { ("501","5","8"), ("65536","5","8"), ("0","5","8"), ("10","-1","8"), ("10","1","4294967296") })
        {
            bool blocked = false;
            try { M2BasicProfile.Apply(paper, "QaNew", invalid.Item1, "2", invalid.Item2, invalid.Item3); }
            catch (InvalidOperationException) { blocked = true; }
            Check.That(blocked && paper.Name == "QaOld" && paper.Level == 500 && paper.PKPoints == 25 &&
                paper.AccountInfo.Gold == 100 && paper.AccountInfo.Credit == 77, "无效普通资料写入一部分");
        }
        var a = world.GetCharacterInfo("QaRole001");
        var b = world.GetCharacterInfo("QaRole002");
        var rows = await world.RequestM2Balances(a);
        var foreign = await world.RequestM2Balances(b);
        bool[] disabled = new bool[5];
        bool[] all = [true, true, true, true, true];
        Check.That(rows.Length == 5 && rows[2].Limit == 8 && foreign[1].Amount == 20, "角色或上限不对");
        if (restore)
        {
            Check.That(M2BalanceSettings.Read().SequenceEqual(all) &&
                rows.Select(x => x.Amount).SequenceEqual(new long[] { 10, 0, 8, 7, 6 }), "重启读回余额和权限失败");
            M2BalanceSettings.Save(disabled, all);
            await Reject(new M2BalanceEdit(rows[0], 2));
            return;
        }

        Check.That(M2BalanceSettings.Read().SequenceEqual(disabled), "首次编辑权限应全关");
        await Reject(new M2BalanceEdit(rows[0], 10));
        M2BalanceSettings.Save([true, false, false, false, false], disabled);
        await Reject(new(rows[0], 10), new(rows[1], 20));
        M2BalanceSettings.Save(all, M2BalanceSettings.Read());
        bool stale = false;
        try { M2BalanceSettings.Save(disabled, disabled); }
        catch (InvalidOperationException) { stale = true; }
        Check.That(stale && M2BalanceSettings.Read().SequenceEqual(all), "旧权限覆盖了新值");
        await Reject(new(rows[0], 10), new(foreign[1], 30));
        await Reject(new(rows[0], 10), new(rows[0], 30));
        await Reject(new(rows[0], 10), new(rows[2], 9));
        await Reject(new(rows[0], 10), new(rows[4], -1));
        Check.That((await world.RequestM2Balances(a)).SequenceEqual(rows), "非法批次部分写入");
        var changed = await world.RequestM2Balances(a, new M2BalanceEdit(rows[2], 1));
        await Reject(new(rows[0], 10), new(rows[2], 8));
        Check.That((await world.RequestM2Balances(a)).SequenceEqual(changed), "过期快照覆盖新余额");
        await world.RequestM2Balances(a, new(changed[0], 10), new(changed[1], 0), new(changed[2], 8),
            new(changed[3], 7), new(changed[4], 6));

        async Task Reject(params M2BalanceEdit[] edits)
        {
            try { await world.RequestM2Balances(a, edits); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException("应拒绝的余额修改被允许");
        }
    }
}
