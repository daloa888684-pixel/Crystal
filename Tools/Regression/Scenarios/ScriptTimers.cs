using System.Reflection;
using System.Text.Json.Nodes;
using Server;
using Server.MirEnvir;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1013, "定时页的时间和每天第一次上线")]
    public static async Task<string> ScriptTimers(string root, string evidence, CancellationToken token)
    {
        const BindingFlags hidden = BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic;
        var due = typeof(Robot).GetMethod("Due", hidden);
        Check.That(due != null, "没有按分钟查定时页的方法");
        var page = typeof(Robot).GetField("Page", hidden);
        string[] all = ["[@_TIME(#,#,20,#,#)]", "[@_TIME(#,#,20,30,#)]", "[@_TIME(#,#,#,15,#)]", "[@_TIME(#,#,#,#,星期一)]",
            "[@_TIME(#,#,9,0,星期天)]", "[@_TIME(#,1,#,#,#)]", "[@_TIME(#,#,#,#,Friday)]"];
        Robot.Clear();
        try
        {
            foreach (string name in all) Robot.AddRobot(name);
            foreach (string name in new[] { "[@_TIME(#,#,9,0,星期八)]", "[@_TIME(#,#,25,0,#)]", "[@_TIME(#,#,9,0,周末)]" }) Robot.AddRobot(name);
            var runs = all.ToDictionary(name => name, _ => new List<DateTime>());
            var start = new DateTime(2027, 3, 1); // 星期一，也是 1 号
            void Visit(DateTime at)
            {
                foreach (object robot in (System.Collections.IEnumerable)due.Invoke(null, [at])) runs[(string)page.GetValue(robot)].Add(at);
            }
            for (DateTime at = start; at < start.AddDays(7); at = at.AddSeconds(at.Date == start.AddDays(2) ? 61 : 20)) Visit(at); // 第三天查得慢
            int[] times = all.Select(name => runs[name].Count).ToArray();
            Check.That(times.SequenceEqual([7, 7, 168, 1, 1, 1, 1]), "一周里每页跑的次数不对：" + string.Join("、", times));

            foreach (var list in runs.Values) list.Clear();
            Visit(start.AddDays(7).AddHours(19).AddMinutes(55));
            foreach (var list in runs.Values) list.Clear();
            Visit(start.AddDays(7).AddHours(20).AddMinutes(4)); // 卡了 9 分钟
            Check.That(runs[all[0]].Count == 1, "卡住漏掉的 20:00 没有补上");
            Visit(start.AddDays(7).AddHours(20).AddMinutes(55)); // 停了 51 分钟，只补最近 10 分钟
            Check.That(runs[all[1]].Count == 0, "过了很久的不该补");
        }
        finally { Robot.Clear(); }

        await using var lab = new Lab(root, Path.Combine(evidence, "每天"));
        await StartWithScripts(lab, "main", token, node =>
        {
            WriteNpc(node, Settings.DefaultNPCFilename, "[@_Daily]\n#ACT\nLOCALMESSAGE \"QA-DAY:每天\" System\n\n[@_Login]\n#ACT\nLOCALMESSAGE \"QA-DAY:上线\" System\n");
            WriteNpc(node, "RegressionGuide", """
                [@Main]
                #SAY
                首页内容
                <时间/@Hour>

                [@Hour]
                #IF
                HOUR >= 0
                HOUR < 24
                MIN <= 59
                NOT HOUR > 23
                NOT HOUR => 0
                #ACT
                LOCALMESSAGE "QA-DAY:不对" System
                #IF
                HOUR >= 0
                HOUR < 24
                MIN <= 59
                NOT HOUR > 23
                #ACT
                LOCALMESSAGE "QA-DAY:对" System
                """);
        });
        using (var bot = await Join(1, Lab.FirstPort, true, token))
        {
            Check.That(await Days(bot) == 0, "没有记录的第一天不该补发");
            await bot.Select(await OpenGuide(bot, token), "@Hour", token);
            string said = (await bot.Expect<S.Chat>(token, x => x.Message.StartsWith("QA-DAY:", StringComparison.Ordinal))).Message;
            Check.That(said == "QA-DAY:对", "HOUR、MIN 带比较符的结果不对：" + said);
        }
        await lab.Stop();
        string file = Path.Combine(lab.NodeDirectory(Lab.FirstPort), "Server.MirScriptVars.json");
        var saved = JsonNode.Parse(File.ReadAllText(file));
        var marks = saved["Players"].AsObject().Select(entry => entry.Value["Int"]?.AsObject()).Where(bag => bag?.ContainsKey("@每日触发日期") == true).ToList();
        Check.That(marks.Count == 1, "没有记下今天的日期");
        marks[0]["@每日触发日期"] = 20200101;
        File.WriteAllText(file, saved.ToJsonString());
        await lab.Start(Lab.FirstPort, token, "resume-node");
        using (var bot = await Join(1, Lab.FirstPort, false, token)) Check.That(await Days(bot) == 1, "昨天跑过，今天第一次上线应当跑一次");
        await Task.Delay(1500, token);
        using (var bot = await Join(1, Lab.FirstPort, false, token)) Check.That(await Days(bot) == 0, "同一天第二次上线不该再跑");
        await lab.Stop();
        await lab.Start(Lab.FirstPort, token, "resume-node");
        using (var bot = await Join(1, Lab.FirstPort, false, token)) Check.That(await Days(bot) == 0, "重开以后同一天不该再跑");
        return "7 种定时写法一周里次数都对，漏掉的补 10 分钟以内的；每天第一次上线重开服务端也不漏不重";

        async Task<int> Days(Bot bot)
        {
            await bot.Expect<S.Chat>(token, x => x.Message == "QA-DAY:上线");
            await Task.Delay(1500, token);
            await bot.Ping(token);
            int count = 0;
            while (bot.HasBuffered<S.Chat>(x => x.Message == "QA-DAY:每天"))
            {
                await bot.Expect<S.Chat>(token, x => x.Message == "QA-DAY:每天");
                count++;
            }
            return count;
        }
    }
}
