namespace GomImportCheck.Tests;

/// <summary>第二遍检查出来的：菜单点不动、隔一次不跑、几种绕过去的白送，还有停得太多。</summary>
internal static partial class SafetyTests
{
    public static void Again(string work, Action<string, bool, string> check)
    {
        void Check(string what, bool good, string detail = "") => check("不白送（二）：" + what, good, detail);
        const string whole = "#ACT|LOCALMESSAGE \"这个功能还没搬好\" System", part = "#IF|#ACT|LOCALMESSAGE \"这里有一部分还没搬好\" Hint";
        string deep = string.Concat(Enumerable.Range(1, 10).Select(i => $"[@层{i}]\n{{\n#IF\n#ACT\nMOV N{i} 1\n{(i < 10 ? $"#CALL [\\深.txt] @层{i + 1}\n" : "")}}}\n"));
        var files = new Dictionary<string, string>
        {
            ["QuestDiary/深.txt"] = deep,
            ["QuestDiary/会员.txt"] = Locked,
            ["QuestDiary/空的.txt"] = "\n",
            ["QuestDiary/公用.txt"] = """
                [@菜单]
                {
                #IF
                #SAY
                选一个。
                <传送/@传送>
                }
                [@收钱菜单]
                {
                #IF
                CHECKGOLD 10
                #ACT
                TAKE 金币 10
                MOV N7 1
                #SAY
                收了十块。
                <传送/@传送>
                }
                [@收石头]
                {
                #IF
                CHECKITEM 样例石 1
                #ACT
                TAKE 样例石 1
                MOV N5 1
                }
                [@查封号]
                {
                #IF
                CHECKNOSUCH 1
                #ACT
                SENDMSG 6 你被封了
                }
                """,
        };
        var r = Small(work, files, """
            [@main]
            #CALL [\公用.txt] @菜单
            [@传送]
            到了。
            [@先判断再菜单]
            #IF
            CHECKGOLD 5
            #ACT
            #CALL [\公用.txt] @菜单
            #IF
            CHECKGOLD 99
            #ACT
            GIVE 样例药 1
            [@收钱在中间]
            #IF
            #ACT
            #CALL [\公用.txt] @收钱菜单
            #IF
            EQUAL N7 1
            #ACT
            GIVE 样例药 1
            [@收钱在最后]
            #IF
            CHECKGOLD 10
            #ACT
            #CALL [\公用.txt] @收钱菜单
            BREAK
            #IF
            #ACT
            SENDMSG 6 钱不够
            [@收完再给]
            #IF
            #ACT
            MOV N5 0
            #CALL [\公用.txt] @收石头
            #IF
            EQUAL N5 1
            #ACT
            GIVE 样例剑 1
            [@三个或者]
            #IF
            CHECKLEVELEX > 60
            #OR
            CHECKGOLD 7
            #OR
            CHECKITEM 样例石 9
            #ACT
            BREAK
            #IF
            #ACT
            GIVE 样例剑 1
            [@或者接如果]
            #OR
            CHECKGOLD 7
            CHECKGOLD 8
            #IF
            CHECKLEVELEX > 60
            #ACT
            GIVE 样例剑 1
            [@改名送礼]
            #IF
            #ACT
            NOSUCHRENAME 甲
            GIVE 样例剑 1
            [@收钱改名]
            #IF
            CHECKGOLD 100
            #ACT
            TAKE 金币 100
            NOSUCHRENAME 甲
            [@改名再跳]
            #IF
            #ACT
            NOSUCHRENAME 甲
            GOTO @发货
            [@发货]
            #IF
            #ACT
            GIVE 样例剑 1
            [@转生]
            #IF
            CHECKLEVELEX > 40
            #ACT
            RENEWLEVEL 1
            GIVE 样例剑 1
            [@只改名]
            #IF
            #ACT
            NOSUCHRENAME 甲
            SENDMSG 6 好了
            [@会员]
            #IF
            NOT CHECKNAMELIST QuestDiary\会员.txt
            #ACT
            BREAK
            #IF
            #ACT
            GIVE 样例剑 1
            [@跳去收钱]
            #IF
            #ACT
            GIVE 样例剑 1
            GOTO @坏的收钱
            [@坏的收钱]
            #IF
            #ACT
            TAKENOSUCH 5
            [@绕一圈]
            #IF
            #ACT
            GIVE 样例剑 1
            GOTO @中转
            [@中转]
            #IF
            #ACT
            DELAYGOTO 1000 @坏的收钱
            [@去看坏的]
            #IF
            #ACT
            GOTO @坏的收钱
            [@贴着减]
            #IF
            CHECKGAMEGOLD 10
            #ACT
            GAMEGOLD -10
            GIVE 样例剑 1
            [@没这东西]
            #IF
            NOT CHECKITEM 没有的剑 1
            #ACT
            GIVE 样例剑 1
            [@收没有的]
            #IF
            #ACT
            TAKE 没有的石 1
            GIVE 样例剑 1
            [@给没有的]
            #IF
            CHECKGOLD 5
            #ACT
            TAKE 金币 5
            GIVE 没有的剑 1
            [@贴着写注释]
            #IF
            CHECKITEM 样例石 2;要两个
            #ACT
            TAKE 样例石 2;收两个
            GIVE 样例剑 1//给一把
            [@一个]
            #IF
            #ACT
            TAKE 样例石 1个
            GIVE 样例剑 1
            [@小数]
            #IF
            #ACT
            MOV N1 0.5
            TAKE 金币 <$STR(N1)>
            GIVE 样例剑 1
            [@除零]
            #IF
            #ACT
            DIV N1 0
            GIVE 样例剑 1
            [@随机字]
            #IF
            #ACT
            GETRANDOMTEXT ..\QuestDiary\空的.txt S3
            GIVE 样例剑 1
            [@背包]
            #IF
            CHECKBAGGAGE
            #ACT
            GIVE 样例剑 1
            [@太深]
            #IF
            #ACT
            #CALL [\深.txt] @层1
            GIVE 样例剑 1
            [@新人]
            #IF
            ISNEWHUMAN
            #ACT
            GIVE 样例剑 1
            """,
            "[@StdModeFunc7]\n#IF\nCHECKGAMEGOLD 10\n#ACT\nGAMEGOLD - 10\n#IF\nCHECKNOSUCH 1\n#ACT\nGIVE 样例剑 1\n[@StdModeFunc8]\n#IF\nCHECKNOSUCH 1\n#ACT\nGIVE 样例剑 1\n" +
            "[@OnKillMob]\n#IF\nCHECKGOLD 5\n#ACT\nSENDMSG 6 甲\nBREAK\n#IF\nCHECKNOSUCH 1\n#ACT\nGIVE 样例剑 1\n#IF\n#ACT\nBREAK\n" +
            "[@Login]\n#IF\n#ACT\nNOSUCHRENAME 甲\n#IF\nCHECKGOLD 5\n#ACT\nGIVE 样例药 1\n" +
            "[@TakeOnEx]\n#IF\nCHECKGOLD 6\n#ACT\nSENDMSG 6 乙\n#IF\nCHECKGOLD 5\n#ACT\nPAYNOSUCH 5\nMOV N31 1\n#IF\nEQUAL N31 1\n#ACT\nGIVE 样例药 1\n" +
            "[@TakeOffEx]\n#IF\nCHECKGOLD 5\n#ACT\nPLAYNOSUCH 5\nMOV N32 1\nSENDMSG 6 丙\n#IF\nCHECKGOLD 5\n#ACT\nGIVE 样例药 1\n");
        string shop = r.Output["Envir/NPCs/店-3.txt"], all = r.Output["Envir/NPCs/00Default.txt"];
        void Is(string label, string wanted) => Check(label, Live(Page(shop, label)) == wanted, Live(Page(shop, label)));
        void Has(string label, string wanted) => Check(label, Live(Page(shop, label)).Contains(wanted), Live(Page(shop, label)));

        Is("[@main]", "#ACT|GOTO @菜单");
        Has("[@先判断再菜单]", "#ACT|GOTO @菜单|#IF");
        Has("[@收钱在中间]", "LOOPGOTO @收钱菜单 1|#IF");
        Check("点不动的标出来", r.Changes.Any(c => c.Confirm && c.Note.Contains("按钮点不动")));
        Has("[@收钱在最后]", "GOTO @收钱菜单|BREAK");
        Has("[@收完再给]", "LOOPGOTO @收石头 1|#IF");
        Is("[@三个或者]", "#OR|LEVEL > 60|CHECKGOLD >= 7|CHECKITEM 样例石 9|#ACT|BREAK|#IF|#ACT|GIVE 样例剑 1|#IF|#ACT");
        foreach (string label in new[] { "[@或者接如果]", "[@改名送礼]", "[@收钱改名]", "[@改名再跳]", "[@会员]", "[@跳去收钱]", "[@坏的收钱]", "[@绕一圈]", "[@贴着减]", "[@没这东西]", "[@收没有的]", "[@给没有的]", "[@一个]", "[@小数]", "[@除零]", "[@随机字]", "[@太深]" }) Is(label, whole);
        Has("[@转生]", "MOV U9999 <$REBIRTH>|INC U9999 1|RENEWLEVEL <$STR(U9999)> 0 0|GIVE 样例剑 1");
        Has("[@转生]", "#IF|CHECKCALC <$REBIRTH> < <$STR(G9990)>|LEVEL > 40|#ACT|");
        var cap = Small(work, new Dictionary<string, string>
        {
            ["QuestDiary/升阶.txt"] = "[@升阶]\n{\n#IF\n#ACT\nRENEWLEVEL 1\n}\n"
        }, """
            [@选项]
            #IF
            CHECKGOLD 99
            #ACT
            SENDMSG 6 提示
            #ELSEACT
            GAMEGOLD - 7
            RENEWLEVEL 1
            [@分段]
            #IF
            CHECKGAMEGOLD 7
            #ACT
            GAMEGOLD - 7
            MOV N5 1
            #IF
            EQUAL N5 1
            #ACT
            RENEWLEVEL 1
            [@直达]
            #ACT
            TAKE 样例石 1
            GOTO @升
            [@中转]
            #ACT
            GAMEGOLD - 7
            GOTO @下一页
            [@下一页]
            #ACT
            GOTO @升
            [@升]
            #ACT
            RENEWLEVEL 1
            [@任选]
            #OR
            CHECKGOLD 20
            CHECKITEM 样例石 2
            #ACT
            GAMEGOLD - 7
            RENEWLEVEL 1
            [@调用]
            #IF
            #ACT
            GAMEGOLD - 7
            #CALL [\升阶.txt] @升阶
            [@先办别的]
            #IF
            CHECKITEM 样例石 1
            #ACT
            TAKE 样例石 1
            GIVE 样例药 1
            BREAK
            #IF
            CHECKGAMEGOLD 8
            #ACT
            GAMEGOLD - 8
            RENEWLEVEL 1
            [@普通菜单]
            #SAY
            <升阶/@升>
            #ACT
            GAMEGOLD - 1
            [@不相干]
            #ACT
            GAMEGOLD - 4
            GOTO @回去
            [@回去]
            #ACT
            GOTO @不相干
            """);
        string Converted(string name) => Live(Page(cap.Output["Envir/NPCs/店-3.txt"], $"[@{name}]"));
        const string room = "CHECKCALC <$REBIRTH> < <$STR(G9990)>";
        foreach (string name in new[] { "选项", "分段", "直达", "中转", "任选", "调用" })
        {
            string page = Converted(name);
            int guard = page.IndexOf(room, StringComparison.Ordinal);
            int fee = page.IndexOf(name == "直达" ? "TAKE 样例石 1" : "TAKECREDIT 7", StringComparison.Ordinal);
            Check(name + "扣除前核对上限", guard >= 0 && fee > guard, page);
        }
        Check("任选仍是任选", Converted("任选").Contains("#OR|CHECKGOLD >= 20|CHECKITEM 样例石 2"));
        Check("普通对话选项不把上限带回菜单", !Converted("普通菜单").Contains(room) && Converted("普通菜单").Contains("TAKECREDIT 1"));
        Check("不相关的循环跳转照旧", !Converted("不相干").Contains(room) && Converted("不相干").Contains("TAKECREDIT 4"));
        Check("转生说明跟判断一致", !cap.Changes.Any(c => c.Note.Contains("还会照收")));
        Check("只在原判断的另一支查上限", Converted("选项").StartsWith("#IF|CHECKGOLD >= 99|#ACT|LOCALMESSAGE \"提示\"", StringComparison.Ordinal)
            && Converted("选项").Contains("BREAK|#IF|" + room + "|#ACT|TAKECREDIT 7"), Converted("选项"));
        Check("同一笔只加一次判断", Converted("中转").Split(room).Length == 2, Converted("中转"));
        Check("办完就结束的其他交易照旧", Converted("先办别的").StartsWith("#IF|CHECKITEM 样例石 1|#ACT|TAKE 样例石 1|GIVE 样例药 1|BREAK|#IF|" + room),
            Converted("先办别的"));
        Check("最多转几次在开服时放好", Live(Page(all, "[@Startup]")).Contains("MOV G9990 10"), Live(Page(all, "[@Startup]")));
        string set = Path.Combine(Path.GetTempPath(), "转生设置" + Guid.NewGuid().ToString("N")[..6]);
        Directory.CreateDirectory(Path.Combine(set, "Configs"));
        File.WriteAllText(Path.Combine(set, "Configs", "RebirthTitle.ini"), "[Rebirth]\r\nMaxRebirth=66\r\n");
        Check("最多转几次跟着服务端的设置", GomImportCheck.Import.ServerWriter.Rebirths(set, all).Contains("MOV G9990 66\r\n"));
        Directory.Delete(set, true);
        Is("[@只改名]", "#IF|#ACT|LOCALMESSAGE \"好了\" Hint");
        Is("[@去看坏的]", "#IF|#ACT|GOTO @坏的收钱");
        Is("[@贴着写注释]", "#IF|CHECKITEM 样例石 2|#ACT|TAKE 样例石 2|GIVE 样例剑 1");
        Has("[@背包]", "HASBAGSPACE >= 1|#ACT|GIVE 样例剑 1");
        Check("加密名单列出来", r.BrokenLists.Any(b => b.Name.EndsWith("会员.txt")) && !r.Output.ContainsKey("Envir/QuestDiary/会员.txt") && Report.Priorities(r).Any(p => p.Contains("名单加密")));
        Check("双击物品整页停，退回来", Live(Page(all, "[@_UseItem(7)]")) == whole + "|GIVE 样例符 1", Live(Page(all, "[@_UseItem(7)]")));
        Check("分不清是哪一件的不乱退", Live(Page(all, "[@_UseItem(8)]")) == whole && r.Stopped.Any(s => s.Page == "[@StdModeFunc8]" && s.Why.Contains("样例令甲、样例令乙")), Live(Page(all, "[@_UseItem(8)]")));
        Check("触发页留下的 BREAK 后面垫空段", Live(Page(all, "[@_KillMob]")).EndsWith("BREAK|#IF|#ACT"), Live(Page(all, "[@_KillMob]")));
        Check("上线页不相干的段照跑", Live(Page(all, "[@_Login]")).Contains("GIVE 样例药 1"), Live(Page(all, "[@_Login]")));
        // 引擎自己有了 TakeOnEx 触发以后，页名就不用换
        string on = all.Contains("[@TakeOnEx]", StringComparison.OrdinalIgnoreCase) ? "[@TakeOnEx]" : "[@_Equip]", off = all.Contains("[@TakeOffEx]", StringComparison.OrdinalIgnoreCase) ? "[@TakeOffEx]" : "[@_Unequip]";
        Check("触发页前一段没收到钱还记着付过了，从那一段往后停", Live(Page(all, on)) == "#IF|CHECKGOLD >= 6|#ACT|LOCALMESSAGE \"乙\" Hint", Live(Page(all, on)));
        Check("触发页记了没人用的变量，不停", Live(Page(all, off)).Contains("GIVE 样例药 1"), Live(Page(all, off)));
        Check("用了“新人”判断的，上线页最前面数次数", Live(Page(all, "[@_Login]")).StartsWith("#ACT|INC U9997 1|#IF"), Live(Page(all, "[@_Login]")));
        Check("改完引擎全收", r.LoadProblems.Count == 0, string.Join("；", r.LoadProblems.Select(p => p.File + "：" + p.Message)));

        // 停得太多
        string head = "#IF\nCHECKNOSUCH 1\n#ACT\nSENDMSG 6 你被封了\nBREAK\n#IF\n#SAY\n看看。\n<买药/@买药>\n";
        const string shopping = "[@买药]\n#IF\nCHECKGOLD 5\n#ACT\nTAKE 金币 5\nGIVE 样例药 1\n", gift = "[@领]\n#IF\n#ACT\nGIVE 样例剑 1\n";
        string Main(string npc, out ScanResult result) => Live(Page((result = Small(work, files, npc)).Output["Envir/NPCs/店-3.txt"], "[@main]"));
        string open = Main("[@main]\n" + head + shopping, out var first);
        Check("首页只有对话，只停认不出的那一段", open == part + "|#IF|#SAY|看看。<买药/@买药>" && first.Stopped.Where(s => s.File.Contains("店-3")).ToList() is [{ How: Stopping.Part }], open);
        string shut = Main("[@main]\n" + head + "<领/@领>\n" + shopping + gift, out var second);
        Check("后面有白给的页，挡人的条件不能少", shut == whole && Report.Doors(second) is ["店-3"] && Report.Priorities(second)[0].Contains("第一页就停用"), shut);
        string call = Main("[@main]\n#CALL [\\公用.txt] @查封号\n#IF\n#SAY\n看看。\n<领/@领>\n" + gift, out var third);
        Check("公共抬头里只提示的条件认不出，首页照开", call.Contains("LOOPGOTO @查封号 1|#IF|#SAY|看看。<领/@领>") && !third.Stopped.Any(s => s.File.Contains("店-3")) && third.Stopped.Any(s => s is { Page: "[@查封号]", How: Stopping.Part }), call);
        string writes = Main("[@main]\n#IF\nCHECKNOSUCH 1\n#ACT\nMOV N1 1\n#IF\n#SAY\n看看。\n", out _);
        Check("那一段改了变量，还是整页停", writes == whole, writes);
    }
}
