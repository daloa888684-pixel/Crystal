using S = ServerPackets;
using C = ClientPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(242, "PK 整页保护边界、实战增减和重启")]
    public static async Task<string> PkLevelPage(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        foreach (string kind in new[] { "white", "red", "fight", "noexp", "legacy" })
        {
            bool red = kind == "red", settles = kind is "white" or "red";
            await using var lab = new Lab(root, Path.Combine(evidence, "PK等级-" + kind));
            await lab.Start(port, token, "player-drop-pk-" + kind);
            string path = Path.Combine(lab.NodeDirectory(port), "Configs", "PKRules.ini");
            using (var a = await Join(1, port, false, token))
            using (var b = await Join(2, port, false, token))
            {
                foreach (var who in new[] { a, b })
                {
                    await who.Chat("@GAMEMASTER", token);
                    await who.Expect<S.Chat>(token, x => x.Message is "Normal Mode." or "普通模式。");
                }
                Check.That(a.EnteredLevel == 12 && b.EnteredLevel == 10 &&
                    a.EnteredExperience == 63 && b.EnteredExperience == 63, "PK 初始等级、经验");
                await b.Select(await OpenGuide(b, token), red ? "@Red" : "@White", token);
                await b.Expect<S.Chat>(token, p => p.Message == (red ? "QA-EXTRA:WEAK:300:100" : "QA-EXTRA:WEAK:0:100"));
                await b.Expect<S.HealthChanged>(token, p => p.HP == 1);
                await Place(a, 24, 19, token);
                await Place(b, 25, 19, token);
                await a.Send(new C.ChangeAMode { Mode = AttackMode.All }, token);
                await a.Expect<S.ChangeAMode>(token, p => p.Mode == AttackMode.All);
                var ini = new InIReader(path);
                async Task Reload(string key, int amount)
                {
                    ini.Write("LevelProtection", key, amount);
                    await a.Chat("@重载PK", token);
                    await a.Expect<S.Chat>(token, m => m.Message.StartsWith("PK 规则已重载", StringComparison.Ordinal));
                }
                async Task Protected(string name)
                {
                    await Task.Delay(1360, token);
                    await Swing(a, MirDirection.Right, token);
                    await b.Expect<S.ObjectAttack>(token, p => p.ObjectID == a.ObjectId);
                    await Task.Delay(510, token);
                    await b.Ping(token);
                    Check.That(b.Health > 0 && !b.HasBuffered<S.Death>(_ => true) &&
                        !b.HasBuffered<S.Struck>(x => x.AttackerID == a.ObjectId) &&
                        !b.HasBuffered<S.DamageIndicator>(x => x.ObjectID == b.ObjectId && x.Damage < 0),
                        kind + " 应拦截 " + name);
                }
                if (kind is "white" or "red" or "noexp")
                {
                    if (red)
                    {
                        // 相差 2 级，先只保留红名绝对等级门槛。
                        await Reload("MinimumLevel", 10);
                        await Reload("RedGap", 2);
                        await Protected("红名等于 10 级");
                        await Reload("RedGap", 1);
                        await Reload("RedLevel", 9);
                        await Protected("相差 2 超过 1");
                        await Reload("RedGap", 2);
                    }
                    else
                    {
                        await Reload("NormalLevel", 9);
                        await Protected("目标 10 低于双方最低 11");
                        await Reload("NormalLevel", 10);
                        await Reload("MinimumLevel", 10);
                        await Protected("普通保护含 10 级");
                        await Reload("NormalLevel", 9);
                    }
                }
                await Task.Delay(1350, token);
                var death = b.Expect<S.Death>(token, seconds: 14);
                for (int i = 0; i < 6 && !death.IsCompleted; i++)
                {
                    await Swing(a, MirDirection.Right, token);
                    await Task.WhenAny(death, Task.Delay(1350, token));
                }
                await death;
                if (settles)
                {
                    await ReadLevel(a, 14, 91, token);
                    await ReadLevel(b, 7, 54, token);
                }
                await Task.WhenAll(a.Ping(token), b.Ping(token));
                Check.That(b.Health == 0 && !b.HasBuffered<S.LevelChanged>(_ => true) &&
                    !a.HasBuffered<S.LevelChanged>(_ => true), kind + " 死亡回血或重复结算");
            }
            await lab.Stop();
            await lab.Start(port, token, "resume-node");
            using (var a = await Join(1, port, false, token))
            using (var b = await Join(2, port, false, token))
                Check.That(a.EnteredLevel == (!settles ? 12 : 14) && b.EnteredLevel == (!settles ? 10 : 7) &&
                    a.EnteredExperience == (!settles ? 63 : 91) && b.EnteredExperience == (!settles ? 63 : 54),
                    $"{kind} 重启读回 {a.EnteredLevel}/{a.EnteredExperience} 与 {b.EnteredLevel}/{b.EnteredExperience}");
        }
        return "PK 双方门槛、普通和红名绝对保护、红名等级差热重载；两次实战 12/63、10/63 变 14/91、7/54，战斗地图、禁经验图与未设置奖惩的旧区不增减。重启双登复核";
    }
}
