using System.Collections.Concurrent;
using System.Reflection;
using Server.MirEnvir;
using S = ServerPackets;

namespace Regression;

internal sealed class LongBuffProfile : FixtureProfile
{
    public override string Name => "long-buffs";
    public override void World(Envir world)
    {
        Role(world, 1, false, 20);
        world.SaveAccounts();
    }
    public override void Scripts() => GuideScript(
        "[@Main]\n#SAY\n<开始/@Give>\n\n[@Give]\n#ACT\nGIVEBUFF Impact 2592000 1 0 0\nGIVEBUFF Magic 60 1 0 0\nLOCALMESSAGE \"QA-GIVEN\" System\n");
}

internal static partial class Scenarios
{
    [Scenario(1413, "一个月的状态和多线程编号")]
    public static async Task<string> LongBuffs(string root, string evidence, CancellationToken token)
    {
        string report = Path.Combine(evidence, "长时间状态");
        await using (var lab = new Lab(root, report))
        {
            await lab.Start(Lab.FirstPort, token, "long-buffs");
            using var player = await Join(1, Lab.FirstPort, false, token);
            await player.Select(await OpenGuide(player, token), "@Give", token);
            var month = await player.Expect<S.AddBuff>(token, packet => packet.Buff.Type == BuffType.Impact);
            var minute = await player.Expect<S.AddBuff>(token, packet => packet.Buff.Type == BuffType.Magic);
            Check.That(month.Buff.ExpireTime is > 2_591_000_000 and <= 2_592_000_000, $"30 天的状态剩 {month.Buff.ExpireTime} 毫秒");
            Check.That(minute.Buff.ExpireTime is > 50_000 and <= 60_000, $"1 分钟的状态剩 {minute.Buff.ExpireTime} 毫秒");
        }
        await using (var sample = new Lab(root, Path.Combine(evidence, "编号")))
            await sample.Start(Lab.FirstPort, token, "storage-Counters");
        string[] rows = await File.ReadAllLinesAsync(Path.Combine(evidence, "编号", "编号.txt"), token);
        Check.That(rows.Length == 3 && rows.All(row => row.StartsWith("通过 ", StringComparison.Ordinal)), string.Join("；", rows));
        return "脚本给 30 天的状态按 30 天算，短的不变；八个线程一起取对象编号和物品编号都不重复";
    }

    internal static void RulesCounters(Envir world, string report)
    {
        var rows = new List<string>();
        const int workers = 8, each = 100_000;
        RecordContinuity(rows, "对象编号", () =>
        {
            var seen = new uint[workers][];
            Parallel.For(0, workers, new ParallelOptions { MaxDegreeOfParallelism = workers }, i =>
                seen[i] = Enumerable.Range(0, each).Select(_ => world.ObjectID).ToArray());
            int distinct = seen.SelectMany(ids => ids).Distinct().Count();
            Check.That(distinct == workers * each, $"重复 {workers * each - distinct} 个");
        });
        RecordContinuity(rows, "物品编号", () =>
        {
            var info = world.ItemInfoList[0];
            var ids = new ConcurrentBag<ulong>();
            Parallel.For(0, workers, new ParallelOptions { MaxDegreeOfParallelism = workers }, _ =>
            {
                var own = new ulong[each / 10];
                for (int i = 0; i < own.Length; i++) own[i] = world.CreateFreshItem(info).UniqueID;
                foreach (ulong id in own) ids.Add(id);
            });
            Check.That(ids.Distinct().Count() == ids.Count, $"重复 {ids.Count - ids.Distinct().Count()} 个");
        });
        RecordContinuity(rows, "跨服来客的物品编号", () =>
        {
            var assign = typeof(Envir).Assembly.GetTypes().Single(type => type.Name == "CrossSiege")
                .GetMethod("AssignVisitorItemId", BindingFlags.Static | BindingFlags.NonPublic)!.CreateDelegate<Action<UserItem>>();
            var info = world.ItemInfoList[0];
            var ids = new ulong[workers][];
            Parallel.For(0, workers, new ParallelOptions { MaxDegreeOfParallelism = workers }, i =>
            {
                var item = new UserItem(info);
                ids[i] = new ulong[each];
                for (int n = 0; n < each; n++)
                {
                    assign(item);
                    ids[i][n] = item.UniqueID;
                }
            });
            int distinct = ids.SelectMany(own => own).Distinct().Count();
            Check.That(distinct == workers * each, $"重复 {workers * each - distinct} 个");
        });
        File.WriteAllLines(Path.Combine(report, "编号.txt"), rows);
    }
}
