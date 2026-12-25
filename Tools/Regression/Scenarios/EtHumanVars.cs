using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(160, "ET 在线人物变量和历史排行文件")]
    public static async Task<string> EtHumanVars(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "ET人物变量排行"));
        await lab.Start(Lab.FirstPort, token, "et-player-vars");
        using var first = await Join(1, Lab.FirstPort, true, token);
        using var second = await Join(2, Lab.FirstPort, true, token);
        uint npc = await OpenGuide(first, token);
        await ScriptMessage(first, npc, "@Prepare", "QA-ET-VAR-PREPARED", token);
        npc = await OpenGuide(second, token);
        await ScriptMessage(second, npc, "@Prepare", "QA-ET-VAR-PREPARED", token);
        npc = await OpenGuide(first, token);
        await first.Select(npc, "@Remote", token);
        await first.Expect<S.Chat>(token, packet => packet.Message == "QA-ET-VAR-10--4-");
        npc = await OpenGuide(second, token);
        await second.Select(npc, "@Confirm", token);
        await second.Expect<S.Chat>(token, packet => packet.Message == "QA-ET-VAR-RECEIVED-发给另一角色--4");
        npc = await OpenGuide(first, token);
        await ScriptMessage(first, npc, "@Ranks", "QA-ET-RANKS", token);

        string names = Path.Combine(lab.NodeDirectory(Lab.FirstPort), "Envir", "QuestDiary");
        CheckRows("EtRankingLive.txt", "QaRole002\t-4", "QaRole001\t17");
        CheckRows("EtRankingNames.txt", "QaRole002", "QaRole001");
        CheckRows("EtRankingHistory.txt", "QaHistory\t42", "QaRole001\t17", "QaRole002\t-4");
        CheckRows("EtRankingFromList.txt", "QaRole001", "QaRole002");
        return "双角色核对临时和持久变量、对方等级、缺失角色清空，在线与历史文件的正反排序和仅名字输出一致";

        void CheckRows(string file, params string[] expected) =>
            Check.That(File.ReadAllLines(Path.Combine(names, file)).SequenceEqual(expected), $"排行文件 {file} 不符");
    }
}
