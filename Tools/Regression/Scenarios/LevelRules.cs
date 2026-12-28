using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    private static async Task LimitPage(Bot bot, string page, string expected, CancellationToken token)
    {
        await bot.Select(await OpenGuide(bot, token), page, token);
        var packet = await bot.Expect<S.Chat>(token, m => m.Message.StartsWith("QA-LEVEL:", StringComparison.Ordinal));
        Check.That(packet.Message == "QA-LEVEL:" + expected, $"{bot.Name} {page} 实际 {packet.Message}");
        await Task.Delay(180, token);
    }

    private static async Task ReadAward(Bot bot, long expected, CancellationToken token)
    {
        var amount = await bot.Expect<S.GainExperience>(token);
        Check.That(amount.Amount == expected, $"{bot.Name} 应得经验 {expected}，实得 {amount.Amount}");
    }

    private static async Task ReadLevel(Bot bot, ushort level, long expected, CancellationToken token)
    {
        var packet = await bot.Expect<S.LevelChanged>(token);
        Check.That(packet.Level == level && packet.Experience == expected,
            $"{bot.Name} 应为 {level} 级余 {expected}，实为 {packet.Level} 级余 {packet.Experience}");
    }

    [Scenario(237, "经验表最后一级不再越过上限")]
    public static async Task<string> LevelCeiling(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "等级上限"));
        await lab.Start(port, token, "level-ceiling");
        using var a = await Join(1, port, true, token);
        using var b = await Join(2, port, true, token);
        await LimitPage(a, "@Last", "LAST", token);
        await ReadAward(a, 137, token);
        await ReadLevel(a, 500, 37, token);
        await LimitPage(b, "@NativeChange", "NATIVE-C", token);
        await ReadLevel(b, 500, 250, token);
        await LimitPage(a, "@Plus", "PLUS", token);
        await ReadAward(a, 1, token);
        await a.Ping(token);
        Check.That(!a.HasBuffered<S.LevelChanged>(_ => true), "经验表末尾重复升级");
        return "499 级普通奖励和脚本命令分别到 500 级，保留 37 和 250 点余额，再奖 1 点不穿过表尾";
    }

    [Scenario(238, "升级经验整页、连续升级与脚本上限")]
    public static async Task<string> LimitExperience(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "升级限制"));
        await lab.Start(port, token, "level-config");
        using (var a = await Join(1, port, true, token))
        using (var b = await Join(2, port, true, token))
        {
            await LimitPage(a,"@Native","NATIVE",token);
            await ReadAward(a,350,token);
            await ReadLevel(a,13,50,token);
            await LimitPage(b,"@NativeChange","NATIVE-C",token);
            await ReadLevel(b,13,50,token);
        }
        await lab.Stop();
        string path = Path.Combine(lab.NodeDirectory(port), "Configs", "LevelLimits.ini");
        File.WriteAllText(path,"[Control]\nLevelsPerAward=2\nHighLevel=16\nLimitChangeExp=1\n");
        await lab.Start(port, token, "resume-node");
        using (var a = await Join(1, port, false, token))
        using (var b = await Join(2, port, false, token))
        {
            await LimitPage(a,"@More","MORE",token);
            await ReadAward(a,300,token);
            await ReadLevel(a,15,150,token);
            await LimitPage(b,"@MoreChange","MORE-C",token);
            await ReadLevel(b,15,150,token);
            await LimitPage(b,"@Decrease","DEC",token);
            await ReadLevel(b,15,149,token);
            await LimitPage(b,"@PlusChange","PLUS-C",token);
            await ReadLevel(b,16,50,token);
            await LimitPage(a,"@Plus","PLUS",token);
            await ReadAward(a,1,token);
            await ReadLevel(a,16,51,token);
            await LimitPage(b,"@Limit","CAP",token);
            await LimitPage(a,"@More","MORE",token);
            await ReadAward(a,300,token);
            await Task.WhenAll(a.Ping(token), b.Ping(token));
            Check.That(!a.HasBuffered<S.LevelChanged>(_ => true) && !b.HasBuffered<S.LevelChanged>(_ => true),
                "超过配置最高等级或重复下发升级");
        }
        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using var one = await Join(1, port, false, token);
        using var two = await Join(2, port, false, token);
        await LimitPage(one,"@Verify","SAVED",token);
        await LimitPage(two,"@Limit","CAP",token);
        return "原版连续 3 级，配置 2 级后余 150，减经验不升级。正向结算续升到 16，限制脚本加值及强设，普通经验不丢，重启回读";
    }

    [Scenario(239, "高等级单人、组队及固定杀怪经验")]
    public static async Task<string> HighKillExperience(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "杀怪等级差"));
        await lab.Start(port, token, "level-rates");
        string path = Path.Combine(lab.NodeDirectory(port), "Configs", "LevelLimits.ini");
        await Kill(true, false, 50, false);
        await Again("FullSolo=1", false, 150, false);
        await Again("FullSolo=1", true, 32, false);
        await Again("FullGroup=1", true, 97, false);
        await Again("FullGroup=1", false, 150, true);
        await Again("HighLevel=21\nHighLevelGetExp=7", false, 7, false);
        return "同一批 21 级角色击杀 1 级普通怪。原 50，单人 150，组队各 32/97，个人免衰减 150，封顶每次 7";

        async Task Again(string config, bool group, int expected, bool individual)
        {
            File.WriteAllText(path, "[Control]\n" + config + "\n");
            await lab.Start(port, token, "resume-node");
            await Kill(false, group, expected, individual);
        }
        async Task Kill(bool create, bool group, int expected, bool individual)
        {
            using (var a = await Join(1, port, create, token))
            using (var b = await Join(2, port, create, token))
            {
                await Place(a, 18, 16, token);
                await Place(b, 19, 16, token);
                await LimitPage(a, individual ? "@Full" : "@Normal", individual ? "FULL" : "NORMAL", token);
                if (group)
                {
                    await a.Send(new C.SwitchGroup { AllowGroup = true }, token);
                    await b.Send(new C.SwitchGroup { AllowGroup = true }, token);
                    await b.Expect<S.SwitchGroup>(token, reply => reply.AllowGroup);
                    await a.Send(new C.AddMember { Name = b.Name }, token);
                    await b.Expect<S.GroupInvite>(token, p => p.Name == a.Name);
                    await b.Send(new C.GroupInvite { AcceptInvite = true }, token);
                    await a.Expect<S.AddMember>(token, p => p.Name == b.Name);
                }
                await VerifyGrade(a,b,MonsterType.Normal,token);
                await DefeatFixtureChicken(a,token);
                await ReadAward(a,expected,token);
                if (group) await ReadAward(b,expected,token);
                await Task.WhenAll(a.Ping(token), b.Ping(token));
                Check.That(!a.HasBuffered<S.GainExperience>(_ => true) && !b.HasBuffered<S.GainExperience>(_ => true),
                    "经验重复发放或旁观者串号");
                await Place(a, 18, 16, token);
            }
            await lab.Stop();
        }
    }
}
