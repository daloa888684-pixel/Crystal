using Server.MirEnvir;
using static Server.MirEnvir.ScriptVars;
using S = ServerPackets;

namespace Regression;

internal sealed class VariableCommitProfile : FixtureProfile
{
    public override string Name => "m2-variable-commit";
    // 这次只数领取的物品，去掉新号自带的同款。
    public override void World(Envir world) => world.ItemInfoList.Single(i => i.Index == Fixture.Sword).StartItem = false;
    public override void Scripts() => GuideScript("""
        [@Main]
        #SAY
        <准备/@StartQA> <领取/@TakeQA> <核对/@ReadQA>

        [@StartQA]
        #ACT
        MOV G40 7
        MOV U40 11
        MOV T40 甲
        LOCALMESSAGE "QA-READY" System

        [@TakeQA]
        #IF
        SMALL U7 3
        #ACT
        GIVE RegressionSword 1
        INC U7 1
        LOCALMESSAGE "QA-COUNT:<$STR(U7)>" System
        #ELSEACT
        LOCALMESSAGE "QA-FULL" System

        [@ReadQA]
        #ACT
        LOCALMESSAGE "QA-READ:<$STR(U7)>:<$STR(G40)>:<$STR(U40)>:<$STR(T40)>" System
        """);
}

internal static partial class Scenarios
{
    [Scenario(1422, "M2 全局和角色变量与账号同批恢复")]
    public static async Task<string> M2VariableCommit(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "变量保存"));
        string Node(string name) => Path.Combine(lab.NodeDirectory(port), name);
        IDisposable Hold(string name) => OperatingSystem.IsWindows()
            ? File.Open(Node(name), FileMode.Open, FileAccess.Read, FileShare.None) : new BlockTestFile(Node(name), false);
        Task Edit(string action) => lab.RequestConfiguration(port, "m2-vars-" + action, "QA-VARS-" + action, token);
        async Task Page(Bot bot, string action, string expected)
        {
            await bot.Select(await OpenGuide(bot, token), "@" + action + "QA", token);
            var reply = await bot.Expect<S.Chat>(token, p => p.Message.StartsWith("QA-"));
            Check.That(reply.Message == "QA-" + expected, $"应为 {expected}，实际 {reply.Message}");
        }

        await lab.Start(port, token, "m2-variable-commit");
        using (var one = await Join(1, port, true, token))
        {
            Check.That(one.InitialInventory.All(i => i?.ItemIndex != Fixture.Sword), "新号额外带了奖励物品");
            await Page(one, "Start", "READY");
            await Page(one, "Take", "COUNT:1");
            await Page(one, "Take", "COUNT:2");
            await Edit("prepare");
            string[] files = [CharacterExtraStore.FilePath, PlayerAttrSystem.FilePath, GomAdminRates.FilePath,
                FilePath, Envir.AccountPath];
            foreach (string file in files)
            {
                var saved = files.ToDictionary(Node, p => File.ReadAllBytes(Node(p)));
                using (Hold(file)) await Edit("check");
                Check.That(saved.All(p => p.Value.SequenceEqual(File.ReadAllBytes(p.Key))), file + " 这一批发生变化");
                await Edit("recover");
            }
            await Page(one, "Take", "COUNT:3");
            using (Hold(CharacterExtraStore.FilePath))
            {
                await Edit("check");
                await lab.PowerOff(port, token);
            }
        }
        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using (var one = await Join(1, port, false, token))
        {
            Check.That(one.InitialInventory.Count(i => i?.ItemIndex == Fixture.Sword) == 2, "中断后物品不符");
            await Page(one, "Read", "READ:2:7:11:甲");
            await Page(one, "Take", "COUNT:3");
            using (Hold(Envir.AccountPath))
            {
                await Edit("check");
                await lab.Stop();
            }
        }
        await lab.Start(port, token, "resume-node");
        using (var one = await Join(1, port, false, token))
        {
            Check.That(one.InitialInventory.Count(i => i?.ItemIndex == Fixture.Sword) == 2, "停服后物品不符");
            await Page(one, "Read", "READ:2:7:11:甲");
            await Page(one, "Take", "COUNT:3");
            await Edit("save");
            await Page(one, "Read", "READ:3:9:13:乙");
        }
        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using var back = await Join(1, port, false, token);
        await Page(back, "Read", "READ:3:9:13:乙");
        await Page(back, "Take", "FULL");
        Check.That(back.InitialInventory.Count(i => i?.ItemIndex == Fixture.Sword) == 3, "三份奖励未完整保存");
        return "账号和四份配套数据均核对，补存前保留原值，正常保存后全局、个人数字、文字和三件奖励重启一致。";
    }

    internal static void CheckVariableCommit(Envir world, string action)
    {
        if (action == "prepare")
        {
            SaveM2GlobalEditing(true);
            SaveM2PlayerIntEditing(true);
            SaveM2PlayerStrSettings(true, 100);
            world.SaveAccounts();
            Check.That(world.SaveAlert.Length == 0, world.SaveAlert);
            return;
        }
        var role = world.GetCharacterInfo("QaRole001");
        M2GlobalVariable Global() => ReadM2GlobalVariables().Single(r => r.Key == "G40");
        M2CharacterVariable Number() => ReadM2PlayerNumbers(role, 40, 1).Single();
        M2CharacterVariable Text() => ReadM2PlayerStrings(role, 40, 1).Single();
        var before = (Global(), Number(), Text());
        Action[] edits = [
            () => SaveM2GlobalVariables([new(before.Item1, "9")]),
            () => SaveM2PlayerNumbers(role, [new(before.Item2, "13")]),
            () => SaveM2PlayerStrings(role, [new(before.Item3, "乙")])
        ];
        if (action is "cut" or "fail-global" or "fail-number" or "fail-text")
        {
            Check.That(world.SaveAlert.Length == 0, "操作前已有存档提示");
            int index = action switch { "fail-number" => 1, "fail-text" => 2, _ => 0 };
            bool saved = false;
            try { edits[index](); saved = true; }
            catch (Exception e) when (e is IOException or InvalidOperationException or UnauthorizedAccessException) { }
            if (action == "cut")
            {
                // 在主循环的同一次操作中记下返回值并中断隔离进程，不能让下一轮自动存盘补齐。
                File.WriteAllText("QaVariableResult.txt", (saved ? "保存 " : "拒绝 ") + Global().Value);
                System.Diagnostics.Process.GetCurrentProcess().Kill();
                return;
            }
            bool restored = !saved && (Global(), Number(), Text()) == before && world.SaveAlert.Contains("账号");
            File.WriteAllText("QaVariableResult.txt", restored ? "已还原" : "未还原");
            return;
        }
        if (action == "save")
        {
            world.BeginSaveAccounts();
            foreach (var edit in edits) edit();
            Check.That(world.SaveAlert.Length == 0, world.SaveAlert);
            return;
        }
        if (action == "check") world.SaveAccounts();
        var warning = world.SaveAlert;
        Check.That(warning.Contains("账号"), "没有得到账号保存提示");
        foreach (var edit in edits)
        {
            try { edit(); }
            catch (InvalidOperationException e) when (e.Message == "账号还没存进，先处理红字再改") { continue; }
            throw new InvalidOperationException("补存前变量修改未被拒绝");
        }
        Check.That((Global(), Number(), Text()) == before && world.SaveAlert == warning, "变量或原提示被改写");
        if (action == "recover")
        {
            world.SaveAccounts();
            Check.That(world.SaveAlert.Length == 0, world.SaveAlert);
        }
    }
}
