using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(181, "ET 自然和脚本刷怪暂停及清图保护")]
    public static async Task<string> EtSpawnControl(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "ET刷怪控制"));
        const int port = Lab.FirstPort;
        await lab.Start(port, token, "et-spawn-control");
        using var first = await Join(1, port, true, token);
        using var second = await Join(2, port, true, token);
        await first.Until(() => first.Monsters.Values.Any(p => p.Name == "验收鸡" && !p.Dead), token);
        uint original = first.Monsters.Values.Single(p => p.Name == "验收鸡" && !p.Dead).ObjectID;

        await State(first, "NOT-BOTH", "NOT-NATURAL", "NOT-SCRIPT");
        await Reply(first, "@NaturalPause", "QA-SPAWN-NATURAL");
        await State(second, "NOT-BOTH", "NATURAL", "NOT-SCRIPT");
        await Reply(first, "@SpawnLow", "QA-SPAWN-REQUESTED");
        uint scripted = (await first.Expect<S.ObjectMonster>(token, p => p.Name == "EtScriptHen")).ObjectID;
        await Reply(first, "@SpawnKeep", "QA-SPAWN-KEEP");
        uint protectedId = (await first.Expect<S.ObjectMonster>(token, p => p.Name == "EtProtectedHen")).ObjectID;
        uint high = (await first.Expect<S.ObjectMonster>(token, p => p.Name == "EtLargeHen")).ObjectID;
        await Reply(second, "@GiveFixturePet", "QA-SPAWN-PET");
        uint pet = (await first.Expect<S.ObjectMonster>(token, p => p.Name.StartsWith("EtScriptHen", StringComparison.Ordinal) &&
            p.ObjectID != scripted)).ObjectID;

        await Reply(first, "@PauseBoth", "QA-SPAWN-BOTH");
        await first.Expect<S.ObjectRemove>(token, p => p.ObjectID == original);
        await first.Expect<S.ObjectRemove>(token, p => p.ObjectID == scripted);
        await State(second, "BOTH", "NATURAL", "SCRIPT");
        await Reply(first, "@SpawnLow", "QA-SPAWN-REQUESTED");
        await Task.Delay(TimeSpan.FromSeconds(2), token);
        await first.Ping(token);
        Check.That(first.Monsters.ContainsKey(protectedId) && first.Monsters.ContainsKey(high) && first.Monsters.ContainsKey(pet) &&
            !first.Monsters.Values.Any(p => p.ObjectID != pet && p.Name is ("验收鸡" or "EtScriptHen")) &&
            !first.HasBuffered<S.ObjectItem>(_ => true), "暂停、保护名单或立即清理结果错误");

        await Reply(first, "@ResumeNatural", "QA-SPAWN-RESUME-NATURAL");
        await State(second, "NOT-BOTH", "NOT-NATURAL", "SCRIPT");
        await first.Expect<S.ObjectMonster>(token, p => p.Name == "验收鸡" && p.ObjectID != original && !p.Dead);
        await Reply(first, "@ResumeBoth", "QA-SPAWN-RESUME");
        await State(second, "NOT-BOTH", "NOT-NATURAL", "NOT-SCRIPT");
        await Reply(first, "@SpawnOther", "QA-SPAWN-REQUESTED");
        uint newScripted = (await first.Expect<S.ObjectMonster>(token, p => p.Name == "EtScriptHen" && p.ObjectID != scripted && p.ObjectID != pet)).ObjectID;
        await Reply(first, "@ClearMap", "QA-SPAWN-CLEARED");
        await first.Expect<S.ObjectRemove>(token, p => p.ObjectID == newScripted);
        await first.Expect<S.ObjectRemove>(token, p => p.ObjectID == high);
        await second.Ping(token);
        Check.That(second.Monsters.ContainsKey(protectedId) && second.Monsters.ContainsKey(pet) &&
            !second.HasBuffered<S.ObjectItem>(_ => true),
            "清除地图时删掉保护怪物或触发掉落");

        return "两端实测两个暂停开关独立、低等级即时清理、高等级和保护名单保留、恢复刷怪、地图清除与无掉落";

        async Task Reply(Bot client, string page, string expected)
        {
            await Select(client, page);
            await client.Expect<S.Chat>(token, packet => packet.Message == expected);
        }

        async Task State(Bot client, params string[] values)
        {
            await Select(client, "@ReadPause");
            foreach (string expected in values)
            {
                var response = await client.Expect<S.Chat>(token,
                    packet => packet.Message.StartsWith("QA-SPAWN-STATE-", StringComparison.Ordinal));
                Check.That(response.Message == "QA-SPAWN-STATE-" + expected, "刷怪暂停状态实际回读 " + response.Message);
            }
        }

        async Task Select(Bot client, string page)
        {
            uint npc = await OpenGuide(client, token);
            await client.Select(npc, page, token);
        }
    }
}
