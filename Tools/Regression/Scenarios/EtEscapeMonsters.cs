using System.Drawing;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(203, "ET 逃亡怪实走、别名和无奖励退场")]
    public static async Task<string> EtEscapeMonsters(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "ET逃亡怪"));
        await lab.Start(Lab.FirstPort, token, "et-escape-monsters");
        using var caster = await Join(1, Lab.FirstPort, true, token);
        using var observer = await Join(2, Lab.FirstPort, true, token);
        await Place(caster, 20, 18, token);
        await Place(observer, 24, 18, token);
        var clients = new[] { caster, observer };
        await Page("@Reuse", "FREE");
        foreach (var client in clients)
        {
            var removed = await client.Expect<S.ObjectMonster>(token, m => m.Name == "QaFixed");
            await client.Expect<S.ObjectRemove>(token, m => m.ObjectID == removed.ObjectID);
        }
        await EmptyMap();
        await Page("@Invalid", "INVALID");
        await Page("@Pause", "PAUSED");
        await EmptyMap();
        foreach (var client in clients)
            Check.That(client.Monsters.Count == 0 && !client.HasBuffered<S.ObjectMonster>(_ => true),
                "非法参数、阻塞坐标或暂停期间仍然刷怪");

        var balances = clients.Select(c => (c.Gold, c.Credit)).ToArray();
        await Page("@Run", "RUN:22:18:3:3");
        var seen = await Task.WhenAll(clients.Select(Observe));
        Check.That(seen[0].SetEquals(seen[1]), "双端看到的逃亡对象不同");
        await Page("@Check", "DONE:-1:-1:0");
        await EmptyMap();
        for (int i = 0; i < clients.Length; i++)
        {
            var client = clients[i];
            Check.That(client.Monsters.Count == 0 && !client.HasBuffered<S.ObjectDied>(m => seen[i].Contains(m.ObjectID)) &&
                !client.HasBuffered<S.ObjectItem>(_ => true) && client.Drops.Count == 0 &&
                balances[i] == (client.Gold, client.Credit), "逃到终点后残留怪物、产生死亡、物品或货币变化");
        }
        Check.That(observer.Location == new Point(24, 18), "挡路的角色被移动");
        await Page("@Intercept", "DEAD:120:160:160:160:0");
        foreach (var client in clients)
        {
            var killed = await client.Expect<S.ObjectMonster>(token, m => m.Name == "中途拦下");
            await client.Expect<S.ObjectDied>(token, m => m.ObjectID == killed.ObjectID);
        }
        await EmptyMap();
        await Page("@End", "AGAIN:0:27:18:1:100:100");
        uint rallyId = 0;
        foreach (var client in clients)
        {
            var normal = await client.Expect<S.ObjectMonster>(token, m => m.Name == "QaRunner");
            Check.That(rallyId == 0 || normal.ObjectID == rallyId, "两端普通怪编号不一致");
            rallyId = normal.ObjectID;
            await client.Expect<S.ObjectWalk>(token, m => m.ObjectID == normal.ObjectID && m.Location == new Point(27, 20));
        }
        await Page("@Clear", "CLEAR");
        foreach (var client in clients)
        {
            await client.Expect<S.ObjectRemove>(token, m => m.ObjectID == rallyId);
        }
        await EmptyMap();
        return "三只同点临时命名怪物逐格绕开玩家，双端核对同一批编号、到达与无奖励撤场。临时血量、续命、中途击杀、模板原名和集结、阻塞、暂停、数量界限、清图及计数均通过。";

        async Task<HashSet<uint>> Observe(Bot client)
        {
            var ids = new HashSet<uint>();
            for (int i = 0; i < 3; i++)
            {
                var spawn = await client.Expect<S.ObjectMonster>(token, m => m.Name == "逃亡斥候");
                Check.That(ids.Add(spawn.ObjectID), "重复的逃亡怪编号");
            }
            foreach (uint id in ids)
            {
                var pos = new Point(22, 18);
                for (int i = 0; i < 10 && pos != new Point(27, 18); i++)
                {
                    var walk = await client.Expect<S.ObjectWalk>(token, m => m.ObjectID == id);
                    Check.That(Functions.MaxDistance(pos, walk.Location) == 1 && walk.Location != new Point(24, 18),
                        $"逃亡怪 {id} 从 {pos} 越格或穿过玩家到 {walk.Location}");
                    pos = walk.Location;
                }
                Check.That(pos == new Point(27, 18), $"逃亡怪 {id} 未抵达，实际 {pos}");
                await client.Expect<S.ObjectRemove>(token, m => m.ObjectID == id);
            }
            return ids;
        }

        async Task EmptyMap() =>
            await lab.RequestConfiguration(Lab.FirstPort, "qa-escape-empty", "QA-ESC-EMPTY", token);

        async Task Page(string path, string expected)
        {
            await caster.Select(await OpenGuide(caster, token), path, token);
            var chat = await caster.Expect<S.Chat>(token, p => p.Message.StartsWith("QA-ESC-", StringComparison.Ordinal));
            Check.That(chat.Message == "QA-ESC-" + expected, $"{path} 实际 {chat.Message}，预期 {expected}");
            foreach (var client in clients) await client.Ping(token);
        }
    }
}
