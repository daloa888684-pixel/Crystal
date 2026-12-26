using System.Drawing;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(200, "ET 范围吸附、定向落点与原生怪物命令")]
    public static async Task<string> EtMoveMonsters(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "ET范围吸附"));
        await lab.Start(Lab.FirstPort, token, "et-move-monsters");
        using var caster = await Join(1, Lab.FirstPort, true, token);
        using var guest = await Join(2, Lab.FirstPort, true, token);
        await Place(caster, 20, 18, token);
        await Place(guest, 24, 18, token);
        uint money = guest.Gold, credit = guest.Credit;
        await Page("@Spawn", "SPAWN:22:18:2:100:100", "PROBE:22,18", "CHECKED");
        uint low = ObjectAt("QaPullLow", 22, 18);
        uint other = ObjectAt("QaPullLow", 22, 19);
        uint high = ObjectAt("QaPullHigh", 23, 18);
        uint fixedId = ObjectAt("QaPullFixed", 23, 19);
        await Page("@Position", "OCCUPIED:22:18", "HP:83:100", "BLOCKED");
        await Page("@Mark", "MARK-OK", "OLD-CLEARED");
        await Page("@Invalid", "INVALID");
        BothAt(low, 22, 17);
        BothAt(other, 22, 19);
        BothAt(high, 23, 18);
        Check.That(guest.Location == new Point(24, 18), "越界或阻塞参数移动了玩家");

        await Page("@Limited", "LIMIT:20:17:2");
        BothAt(low, 20, 17);
        BothAt(other, 22, 19);
        await Page("@Stack", "STACK");
        BothAt(low, 20, 18);
        BothAt(other, 20, 18);
        BothAt(high, 23, 18);
        BothAt(fixedId, 23, 19);
        Check.That(guest.Location == new Point(24, 18), "仅吸怪时移动了玩家");
        await Page("@Clear", "CLEAR:-1:-1:0:0:0");
        foreach (var client in new[] { caster, guest })
        {
            await client.Expect<S.ObjectDied>(token, p => p.ObjectID == low);
            await client.Expect<S.ObjectDied>(token, p => p.ObjectID == other);
            Check.That(!client.HasBuffered<S.ObjectItem>(_ => true), "无掉落清除时出现道具");
        }

        await Page("@Players", "PLAYER");
        await guest.Expect<S.MapChanged>(token, p => p.FileName == "regression" && p.Location == new Point(20, 17));
        Check.That(guest.Location == new Point(20, 17), "人物落点不符");
        BothAt(high, 23, 18);
        await Place(guest, 24, 18, token);
        await Page("@Mixed", "MIXED");
        await guest.Expect<S.MapChanged>(token, p => p.FileName == "regression" && p.Location == new Point(21, 17));
        BothAt(high, 20, 17);
        BothAt(fixedId, 23, 19);
        Check.That(guest.Location == new Point(21, 17) && caster.Location == new Point(20, 18),
            "五向混合吸附覆盖了先落位的目标，或移动了施法者");

        await Place(guest, 15, 15, token);
        await Page("@Safe", "SAFE");
        Check.That(guest.Location == new Point(15, 15) && guest.Gold == money && guest.Credit == credit,
            "安全区角色被拉走或货币发生变化");
        await Place(guest, 24, 18, token);
        await guest.Chat("@GAMEMASTER", token);
        await guest.Expect<S.Chat>(token, p => p.Message is "Normal Mode." or "普通模式。");
        // This test needs a fighting monster, not a race between random initial search and roam times.
        // The adjacent non-GM character issues a real taunt. It must not move the monster.
        await ScriptMessage(guest, await OpenGuide(guest, token), "@Combat", "QA-PULL-COMBAT", token);
        await caster.Ping(token);
        await guest.Ping(token);
        uint active = ObjectAt("QaPullActive", 25, 18);
        foreach (var client in new[] { caster, guest })
        {
            var hit = await client.Expect<S.ObjectAttack>(token, p => p.ObjectID == active);
            Check.That(hit.Location == new Point(25, 18) &&
                hit.Direction == Functions.DirectionFromPoint(hit.Location, guest.Location),
                "交战过滤前应从原格朝相邻玩家真实出手");
        }
        await Page("@Idle", "IDLE");
        BothAt(active, 25, 18);
        await Page("@Force", "FORCE");
        BothAt(active, 20, 18);
        await Page("@Fill", "FILL");
        var occupied = new HashSet<Point> { new(21, 17), new(21, 18), new(19, 18), new(19, 17), new(22, 19) };
        foreach (var client in new[] { caster, guest })
        {
            var group = client.Monsters.Values.Where(m => m.Name == "QaPullRow").ToArray();
            Check.That(group.Length == 5 && occupied.SetEquals(group.Select(m => m.Location)),
                $"五向满位不符 {client.Name}：{string.Join(" / ", group.Select(m => m.Location))}");
        }
        BothAt(high, 20, 17);
        return "双端核对坐标、编号、标记、血量、上限、等级、交战过滤、同点与五向满位、人物保护和清理无掉落。";

        async Task Page(string route, params string[] expected)
        {
            await caster.Select(await OpenGuide(caster, token), route, token);
            foreach (string value in expected)
            {
                var packet = await caster.Expect<S.Chat>(token, p => p.Message.StartsWith("QA-PULL-", StringComparison.Ordinal));
                Check.That(packet.Message == "QA-PULL-" + value, $"{route} 实际 {packet.Message}，预期 {value}");
            }
            await caster.Ping(token);
            await guest.Ping(token);
        }

        uint ObjectAt(string name, int x, int y)
        {
            uint id = caster.Monsters.Values.Single(m => m.Name == name && m.Location == new Point(x, y)).ObjectID;
            BothAt(id, x, y);
            return id;
        }

        void BothAt(uint id, int x, int y)
        {
            foreach (var client in new[] { caster, guest })
            {
                Check.That(client.Monsters.TryGetValue(id, out var m) && m.Location == new Point(x, y),
                    $"{client.Name} 的怪物 {id} 实际坐标 {m?.Location}，预期 {x},{y}");
            }
        }
    }
}
