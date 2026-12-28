using Server.MirEnvir;
using S = ServerPackets;
using static Server.MirEnvir.ScriptVars;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(202, "M2 角色文字变量整页、具名与数字隔离及重启")]
    public static async Task<string> M2CharacterStrings(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "M2角色文字变量"));
        const int port = Lab.FirstPort;
        await lab.Start(port, token, "m2-character-strings");
        using (var one = await Join(1, port, true, token))
        using (var two = await Join(2, port, true, token))
        {
            await Page(one, "@TextInitA", "A");
            await Page(two, "@TextInitB", "B");
            await Page(one, "@TextRead", "读:清空:甲::11:7:小甲:这段旧文字在调低限制前已经存在");
            await Page(two, "@TextRead", "读::乙::22:7:小乙:");
            await Page(one, "@TextCheck", "条件拒绝");
            await lab.RequestConfiguration(port, "m2-player-text-save", "QA-STR-SAVED", token);
            await Verify(one, two);
        }
        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using (var one = await Join(1, port, false, token))
        using (var two = await Join(2, port, false, token))
        {
            await Verify(one, two);
            await lab.RequestConfiguration(port, "m2-player-text-read", "QA-STR-REOPENED", token);
            await Page(one, "@TextCheck", "条件通过");
        }
        await lab.Stop();
        var ini = new InIReader(Path.Combine(lab.NodeDirectory(port), "Configs", "ScriptVars.ini"));
        Check.That(!ini.ReadBoolean("Vars", "M2PlayerStrEditing", true, false) &&
            ini.ReadInt32("Vars", "M2PlayerStrMaxLength", -1, false) == 8, "权限或自定义长度未写盘");
        return "两角色 NPC 读回 T0、T40、T9999、全局、数字及具名变量，未截断旧长文字。验证独立权限、空值、中文、超限、冲突、写盘失败与重启。";

        async Task Verify(Bot one, Bot two)
        {
            await Page(one, "@TextRead", "读::比奇 盟重:  甲乙  :11:7:小甲:这段旧文字在调低限制前已经存在");
            await Page(two, "@TextRead", "读::乙::22:7:小乙:");
            await Page(one, "@TextCheck", "条件通过");
            await Page(two, "@TextCheck", "条件拒绝");
        }

        async Task Page(Bot client, string route, string expected)
        {
            await client.Select(await OpenGuide(client, token), route, token);
            var reply = await client.Expect<S.Chat>(token, x => x.Message.StartsWith("QA-STR-", StringComparison.Ordinal));
            Check.That(reply.Message == "QA-STR-" + expected, $"{route} 实际 {reply.Message}，期望 {expected}");
        }
    }

    internal static void CheckPlayerStrings(Envir world, bool afterRestart)
    {
        var one = world.GetCharacterInfo("QaRole001");
        var two = world.GetCharacterInfo("QaRole002");
        var rows = ReadM2PlayerStrings(one, 0, 50);
        var tail = ReadM2PlayerStrings(one, 9999, 50).Single();
        var foreign = ReadM2PlayerStrings(two, 40, 1).Single();
        Check.That(!M2GlobalEditing && !M2PlayerIntEditing && rows.Length == 50 && rows[40].Key == "T40" &&
            tail.Key == "T9999" && foreign.Value == "乙" && rows[1].Value == "这段旧文字在调低限制前已经存在",
            "文字与数字、全局、其他角色未隔离或旧值已截断");
        if (afterRestart)
        {
            Check.That(M2PlayerStrEditing && M2PlayerStrMaxLength == 8 && rows[0].Value == "" &&
                rows[40].Value == "比奇 盟重" && rows[49].Value == "甲乙丙丁戊己𠀀" && tail.Value == "  甲乙  ",
                "重启后文字、补充字符、长度或权限不符");
            SaveM2PlayerStrSettings(false, 8);
            Reject(() => SaveM2PlayerStrings(one, [new(rows[40], "改")]), "关闭后仍可改文字");
            return;
        }
        Check.That(!M2PlayerStrEditing && M2PlayerStrMaxLength == 4096 && rows[40].Value == "甲", "默认权限或长度异常");
        Reject(() => SaveM2PlayerStrings(one, [new(rows[40], "新")]), "默认权限可改文字");
        Reject(() => SaveM2PlayerStrSettings(true, 0), "上限为零");
        Reject(() => SaveM2PlayerStrSettings(true, 32768), "允许超过输入框上限");
        Check.That(!M2PlayerStrEditing && M2PlayerStrMaxLength == 4096, "设置失败却放开权限");
        SaveM2PlayerStrSettings(true, 8);
        Reject(() => SaveM2PlayerNumbers(one, [new(ReadM2PlayerNumbers(one, 40, 1)[0], "2")]), "文字授权连带放开数字");
        Reject(() => SaveM2PlayerStrings(one, [new(rows[0], "甲"), new(foreign, "乙")]), "跨角色写入");
        Reject(() => SaveM2PlayerStrings(one, [new(rows[40], "一"), new(rows[40], "二")]), "重复行");
        foreach (string key in new[] { "U40", "A40", "G40", "S$别名", "@别名", "T10000", "T040" })
            Reject(() => SaveM2PlayerStrings(one, [new(rows[40] with { Key = key }, "异常")]), $"写入了 {key}");
        foreach (string bad in new[] { "123456789", "甲\n乙", "制\t表", "\0", "\ud800" })
            Reject(() => SaveM2PlayerStrings(one, [new(rows[0], "错误"), new(rows[40], bad)]), "非法文字写入");

        SaveM2PlayerStrings(one, [new(rows[40], "临时")]);
        Reject(() => SaveM2PlayerStrings(one, [new(rows[0], "错误"), new(rows[40], "过期")]), "旧窗口覆盖");
        rows = ReadM2PlayerStrings(one, 0, 50);
        Check.That(rows[0].Value == "清空" && rows[40].Value == "临时", "失败修改未整批撤销");
        var stored = File.ReadAllBytes(ScriptVars.FilePath);
        bool failed = false;
        using (new BlockTestFile(ScriptVars.FilePath + ".bak", false))
        {
            try { SaveM2PlayerStrings(one, [new(rows[0], "错误")]); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { failed = true; }
        }
        Check.That(failed && ReadM2PlayerStrings(one, 0, 1)[0].Value == "清空" &&
            File.ReadAllBytes(ScriptVars.FilePath).SequenceEqual(stored), "写盘失败后仍有修改");
        Reject(() => SaveM2PlayerStrings(one, [new(rows[0], "文字")]), "变量报警尚未补存就允许改值");
        world.SaveAccounts();
        Check.That(world.SaveAlert.Length == 0, world.SaveAlert);
        SaveM2PlayerStrings(one, [new(rows[0], ""), new(rows[40], "比奇 盟重"), new(rows[49], "甲乙丙丁戊己𠀀")]);
        SaveM2PlayerStrings(one, [new(tail, "  甲乙  ")]);

        static void Reject(Action action, string message)
        {
            try { action(); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException(message);
        }
    }
}
