using System.Diagnostics;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(195, "M2 Robot 定时脚本整页保存、时点保留和重启")]
    public static async Task<string> RobotScheduleReload(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "Robot定时脚本"));
        await lab.Start(Lab.FirstPort, token, "m2-robot-schedules");
        using var first = await Join(1, Lab.FirstPort, true, token);
        using var second = await Join(2, Lab.FirstPort, true, token);
        string environment = Path.Combine(lab.NodeDirectory(Lab.FirstPort), "Envir");
        string draft = Path.Combine(environment, "QaRobotDraft.txt");
        string script = Path.Combine(environment, "Robot_def", "RobotManage.txt");

        Check.That(!File.Exists(script), "空底板应默认关闭新 Robot 页");
        await Save("旧");
        await Task.Delay(TimeSpan.FromSeconds(8), token);
        await first.Ping(token);
        await second.Ping(token);
        Check.That(!first.HasBuffered<S.Chat>(IsRobotMessage) && !second.HasBuffered<S.Chat>(IsRobotMessage),
            "只保存就执行了 Robot 定时页");
        await Reload();
        await ReceiveOnBoth(first, second, "旧");

        var gap = Stopwatch.StartNew();
        await Task.Delay(TimeSpan.FromSeconds(4), token);
        await Save("新");
        await Reload();
        await ReceiveOnBoth(first, second, "新");
        Check.That(gap.Elapsed.TotalSeconds < 9.5, $"修改同一个任务的正文重置了定时，实测间隔 {gap.Elapsed.TotalSeconds:F2} 秒");

        string saved = File.ReadAllText(script);
        File.WriteAllText(script, saved.Replace("@公告", "@未配置", StringComparison.Ordinal)
            .Replace("[@未配置]", "[@公告]", StringComparison.Ordinal));
        await lab.RequestConfiguration(Lab.FirstPort, "robot-schedules", "重读设置失败（RobotSchedules）", token);
        await ReceiveOnBoth(first, second, "新");
        File.WriteAllText(script, saved);

        first.Dispose();
        second.Dispose();
        await lab.Stop();
        await lab.Start(Lab.FirstPort, token, "resume-node");
        using var afterA = await Join(1, Lab.FirstPort, false, token);
        using var afterB = await Join(2, Lab.FirstPort, false, token);
        await ReceiveOnBoth(afterA, afterB, "新");
        Check.That(File.ReadAllText(script) == saved, "重启改写了 Robot 设置或脚本");
        return "双账号验证默认关闭、保存后等待明确重读、改正文保留下次时点、非法更新保留旧规则和重启后自动执行。";

        async Task Save(string version)
        {
            File.WriteAllText(draft, $"""
                #AutoRun NPC SEC 7 @公告
                #AutoRun NPC MIN 30 @备用
                #AutoRun NPC HOUR 2 @备用
                #AutoRun NPC DAY 1 @备用
                #AutoRun NPC RUNONWEEK 7:3:04 @备用

                [@公告]
                #ACT
                GLOBALMESSAGE "QA-ROBOT-{version}" System

                [@备用]
                #ACT
                GLOBALMESSAGE "QA-ROBOT-备用" System
                """);
            await lab.RequestConfiguration(Lab.FirstPort, "robot-schedules-save", "QA-ROBOT-SAVED", token);
        }

        Task Reload() => lab.RequestConfiguration(Lab.FirstPort, "robot-schedules", "Robot 定时脚本已重读。", token);
        static bool IsRobotMessage(S.Chat packet) => packet.Message.StartsWith("QA-ROBOT-", StringComparison.Ordinal);
        async Task ReceiveOnBoth(Bot a, Bot b, string version)
        {
            foreach (var bot in new[] { a, b })
            {
                var packet = await bot.Expect<S.Chat>(token, IsRobotMessage);
                Check.That(packet.Message == $"QA-ROBOT-{version}" && packet.Type == ChatType.System,
                    $"定时脚本实际消息 {packet.Message}，应为 {version}");
            }
        }
    }
}
