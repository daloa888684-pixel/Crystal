using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(256, "发放、检查、回收物品按原文件报错")]
    public static async Task<string> VerifyGrantErrors(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        string dir = Path.Combine(evidence, "发物品和检查");
        await using var lab = new Lab(root, dir);
        await lab.Start(port, token, "grant-errors");
        ulong[] saved;
        using (var first = await Join(1, port, true, token))
        using (var second = await Join(2, port, true, token))
        {
            foreach (var actor in new[] { first, second })
            {
                var before = actor.Bag.Keys.Order().ToArray();
                await Page(actor, "@Missing", "REJECT");
                await Page(actor, "@Invalid", "REJECTED:00000");
                Check.That(before.Length == 2 && before.SequenceEqual(actor.Bag.Keys.Order()) &&
                    actor.Credit == 0 && actor.Gold == Fixture.StartingGold &&
                    !actor.HasBuffered<S.GainedItem>(_ => true) && !actor.HasBuffered<S.DeleteItem>(_ => true),
                    $"{actor.Name} 非法参数改变物品、元宝或金币");
                await Page(actor, "@Real", "GOOD:1");
                await Page(actor, "@Reverse", "READ");
                Check.That(actor.Bag.Count == 2 && actor.Bag.Values.All(t => t.ItemIndex == Fixture.Sword && t.Count == 1) &&
                    actor.Bag.Values.Count(t => t.CurrentDura == 3000) == 1 && before.Intersect(actor.Bag.Keys).Count() == 1,
                    $"{actor.Name} 合法收发或来源持久错误");
            }
            saved = first.Bag.Keys.Concat(second.Bag.Keys).Order().ToArray();
            Check.That(saved.Distinct().Count() == 4, "两个角色物品编号重复");
        }
        await lab.Stop();
        var lines = File.ReadAllLines(Path.Combine(dir, $"server-{port}.log"))
            .Where(s => s.Contains("脚本报错｜") && s.Contains("RegressionGuide.txt｜")).ToArray();
        var source = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Fixtures", "GrantErrors.txt"));
        var expect = new Dictionary<int,string>
        {
            [7]="CHECKITEM", [15]="重名", [19]="找不到物品", [23]="数量", [27]="持久",
            [33]="名称", [34]="BIND", [35]="EXPIRE", [36]="属性", [37]="数量", [38]="重名",
            [39]="找不到物品", [40]="重名", [41]="找不到物品", [42]="持久", [43]="时间",
            [44]="TAKEITEM", [45]="持久", [46]="找不到物品", [47]="重名", [48]="数量",
            [49]="重名", [50]="找不到物品", [51]="通配符", [52]="数量", [53]="奖励"
        };
        foreach (var (row, reason) in expect)
        {
            int times = row is 7 or 33 or 44 ? 1 : 2;
            string address = $"RegressionGuide.txt｜第 {row} 行｜{source[row-1].Split(' ')[0]}｜";
            var matches = lines.Where(l => l.Contains(address)).ToArray();
            Check.That(matches.Length == times && matches.All(line => line.Split('｜')[^1].Contains(reason)),
                $"{address} 预期 {times} 条 {reason}，实报 {matches.Length}");
        }
        Check.That(lines.Length == expect.Count * 2 - 3, $"正常命令被误报，共 {lines.Length} 条");
        await lab.Start(port, token, "resume-node");
        using var a = await Join(1, port, false, token);
        using var b = await Join(2, port, false, token);
        await Page(a, "@Reverse", "READ");
        await Page(b, "@Reverse", "READ");
        Check.That(saved.SequenceEqual(a.Bag.Keys.Concat(b.Bag.Keys).Order()), "重开物品编号不符");
        return "两角色 26 个错误位置，3 条解析错误、23 条各执行两次。重名、未知、越界、NOT 不放行；正常给取后重启，两把旧武器与两把指定持久的新武器编号保持";

        async Task Page(Bot actor, string key, string expected)
        {
            await Task.Delay(200, token);
            await actor.Select(await OpenGuide(actor, token), key, token);
            var result = await actor.Expect<S.Chat>(token, p => p.Message.StartsWith("QA-GRANT:", StringComparison.Ordinal));
            Check.That(result.Message == "QA-GRANT:" + expected, $"{actor.Name} {key} 预期 {expected}，收到 {result.Message}");
            await actor.Ping(token);
            Check.That(!actor.HasBuffered<S.Chat>(m => m.Message.StartsWith("QA-GRANT:", StringComparison.Ordinal)), "多走分支");
        }
    }
}