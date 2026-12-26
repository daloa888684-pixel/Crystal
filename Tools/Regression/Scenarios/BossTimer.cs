using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(254, "首领刷新面板、存活条件与倒计时脚本")]
    public static async Task<string> BossTimeChecks(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "首领倒计时"));
        await lab.Start(port, token, "qa-boss-timer");
        using var a = await Join(1, port, true, token);
        using var b = await Join(2, port, true, token);
        var errors = new List<string>();
        await a.Until(() => a.Monsters.Values.Any(m => m.Name == "验收鸡" && !m.Dead),token);
        await Inspect(a,true);
        await Inspect(b,true);
        await DefeatFixtureChicken(a,token);
        await Inspect(b,false);
        await Place(a,18,15,token);
        await Inspect(a,false);
        await Select(b,"@External");
        Check.That(await Next(b) == "IN" && await Next(b) == "OUT", "外部页取值或返回错误");
        await Select(b,"@BUYNEW");
        var goods = await b.Expect<S.NPCGoods>(token);
        Check.That(goods.List.Select(x => x.ItemIndex).Order().SequenceEqual(new[] { Fixture.Potion, 51 }),
            "商品列表应只含唯一中文名和唯一内部名 " + string.Join("/", goods.List.Select(x => x.ItemIndex)));
        Check.That(errors.Count == 0, string.Join(" / ", errors));
        string[] source = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory,"Fixtures","BossTimer.txt"));
        await lab.Stop();
        var logs = File.ReadAllLines(Path.Combine(evidence, "首领倒计时", $"server-{port}.log"));
        void Log(string file, int line, string reason, int count = 1)
        {
            string location = $"{file}｜第 {line} 行｜";
            var hits = logs.Where(s => s.Contains("脚本报错｜") && s.Contains(location)).ToArray();
            Check.That(hits.Length == count && hits.All(s => s.Contains(reason, StringComparison.Ordinal)),
                $"日志应在 {location} 含 {reason} 共 {count} 条，实际 {hits.Length} 条 {string.Join("/", hits)}");
        }
        void Here(string script, string reason, int count = 1) =>
            Log("RegressionGuide.txt", Array.IndexOf(source,script) + 1,reason,count);
        Here("同名药水 1", "重名");
        Here("失踪的货物 1", "找不到物品");
        Here("RegressionSword -1", "数量非法");
        Here("RegressionSword 65536", "越界");
        Here("CHKBOSSTIME 验收鸡 >", "参数不完整");
        Here("CHECKBOSSALIVE", "参数不完整");
        Here("CHECKBOSSTIME", "参数不完整");
        Here("CHKBOSSALIVE", "参数不完整");
        Here("CHKBOSSALIVE 验收鸡 绝无此图", "找不到", 4);
        Here("CHKBOSSTIME 验收鸡 != 文字", "非法", 4);
        Here("错误权重 无效行", "权重");
        Here("NOT CHECKBOSSALIVE", "参数不完整");
        Here("CHKBOSSTIME 验收鸡 >= 9223372036854775808", "越界", 4);
        Here("CHECKBOSSTIME 绝无此怪 = -1", "找不到", 4);
        Here("-1", "物品类型编号");
        Here("12345", "物品类型编号");
        Here("失踪的配方物品", "找不到物品");
        Here("-2147483648", "任务编号非法");
        Here("12345678", "找不到任务");
        Log("QaBossInclude.txt", 6, "秒数");
        Log("QaBossInsert.txt", 8, "不需要参数");
        Log("QaBossRoutine.txt", 5, "秒数");
        return "击杀前后两端分别核对 NPC 面板、别名、存活、六种比较、缺图缺怪、参数缺失、错误秒数，以及最近击杀人和刷新倒计时。复核 22 个出错位置、三种外部引用及重名商品";

        async Task Inspect(Bot actor, bool alive)
        {
            string bits = alive ? "1111001100000000000" : "0000111010000000000";
            await Select(actor,"@Query");
            for(int i=0; i<bits.Length; i++)
            {
                var actual = await Next(actor);
                if (actual != $"{i}={bits[i]}") errors.Add($"{actor.Name} 存活 {alive} 条件 {i} 实际 {actual} 要 {bits[i]}");
            }
            await Select(actor,"@Clock");
            var list = await actor.Expect<S.BossTimerList>(token);
            Check.That(list.Open && list.Rows.Count == 1 && list.Title == "验收首领", "打开、标题或名单错误");
            var row = list.Rows.Single();
            var killer = alive ? "" : a.Name;
            Check.That(row.Name == "演示首领" && row.Alive == (alive ? 1 : 0) &&
                (alive ? row.RemainSeconds == 0 : row.RemainSeconds > 0) && row.Killer == killer &&
                (alive ? row.LastDeath.Length == 0 : row.LastDeath.Length > 0),
                $"面板 {row.Name} 数量 {row.Alive} 等待 {row.RemainSeconds} 击杀 {row.Killer} {row.LastDeath}");
            await Select(actor,"@Missing");
            var msg = await Next(actor);
            var fields = msg.Split('|');
            Check.That(fields.Length == 4 && fields[0] == "标签" && fields[2] == killer && fields[3] == "-1" &&
                long.TryParse(fields[1],out var seconds) && (alive ? seconds == 0 : seconds > 0 && seconds <= row.RemainSeconds),
                "查询标签 " + msg);
        }

        async Task Select(Bot actor, string key)
        {
            await Task.Delay(225,token);
            await actor.Select(await OpenGuide(actor, token), key, token);
        }

        async Task<string> Next(Bot actor)
        {
            const string prefix = "QA-BOSS:";
            var got = await actor.Expect<S.Chat>(token, x => x.Message.StartsWith(prefix,StringComparison.Ordinal));
            return got.Message[prefix.Length..];
        }
    }
}