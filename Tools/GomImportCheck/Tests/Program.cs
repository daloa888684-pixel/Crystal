using System.Security.Cryptography;
using System.Text;
using GomImportCheck;
using GomImportCheck.Import;
using GomImportCheck.Tests;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;

if (args is ["--迎新试开"]) return await NewPlayerTests.Host();
if (args is ["--地图任务试开"]) return await MapQuestTests.Host();
if (args is ["--试搬穿戴试开"]) return await ImportedWearTests.Host();
if (args is ["--旧装备试开"]) return EquipmentSyntaxTests.Host();
if (args is ["--成品试开"]) return SafetyTests.ProductHost();
if (QuickTrial.Handles(args)) return QuickTrial.Command(args);
if (args is ["--双击道具试开"]) return await ItemUseTests.Host();
if (args is ["--个人菜单试开"]) return ScriptButtonTests.Host();

// 不带参数：跑全部测试。
// --样例 文件夹：在那里生成一个自己写的样例版本，可以拿来试工具。
// --扫描 版本文件夹 结果文件夹 [图片文件夹]：不开窗口扫一次。
if (args is ["--样例", var place]) { Samples.Create(place); Console.WriteLine("样例版本放在：" + place); return 0; }
// --窗口样例 文件夹：生成窗口排版的样例版本和图片。
if (args is ["--窗口样例", var windows]) { DialogSamples.Create(Path.Combine(windows, "窗口版本")); DialogSamples.Pictures(Path.Combine(windows, "导出的图")); return 0; }
if (args is ["--扫描", var version, ..])
{
    var watch = System.Diagnostics.Stopwatch.StartNew();
    var scanned = Scanner.Scan(version, Console.WriteLine, args.Length > 3 ? args[3] : null);
    Console.WriteLine(Report.Write(scanned, args.Length > 2 ? args[2] : Report.DefaultOutput(version)));
    Console.WriteLine($"{scanned.Score}%，{scanned.Findings.Count} 处，{watch.Elapsed.TotalSeconds:0.0} 秒");
    foreach (var p in scanned.LoadProblems.Take(20)) Console.WriteLine($"引擎提示 {p.File}：{p.Message}");
    return 0;
}

// --搬入 版本文件夹 服务端文件夹 结果文件夹 [正式] [加进现有]：不开窗口搬一次。
// --点按钮：只跑“搬来的脚本逐个按钮点一遍”，每个按钮的结果都列出来。
// --走一遍 测试服文件夹 店主 买什么 打什么 掉什么：机器人进去走一遍。
if (args is [TrialStart.Argument, var place2, var file2]) return TrialStart.Host(place2, file2);
if (args is [Walk.HostArgument, var place3, var port])
{
    // 父进程按 UTF-8 读试开结果，隐藏窗口时系统的默认代码页可能不同。
    Console.OutputEncoding = new UTF8Encoding(false);
    return Walk.Host(place3, int.Parse(port));
}
var self = (Environment.ProcessPath!, Path.GetFileNameWithoutExtension(Environment.ProcessPath!) == "dotnet" ? new[] { typeof(Samples).Assembly.Location } : []);
if (args is ["--压测", var bigRoot, var bigScripts, var bigMonsters, var bigDrops])
{
    int wrong = 0;
    Stress.Run(Path.Combine(bigRoot, "压测版本"), int.Parse(bigScripts), int.Parse(bigMonsters), int.Parse(bigDrops), 600, (what, good, detail) => { if (!good) { wrong++; Console.WriteLine($"不对：{what}　{detail}"); } });
    return wrong;
}
if (args is ["--扫", var only]) { var one = Scanner.Scan(only, t => Console.WriteLine($"{DateTime.Now:HH:mm:ss.f} {t}")); Console.WriteLine($"{one.ScriptFiles} 个脚本，{one.Findings.Count} 处"); return 0; }
if (args is ["--一键样例", var trialFolder]) { QuickTrialTests.Version(trialFolder); return 0; }
if (args is ["--搬入样例", var sampleRoot]) { ImportSamples.Version(Path.Combine(sampleRoot, "样例版本")); ImportSamples.Server(Path.Combine(sampleRoot, "样例服务端")); return 0; }
if (args is ["--搬入", var from, var server, var output, ..])
{
    var watch = System.Diagnostics.Stopwatch.StartNew();
    var moved = Importer.Run(new() { Version = from, Server = server, Output = output, Trial = !args.Contains("正式"), KeepWorld = args.Contains("加进现有") }, Console.WriteLine);
    if (moved.TestServer.Length > 0) moved.Start = TrialStart.Run(moved.TestServer, self, Console.WriteLine);
    Console.WriteLine(ImportReport.Write(moved));
    var verdict = ImportReport.Conclusion(moved);
    Console.WriteLine($"{verdict} {watch.Elapsed.TotalSeconds:0.0} 秒");
    return verdict.Good ? 0 : 1;
}
if (args is ["--走一遍", var where, var shop, var goods, var prey, var loot]) { foreach (string line in await Walk.Run(where, self, shop, goods, prey, loot)) Console.WriteLine(line); return 0; }

int passed = 0, failed = 0;
bool clicks = args is ["--点按钮"];
void Check(string what, bool good, string detail = "")
{
    if (good) { passed++; return; }
    failed++;
    Console.WriteLine($"不对：{what}{(detail.Length > 0 ? "　" + detail : "")}");
}
string Throws(Action action) { try { action(); return ""; } catch (UserException error) { return error.Message; } }

string work = Path.Combine(Path.GetTempPath(), "GomImportCheckTests_" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(work);
try
{
    if (args is ["--等级临时变量自检"])
    {
        string root = ImportSamples.Version(Path.Combine(work, "等级加减"));
        string scripts = Path.Combine(root, "Mir200", "Envir", "Market_Def");
        File.WriteAllText(Path.Combine(scripts, "等级-3.txt"), """
            [@Main]
            #IF
            CHECKGAMEGOLD > 9
            #ACT
            GAMEGOLD - 10
            CHANGELEVEL + 1
            BREAK
            [@Lower]
            #ACT
            CHANGELEVEL - 1
            BREAK
            [@Set]
            #ACT
            CHANGELEVEL = 30
            BREAK
            """, Samples.Gbk);
        string reservedFile = Path.Combine(scripts, "变量-3.txt");
        File.WriteAllText(reservedFile, "[@Main]\n#ACT\nMOV N9900 83\nBREAK", Samples.Gbk);
        var scan = Scanner.Scan(root, etItemAttributes: true);
        var changes = scan.Findings.Where(row => row.Name == "CHANGELEVEL").ToArray();
        Check("加减使用未占用的临时数字", changes.Length == 3 &&
            changes.Any(row => row.After.Contains("INC N9901 1", StringComparison.Ordinal)) &&
            changes.Any(row => row.After.Contains("DEC N9901 1", StringComparison.Ordinal)) &&
            changes.All(row => !row.After.Contains("U9999", StringComparison.Ordinal)));
        Check("直接写等级仍转成原动作", changes.Any(row => row.After == "CHANGELEVEL 30"));

        string occupied = string.Join("\n", Enumerable.Range(9900, 100)
            .Select(number => FormattableString.Invariant($"MOV N{number} 83")));
        File.WriteAllText(reservedFile, "[@Main]\n#ACT\n" + occupied + "\nBREAK", Samples.Gbk);
        var noRoom = Scanner.Scan(root, etItemAttributes: true);
        Check("无空闲临时数字时保持扣费页停用",
            noRoom.Findings.Count(row => row.Name == "CHANGELEVEL" && row.Outcome == Outcome.No) == 2 &&
            noRoom.Stopped.Any(page => page.File.EndsWith("等级-3.txt", StringComparison.Ordinal) && page.Page == "[@Main]"));
        var originalMode = Scanner.Scan(root);
        Check("普通 GOM 转换保持既有行为", originalMode.Findings.Any(row => row.Name == "CHANGELEVEL" &&
            row.After.Contains("INC U9999 1", StringComparison.Ordinal)));
        Console.WriteLine($"通过 {passed} 项，失败 {failed} 项");
        return failed;
    }
    if (args is ["--爆率分隔线自检"])
    {
        DropDividerTests.Run(work, Check);
        Console.WriteLine($"通过 {passed} 项，失败 {failed} 项");
        return failed;
    }
    if (args is ["--人物经验表自检"])
    {
        PlayerExperienceSectionTests.Run(work, Check);
        Console.WriteLine($"通过 {passed} 项，失败 {failed} 项");
        return failed;
    }
    if (args is ["--城防自检"]) { SiegeImportTests.Run(work, Check); Console.WriteLine($"通过 {passed} 项，失败 {failed} 项"); return failed; }
    if (args is ["--迎新自检"]) { await NewPlayerTests.Run(work, self, Check); Console.WriteLine($"通过 {passed} 项，失败 {failed} 项"); return failed; }
    if (args is ["--地图任务自检"]) { await MapQuestTests.Run(work, self, Check); Console.WriteLine($"通过 {passed} 项，失败 {failed} 项"); return failed; }
    if (args is ["--双击道具自检"])
    {
        await ItemUseTests.Run(work, self, Check);
        Console.WriteLine($"通过 {passed} 项，失败 {failed} 项");
        return failed;
    }
    if (args is ["--个人菜单自检"]) { await ScriptButtonTests.Run(work, self, Check); Console.WriteLine($"通过 {passed} 项，失败 {failed} 项"); return failed; }
    if (args is ["--ET回收泡点上限自检"])
    {
        EtPointRecyclingLimitTests.Run(work, Check);
        Console.WriteLine($"通过 {passed} 项，失败 {failed} 项");
        return failed;
    }
    if (args is ["--菜单配置自检"]) { ScriptButtonTests.Config(work, Check); Console.WriteLine($"通过 {passed} 项，失败 {failed} 项"); return failed; }
    if (args is ["--成品自检"] or ["--成品试走"])
    {
        var sample = SafetyTests.Products(work, Check);
        if (failed == 0 && args[0] == "--成品试走") await SafetyTests.TryProducts(sample.TestServer, self, Check);
        Console.WriteLine($"通过 {passed} 项，失败 {failed} 项");
        return failed;
    }
    if (args is ["--装备试搬自检"] or ["--装备进服自检"])
    {
        var migration = EquipmentMigrationTests.Run(work, Check);
        if (args[0] == "--装备进服自检") await ImportedWearTests.Play(migration, self, Check);
        Console.WriteLine($"通过 {passed} 项，失败 {failed} 项");
        return failed;
    }
    if (args is ["--输入回调核对"])
    {
        InputCallbackAuditTests.Run(Check);
        Console.WriteLine($"通过 {passed} 项，失败 {failed} 项");
        return failed;
    }
    if (args is ["--NPC路径核对"])
    {
        NpcScriptPathTests.Run(work, Check);
        Console.WriteLine($"通过 {passed} 项，失败 {failed} 项");
        return failed;
    }
    if (args is ["--同名核对"])
    {
        MappingChecksTests.Run(work, ImportSamples.Server(Path.Combine(work, "样例底板")), Check);
        Console.WriteLine($"通过 {passed} 项，失败 {failed} 项");
        return failed;
    }
    if (args is ["--ET元宝兑换自检"])
    {
        EtCreditExchangeLimitTests.Run(work, Check);
        Console.WriteLine($"通过 {passed} 项，失败 {failed} 项");
        return failed;
    }
    if (args is ["--只读调用页自检"])
    {
        DiaryDisplayJumpTests.Run(work, Check);
        Console.WriteLine($"通过 {passed} 项，失败 {failed} 项");
        return failed;
    }
#if WINDOWS
    if (args is ["--一键窗口自检"]) return QuickWindowTests.Run(work);
#endif
    if (args is ["--修武器卷轴自检"])
    {
        RepairScrollTests.Run(work, Check);
        Console.WriteLine($"通过 {passed} 项，失败 {failed} 项");
        return failed;
    }
    if (args is ["--发奖试走"]) { await SafetyTests.PlayGrants(work, self, Check); Console.WriteLine($"通过 {passed} 项，失败 {failed} 项"); return failed; }
    if (args is ["--泡点奖池自检"])
    {
        EtPointPoolTests.Run(work, Check);
        Console.WriteLine($"通过 {passed} 项，失败 {failed} 项");
        return failed;
    }
    if (args is ["--发奖自检"]) { SafetyTests.Grants(work, Check); Console.WriteLine($"通过 {passed} 项，失败 {failed} 项"); return failed; }
    if (args is ["--技能升重自检"])
    {
        SafetyTests.Grants(work, Check);
        SafetyTests.SkillRanks(work, Check);
        Console.WriteLine($"通过 {passed} 项，失败 {failed} 项");
        return failed;
    }
    if (args is ["--ET放入框幸运自检"])
    {
        EtBoxTagLuckTests.Run(work, Check);
        Console.WriteLine($"通过 {passed} 项，失败 {failed} 项");
        return failed;
    }
    if (args is ["--技能旧名自检"])
    {
        EtSkillReferenceAliasTests.Run(work, Check);
        Console.WriteLine($"通过 {passed} 项，失败 {failed} 项");
        return failed;
    }
    if (args is ["--改名进度自检"])
    {
        EtRenameProgressTests.Run(work, Check);
        Console.WriteLine($"通过 {passed} 项，失败 {failed} 项");
        return failed;
    }
    if (args is ["--第三仓库自检"])
    {
        EtThirdStoragePageTests.Run(work, Check);
        Console.WriteLine($"通过 {passed} 项，失败 {failed} 项");
        return failed;
    }
    if (args is ["--攻城申请自检"])
    {
        using var engine = new Engine();
        Check("名单变量可显示", engine.SupportsToken("<$LISTOFWAR>"));
        Check("名单变量兼容原大小写", engine.SupportsToken("<$ListOfWar>"));
        Check("相邻未知变量仍保留诊断", !engine.SupportsToken("<$LISTOFWARS>"));
        Console.WriteLine($"通过 {passed} 项，失败 {failed} 项");
        return failed;
    }
    if (args is ["--怪物麻痹自检"])
    {
        using var engine = new Engine();
        var rewrite = new Rewriter(engine, []);
        foreach (string line in new[] { "M.MAKEPOSION 5 3", "M.MAKEPOSION 5 <$STR(U1)>" })
            Check(line, rewrite.Line(line, false).Outcome != Outcome.No);
        foreach (string line in new[] { "M.MAKEPOSION 0 3", "M.MAKEPOSION 5 0", "M.MAKEPOSION 5 301", "M.MAKEPOSION 5 3 1", "M.MAKEPOSION 5" })
        {
            var rejected = rewrite.Line(line, false);
            Check(line, rejected.Outcome == Outcome.No, rejected.Note);
        }
        var timed = rewrite.Line("M.MAKEPOSION 5 3", false, robot: true);
        Check("定时页没有当前受击怪物", timed.Outcome == Outcome.No, timed.Note);
        Console.WriteLine($"通过 {passed} 项，失败 {failed} 项");
        return failed;
    }
    if (args is ["--怪物名单自检"])
    {
        using var engine = new Engine();
        var rewrite = new Rewriter(engine, []);
        string line = @"M.CHECKNAMELIST ..\QuestDiary\样例名单.txt";
        var read = rewrite.Line(line, true);
        Check("一个原名单参数", read.Outcome != Outcome.No, read.Note);
        var extra = rewrite.Line(line + " 样例怪", true);
        Check("不接受第二个目标参数", extra.Outcome == Outcome.No, extra.Note);
        var timed = rewrite.Line(line, true, robot: true);
        Check("定时页没有当前受击怪物", timed.Outcome == Outcome.No, timed.Note);
        Console.WriteLine($"通过 {passed} 项，失败 {failed} 项");
        return failed;
    }
    if (args is ["--血量点数自检"])
    {
        using var engine = new Engine();
        var rewrite = new Rewriter(engine, []);
        foreach (string line in new[] { "M.HUMANHP - 1000000", "M.HUMANHP - <$STR(U1)>", "HUMANHP = 500" })
            Check(line, rewrite.Line(line, false).Outcome != Outcome.No);
        foreach (string line in new[] { "M.HUMANHP - 1000001", "M.HUMANHP - 99999999999999", "M.HUMANHP - -5",
            "M.HUMANHP - 1.5", "M.HUMANHP +" })
        {
            var result = rewrite.Line(line, false);
            Check(line, result.Outcome == Outcome.No && result.Note.Contains("0 至 1000000"), result.Note);
        }
        Console.WriteLine($"通过 {passed} 项，失败 {failed} 项");
        return failed;
    }
    if (args is ["--ET项链魔御自检"]) { EquipmentSyntaxTests.EtAccessory(Check); Console.WriteLine($"通过 {passed} 项，失败 {failed} 项"); return failed; }
    if (args is ["--ET镶嵌收发自检"]) { EtSocketPairsTests.Run(work, Check); Console.WriteLine($"通过 {passed} 项，失败 {failed} 项"); return failed; }
    if (args is ["--旧装备语法自检"]) { EquipmentSyntaxTests.Run(work, Check); Console.WriteLine($"通过 {passed} 项，失败 {failed} 项"); return failed; }
    if (args is ["--旧装备试走"]) { await EquipmentSyntaxTests.Play(work, self, Check); Console.WriteLine($"通过 {passed} 项，失败 {failed} 项"); return failed; }
    if (args is ["--一键自检"]) { await QuickTrialTests.Run(work, self, Check); Console.WriteLine($"通过 {passed} 项，失败 {failed} 项"); return failed; }
    if (args is ["--提示按钮核对"])
    {
        TooltipButtonAuditTests.Run(work, Check);
        Console.WriteLine($"通过 {passed} 项，失败 {failed} 项");
        return failed;
    }
    if (args is ["--窗口"]) { DialogTests.Run(work, Check); Console.WriteLine($"通过 {passed} 项，失败 {failed} 项"); return failed; }
    if (args is ["--头顶图标自检"])
    {
        HeadIconTests.Run(work, Check);
        Console.WriteLine($"通过 {passed} 项，失败 {failed} 项");
        return failed;
    }
    if (clicks) { await Clicks.Run(work, self, Check, true); return failed == 0 ? 0 : 1; }
    if (args is ["--称号显示自检"]) { TitleDisplayTests.Run(work, Check); Console.WriteLine($"通过 {passed} 项，失败 {failed} 项"); return failed; }
    if (args is ["--名单输出自检"]) { ListStringOutputTests.Run(Check); ListStringOutputTests.Clear(work, Check); Console.WriteLine($"通过 {passed} 项，失败 {failed} 项"); return failed; }
    if (args is ["--动态名字自检"]) { RankNameTests.Run(work, Check); Console.WriteLine($"通过 {passed} 项，失败 {failed} 项"); return failed; }
    if (args is ["--延迟发货核对"])
    {
        DelayedGrantPitfallTests.Run(work, Check);
        Console.WriteLine($"通过 {passed} 项，失败 {failed} 项");
        return failed;
    }
    Encodings();
    Rules();
    EquipmentSyntaxTests.Run(work, Check);
    await EquipmentSyntaxTests.Play(work, self, Check);
    DelayedGrantPitfallTests.Run(work, Check);
    NamedReferences();
    RankNameTests.Run(work, Check);
    TitleDisplayTests.Run(work, Check);
    Databases();
    var products = SafetyTests.Products(work, Check);
    await SafetyTests.TryProducts(products.TestServer, self, Check);
    await ScriptButtonTests.Run(work, self, Check);
    ScriptButtonTests.Config(work, Check);
    InputCallbackAuditTests.Run(Check);
    NpcScriptPathTests.Run(work, Check);
    Whole();
    SafetyTests.Run(work, Check);
    SafetyTests.Again(work, Check);
    SafetyTests.Grants(work, Check);
    EtPointPoolTests.Run(work, Check);
    SafetyTests.SkillRanks(work, Check);
    await SafetyTests.PlayGrants(work, self, Check);
    RepairScrollTests.Run(work, Check);
    Folders();
    TooltipButtonAuditTests.Run(work, Check);
    DialogTests.Run(work, Check);
    HeadIconTests.Run(work, Check);
    Stress.Run(Path.Combine(work, "压测版本"), 300, 60, 200, 120, Check);
    await NewPlayerTests.Run(work, self, Check);
    await MapQuestTests.Run(work, self, Check);
    SiegeImportTests.Run(work, Check);
    await ImportedWearTests.Play(EquipmentMigrationTests.Run(work, Check), self, Check);
    await ImportTests.Run(work, self, Check);
    await ItemUseTests.Run(work, self, Check);
    await QuickTrialTests.Run(work, self, Check);
    await Clicks.Run(work, self, Check);
}
finally { Directory.Delete(work, true); }
Console.WriteLine($"通过 {passed} 项，失败 {failed} 项");
return failed == 0 ? 0 : 1;

// ---------- 编码和加密 ----------
void Encodings()
{
    TextFile Read(byte[] data, bool script = true)
    {
        string path = Path.Combine(work, "一个文件.txt");
        File.WriteAllBytes(path, data);
        return TextFile.Read(path, "一个文件.txt", script);
    }
    const string text = "[@main]\r\n欢迎来到沙巴克，<$USERNAME>\\\r\n#IF\r\nCHECKITEM 屠龙 1\r\n";
    foreach (var (name, encoding) in new[] { ("GBK", Samples.Gbk), ("UTF-8", Samples.Utf8), ("UTF-16", Encoding.Unicode) })
    {
        var file = Read([.. encoding.GetPreamble(), .. encoding.GetBytes(text)]);
        Check(name + " 认得出", file.State == FileState.Normal && file.Encoding == name && file.Lines[1].StartsWith("欢迎来到沙巴克"), $"{file.State} {file.Encoding}");
    }
    var bom = Read([0xEF, 0xBB, 0xBF, .. Samples.Utf8.GetBytes(text)]);
    Check("UTF-8 带标记", bom.Encoding == "UTF-8" && bom.Lines[0] == "[@main]");
    Check("纯英文脚本不算加密", Read(Encoding.ASCII.GetBytes("[@main]\r\n#ACT\r\nGIVE Sword 1\r\n")).State == FileState.Normal);
    Check("空文件不算加密", Read([]).State == FileState.Normal);
    var random = new Random(3);
    for (int i = 0; i < 20; i++)
    {
        var noise = new byte[200 + i * 50];
        random.NextBytes(noise);
        Check("二进制乱码认作加密", Read(noise).State == FileState.Encrypted);
        for (int k = 0; k < noise.Length; k++) noise[k] = (byte)(0x81 + noise[k] % 0x7D);
        Check("高位乱码认作加密", Read(noise).State == FileState.Encrypted);
    }
    string cipher = string.Join("\r\n", Enumerable.Range(0, 8).Select(i => Convert.ToHexString(SHA256.HashData([(byte)i]))));
    Check("一串串字符认作加密", Read(Encoding.ASCII.GetBytes(cipher)).State == FileState.Encrypted);
    Check("名单里的长串不算加密", Read(Encoding.ASCII.GetBytes(cipher), false).State == FileState.Normal);
    Check("正常中文对话不算加密", Read(Samples.Gbk.GetBytes("[@main]\r\n" + string.Concat(Enumerable.Repeat("镖师说：螭龙、饕餮、魑魅魍魉都在此处。\\\r\n", 30)))).State == FileState.Normal);
}

// ---------- 改写规则，每条都由引擎判过 ----------
void NamedReferences()
{
    string source = Samples.Create(Path.Combine(work, "变量示例"));
    string folder = Path.Combine(source, "Mir200", "Envir", "Market_Def");
    void Put(string name, string body) => File.WriteAllText(Path.Combine(folder, name + "-3.txt"),
        "[@main]\r\n" + body, Samples.Utf8);
    Put("问路", "#SAY\n物品-说明 <$STR(N$步数-今日)> <$STR(S$来客-名)>\n");
    Put("记录", "#ACT\nMOV N$步数-今日 2\nINC N$步数-今日 1\nMOV S$来客-名 山客\nSETSTRINGBLANK S$来客-名 $(N$步数-今日) 1\n");
    Put("已有", "#ACT\nMOV N$GOM_N_星_H数 7\n");
    Put("同名", "#ACT\nMOV N$星-数 5\nGAMEGOLD + N$星-数\n");
    Put("说明", "#SAY\n图鉴 <$STR(N$星-数)>\n");
    Put("正文", "#ACT\nMOV N$序号-今日 2\nINC S$来客-名 $(S1)\nMOV N12 $(N$序号-今日)\nDEC N12 $(N1)\n");
    Put("冲突读取", "#ACT\nMOV N1 N$星-数\n");
    Put("冲突行号", "#ACT\nGETRANDOMTEXT ..\\QuestDiary\\名-单.txt S1 $(N$星-数)\n");
    Put("读名", "#ACT\nGETRANDOMLINETEXT ..\\QuestDiary\\名-单.txt S$来客-名 $(N$序号-今日) OLDMODE\n");
    string data = Path.Combine(source, "Mir200", "Envir", "QuestDiary", "名-单.txt");
    Directory.CreateDirectory(Path.GetDirectoryName(data)!);
    File.WriteAllText(data, "山客\r\n江客\r\n", Samples.Utf8);
    var original = File.ReadAllBytes(data);
    var result = Scanner.Scan(source);
    string Output(string name) => result.Output["Envir/NPCs/" + name + "-3.txt"];
    Check("跨文件读取变量与指定行", Output("正文").Contains("MOV U5012 N$GOM_N_序号_H今日") &&
        Output("正文").Contains("DEC U5012 <$STR(U5001)>") &&
        Output("正文").Contains("INC S$GOM_S_来客_H名 <$STR(T5001)>") &&
        Output("读名").Contains(@"GETRANDOMTEXT ..\QuestDiary\名-单.txt S$GOM_S_来客_H名 <$STR(N$GOM_N_序号_H今日)> OLDMODE") &&
        !Output("读名").Contains("整页停用") && original.SequenceEqual(File.ReadAllBytes(data)));
    foreach (string page in new[] { "冲突读取", "冲突行号" })
        Check("引用改名冲突保留原行 " + page, result.Findings.Any(f => f.File.EndsWith(page + "-3.txt") &&
            f.Line == 3 && f.Outcome == Outcome.No && f.Note.Contains("重名")));
    Check("不同文件里的读写同名", Output("问路").Contains("物品-说明 <$STR(N$GOM_N_步数_H今日)> <$STR(S$GOM_S_来客_H名)>") &&
        Output("记录").Contains("SETSTRINGBLANK S$GOM_S_来客_H名 <$STR(N$GOM_N_步数_H今日)> 1") &&
        !Output("记录").Contains("整页停用"));
    Check("保留已有命名变量", Output("已有").Contains("MOV N$GOM_N_星_H数 7") &&
        Output("同名").Contains("整页停用") && !Output("同名").Contains("GIVECREDIT"));
    Check("重名提示标出文件和行", result.Findings.Any(f => f.File.EndsWith("说明-3.txt") && f.Line == 3 &&
        f.Outcome == Outcome.No && f.Note.Contains("重名")));
}

void Rules()
{
    using var engine = new Engine();
    var rewriter = new Rewriter(engine, ["D701", "N0", "3"]);
    void Line(string from, Outcome outcome, string to = "", bool check = false, bool robot = false, bool any = false)
    {
        var r = rewriter.Line(from, check, robot, any);
        string got = string.Join(" / ", r.Lines);
        Check(from, r.Outcome == outcome && (to.Length == 0 || got == to), $"得到 {r.Outcome} {got} {r.Note}");
    }
    void If(string from, Outcome outcome, string to = "") => Line(from, outcome, to, true);

    foreach (string line in new[] { "GIVE 屠龙 1", "TAKE 屠龙 1", "SET [100] 1", "MAPMOVE 3 330 330", "BREAK", "GOTO @页", "MONGENEX 3 330 330 祖玛教主 3 1", "INC U1 1", "MOV T1 你好", "KICK" }) Line(line, Outcome.Ok, line);
    foreach (string line in new[] { "CHECKITEM 屠龙 1", "CHECK [100] 1", "RANDOM 5", "LEVEL > 40", "NOT LEVEL > 40", "CHECKBAGSIZE 5", "EQUAL U1 3", "INSAFEZONE" }) If(line, Outcome.Ok, line);
    foreach (string line in new[] { "THISISNOTACOMMAND 1", "H.GIVE 屠龙 1", "TAKESOMETHINGNEW 金矿 1", "NOSUCHACT" }) Line(line, Outcome.No);
    If("THISISNOTACHECK 1", Outcome.No);

    Line("SENDMSG 6 你好 %s", Outcome.Auto, "LOCALMESSAGE \"你好 <$USERNAME>\" Hint");
    Line("sendmsg 0 全服 \"公告\"", Outcome.Auto, "GLOBALMESSAGE \"全服 “公告”\" Announcement");
    Line("SENDMSG 5 250 0 {红字|249}在此", Outcome.Auto, "LOCALMESSAGE \"红字在此\" System");
    Line("GIVE 金币 500", Outcome.Auto, "GIVEGOLD 500");
    Line("TAKE 金币 500", Outcome.Auto, "TAKEGOLD 500");
    Line("MOV $(N12) 7", Outcome.Auto, "MOV U5012 7");
    Line("MOV $(N2) $(N12)", Outcome.Auto, "MOV U5002 <$STR(U5012)>");
    Line("MOV S1 $(S12)", Outcome.Auto, "MOV T5001 <$STR(T5012)>");
    Line("INC $(N2) N$步数-今日", Outcome.Auto, "INC U5002 N$GOM_N_步数_H今日");
    Line("DEC N$步数-今日 $(N2)", Outcome.Auto, "DEC N$GOM_N_步数_H今日 <$STR(U5002)>");
    Line("MOV N1 $(N$步数-今日)", Outcome.Auto, "MOV U5001 N$GOM_N_步数_H今日");
    Line("MOV S1 S$来客-名", Outcome.Auto, "MOV T5001 S$GOM_S_来客_H名");
    Line("INC $(S1) 尾", Outcome.Auto, "INC T5001 尾");
    Line("INC S$来客-名 $(S$称呼-后缀)", Outcome.Auto, "INC S$GOM_S_来客_H名 S$GOM_S_称呼_H后缀");
    Line("MOV S1 \"$(N12) S$称呼-后缀\"", Outcome.Auto, "MOV T5001 \"$(N12) S$称呼-后缀\"");
    Line("INC S$来客-名 \"有  两格\"", Outcome.Auto, "INC S$GOM_S_来客_H名 \"有  两格\"");
    Line("MOV S1 名字-$(N12)", Outcome.Auto, "MOV T5001 名字-$(N12)");
    Line("MOV N1 $(不确定)", Outcome.No);
    Line("MOV N1 $(N12+3)", Outcome.No);
    Line("INC N1 $(N1000)", Outcome.No);
    Line("DEC N2 $(S12)", Outcome.No);
    Line("DEC $(S2) 1", Outcome.No);
    Line("MOV N1 N$错--名", Outcome.No);
    Line("INC N1 $(N2) 3", Outcome.No);
    Line("SETSTRINGBLANK $(S1) N$补-宽 $(N2)", Outcome.Auto, "SETSTRINGBLANK T5001 <$STR(N$GOM_N_补_H宽)> <$STR(U5002)>");
    Line("SETSTRINGBLANK S1 $(N2) $(S1)", Outcome.No);
    Line(@"GETRANDOMTEXT ..\QuestDiary\名-单.txt $(S12) $(N2)", Outcome.Auto,
        @"GETRANDOMTEXT ..\QuestDiary\名-单.txt T5012 <$STR(U5002)>");
    Line(@"GETRANDOMLINETEXT ..\QuestDiary\名-单.txt S$来客-名 N$第-行 OLDMODE", Outcome.Auto,
        @"GETRANDOMTEXT ..\QuestDiary\名-单.txt S$GOM_S_来客_H名 <$STR(N$GOM_N_第_H行)> OLDMODE");
    Line(@"GETRANDOMTEXT ..\QuestDiary\名-单.txt $(S$来客-名) OLDMODE", Outcome.Auto,
        @"GETRANDOMTEXT ..\QuestDiary\名-单.txt S$GOM_S_来客_H名 OLDMODE");
    Line(@"GETRANDOMTEXT ..\QuestDiary\名-单.txt S1 $(S3)", Outcome.No);
    Line(@"GETRANDOMTEXT ..\QuestDiary\名-单.txt S1 $(行号)", Outcome.No);
    Line(@"GETRANDOMTEXT ..\QuestDiary\名-单.txt S1 $(N1) 2", Outcome.No);
    Line(@"GETRANDOMTEXT ..\QuestDiary\名-单.txt S1 1000001", Outcome.No);
    Line(@"GETRANDOMTEXT ..\QuestDiary\名-单.txt S1 -1", Outcome.No);
    Line("INC $(U27) 2", Outcome.Auto, "INC U27 2");
    Line("DEC $(N$余量) 1", Outcome.Auto, "DEC N$余量 1");
    Line("MOV $(未定义) 3", Outcome.No);
    Line("MOV $(N99999) 3", Outcome.No);
    Line("MOV $(N3+1) 3", Outcome.No);
    Line("SETSTRINGBLANK <$STR(S$称呼)> $(N12) 1", Outcome.Auto, "SETSTRINGBLANK <$STR(S$称呼)> <$STR(U5012)> 1");
    Line("SETSTRINGBLANK S1 $(S2) 1", Outcome.No);
    Line("SETSTRINGBLANK S1 $(宽度) 0", Outcome.No);
    Line("MOV N$图鉴-进度 7", Outcome.Auto, "MOV N$GOM_N_图鉴_H进度 7");
    Line("INC N$图鉴-进度 2", Outcome.Auto, "INC N$GOM_N_图鉴_H进度 2");
    Line("DEC N$图鉴-进度 1", Outcome.Auto, "DEC N$GOM_N_图鉴_H进度 1");
    Line("MOV S$图鉴-页 文字", Outcome.Auto, "MOV S$GOM_S_图鉴_H页 文字");
    Line("MOV S$图鉴-页 <$STR(S$图鉴-页)>尾", Outcome.Auto, "MOV S$GOM_S_图鉴_H页 <$STR(S$GOM_S_图鉴_H页)>尾");
    Line("MOV N$甲_乙-丙 1", Outcome.Auto, "MOV N$GOM_N_甲__乙_H丙 1");
    Line("MOV N$甲-乙_丙 2", Outcome.Auto, "MOV N$GOM_N_甲_H乙__丙 2");
    Line("MOV N$甲_乙 3", Outcome.Ok, "MOV N$甲_乙 3");
    Line("MOV N$" + new string('长', 60) + "-尾 1", Outcome.No);
    Line("GAMEGOLD + 82", Outcome.Auto, "GIVECREDIT 82");
    Line("GAMEGOLD + N$奖励", Outcome.Auto, "GIVECREDIT <$STR(N$奖励)>");
    Line("GAMEGOLD + $(N12)", Outcome.Auto, "GIVECREDIT <$STR(U5012)>");
    Line("GAMEGOLD + S$文本", Outcome.No);
    Line("GAMEGOLD + $(未定义)", Outcome.No);
    Line("GAMEGOLD + 2 3", Outcome.No);
    Line("GAMEGOLD + 3.5", Outcome.No);
    Line("GAMEGOLD + $(S1)", Outcome.No);
    If("ISDUMMY", Outcome.Ok, "ISDUMMY");
    If("NOT ISDUMMY", Outcome.Ok, "NOT ISDUMMY");
    If("NOT ISDUMMY 1", Outcome.No);
    If("CHECKITEMADDVALUE -1 2 < 5", Outcome.No);
    Line("CHANGEITEMADDVALUE -1 2 = 5", Outcome.No);
    Line("TAKEONITEM 样例剑 99", Outcome.No);
    Line("UPDATEBOXITEM 99", Outcome.No);
    Line("SETSUCKDAMAGE = 2 3 4", Outcome.Ok);
    Line("SETSUCKDAMAGE + 200 <$STR(N$池比例)>0 100", Outcome.Ok);
    Line("SETSUCKDAMAGE = 2 3", Outcome.No);
    Line("SETSUCKDAMAGE = 2", Outcome.No);
    Line("SETSUCKDAMAGE 7", Outcome.Ok);
    Line("GAMEGOLD - 5", Outcome.Auto, "TAKECREDIT 5");
    Line("GAMEGOLD = 5", Outcome.Auto, "TAKECREDIT <$CREDIT> / GIVECREDIT 5");
    Line("DELAYGOTO 2500 @页", Outcome.Auto, "DELAYGOTO 3 @页");
    Line("TIMERECALL 5", Outcome.Auto, "TIMERECALL 300 @到点");
    Line("CHANGELEVEL = 40", Outcome.Auto, "CHANGELEVEL 40");
    Line("CHANGELEVEL - 1", Outcome.Auto, "MOV U9999 <$LEVEL> / DEC U9999 1 / CHANGELEVEL <$STR(U9999)>");
    Line("HUMANHP + 100", Outcome.Auto, "GIVEHP 100");
    Line("RESET [10] 3", Outcome.Auto, "SET [10] 0 / SET [11] 0 / SET [12] 0");
    Line("ADDSKILL 雷电术 3", Outcome.Auto, "GIVESKILL ThunderBolt 3");
    Line("ADDSKILL 没这技能 3", Outcome.No);
    Line("CHANGEJOB Taos", Outcome.Auto, "CHANGECLASS Taoist");
    Line("CHANGEPKPOINT - 100", Outcome.Auto, "REDUCEPKPOINT 100");
    Line("KILLSLAVE", Outcome.Auto, "CLEARPETS");

    Line("WEBBROWSER http://a.b", Outcome.Auto, "OPENBROWSER http://a.b");
    Line("RESTRENEWLEVEL", Outcome.Auto, "SETREBIRTH 0");
    Line("TAKEOFFITEM 1", Outcome.Auto, "UNEQUIPITEM Weapon");
    // 引擎认得、但意思不一样的：换不了的不能照抄过去
    Line("RENEWLEVEL 1 30 0", Outcome.Auto, "MOV U9999 <$REBIRTH> / INC U9999 1 / RENEWLEVEL <$STR(U9999)> 30 0");
    Line("RENEWLEVEL 2", Outcome.Auto, "MOV U9999 <$REBIRTH> / INC U9999 2 / RENEWLEVEL <$STR(U9999)> 0 0");
    Line("TAKEEX 1", Outcome.Auto, "TAKEEX 武器");
    Line("TAKEEX 13", Outcome.No, "");
    Line("SETITEMBIND 0 1", Outcome.Auto, "SETITEMBIND 衣服 1");
    Line("SETITEMBIND -1 1", Outcome.Ok, "SETITEMBIND -1 1");
    Line("SETITEMSTATE 1 1 1", Outcome.Auto, "SETITEMSTATE 武器 1 1");
    Line("SETITEMSTATE 1 5 1", Outcome.No, "");
    Line("CHANGEITEMNAME 6 样例手镯", Outcome.Auto, "CHANGEITEMNAME 左手镯 样例手镯");
    Line("CHANGEITEMADDVALUE 1 0 + 5", Outcome.Auto, "CHANGEITEMADDVALUE 武器 攻击 + 5");
    Line("CHANGEITEMADDVALUE 0 0 + 5", Outcome.Auto, "CHANGEITEMADDVALUE 衣服 防御 + 5");
    Line("CHANGEITEMADDVALUE 3 0 + 5", Outcome.No, "");
    Line("CHANGEITEMADDVALUE -1 2 + 5", Outcome.No, "");
    Line("CHANGECUSTOMITEMVALUE 1 0 + 5", Outcome.Auto, "CHANGECUSTOMITEMVALUE 武器 0 + 5");
    Line("CHANGECUSTOMITEMVALUE 1 9 + 5", Outcome.Auto, "CHANGECUSTOMITEMVALUE 武器 9 + 5");
    Line("CHANGECUSTOMITEMVALUE 1 10 + 5", Outcome.No, "");
    Line("CHANGECUSTOMITEMVALUE 14 0 + 5", Outcome.No, "");
    Line("CHANGECUSTOMITEMABIL 0 0 1 3", Outcome.Auto, "CHANGECUSTOMITEMABIL 衣服 0 1 3");
    Line("CHANGECUSTOMITEMABIL 0 12 1 3", Outcome.No, "");
    Line("CHANGECUSTOMITEMTEXT 0 样例字", Outcome.Auto, "CHANGECUSTOMITEMTEXT 衣服 样例字");
    Line("CHANGECUSTOMITEMTEXTCOLOR 1 250", Outcome.Auto, "CHANGECUSTOMITEMTEXTCOLOR 武器 250");
    Line("SETSHOWITEMWINDOWEFFECTINDEX 1 2 0", Outcome.Auto, "SETSHOWITEMWINDOWEFFECTINDEX 武器 2 0");
    Line("MAKEPOSION 0 10 5", Outcome.Auto, "MAKEPOSION 绿毒 10 5");
    Line("MAKEPOSION 1 10 5", Outcome.Auto, "MAKEPOSION 红毒 10 5");
    Line("MAKEPOSION 13 10 5", Outcome.No, "");
    Line("SETHUMATTACKMODE 1 3600", Outcome.Auto, "SETHUMATTACKMODE 和平");
    Line("SETHUMATTACKMODE 8", Outcome.No, "");
    Line("CHANGEMODE 2 1", Outcome.Auto, "CHANGEMODE INVINCIBLE 1");
    Line("CHANGENAMECOLOR 249", Outcome.Auto, "CHANGENAMECOLOR #FF0000");
    Line("PLAYSOUND Wav\\1.wav 1 0", Outcome.No, "");
    If("CHECKITEMBIND 1", Outcome.Auto, "CHECKITEMBIND 武器");
    If("CHECKITEMADDVALUE 1 0 > 5", Outcome.Auto, "CHECKITEMADDVALUE 武器 攻击 > 5");
    If("CHECKUSEITEM 1", Outcome.Ok, "CHECKUSEITEM 1");
    If("CHECKPOSEGENDER WOMAN", Outcome.Auto, "CHECKPOSEGENDER 女");
    If("CHECKATTACKMODE 0", Outcome.Auto, "CHECKATTACKMODE 全体");
    If("CHECKMOD 11 5 = 1", Outcome.Auto, "CHECKMOD 11 5 1");
    If("DAYOFMONTH > 15", Outcome.No, "");
    If("DAYOFMONTH 1 10", Outcome.Ok, "DAYOFMONTH 1 10");
    If("CHECKTIMER", Outcome.No, "");
    If("ISNEWHUMAN", Outcome.Auto, "EQUAL U9997 1");
    If("NOT ISNEWHUMAN", Outcome.Auto, "NOT EQUAL U9997 1");
    Line("GETRANDOMLINETEXT ..\\QuestDiary\\名单.txt S1", Outcome.Auto, "GETRANDOMTEXT ..\\QuestDiary\\名单.txt T5001");
    If("GENDERMAN", Outcome.Auto, "CHECKGENDER Male");
    If("CHECKMAGIC 雷电术", Outcome.Auto, "CHECKSKILL ThunderBolt");
    If("ISSYSOP", Outcome.Auto, "ISADMIN");
    If("CHECKSLAVENAME 神兽", Outcome.Auto, "CHECKPET 神兽");
    If("CHECKMONMAP 3 = 0", Outcome.Auto, "CHECKMON = 0 3");

    If("CHECKLEVELEX > 40", Outcome.Auto, "LEVEL > 40");
    If("CHECKLEVEL 40", Outcome.Auto, "LEVEL >= 40");
    If("NOT CHECKJOB Wizard", Outcome.Auto, "NOT CHECKCLASS Wizard");
    If("GENDER WOMAN", Outcome.Auto, "CHECKGENDER Female");
    If("CHECKGOLD 100", Outcome.Auto, "CHECKGOLD >= 100");
    If("CHECKGOLD > 100", Outcome.Ok, "CHECKGOLD > 100");
    If("CHECKGAMEGOLD > 100", Outcome.Auto, "CHECKCREDIT > 100");
    If("CHECKPKPOINT 2", Outcome.Auto, "CHECKPKPOINT >= 200");
    If("HOUR 8 20", Outcome.Auto, "CHKTIME 8:00 20:59");
    If("HOUR 8", Outcome.Auto, "CHKTIME 8:00 8:59");
    If("MIN 0 30", Outcome.Auto, "CHECKCALC <$TIME(mm)> >= 0 / CHECKCALC <$TIME(mm)> <= 30");
    Line("MIN 0 30", Outcome.No, check: true, any: true);
    If("DAYOFWEEK Sat", Outcome.Auto, "CHKWEEKDAY 6");
    If("DAYOFWEEK Sun Mon", Outcome.Auto, "CHKWEEKDAY 7 1");
    If("CHECKHUM 3 10", Outcome.Auto, "CHECKHUM >= 10 3");
    If("CHECKMONMAP 3 10", Outcome.Auto, "CHECKMON >= 10 3");
    If("EQUAL <$MAP> 3", Outcome.Auto, "CHKSTR <$MAP> = 3");
    If("LARGE <$LEVEL> 3", Outcome.Auto, "CHECKCALC <$LEVEL> > 3");

    Line("MOV N1 <$STR(P2)>", Outcome.Auto, "MOV U5001 <$STR(U2002)>");
    Line("INC M3 N4", Outcome.Auto, "INC U4003 <$STR(U5004)>");
    Line("GIVE 屠龙 N1", Outcome.Auto, "GIVE 屠龙 <$STR(U5001)>");
    Line("GIVE 屠龙 U1", Outcome.Auto, "GIVE 屠龙 <$STR(U1)>");
    Line("MAPMOVE D701 10 10", Outcome.Ok, "MAPMOVE D701 10 10");
    Line("MAPMOVE N0 N1 N2", Outcome.Auto, "MAPMOVE N0 <$STR(U5001)> <$STR(U5002)>");
    Line("SENDMSG 6 地图N1很好 <$STR(S1)>", Outcome.Auto, "LOCALMESSAGE \"地图N1很好 <$STR(T5001)>\" Hint");
    If("EQUAL S1 你好", Outcome.Auto, "EQUAL T5001 你好");
    Line("INC N1 1", Outcome.Auto, "INC G6001 1", robot: true);
    Line("GIVE 屠龙 1", Outcome.No, robot: true);
    Line("MONGENEX 3 330 330 祖玛教主 3 1", Outcome.Ok, robot: true);

    foreach (string token in new[] { "<$USERNAME>", "<$LEVEL>", "<$MAP>", "<$CREDIT>", "<$TIME(mm)>" }) Check(token, engine.SupportsToken(token));
    Check("没有的变量认得出", !engine.SupportsToken("<$没有这个变量>") && !engine.SupportsToken("<$NOSUCHTOKEN>"));
    Check("触发点：引擎自己载入的", engine.AutoLoadsPage("[@KillPlay]") && engine.AutoLoadsPage("[@OnTimer5]") && !engine.AutoLoadsPage("[@NoSuchTrigger]"));
    // 换过去的触发点名字，引擎里真的会触发：有这个枚举，或者程序里有这个名字
    foreach (string name in new[] { "Login", "KillMob", "AttackDamage", "StruckDamage", "Attack", "TakeOnBefore", "TakeOffBefore", "Equip", "Unequip", "UseItem", "CustomCommand", "Daily" })
        Check("引擎有触发点 _" + name, Enum.TryParse<DefaultNPCType>(name, true, out _) || engine.HasLiteral(name) || engine.HasLiteral("[@_" + name + "]"));
    Check("开服触发", engine.HasLiteral("[@Startup]"));
}

// ---------- 数据库 ----------
void Databases()
{
    string Try(string name, byte[] data)
    {
        string root = Path.Combine(work, "库" + Guid.NewGuid().ToString("N")[..6]);
        Directory.CreateDirectory(Path.Combine(root, "Envir", "Market_Def"));
        File.WriteAllBytes(Path.Combine(root, name), data);
        var source = new GomDatabase(new GameVersion(root)).Sources.Single();
        return (source.Good ? "好 " : "坏 ") + source.Result;
    }
    var many = Enumerable.Range(0, 500).Select(i => new object[] { i, "物品" + i, i % 60 }).ToArray();
    byte[] table = Samples.Paradox([("Idx", 4, 4), ("Name", 1, 20), ("StdMode", 4, 4)], many);
    Check("Paradox 多页", Try("StdItems.DB", table) == "好 读到 500 个物品", Try("StdItems.DB", table));
    byte[] secret = [.. table]; secret[0x5C] = 7;
    Check("Paradox 有密码", Try("StdItems.DB", secret).Contains("设了密码"));
    Check("Paradox 坏文件", Try("StdItems.DB", table[..3000]).Contains("没读成"));
    Check("乱写的 DB", Try("Monster.DB", new byte[5000]).Contains("没读成"));
    Check("SQLite 说清楚", Try("StdItems.db", [.. "SQLite format 3\0"u8, .. new byte[500]]).Contains("SQLite"));
    Check("Excel 说清楚", Try("StdItems.xls", new byte[500]).Contains("CSV"));
    Check("假 mdb 说清楚", Try("GameData.mdb", new byte[9000]).Contains("没读成"));
    Check("CSV", Try("Monster.csv", Samples.Gbk.GetBytes("Name,Lvl\r\n\"怪,一\",3\r\n怪二,4\r\n")) == "好 读到 2 个怪物");
}

// ---------- 整个样例版本 ----------
void Whole()
{
    string root = Samples.Create(Path.Combine(work, "样例版本"));
    string Fingerprint() => string.Join("|", Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal).Select(f => f + Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f))) + File.GetLastWriteTimeUtc(f).Ticks));
    string before = Fingerprint(), directory = Environment.CurrentDirectory;
    var r = Scanner.Scan(root);
    Check("扫完当前目录没变", Environment.CurrentDirectory == directory);

    Outcome? Of(string category, string name) => r.Groups.FirstOrDefault(g => g.Category == category && g.Name.Equals(name, StringComparison.OrdinalIgnoreCase) && g.Outcome != Outcome.Ok)?.Outcome ?? r.Groups.FirstOrDefault(g => g.Category == category && g.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.Outcome;
    Check("能跑", Of("命令", "MAPMOVE") == Outcome.Ok && Of("检测", "CHECKITEM") == Outcome.Ok && Of("触发点", "@KillPlay") == Outcome.Ok && Of("触发点", "@OnTimer1") == Outcome.Ok);
    Check("能改", Of("命令", "SENDMSG") == Outcome.Auto && Of("检测", "CHECKLEVELEX") == Outcome.Auto && Of("触发点", "@Login") == Outcome.Auto && Of("触发点", "@StdModeFunc3") == Outcome.Auto && Of("脚本调用", "#CALL") == Outcome.Auto);
    Check("不支持", Of("检测", "CHECKSOMETHINGNEW") == Outcome.No && Of("命令", "TAKESOMETHINGNEW") == Outcome.No && Of("触发点", "@MagicAttackSomething") == Outcome.No && Of("触发点", "MapQuest.txt 地图任务") == Outcome.No);
    Check("机器人里没有玩家", r.Findings.Any(f => f.File.EndsWith("RobotManage.txt") && f.Outcome == Outcome.No && f.Name.StartsWith("GIVE")));
    Check("行号对得上", r.Findings.Single(f => f.Name == "TAKESOMETHINGNEW").Line == Array.FindIndex(File.ReadAllLines(Path.Combine(r.Version.Envir, "Market_Def", "样例店-3.txt"), Samples.Gbk), l => l.StartsWith("TAKESOMETHINGNEW")) + 1);
    Check("加密两个", r.Encrypted.Select(f => f.Name).Order().SequenceEqual(["Market_Def/加密店-3.txt", "Npc_def/加密人-3.txt"]), string.Join("、", r.Encrypted.Select(f => f.Name)));
    Check("加密的没放进改好的", !r.Output.Keys.Any(k => k.Contains("加密")));
    Check("两种编码都读了", r.Encodings.ContainsKey("GBK") && r.Encodings.ContainsKey("UTF-8"));
    var missing = new[] { ("物品", "没有的物品"), ("怪物", "没有的怪"), ("地图", "X99"), ("脚本文件", "Market_Def/没脚本-3.txt"),
        ("脚本文件", "MapQuest_def/Q001.txt"), ("脚本页面", "[@丢了]"), ("脚本页面", "[@没这页]") };
    foreach (var (kind, name) in missing)
        Check($"缺{kind} {name}", r.Missing.Any(m => m.Kind == kind && m.Name == name));
    Check("地图任务缺目标定位到原表", r.Missing.Any(m => m.Name == "MapQuest_def/Q001.txt" && m.File == "MapQuest.txt" && m.Line == 1));
    Check("没有乱报缺东西", r.Missing.Select(m => (m.Kind, m.Name)).ToHashSet().SetEquals(missing),
        string.Join("、", r.Missing.Select(m => m.Name).Distinct()));

    string shop = r.Output["Envir/NPCs/样例店-3.txt"], all = r.Output["Envir/NPCs/00Default.txt"], robot = r.Output["Envir/Robot_def/RobotManage.txt"];
    Check("认不出条件或者扣除的，整页停用", shop.Contains("[@兑换]\r\n#ACT\r\nLOCALMESSAGE \"这个功能还没搬好\" System\r\n; ----") && shop.Contains("; [不支持] TAKESOMETHINGNEW 金矿 10 5\r\n; GIVE 样例药 5") && !shop.Contains("\nTAKEGOLD 1000") && r.Stopped.Any(s => s.Page == "[@兑换]"));
    Check("换行拆开", shop.Contains("元宝\r\n \r\n<买东西/@buy>") && !shop.Contains('\\' + "\r\n"));
    Check("颜色换了", shop.Contains("{今日特价/Red}"));
    Check("功能页面换名", shop.Contains("<特殊修理/@SREPAIR>") && shop.Contains("<仓库/@STORAGE>"));
    Check("元宝变量没弄反", shop.Contains("你有<$CREDIT>元宝"));
    Check("同名调用不会撞", shop.Contains("[@公告]\r\n#INCLUDE [QuestDiary\\公共.txt] @公告") && shop.Contains("[@公告_2]\r\n#INCLUDE [QuestDiary\\更深.txt] @公告"));
    Check("临时变量补清零", all.Contains("MOV U5001 0") && all.Contains("MOV T5001 \"\"") && all.Contains("[@_Daily]") && all.Contains("[@Startup]"));
    Check("两处上线触发接起来", all.Split("[@_Login]").Length == 2 && all.Contains("SETONTIMER 1 60\r\n#IF\r\n#SAY\r\n欢迎回来。"));
    Check("自定义命令触发", all.Contains("[@_CustomCommand(回城)]"));
    Check("每天几点拆成七条", Enumerable.Range(1, 7).All(d => robot.Contains($"RUNONWEEK {d}:12:00 @攻城")) && !robot.Contains("@没这页"));
    Check("机器人里不用引用", !robot.Contains("#INCLUDE") && robot.Contains("[@收尾]"));
    Check("改好的脚本引擎全收", r.LoadProblems.Count == 0 && r.LoadedScripts == 2, string.Join("；", r.LoadProblems.Select(p => p.File + "：" + p.Message)));

    Check("地图导入文件", r.Output["导入用/MapInfo.txt"].Contains("[D001 样例矿洞] DARK MINE(1) NORANDOMMOVE LIGHTNING(20)\r\n") && r.Output["导入用/MapInfo.txt"].Contains("[3 样例土城] MINIMAP(103)\r\n") && r.Output["导入用/MapInfo.txt"].Contains("STARTZONE(3,15,330,330)"));
    Check("刷怪导入文件", r.Output["导入用/MonGen.txt"].Contains("D001,50,50,样例鹿,30,20,5,0\r\n") && r.Output["导入用/MonGen.txt"].Contains("D001,70,70,样例鹿") && r.Output["导入用/MonGen.txt"].Contains("3,330,330,样例卫士,0,1,1,4"));
    Check("NPC 导入文件", r.Output["导入用/NPC.csv"].Contains(",样例店-3,3,330,335,样例掌柜,12,120,") && !r.Output["导入用/NPC.csv"].Contains("X99"));
    Check("数据库", r.Database.ItemNames.Count == 4 && r.Database.Monsters.Count == 3 && r.Database.Magics.Contains("火球术") && r.Database.Items.Single(i => i.Name == "样例卷") == new GomItem("样例卷", 31, 3, r.Database.Items.Single(i => i.Name == "样例卷").AniCount));

    // 改好的爆率交给引擎自己的爆率读取
    using (var engine = new Engine())
    {
        engine.AddNames(r.Database.ItemNames, []);
        foreach (var (monster, lines) in new[] { ("样例鹿", 4), ("样例王", 3) })
        {
            string path = Path.Combine(engine.Sandbox, monster + ".txt");
            File.WriteAllText(path, r.Output[$"Envir/Drops/{monster}.txt"], Samples.Utf8);
            while (MessageQueue.Instance.MessageLog.TryDequeue(out _)) { }
            var drops = new List<DropInfo>();
            DropInfo.Load(drops, monster, path);
            Check("引擎读爆率 " + monster, drops.Count == lines && MessageQueue.Instance.MessageLog.IsEmpty, $"{drops.Count} 条，{MessageQueue.Instance.MessageLog.Count} 条提示");
            if (monster == "样例王") Check("分组爆率", drops.Any(d => d.GroupedDrop is { Random: true, Count: 2 } && d.Chance == 3));
        }

        // 复查不是摆设：坏脚本、坏定时要报得出来
        File.WriteAllText(Path.Combine(engine.EnvirFolder, "NPCs", "坏的.txt"), "[@Main]\n#乱写\n");
        Check("坏脚本报得出来", engine.Load("坏的", false).Messages.Count > 0);
        Directory.CreateDirectory(Path.Combine(engine.EnvirFolder, "Robot_def"));
        File.WriteAllText(Path.Combine(engine.EnvirFolder, "Robot_def", "RobotManage.txt"), robot);
        Check("定时文件引擎收", engine.CheckRobots() == "", engine.CheckRobots());
        File.WriteAllText(Path.Combine(engine.EnvirFolder, "Robot_def", "RobotManage.txt"), ";!RobotSchedulesEnabled=True\n#AutoRun NPC SEC x @页\n");
        Check("坏定时报得出来", engine.CheckRobots().Length > 0);
    }

    var again = Scanner.Scan(root);
    Check("连着扫两次结果一样", again.Score == r.Score && again.Output.SequenceEqual(r.Output) && again.LoadProblems.Count == 0 && again.Findings.SequenceEqual(r.Findings));

    string output = Path.Combine(work, "结果");
    string report = Report.Write(r, output);
    string html = File.ReadAllText(report);
    Check("报告内容", html.Contains("CHECKSOMETHINGNEW") && html.Contains("加密店") && html.Contains($"{r.Score}<small>%") && !html.Contains("<text:"));
    Check("明细齐全", Directory.GetFiles(Path.Combine(output, "明细"), "*.csv").Length == 8);
    Check("改好的是 UTF-8", File.ReadAllText(Path.Combine(output, "改好的", "Envir", "NPCs", "样例店-3.txt"), Samples.Utf8) == shop);
    Check("结果不肯放进版本里", Throws(() => Report.Write(r, Path.Combine(root, "结果"))).Contains("不能放在版本文件夹里面"));
    Check("不盖掉已有的结果", Throws(() => Report.Write(r, output)).Contains("已经有东西"));
    Check("原文件一个字没动", Fingerprint() == before);
}

// ---------- 拖错东西 ----------
void Folders()
{
    string empty = Path.Combine(work, "空的"), zip = Path.Combine(work, "版本.zip");
    Directory.CreateDirectory(empty);
    File.WriteAllText(zip, "x");
    Check("空文件夹", Throws(() => Scanner.Scan(empty)).Contains("没找到 Envir"));
    Check("压缩包", Throws(() => Scanner.Scan(zip)).Contains("先解压"));
    Check("不存在", Throws(() => Scanner.Scan(Path.Combine(work, "没有"))).Contains("找不到"));
    string root = Path.Combine(work, "样例版本");
    Check("直接拖 Envir 也行", Scanner.Scan(Path.Combine(root, "Mir200", "Envir")) is { ScriptFiles: > 5 } inner && inner.Database.ItemNames.Count == 4);
}
