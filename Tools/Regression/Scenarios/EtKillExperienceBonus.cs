using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    private static async Task VerifyGrade(Bot player, Bot observer, MonsterType expected, CancellationToken token)
    {
        await player.Until(() => player.Monsters.Values.Any(m => m.Name == "验收鸡" && !m.Dead), token);
        var target = player.Monsters.Values.Single(m => m.Name == "验收鸡" && !m.Dead);
        await observer.Until(() => observer.Monsters.ContainsKey(target.ObjectID), token);
        var other = observer.Monsters[target.ObjectID];
        Check.That(target.Rarity == expected && other.Rarity == expected,
            $"两端应见 {expected}，实际 {target.Rarity} 和 {other.Rarity}");
    }

    [Scenario(224, "ET 杀怪元素按怪物实际品级计算")]
    public static async Task<string> EtKillRarity(string root, string evidence, CancellationToken token)
    {
        foreach (var (grade, amount) in new[]
        {
            (MonsterType.Uncommon, 240u), (MonsterType.Rare, 320u), (MonsterType.Elite, 440u)
        })
        {
            await using var lab = new Lab(root, Path.Combine(evidence, "杀怪经验-" + grade));
            await lab.Start(Lab.FirstPort, token, "exp-" + grade);
            using var player = await Join(1, Lab.FirstPort, true, token);
            using var observer = await Join(2, Lab.FirstPort, true, token);
            await VerifyGrade(player, observer, grade, token);
            ulong id = player.Bag.Values.Single(i => i.ItemIndex == Fixture.Sword).UniqueID;
            await player.Send(new C.EquipItem { Grid = MirGridType.Inventory, To = (int)EquipmentSlot.Weapon, UniqueID = id }, token);
            await player.Expect<S.EquipItem>(token, p => p.Success && p.UniqueID == id);
            await player.Select(await OpenGuide(player, token), "@Solo", token);
            await player.Expect<S.Chat>(token, p => p.Message == "QA-EXP:SOLO:100");
            await DefeatFixtureChicken(player, token);
            var exp = await player.Expect<S.GainExperience>(token);
            Check.That(exp.Amount == amount, $"{grade} 应得 {amount}，实得 {exp.Amount}");
            await player.Ping(token);
            await observer.Ping(token);
            Check.That(!player.HasBuffered<S.GainExperience>(_ => true) && !observer.HasBuffered<S.GainExperience>(_ => true),
                grade + " 经验重复发放或旁观者获得经验");
        }
        return "双端确认同一只怪的品级。模板 100，杀怪元素 100，三种非普通品级分别得 240、320、440，旁观角色均未获得经验";
    }

    [Scenario(218, "ET 杀怪基础经验、组队和倍率叠加")]
    public static async Task<string> EtKillExperienceBonus(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "ET杀怪经验元素"));
        await lab.Start(port, token, "et-kill-exp");
        using (var a = await Join(1, port, true, token))
        using (var b = await Join(2, port, true, token))
        {
            await Page(a, "@CanGain", "OPEN");
            await Amount(a, 7);
            await Page(b, "@CanGain", "OPEN");
            await Amount(b, 7);
            await Equip(a);
            await Page(a, "@Limits", "LIMIT:300000");
            await Page(a, "@Solo", "SOLO:100");
            await Page(a, "@Rates", "RATE");
            await Page(b, "@Extra", "EXTRA");
            await Page(a, "@Read", "100:200:300");
            await Page(b, "@Read", "200:200:100");
            await a.Select(await OpenGuide(a, token), "@Test", token);
            await Amount(a, 60);
            await b.Select(await OpenGuide(b, token), "@Test", token);
            await Amount(b, 40);
            await a.Send(new C.SwitchGroup { AllowGroup = true }, token);
            await b.Send(new C.SwitchGroup { AllowGroup = true }, token);
            await b.Expect<S.SwitchGroup>(token, reply => reply.AllowGroup);
            await a.Send(new C.AddMember { Name = b.Name }, token);
            await b.Expect<S.GroupInvite>(token, p => p.Name == a.Name);
            await b.Send(new C.GroupInvite { AcceptInvite = true }, token);
            await a.Expect<S.AddMember>(token, p => p.Name == b.Name);
            await VerifyGrade(a, b, MonsterType.Normal, token);
            await DefeatFixtureChicken(a, token);
            // 基础 100，组队份额各 65。甲 65×2×3×1.5 + 65，乙 65×2 + 130。
            await Amount(a, 650);
            await Amount(b, 260);
            await Place(a, 18, 16, token);
            await Page(a, "@BalanceA", "A:717");
            await Page(b, "@BalanceB", "B:307");
            await Page(a, "@Reset", "RESET");
            await Page(a, "@Read", "100:100:100");
            await Page(b, "@Read", "200:100:100");
        }

        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using var first = await Join(1, port, false, token);
        using var second = await Join(2, port, false, token);
        await Page(first, "@Read", "100:100:100");
        await Page(second, "@Read", "0:100:100");
        await Page(first, "@BalanceA", "A:717");
        await Page(second, "@BalanceB", "B:307");
        await VerifyGrade(first, second, MonsterType.Normal, token);
        await DefeatFixtureChicken(first, token);
        await Amount(first, 200);
        await Place(first, 18, 16, token);
        await Page(first, "@Final", "F:917");
        await Page(second, "@BalanceB", "B:307");
        await first.Ping(token);
        await second.Ping(token);
        Check.That(!first.HasBuffered<S.GainExperience>(_ => true) && !second.HasBuffered<S.GainExperience>(_ => true),
            "单人重复发放或另一角色也获得杀怪经验");
        return "两人基础份额 65，地图倍率、个人倍率和经验属性后分别收到 650、260，禁经验与无效开关、普通发放 60 和 40，存档 717 和 307，重启单人再得 200";

        async Task Amount(Bot bot, uint expected)
        {
            var packet = await bot.Expect<S.GainExperience>(token);
            Check.That(packet.Amount == expected, $"{bot.Name} 经验期望 {expected}，实际 {packet.Amount}");
        }

        async Task<ulong> Equip(Bot bot)
        {
            ulong id = bot.Bag.Values.Single(i => i.ItemIndex == Fixture.Sword).UniqueID;
            await bot.Send(new C.EquipItem { Grid = MirGridType.Inventory, To = (int)EquipmentSlot.Weapon, UniqueID = id }, token);
            await bot.Expect<S.EquipItem>(token, r => r.Success && r.UniqueID == id);
            return id;
        }

        async Task Page(Bot bot, string page, string expected)
        {
            await bot.Select(await OpenGuide(bot, token), page, token);
            var packet = await bot.Expect<S.Chat>(token, p => p.Message.StartsWith("QA-EXP:", StringComparison.Ordinal));
            Check.That(packet.Message == "QA-EXP:" + expected, $"{bot.Name} {page} 应为 {expected}，实际 {packet.Message}");
            await Task.Delay(200, token);
        }
    }
}
