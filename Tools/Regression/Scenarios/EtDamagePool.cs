using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal sealed class EtDamagePoolProfile : FixtureProfile
{
    public override string Name => "et-damage-pool";

    public override void Scripts()
    {
        GuideScript("""
            [@Main]
            #SAY
            <固定和吸收池/@Pool> <减少及非法总量/@Edit> <重进前/@BeforeExit> <打击/@Swing> <恢复/@Heal>

            [@Pool]
            #ACT
            SETSUCKDAMAGE 7
            MOV N$比率 20
            SETSUCKDAMAGE = 25 <$STR(N$比率)>0 100
            LOCALMESSAGE "POOL:READY" System

            [@Edit]
            #ACT
            SETSUCKDAMAGE + 50 200 100
            SETSUCKDAMAGE - 38 200 100
            SETSUCKDAMAGE + 2000000001 1000 100
            LOCALMESSAGE "POOL:EDITED" System

            [@BeforeExit]
            #ACT
            SETSUCKDAMAGE = 2000000000 1000 100
            SETSUCKDAMAGE + 2000000000 1000 100
            LOCALMESSAGE "POOL:EXIT" System

            [@Swing]
            #ACT
            SETHUMSTAT 验收 Accuracy 150
            SETHUMSTAT 验收 MinDC 40
            SETHUMSTAT 验收 MaxDC 40
            SETNEXTDAMAGE 100
            LOCALMESSAGE "POOL:HIT" System

            [@Heal]
            #ACT
            CHANGELEVEL 50
            GIVEHP 10000
            LOCALMESSAGE "POOL:HEAL" System
            """);
    }
}

internal static partial class Scenarios
{
    [Scenario(1618, "ET 吸收池固定减伤、耗尽和重登")]
    public static async Task<string> EtDamagePool(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "ET吸收池"));
        const int port = Lab.FirstPort;
        await lab.Start(port, token, "et-damage-pool");
        using (var attacker = await Join(1, port, true, token))
        using (var target = await Join(2, port, true, token))
        {
            await Ready(attacker, target);
            await Page(target, "@Pool", "READY");
            await Strike(attacker, target, 75);
            await Strike(attacker, target, 86);
            await Strike(attacker, target, 93);
            await Page(target, "@Edit", "EDITED");
            await Strike(attacker, target, 81);
            await Page(target, "@BeforeExit", "EXIT");
        }

        using (var attacker = await Join(1, port, false, token))
        using (var target = await Join(2, port, false, token))
        {
            await Ready(attacker, target);
            await Strike(attacker, target, 100);
        }
        await lab.Stop();
        string log = File.ReadAllText(Path.Combine(evidence, "ET吸收池", $"server-{port}.log"));
        Check.That(log.Contains("RegressionGuide.txt｜第 16 行｜SETSUCKDAMAGE｜吸收池要求") && log.Contains("@Edit"), "非法总量缺少脚本诊断");
        return "伤害依次为 75、86、93、81、100，验证变量比例、池耗尽、增减、非法总量和重新登录清空";

        async Task Ready(Bot attacker, Bot target)
        {
            foreach (var bot in new[] { attacker, target })
            {
                await bot.Chat("@GAMEMASTER", token);
                await bot.Expect<S.Chat>(token, p => p.Message is "Normal Mode." or "普通模式。");
            }
            await Place(attacker, 19, 18, token);
            await Place(target, 20, 18, token);
            await attacker.Send(new C.ChangeAMode { Mode = AttackMode.All }, token);
            await attacker.Expect<S.ChangeAMode>(token, p => p.Mode == AttackMode.All);
        }

        async Task Page(Bot bot, string page, string expected)
        {
            await bot.Select(await OpenGuide(bot, token), page, token);
            await bot.Expect<S.Chat>(token, p => p.Message == "POOL:" + expected);
        }

        async Task Strike(Bot attacker, Bot target, int expected)
        {
            await Page(attacker, "@Heal", "HEAL");
            await Page(target, "@Heal", "HEAL");
            await Page(attacker, "@Swing", "HIT");
            await Task.Delay(1400, token);
            await Swing(attacker, MirDirection.Right, token);
            await target.Expect<S.ObjectAttack>(token, p => p.ObjectID == attacker.ObjectId);
            var hit = await target.Expect<S.DamageIndicator>(token, p => p.ObjectID == target.ObjectId &&
                p.Type == DamageType.Hit && p.Damage < 0);
            Check.That(hit.Damage == -expected, $"伤害预期 {expected}，实得 {-hit.Damage}");
        }
    }
}
