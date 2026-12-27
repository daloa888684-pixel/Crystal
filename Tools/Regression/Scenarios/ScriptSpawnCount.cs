using System.Text;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1601, "脚本刷怪在墙多的地方也不少刷")]
    public static async Task<string> ScriptSpawnCount(string root, string evidence, CancellationToken token)
    {
        const int middle = 60, reach = 12;
        (int X, int Y)[] open = [(50, 50), (55, 62), (60, 70), (66, 52), (70, 66), (71, 49)]; // 625 格里只有这 6 格能站
        await using var lab = new Lab(root, Path.Combine(evidence, "刷怪"));
        await StartWithScripts(lab, "main", token, node =>
        {
            string file = Directory.GetFiles(node, "regression.map", SearchOption.AllDirectories).Single();
            byte[] map = File.ReadAllBytes(file);
            int height = BitConverter.ToInt16(map, 2);
            for (int x = middle - reach; x <= middle + reach; x++)
                for (int y = middle - reach; y <= middle + reach; y++)
                    if (!open.Contains((x, y))) map[52 + (x * height + y) * 12 + 1] = 0x80;
            File.WriteAllBytes(file, map);

            string Spawn(string page, int x, int y, int range, int count) => $"""
                [@{page}]
                #IF
                #ACT
                GETMAPMONCOUNT regression 1 N$以前
                MONGENEX regression {x} {y} RegressionHen {range} {count}
                GETMAPMONCOUNT regression 1 N$现在
                CALC N$现在 - <$STR(N$以前)>
                LOCALMESSAGE "QA-SPAWN:<$STR(N$现在)>" System


                """;
            WriteNpc(node, "RegressionGuide", "[@Main]\n#SAY\n首页内容\n<一/@Few> <二/@Again> <三/@Wall> <四/@Wide>\n\n"
                + Spawn("Few", middle, middle, reach, 5) + Spawn("Again", middle, middle, reach, 4)
                + Spawn("Wall", 61, 61, 0, 3) + Spawn("Wide", 30, 60, 8, 40));
        });
        using (var bot = await Join(1, Lab.FirstPort, true, token))
        {
            int few = await Count("@Few"), rest = await Count("@Again");
            Check.That(few == 5 && rest == 1, $"6 格能站：要 5 只刷了 {few} 只，再要 4 只刷了 {rest} 只，应当是 5 和 1");
            Check.That(await Count("@Wall") == 0, "全是墙的地方不该刷出来");
            Check.That(await Count("@Wide") == 40, "空地上 40 只没有刷齐");

            async Task<int> Count(string page)
            {
                await Task.Delay(400, token);
                await bot.Select(await OpenGuide(bot, token), page, token);
                string said = (await bot.Expect<S.Chat>(token, x => x.Message.StartsWith("QA-SPAWN:", StringComparison.Ordinal))).Message;
                return int.Parse(said["QA-SPAWN:".Length..]);
            }
        }
        await lab.Stop();
        string log = string.Join('\n', Directory.GetFiles(evidence, "*.log", SearchOption.AllDirectories).Select(x => File.ReadAllText(x, Encoding.UTF8)));
        Check.That(log.Contains("周围 0 格没有能站的地方，一只也没刷出来", StringComparison.Ordinal), "没地方站时日志里没有说");
        return "625 格里只有 6 格能站，要 5 只就是 5 只，再要 4 只只补最后 1 格；全是墙时日志里说清楚；空地 40 只刷齐";
    }
}
