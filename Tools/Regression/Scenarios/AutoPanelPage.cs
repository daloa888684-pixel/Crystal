using S = ServerPackets;
using A = ServerPackets.AutoPlayWindowRequest;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(219, "内挂控制整页、脚本呼出与三类动作时间")]
    public static async Task<string> AutoPanelPage(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "内挂控制"));
        const int port = Lab.FirstPort;
        var active = new S.AutoPlayPanelOptions(true, true, true, 300, 425, 305, true, true, true);
        await lab.Start(port, token, "auto-panel");
        using (var a = await Join(1, port, true, token))
        {
            var before = await a.Expect<S.AutoPlayRules>(token);
            Check.That(before.Window == A.None && before.Panel == default && before.AllowAttack && before.AllowPotion,
                "旧配置的权限或动作发生变化");
            await Page(a, "@Panel", "SHOW", A.None);
            await lab.RequestConfiguration(port, "panel-save", "QA-PANEL-SAVED", token);
            using var b = await Join(2, port, true, token);
            var old = await b.Expect<S.AutoPlayRules>(token);
            Check.That(old.Panel == default, "存盘未重启就改了内挂");
            await Page(b, "@Hunt", "HUNT", A.None);
        }

        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using var first = await Join(1, port, false, token);
        using var other = await Join(2, port, false, token);
        foreach (var user in new[] { first, other })
        {
            var rule = await user.Expect<S.AutoPlayRules>(token);
            Check.That(rule.Panel == active && rule.Window == A.None && rule.AllowAttack && rule.AllowPotion &&
                rule.PotionPresets.Length == 0, $"重启读回错误 {rule.Panel}");
            CheckTiming(rule.Panel);
        }

        await Page(first, "@Panel", "SHOW", A.Show);
        await Page(first, "@Hunt", "HUNT", A.Hunt);
        await Page(first, "@Invalid", "INVALID", A.None);
        await other.Ping(token);
        Check.That(!other.HasBuffered<S.AutoPlayRules>(p => p.Window != A.None), "另一角色的内挂面板被打开");
        await Page(other, "@Hide", "HIDE", A.Hide);
        await first.Ping(token);
        Check.That(!first.HasBuffered<S.AutoPlayRules>(p => p.Window != A.None), "另一角色关掉了本人的内挂面板");
        return "旧配置、保存与重启、双角色窗口隔离、禁用及无效值、三类本机动作毫秒边界和不限制受击通过";

        async Task Page(Bot actor, string page, string mark, A action)
        {
            await actor.Select(await OpenGuide(actor, token), page, token);
            await actor.Expect<S.Chat>(token, p => p.Message == "QA-PANEL:" + mark);
            if (action != A.None)
            {
                var r = await actor.Expect<S.AutoPlayRules>(token, p => p.Window != A.None);
                Check.That(r.Window == action && r.Panel == active && r.AllowAttack && r.AllowPotion,
                    $"{page} 返回 {r.Window}");
            }
            await actor.Ping(token);
            Check.That(!actor.HasBuffered<S.AutoPlayRules>(p => p.Window != A.None), page + " 多余的窗口操作");
            await Task.Delay(180, token);
        }

        static void CheckTiming(S.AutoPlayPanelOptions values)
        {
            var timer = new S.ClientActionTiming();
            foreach (var (start, next, time) in new[]
            {
                (MirAction.Walking, MirAction.Running, 300),
                (MirAction.Attack1, MirAction.AttackRange1, 425),
                (MirAction.Spell, MirAction.Spell, 305)
            })
            {
                Check.That(timer.TryStart(values, start, 1000) &&
                    !timer.TryStart(values, next, 1000 + time - 1) && timer.TryStart(values, next, 1000 + time),
                    $"{start} 时间边界");
            }
            Check.That(timer.TryStart(values, MirAction.Pushed, 1010) && timer.TryStart(values, MirAction.Struck, 1010) &&
                timer.TryStart(default, MirAction.Attack1, 1010) && timer.TryStart(default, MirAction.Attack1, 1010),
                "受击、击退或默认规则被限制");
            Check.That(S.AutoPlayPanelOptions.Interval(int.MinValue) == 0 &&
                S.AutoPlayPanelOptions.Interval(int.MaxValue) == 5000, "动作范围无效");
        }
    }
}
