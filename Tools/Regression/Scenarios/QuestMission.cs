using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(190, "QMission 整页保存、重读和旧对话")]
    public static async Task<string> QuestMissionReload(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "QMission"));
        await lab.Start(Lab.FirstPort, token, "et-login");
        using var first = await Join(1, Lab.FirstPort, true, token);
        using var second = await Join(2, Lab.FirstPort, true, token);
        string environment = Path.Combine(lab.NodeDirectory(Lab.FirstPort), "Envir");
        string draft = Path.Combine(environment, "QaMissionDraft.txt");
        string script = Path.Combine(environment, "Market_Def", "QMission-0.txt");

        foreach (var bot in new[] { first, second })
            await bot.Expect<S.Chat>(token, packet => packet.Message == "QA-LOGIN-OLD");

        Check.That(!File.Exists(script), "空底板不应写入或开启 QMission");
        File.WriteAllText(draft, Mission("旧"));
        await lab.RequestConfiguration(Lab.FirstPort, "qmission-save", "QA-MISSION-SAVED", token);
        await first.Chat("@任务脚本 主线任务", token);
        await first.Ping(token);
        Check.That(!first.HasBuffered<S.NPCResponse>(packet => packet.Page.Contains("任务首页-旧")),
            "只保存就启用了 QMission");

        await lab.RequestConfiguration(Lab.FirstPort, "qmission", "QMission 任务脚本已重读", token);
        uint npc = (await first.Expect<S.NPCUpdate>(token)).NPCID;
        await Open(first, "旧");
        await Open(second, "旧");

        File.WriteAllText(draft, Mission("新"));
        await lab.RequestConfiguration(Lab.FirstPort, "qmission-save", "QA-MISSION-SAVED", token);
        await lab.RequestConfiguration(Lab.FirstPort, "qmission", "QMission 任务脚本已重读", token);
        await first.Select(npc, "@任务详情", token);
        await Reply(first, "任务详情-旧");
        await Open(second, "新");
        await second.Select(npc, "@任务详情", token);
        await Reply(second, "任务详情-新");

        string good = File.ReadAllText(script);
        File.WriteAllText(script, good + "\n#INSERT \"QaMissingMission.txt\"\n");
        await lab.RequestConfiguration(Lab.FirstPort, "qmission", "重读设置失败（QuestMission）", token);
        await Open(first, "新");
        await Open(second, "新");
        File.WriteAllText(script, good);

        first.Dispose();
        second.Dispose();
        await lab.Stop();
        await lab.Start(Lab.FirstPort, token, "resume-node");
        using var afterA = await Join(1, Lab.FirstPort, false, token);
        using var afterB = await Join(2, Lab.FirstPort, false, token);
        foreach (var bot in new[] { afterA, afterB })
        {
            await bot.Expect<S.Chat>(token, packet => packet.Message == "QA-LOGIN-OLD");
            await bot.Expect<S.Chat>(token, packet => packet.Message == "任务登录-新");
            await Open(bot, "新");
            await bot.Chat("@任务脚本 任务详情", token);
            await bot.Expect<S.Chat>(token, packet => packet.Message.StartsWith("用法：@任务脚本"));
        }

        return "双角色验证默认关闭、整页存盘、旧对话保留、重读失败回退、重启回读及独立登录和公开页限制";

        async Task Open(Bot bot, string version)
        {
            await bot.Chat("@任务脚本 主线任务", token);
            await Reply(bot, "任务首页-" + version);
        }

        Task<S.NPCResponse> Reply(Bot bot, string expected) =>
            bot.Expect<S.NPCResponse>(token, packet => packet.Page.Contains(expected));

        static string Mission(string version) => $"""
            [@Login]
            #ACT
            LOCALMESSAGE "任务登录-{version}" System

            [@主线任务]
            #SAY
            任务首页-{version}
            <查看详情/@任务详情>

            [@任务详情]
            #SAY
            任务详情-{version}
            """;
    }
}
