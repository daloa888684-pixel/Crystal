namespace GomImportCheck.Tests;

internal static class TitleDisplayTests
{
    public static void Run(string work, Action<string, bool, string> check)
    {
        string version = ImportSamples.Version(Path.Combine(work, "称号显示"));
        string root = Path.Combine(version, "Mir200", "Envir");
        void Write(string name, string text)
        {
            string file = Path.Combine(root, name);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, text, Samples.Gbk);
        }

        Write("Market_Def/样例店-3.txt", """
            [@main]
            #SAY
            <晋升/@晋升> <转生/@转生> <坏条件/@坏条件> <坏奖励/@坏奖励>
            [@晋升]
            #IF
            CHECKTITLE 11
            #ACT
            CONFERTITLE 12
            DELTITLE 11
            GAMEGOLD - 7
            SETICON 0 2 7 3 1 1
            SETICON 2 -1
            [@转生]
            #ACT
            TAKE 样例铁 2
            GAMEGOLD - 5
            RENEWLEVEL 1
            #CALL [\头顶.txt] @重算
            [@坏条件]
            #IF
            SETICON 1 -1
            #ACT
            GAMEGOLD - 1
            CONFERTITLE 13
            [@坏奖励]
            #ACT
            GAMEGOLD - 3
            UNKNOWNREWARD 4
            SETICON 0 1 3 4 5 6
            [@免费撤]
            #ACT
            DELTITLE 11
            GOTO @免费领
            [@免费领]
            #ACT
            CONFERTITLE 12
            [@免费收回]
            #ACT
            TAKETITLE 12
            GOTO @免费领
            [@收费换]
            #ACT
            GAMEGOLD - 45
            GOTO @换新
            [@换新]
            #ACT
            DEPRIVETITLE 11
            CONFERTITLE 12
            [@先付款]
            #ACT
            GAMEGOLD - 41
            GOTO @转去
            [@转去]
            #ACT
            GOTO @领称号
            [@领称号]
            #ACT
            CONFERTITLE 11
            [@先领称号]
            #ACT
            CONFERTITLE 12
            #CALL [\头顶.txt] @收费
            [@分段]
            #IF
            CHECKTITLE 11
            #ACT
            TAKE 样例铁 8
            #IF
            CHECKTITLE 12
            #ACT
            CONFERTITLE 13
            [@配套]
            #IF
            CHECKTITLE 11
            #ACT
            TAKE 样例铁 1
            CONFERTITLE 12
            deprivetitle 11
            BREAK
            #IF
            CHECKTITLE 12
            #ACT
            CONFERTITLE 13
            DELTITLE 12
            TAKE 样例铁 1
            [@少参数]
            #ACT
            GAMEGOLD - 43
            CONFERTITLE
            [@清空后显示]
            #IF
            #ACT
            MOV S99
            MOV S18 2
            DIV M18 100
            #IF
            CHECKLEVELEX > 0
            #ACT
            SETRANKLEVELNAME %s\样例排行\<$STR(U20)>\<$STR(S99)>
            [@重写后显示]
            #IF
            #ACT
            MOV S99
            MOV S99 私有内容
            SETRANKLEVELNAME %s\样例排行\<$STR(S99)>
            [@多参数]
            #ACT
            GAMEGOLD - 44
            CONFERTITLE 12 60
            """);
        Write("QuestDiary/头顶.txt", """
            [@重算]
            #ACT
            SETRANKLEVELNAME %S\未知:<$不明>
            MOV U8 42
            [@收费]
            #ACT
            GAMEGOLD - 42
            """);
        Write("Market_Def/QFunction-0.txt", """
            [@TitleOn11]
            #ACT
            SETRANKLEVELNAME <$TITLE>%s
            [@TitleOff11]
            #ACT
            SETICON 0 -1
            [@StdModeFunc61]
            #IF
            NOT CHECKTITLE 11
            #ACT
            CONFERTITLE 11
            SETICON 0 2 5 1 1 1 2
            [@StdModeFunc62]
            #ACT
            MOV U4 25
            #CALL [\头顶.txt] @重算
            [@榜后]
            #IF
            CHECKTITLE 11
            #ACT
            SETICON 0 -1
            """);
        Write("Robot_def/AutoRunRobot.txt", "#AutoRun NPC RUNONDAY 00:00 @清榜\n");
        Write("Robot_def/RobotManage.txt", """
            [@清榜]
            #ACT
            MOV G10 0
            MOV G11 0
            MOV G12 0
            MOV G13 0
            GMEXECUTE TRIGGER @榜后
            [@不明]
            #ACT
            MOV G21 0
            GMEXECUTE OTHER @榜后
            [@缺页]
            #ACT
            MOV G22 0
            GMEXECUTE TRIGGER @缺的
            """);
        string shop = Path.Combine(root, "Market_Def/样例店-3.txt");
        byte[] before = File.ReadAllBytes(shop);
        var scan = Scanner.Scan(version);
        string npc = scan.Output["Envir/NPCs/样例店-3.txt"], all = scan.Output["Envir/NPCs/00Default.txt"];
        string robot = scan.Output["Envir/Robot_def/RobotManage.txt"];
        bool Runs(string text, string cmd) => text.Split('\n').Any(line => line.Trim().Equals(cmd, StringComparison.OrdinalIgnoreCase));
        bool Stops(string page) => scan.Stopped.Any(p => p.Page.Equals("[@" + page + "]", StringComparison.OrdinalIgnoreCase));
        void Verify(string name, bool ok) => check("称号显示 " + name, ok,
            string.Join("、", scan.Stopped.Select(p => p.Page + p.Why)));
        Verify("有旧称号才能扣费晋升", !Stops("晋升") && Runs(npc, "CHECKTITLE 11") &&
            Runs(npc, "CONFERTITLE 12") && Runs(npc, "DELTITLE 11") && Runs(npc, "TAKECREDIT 7") && Runs(npc, "SETICON 2 -1"));
        Verify("只去掉默认清空的排行后缀", Runs(npc, @"SETRANKLEVELNAME %s\样例排行\<$STR(U20)>") &&
            npc.Split('\n').Count(line => line.TrimStart().StartsWith("SETRANKLEVELNAME %s\\样例排行", StringComparison.Ordinal)) == 1);
        Verify("文字不明仍转生并调用重算", !Stops("转生") && !Stops("重算") && Runs(npc, "TAKE 样例铁 2") &&
            Runs(npc, "TAKECREDIT 5") && Runs(npc, "RENEWLEVEL <$STR(U9999)> 0 0"));
        Verify("按编号换戴", all.Contains("[@_TitleOn(11)]") && all.Contains("[@_TitleOff(11)]") &&
            Runs(all, "SETRANKLEVELNAME <$TITLE>%s") && Runs(all, "SETICON 0 -1"));
        Verify("授予和使用分开看", !Stops("StdModeFunc61") && !Stops("StdModeFunc62") && Runs(all, "CONFERTITLE 11") && Runs(all, "MOV U4 25"));
        Verify("只标出跳过的显示行", scan.Findings.Count(f => f.Outcome == Outcome.No && f.Note.Contains("仅跳过显示") &&
            f.Name is "SETICON" or "SETRANKLEVELNAME" && f.Line > 0) >= 3 && !Runs(npc, "SETICON 0 2 7 3 1 1"));
        Verify("未知条件及奖励仍拦截", Stops("坏条件") && Stops("坏奖励") && !Runs(npc, "TAKECREDIT 1") && !Runs(npc, "TAKECREDIT 3"));
        Verify("每日清榜再通知在线玩家", !Stops("清榜") && Enumerable.Range(10, 4).All(i => Runs(robot, $"MOV G{i} 0")) &&
            Runs(robot, "NOTIFYONLINE 榜后") && all.Contains("[@_Online(榜后)]"));
        Verify("未知指令与缺页不能先清榜", !Runs(robot, "MOV G21 0") && !Runs(robot, "MOV G22 0") &&
            !Runs(robot, "GMEXECUTE OTHER @榜后") && !Runs(robot, "NOTIFYONLINE 缺的"));
        Verify("免费收回和授予可以跳页", !Stops("免费撤") && !Stops("免费领") && !Stops("免费收回") &&
            Runs(npc, "GOTO @免费领"));
        Verify("收费与换称号应在同一支", Stops("收费换") && !Runs(npc, "TAKECREDIT 45"));
        Verify("相隔两次自动跳转不能只收钱", Stops("先付款") && !Runs(npc, "TAKECREDIT 41"));
        Verify("授予和收费分开也要拦", Stops("先领称号") && Stops("分段") && !Runs(npc, "TAKE 样例铁 8"));
        Verify("每档收发在一支的正常晋升保留", !Stops("配套") && Runs(npc, "deprivetitle 11"));
        Verify("授予参数不清楚不能收费", !Runs(npc, "TAKECREDIT 43") && !Runs(npc, "TAKECREDIT 44"));
        Verify("保留源文件", before.SequenceEqual(File.ReadAllBytes(shop)));
    }
}
