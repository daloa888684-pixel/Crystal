using Server.MirEnvir;
using S = ServerPackets;
using static Server.MirEnvir.ScriptVars;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(201, "M2 角色数字变量整页、在线冲突与重启")]
    public static async Task<string> M2CharacterVariables(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "M2角色数字变量"));
        const int port = Lab.FirstPort;
        await lab.Start(port, token, "m2-character-numbers");
        using (var one = await Join(1, port, true, token))
        using (var two = await Join(2, port, true, token))
        {
            await Page(one, "@First", "INIT-A");
            await Page(two, "@Second", "INIT-B");
            await Page(one, "@Read", "NUM:5:11:0:0:甲:7");
            await Page(two, "@Read", "NUM:6:22:0:0:乙:7");
            await lab.RequestConfiguration(port, "m2-player-number-save", "QA-CHAR-SAVED", token);
            await AfterSave(one, two);
        }
        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using (var one = await Join(1, port, false, token))
        using (var two = await Join(2, port, false, token))
        {
            await AfterSave(one, two);
            await lab.RequestConfiguration(port, "m2-player-number-read", "QA-CHAR-REOPENED", token);
            await AfterSave(one, two);
        }
        await lab.Stop();
        var config = new InIReader(Path.Combine(lab.NodeDirectory(port), "Configs", "ScriptVars.ini"));
        Check.That(!config.ReadBoolean("Vars", "M2PlayerIntEditing", true, false), "关闭数字变量后台编辑后未写盘");
        return "两个角色同号变量隔离，默认只读、冲突、重复行、跨角色与溢出整批拒绝，清零、64 位边界、权限与数值重启一致。";

        async Task AfterSave(Bot first, Bot second)
        {
            await Page(first, "@Read", "NUM:0:-39:9223372036854775807:-9223372036854775808:甲:7");
            await Page(second, "@Read", "NUM:6:22:0:0:乙:7");
        }

        async Task Page(Bot client, string route, string expected)
        {
            await client.Select(await OpenGuide(client, token), route, token);
            var reply = await client.Expect<S.Chat>(token, x => x.Message.StartsWith("QA-CHAR-", StringComparison.Ordinal));
            Check.That(reply.Message == "QA-CHAR-" + expected, $"{client.Name} 实际 {reply.Message}，期望 {expected}");
        }
    }

    internal static void CheckPlayerNumbers(Envir world, bool afterRestart)
    {
        var first = world.GetCharacterInfo("QaRole001");
        var other = world.GetCharacterInfo("QaRole002");
        var rows = ReadM2PlayerNumbers(first, 0, 50);
        var tail = ReadM2PlayerNumbers(first, 9999, 50);
        var foreign = ReadM2PlayerNumbers(other, 40, 1).Single();
        Check.That(!M2GlobalEditing && rows.Length == 50 && tail.Length == 1 &&
            tail[0].Key == "U9999" && foreign.Value == "22", "编号上限、全局开关或第二角色不符");
        if (afterRestart)
        {
            Check.That(M2PlayerIntEditing && rows[0].Value == "0" && rows[40].Value == "-39" &&
                rows[49].Value == "9223372036854775807" && tail[0].Value == "-9223372036854775808", "重启回读失败");
            SaveM2PlayerIntEditing(false);
            Reject(() => SaveM2PlayerNumbers(first, [new(rows[0], "7")]), "撤销权限后仍能保存");
            return;
        }
        Check.That(!M2PlayerIntEditing && rows[0].Value == "5" && rows[40].Value == "11", "初始数字或默认只读不符");
        Reject(() => SaveM2PlayerNumbers(first, [new(rows[40], "9")]), "默认只读失效");
        SaveM2PlayerIntEditing(true);
        Reject(() => ReadM2PlayerNumbers(first, -1, 1), "负编号可读");
        Reject(() => ReadM2PlayerNumbers(first, 10000, 1), "超限编号可读");
        Reject(() => SaveM2PlayerNumbers(first, [new(rows[0], "10"), new(foreign, "80")]), "混入另一角色仍可写");
        Reject(() => SaveM2PlayerNumbers(first, [new(rows[0], "10"), new(rows[0], "10")]), "重复行未拦截");
        Reject(() => SaveM2PlayerNumbers(first, [new(rows[0] with { Key = "G40" }, "7")]), "全局变量被当作角色数字");
        Reject(() => SaveM2PlayerNumbers(first, [new(rows[0] with { Key = "T40" }, "7")]), "文字变量被当作角色数字");
        foreach (string invalid in new[] { "", "-9223372036854775809", "9223372036854775808", "1.5" })
            Reject(() => SaveM2PlayerNumbers(first, [new(rows[0], "10"), new(rows[40], invalid)]), "非法数值落盘");

        SaveM2PlayerNumbers(first, [new(rows[40], "12")]);
        Reject(() => SaveM2PlayerNumbers(first, [new(rows[0], "10"), new(rows[40], "13")]), "旧页覆盖另一窗口保存");
        rows = ReadM2PlayerNumbers(first, 0, 50);
        Check.That(rows[0].Value == "5" && rows[40].Value == "12", "失败操作留下部分修改");
        var stored = File.ReadAllBytes(ScriptVars.FilePath);
        bool failed = false;
        using (new BlockTestFile(ScriptVars.FilePath + ".bak", false))
        {
            try { SaveM2PlayerNumbers(first, [new(rows[0], "8"), new(rows[40], "77")]); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { failed = true; }
        }
        var unchanged = ReadM2PlayerNumbers(first, 0, 50);
        Check.That(failed && unchanged[0].Value == "5" && unchanged[40].Value == "12" &&
            File.ReadAllBytes(ScriptVars.FilePath).SequenceEqual(stored), "存档写入失败后仍有修改");
        Reject(() => SaveM2PlayerNumbers(first, [new(rows[0], "8")]), "变量报警尚未补存就允许改值");
        world.SaveAccounts();
        Check.That(world.SaveAlert.Length == 0, world.SaveAlert);
        SaveM2PlayerNumbers(first, [new(rows[0], "0"), new(rows[40], "-39"), new(rows[49], "9223372036854775807")]);
        SaveM2PlayerNumbers(first, [new(tail[0], "-9223372036854775808")]);

        static void Reject(Action action, string message)
        {
            try { action(); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException(message);
        }
    }
}
