namespace Regression;

internal static partial class Scenarios
{
    [Scenario(178, "M2 弹出说明颜色保存与重启回读")]
    public static async Task<string> M2HintBackground(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "M2弹出说明颜色"));
        const int port = Lab.FirstPort;
        await lab.Start(port, token, "m2-hint-background");
        using (var first = await Join(1, port, true, token))
        using (var second = await Join(2, port, true, token))
        {
            await OpenGuide(first, token);
            await OpenGuide(second, token);
            await lab.RequestConfiguration(port, "m2-hint-background-save", "QA-M2-HINT-SAVED", token);
        }
        await lab.Stop();

        var ini = new InIReader(Path.Combine(lab.NodeDirectory(port), "Configs", "Setup.ini"));
        Check.That(ini.ReadString("M2Appearance", "HintBackground", "", false) == "#2854AB", "M2 背景颜色写盘不一致");
        await lab.Start(port, token, "resume-node");
        using var resumedFirst = await Join(1, port, false, token);
        using var resumedSecond = await Join(2, port, false, token);
        await lab.RequestConfiguration(port, "m2-hint-background-read", "QA-M2-HINT-RESTARTED", token);
        await OpenGuide(resumedFirst, token);
        await OpenGuide(resumedSecond, token);
        return "复核空值原色、合法色值标准化、非法值拒绝、配置落盘和重启读回，两客户端均能登录并打开演示 NPC";
    }
}
