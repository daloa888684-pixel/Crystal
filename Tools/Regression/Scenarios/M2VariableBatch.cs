using Server.MirEnvir;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1440, "M2 保存变量后重开核对物品与次数")]
    public static Task<string> M2BatchSaved(string root, string evidence, CancellationToken token) =>
        VariableBatchRestart(root, evidence, token, blocked: false);

    [Scenario(1441, "M2 暂缓修改后重开核对原值和补领")]
    public static Task<string> M2BatchDeferred(string root, string evidence, CancellationToken token) =>
        VariableBatchRestart(root, evidence, token, blocked: true);

    private static IDisposable HoldVariableBatchFile(string path) => OperatingSystem.IsWindows()
        ? File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None) : new BlockTestFile(path, false);

    private static async Task VariableBatchPage(Bot bot, string action, string expected, CancellationToken token)
    {
        await bot.Select(await OpenGuide(bot, token), "@" + action + "QA", token);
        var reply = await bot.Expect<S.Chat>(token, p => p.Message.StartsWith("QA-"));
        Check.That(reply.Message == "QA-" + expected, $"应为 {expected}，实际 {reply.Message}");
    }

    private static async Task PrepareVariableBatch(Lab lab, Bot bot, CancellationToken token)
    {
        Check.That(bot.InitialInventory.All(i => i?.ItemIndex != Fixture.Sword), "新号自带了奖励");
        await VariableBatchPage(bot, "Start", "READY", token);
        await VariableBatchPage(bot, "Take", "COUNT:1", token);
        await VariableBatchPage(bot, "Take", "COUNT:2", token);
        await lab.RequestConfiguration(Lab.FirstPort, "m2-vars-prepare", "QA-VARS-prepare", token);
        await VariableBatchPage(bot, "Take", "COUNT:3", token);
    }

    private static async Task<string> VariableBatchRestart(string root, string evidence, CancellationToken token, bool blocked)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, blocked ? "保留原值" : "立即保存"));
        await lab.Start(port, token, "m2-variable-commit");
        string Node(string name) => Path.Combine(lab.NodeDirectory(port), name);
        using (var bot = await Join(1, port, true, token))
        {
            await PrepareVariableBatch(lab, bot, token);
            using var hold = blocked ? HoldVariableBatchFile(Node(CharacterExtraStore.FilePath)) : null;
            await lab.Crash(port, "m2-vars-cut", token);
        }
        await lab.Stop();
        string status = File.ReadAllText(Node("QaVariableResult.txt"));
        await lab.Start(port, token, "resume-node");
        using (var bot = await Join(1, port, false, token))
        {
            int count = bot.InitialInventory.Count(i => i?.ItemIndex == Fixture.Sword);
            int expected = blocked ? 2 : 3;
            await VariableBatchPage(bot, "Read", $"READ:{expected}:{(blocked ? 7 : 9)}:11:甲", token);
            Check.That(count == expected && status == (blocked ? "拒绝 7" : "保存 9"),
                $"重开后木剑 {count}，应为 {expected}，M2 结果 {status}");
            if (blocked) await VariableBatchPage(bot, "Take", "COUNT:3", token);
            await VariableBatchPage(bot, "Take", "FULL", token);
        }
        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using var back = await Join(1, port, false, token);
        await VariableBatchPage(back, "Read", $"READ:3:{(blocked ? 7 : 9)}:11:甲", token);
        await VariableBatchPage(back, "Take", "FULL", token);
        var ids = back.InitialInventory.Where(i => i?.ItemIndex == Fixture.Sword).Select(i => i!.UniqueID).ToArray();
        Check.That(ids.Length == 3 && ids.Distinct().Count() == 3, "最终奖励数量或编号不对");
        return $"M2 {status}，两次重开与次数相符，最终三件，编号各不相同";
    }

    [Scenario(1442, "M2 变量修改失败和同批重试")]
    public static async Task<string> M2BatchRetry(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "原值重试"));
        await lab.Start(port, token, "m2-variable-commit");
        string Node(string name) => Path.Combine(lab.NodeDirectory(port), name);
        Task Edit(string action) => lab.RequestConfiguration(port, "m2-vars-" + action, "QA-VARS-" + action, token);
        using (var bot = await Join(1, port, true, token))
        {
            await PrepareVariableBatch(lab, bot, token);
            foreach (var name in new[] { "global", "number", "text" })
            {
                byte[] before = File.ReadAllBytes(Node(ScriptVars.FilePath));
                using (HoldVariableBatchFile(Node(Envir.AccountPath))) await Edit("fail-" + name);
                Check.That(File.ReadAllBytes(Node(ScriptVars.FilePath)).SequenceEqual(before), "提交失败却写了变量文件");
                await Edit("recover");
                Check.That(File.ReadAllText(Node("QaVariableResult.txt")) == "已还原", name + " 的内存没还原");
                await VariableBatchPage(bot, "Read", "READ:3:7:11:甲", token);
            }
            await Edit("save");
            await lab.PowerOff(port, token);
        }
        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using var back = await Join(1, port, false, token);
        await VariableBatchPage(back, "Read", "READ:3:9:13:乙", token);
        Check.That(back.InitialInventory.Count(i => i?.ItemIndex == Fixture.Sword) == 3, "奖励数量不对");
        return "三类修改失败保留原值，补存和再次保存后重开，三份物品与变量一致";
    }
}
