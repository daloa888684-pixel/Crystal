using System.Drawing;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(225, "副本次数、加时、独立击杀与结算脚本")]
    public static async Task<string> DungeonCommands(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "副本命令"));
        await lab.Start(port, token, "dungeon-commands");
        ulong prize;
        using (var a = await Join(1, port, true, token))
        using (var b = await Join(2, port, true, token))
        {
            await Marker(a, "@Outside", "OUT:0:2");
            await Marker(b, "@Outside", "OUT:0:2");
            string count = await Read(a, "@Count");
            await Marker(a, "@Reset", "RESET");
            await Marker(b, "@One", "ONE");
            uint first = await Enter(a, 1);
            uint second = await Enter(b, 2);
            Check.That(first != second, "同名独立实例共用怪物对象");
            await Marker(a, "@Time", "TIME");
            await a.Expect<S.DungeonTimer>(token, p => p.Show && !p.Finished && p.SecondsLeft is > 180 and <= 240);
            string time = await Read(a, "@Huge");
            Check.That(count == "COUNT:2" && time.StartsWith("HUGE:", StringComparison.Ordinal) &&
                int.TryParse(time[5..], out var left) && left is > 3000180 and <= 3000240,
                $"设置次数 2 后非法输入读回 {count}。300 万秒加时后读回 {time}");
            await a.Expect<S.DungeonTimer>(token, p => p.SecondsLeft is > 3000180 and <= 3000240);
            await Marker(a, "@Back", "BACK");
            await a.Expect<S.DungeonTimer>(token, p => p.SecondsLeft is > 180 and <= 240);
            await b.Ping(token);
            Check.That(!b.HasBuffered<S.DungeonTimer>(t => t.SecondsLeft > 180), "其他实例的计时被改变");

            for (int attempt = 0; attempt < 6; attempt++)
            {
                await a.Ping(token);
                var target = a.Monsters[first].Location;
                if (Functions.MaxDistance(a.Location, target) <= 1) break;
                await Step(a, () => Functions.PointMove(a.Location, Functions.DirectionFromPoint(a.Location, target), 1), token);
                await Task.Delay(450, token);
            }
            await Task.Delay(700, token);
            await a.Ping(token);
            Point mob = a.Monsters[first].Location;
            Check.That(Functions.MaxDistance(a.Location, mob) == 1, $"副本内击杀距离异常 {a.Location} {mob}");
            await Swing(a, Functions.DirectionFromPoint(a.Location, mob), token);
            await a.Expect<S.ObjectDied>(token, p => p.ObjectID == first);
            await Marker(a, "@Killed", "KILLED");
            await Marker(b, "@Inside", "IN:2:0:180");
            await Marker(a, "@Win", "WIN:1:S");
            await Result(a, 0, "S", 1);
            prize = (await a.Expect<S.GainedItem>(token, p => p.Item.ItemIndex == Fixture.Potion)).Item.UniqueID;
            await Marker(a, "@Pass", "PASS");
            await Marker(b, "@Lose", "LOSS:失败:F");
            await Result(b, 2, "F", 0);
            await Marker(b, "@Fail", "FAIL");
            await Exit(a, "OUT:1:1");
            await Exit(b, "BLOCK:2:0");
            await Marker(b, "@Limit", "LIMIT");
            foreach (var user in new[] { a, b })
            {
                await user.Ping(token);
                Check.That(!user.HasBuffered<S.DungeonResult>(_ => true) && !user.HasBuffered<S.GainedItem>(_ => true)
                    && !user.HasBuffered<S.Chat>(p => p.Message.StartsWith("QA-TOWER:", StringComparison.Ordinal)),
                    user.Name + " 重复结算、错误奖励或分支越界");
            }
        }
        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using var x = await Join(1, port, false, token);
        using var y = await Join(2, port, false, token);
        await Marker(x, "@Outside", "OUT:1:1");
        await Marker(y, "@Outside", "BLOCK:2:0");
        await Marker(y, "@Limit", "LIMIT");
        Check.That(!y.HasBuffered<S.DungeonTimer>(p => p.Show) && x.Bag.ContainsKey(prize) && !y.Bag.ContainsKey(prize) &&
            x.Bag.Values.Count(i => i.ItemIndex == Fixture.Potion) == 2 && y.Bag.Values.Count(i => i.ItemIndex == Fixture.Potion) == 1,
            "日限、奖励归属或数量重启不一致");
        await Marker(x, "@Long", "START:长塔:1");
        await x.Expect<S.DungeonTimer>(token, p => p.Name == "长塔" && !p.Finished && p.SecondsLeft is > 2999990 and <= 3000000);
        await Marker(x, "@LongCount", "LONG-MAX");
        await Marker(x, "@Lose", "LOSS:失败:F");
        await x.Expect<S.DungeonResult>(token, p => p.Name == "长塔" && p.StaySeconds == 3000000 && p.Result == 2);
        await x.Expect<S.DungeonTimer>(token, p => p.Finished && p.SecondsLeft is > 2999990 and <= 3000000);
        await Exit(x, "OUT:1:1");
        return "两个独立实例同图异怪，次数、满额限制、300 万秒加减时、真实击杀 1/0、评级 S/F、重复操作只结算一次，主动退出与重启后原编号和次数通过";

        async Task<string> Read(Bot who, string page)
        {
            await Task.Delay(275, token);
            await who.Select(await OpenGuide(who, token), page, token);
            var msg = await who.Expect<S.Chat>(token, c => c.Message.StartsWith("QA-TOWER:", StringComparison.Ordinal));
            return msg.Message["QA-TOWER:".Length..];
        }
        async Task Marker(Bot who, string page, string expected)
        {
            string actual = await Read(who, page);
            Check.That(actual == expected, $"{who.Name}{page} 应为 {expected}，实际 {actual}");
        }
        async Task<uint> Enter(Bot who, int number)
        {
            await Marker(who, "@Enter", "START:验收塔:1");
            await who.Expect<S.DungeonTimer>(token, p => p.Show && p.Name == "验收塔" &&
                p.SecondsLeft is > 170 and <= 180 && !p.Finished);
            await Marker(who, "@Inside", $"IN:{number}:0:180");
            await who.Until(() => who.Monsters.Values.Any(m => m.Name == "验收鸡" && !m.Dead), token);
            return who.Monsters.Values.Single(m => m.Name == "验收鸡" && !m.Dead).ObjectID;
        }
        async Task Result(Bot who, byte code, string grade, int kills)
        {
            var result = await who.Expect<S.DungeonResult>(token);
            Check.That(result.Name == "验收塔" && result.Result == code && result.Grade == grade &&
                result.Kills == kills && result.ShowPanel && result.StaySeconds == 90, "结算面板与脚本不一致");
            await who.Expect<S.DungeonTimer>(token, p => p.Finished && p.Show && p.SecondsLeft is > 0 and <= 90);
        }
        async Task Exit(Bot who, string expected)
        {
            await Task.Delay(275, token);
            await who.Select(await OpenGuide(who, token), "@Exit", token);
            await who.Expect<S.DungeonTimer>(token, p => !p.Show);
            await who.Until(() => who.Location == new Point(16, 16), token);
            await Marker(who, "@Outside", expected);
        }
    }
}
