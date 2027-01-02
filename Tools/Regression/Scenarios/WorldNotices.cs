using Server;
using S = ServerPackets;

namespace Regression;

internal sealed class WorldNoticeFixture : FixtureProfile
{
    public override string Name => "world-notices";

    public override void Scripts()
    {
        string path = Path.Combine(Settings.EnvirPath, "Robot_def", "RobotManage.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, """
            ;!RobotSchedulesEnabled=True
            #AutoRun NPC SEC 2 @全服通知

            [@全服通知]
            #ACT
            SENDCENTERMSG 254 252 "QA:定时大厅公告" 1 10
            SENDMOVEMSG 0 254 252 120 2 "QA:定时滚动公告"
            SENDCENTERMSG 254 252 "QA:按人发送" 0 20
            SENDCENTERMSG 254 252 "QA:带回调" 1 20 @禁用
            SENDCENTERMSG 254 252 "QA:颜色错误" 999 20
            SENDCENTERMSG 254 252 "QA:<$USERNAME>" 1 20

            [@禁用]
            #ACT
            GLOBALMESSAGE "QA:不应进入回调" System
            """);
    }
}

internal static partial class Scenarios
{
    [Scenario(1619, "Robot 中间公告和滚动公告只发全服")]
    public static async Task<string> WorldNoticeFlow(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "Robot公告"));
        const int port = Lab.FirstPort;
        await lab.Start(port, token, "world-notices");
        using var one = await Join(1, port, true, token, scriptNotices: true);
        using var two = await Join(2, port, true, token, scriptNotices: true);
        foreach (var viewer in new[] { one, two })
        {
            var center = await viewer.Expect<S.ScriptNotice>(token, packet => packet.Text == "QA:定时大厅公告");
            Check.That(center.Kind == S.ScriptNoticeKind.Center && center.Seconds == 10 && !center.Countdown, "中间公告样式或计时不符");
            var scroll = await viewer.Expect<S.ScriptNotice>(token, packet => packet.Text == "QA:定时滚动公告");
            Check.That(scroll.Kind == S.ScriptNoticeKind.Horizontal && scroll.ScreenY == 120 && scroll.Repetitions == 2,
                "滚动公告的位置或次数不符");
            Check.That(!viewer.HasBuffered<S.ScriptNotice>(notice => notice.Text.StartsWith("QA:", StringComparison.Ordinal) &&
                notice.Text is not ("QA:定时大厅公告" or "QA:定时滚动公告")), "收到未允许的公告");
        }
        await lab.Stop();
        string log = File.ReadAllText(Path.Combine(evidence, "Robot公告", $"server-{port}.log"));
        Check.That(log.Contains("RobotManage.txt｜第 7 行") && log.Contains("Robot 只支持"), "未记录不适用命令的脚本文件和行号");
        return "两名角色都收到中间与滚动包，样式、时长、位置、次数一致，个人公告、回调和玩家变量均未发送";
    }
}
