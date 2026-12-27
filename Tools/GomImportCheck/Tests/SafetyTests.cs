using GomImportCheck.Import;
using Server;
using Server.MirEnvir;

namespace GomImportCheck.Tests;

/// <summary>改坏了会白送东西、或者没读到数据却说搬完了的地方，一条一条盯住。</summary>
internal static partial class SafetyTests
{
    public static void Run(string work, Action<string, bool, string> check)
    {
        void Check(string what, bool good, string detail = "") => check("不白送：" + what, good, detail);
        var files = new Dictionary<string, string>();
        ScanResult Scan(string npc, string quest = "", string robot = "", string schedule = "") => Small(work, files, npc, quest, robot, schedule);
        const string sealed_ = "#ACT|LOCALMESSAGE \"这个功能还没搬好\" System";
        files["QuestDiary/会员/名单.txt"] = "甲\n";
        files["QuestDiary/公用.txt"] = "[@扣材料]\n{\n#IF\nCHECKITEM 样例石 1\n#ACT\nTAKE 样例石 1\nMOV N5 1\n}\n[@坏的]\n{\n#IF\n#ACT\nTAKENOSUCH 1\n}\n[@更坏]\n{\n#IF\n#ACT\n#CALL [\\公用.txt] @坏的\n}\n[@只说话]\n{\n#IF\n#ACT\nSENDMSG 6 你好\n}\n";
        var r = Scan("""
            [@main]
            看看。
            <甲/@甲> <到乙/@乙> {<变色/@丙>/FCOLOR=250} <{红字/FCOLOR=249}/@丁> <问名字/@@InputString1> <问数字/@@InputInteger2>
            [@InputInteger2]
            #IF
            LARGE N2 10
            #ACT
            TAKE 金币 N2
            GIVE 样例剑 1
            [@甲]
            #IF
            CHECKNOSUCH 1
            #ACT
            GIVE 样例剑 1
            [@反着]
            #IF
            NOT CHECKNOSUCH 1
            #ACT
            GIVE 样例剑 1
            [@乙]
            #IF
            #ACT
            TAKENOSUCH 5
            GIVE 样例剑 1
            [@算价]
            #IF
            #ACT
            CALCNOSUCH N1 N2 N3
            TAKE 金币 N1
            GIVE 样例剑 1
            [@给不出]
            #IF
            CHECKGOLD 100
            #ACT
            TAKE 金币 100
            GIVENOSUCH 样例剑
            [@只是特效]
            #IF
            #ACT
            NOSUCHEFFECT 1
            GIVE 样例药 1
            [@路径]
            #IF
            CHECKTEXTLIST D:\Mir200\Envir\名单.txt 甲
            #ACT
            GIVE 样例药 1
            [@制表]
            #IF
            CHECKGOLD	100
            #ACT
            TAKE	金币　100
            GIVE  样例药	1
            [@名单]
            #IF
            NOT CHECKNAMELIST QuestDiary\会员\名单.txt
            #ACT
            ADDNAMELIST ..\QuestDiary\会员\名单.txt
            [@或者]
            #IF
            CHECKGOLD 100
            #OR
            CHECKLEVELEX > 10
            #ACT
            GIVE 样例药 1
            [@调用]
            #IF
            #ACT
            #CALL [\公用.txt] @扣材料
            #IF
            EQUAL N5 1
            #ACT
            GIVE 样例剑 1
            [@调坏的]
            #IF
            #ACT
            #CALL [\公用.txt] @更坏
            GIVE 样例剑 1
            [@元宝]
            #IF
            CHECKITEM 元宝 100
            #ACT
            TAKE 元宝 100
            GIVE 元宝 1
            [@声望]
            #IF
            #ACT
            TAKE 声望 100
            GIVE 样例剑 1
            [@比较]
            #IF
            EQUAL N1 0
            CHECKGOLD ? 5
            CHECKGOLD => 5
            CHECKLEVELEX =< 60
            #ACT
            GIVE 样例药 1
            [@怪比较]
            #IF
            CHECKGOLD ! 5
            #ACT
            GIVE 样例药 1
            [@绑定]
            #IF
            #ACT
            GIVE 样例剑 1 1
            MOB 样例鸡 2
            TIMERECALL 3
            MOV P1 5
            SENDMSG 6 <点这里/@甲>看看{红字/FCOLOR=249}
            MOV N8 <$STR(S1)>
            """,
            "[@Login]\n#IF\n#ACT\nMOV M1 1\nMOV J1 1\nSENDMSG 6 欢迎\n#IF\nCHECKNOSUCH 1\n#ACT\nGIVE 样例剑 1\n#IF\n#ACT\nSENDMSG 6 后面\n",
            "[@整点]\n#IF\n#ACT\nSENDMSG 0 报时\n", "#AutoRun NPC RUNONWEEK 1:5:30 @整点\n#AutoRun NPC RUNONDAY 20:00 @整点\n");
        string shop = r.Output["Envir/NPCs/店-3.txt"], all = r.Output["Envir/NPCs/00Default.txt"], robot = r.Output["Envir/Robot_def/RobotManage.txt"];
        void Is(string label, string wanted) => Check(label, Live(Page(shop, label)) == wanted, Live(Page(shop, label)));
        void Has(string label, params string[] parts) { string live = Live(Page(shop, label)); Check(label + " " + parts[0], parts.All(p => live.Contains(p)), live); }
        foreach (string label in new[] { "[@甲]", "[@反着]", "[@乙]", "[@算价]", "[@给不出]", "[@路径]", "[@调坏的]", "[@声望]", "[@怪比较]" }) Is(label, sealed_);
        Has("[@只是特效]", "GIVE 样例药 1");
        Has("[@制表]", "CHECKGOLD >= 100", "TAKEGOLD 100", "GIVE 样例药 1");
        Has("[@名单]", @"NOT CHECKNAMELIST ..\QuestDiary\会员\名单.txt", @"ADDNAMELIST ..\QuestDiary\会员\名单.txt");
        Is("[@或者]", "#OR|CHECKGOLD >= 100|LEVEL > 10|#ACT|GIVE 样例药 1");
        Has("[@调用]", "LOOPGOTO @扣材料 1|#IF|EQUAL U5005 1|#ACT|GIVE 样例剑 1");
        Is("[@元宝]", "#IF|CHECKCREDIT >= 100|#ACT|TAKECREDIT 100|GIVECREDIT 1");
        Has("[@比较]", "CHECKGOLD >= 5|CHECKGOLD >= 5|LEVEL <= 60");
        Has("[@绑定]", "GIVE 样例剑 1 BIND=1", "MONGENEX <$MAP> <$X_COORD> <$Y_COORD> 样例鸡 1 2", "TIMERECALL 180 @到点", "LOCALMESSAGE \"点这里看看红字\" Hint", "<$STR(S1)>");
        Check("补的空页", Live(Page(shop, "[@到点]")) == "#ACT");
        Check("P 变量打开时清", Live(Page(shop, "[@main]")).StartsWith("#ACT|MOV U2001 0|#IF|#SAY|看看。"), Live(Page(shop, "[@main]")));
        Check("按钮和颜色拆开", shop.Contains("<变色/@丙> <红字/@丁>"), Page(shop, "[@main]"));
        Check("数字输入框抄进换名的变量", Live(Page(shop, "[@InputInteger2]")) == "#ACT|MOV U5002 <$STR(N2)>|#IF|LARGE U5002 10|#ACT|TAKEGOLD <$STR(U5002)>|GIVE 样例剑 1", Live(Page(shop, "[@InputInteger2]")));
        Check("上线页只停后半截", Live(Page(all, "[@_Login]")) is var login && login.Contains("欢迎") && !login.Contains("样例剑") && !login.Contains("后面") && !login.Contains("还没搬好"), Live(Page(all, "[@_Login]")));
        Check("J 按日期清", Live(Page(all, "[@_Login]")).Contains("NOT EQUAL U9998 <$TIME(yyyyMMdd)>|#ACT|MOV U6001 0|MOV U9998 <$TIME(yyyyMMdd)>"), Live(Page(all, "[@_Login]")));
        Check("M 换图清", Live(Page(all, "[@EnterMap]")).Contains("MOV U4001 0"), Live(Page(all, "[@EnterMap]")));
        Check("停用的页面都列出来", r.Stopped.Count(s => !s.Partial) >= 9 && r.Stopped.Any(s => s is { Page: "[@Login]", Partial: true }), string.Join("、", r.Stopped.Select(s => s.Page)));
        Check("机器人时间减 8 小时，跨天换星期", robot.Contains("RUNONWEEK 7:21:30 @整点") && robot.Contains("RUNONWEEK 1:12:00 @整点"), robot);
        Check("改完引擎全收", r.LoadProblems.Count == 0, string.Join("；", r.LoadProblems.Select(p => p.File + "：" + p.Message)));

        var pits = Scan("""
            [@main]
            你好。
            <甲/@甲>
            [@甲]
            #IF
            PETLEVEL >= 7
            RANDOM <$STR(U1)>
            #ACT
            TAKE 样例剑 1
            GIVE 样例药 1
            LOOPGOTO @乙 <$STR(U1)>
            MAPMOVE 3 5 5
            #SAY
            <再领/@乙>
            [@乙]
            #IF
            #ACT
            GOTO @乙
            """);
        foreach (string what in new[] { "查宝宝等级", "RANDOM 用了变量", "收装备当材料", "先收后给，没查背包", "循环次数是变量", "传送以后还有按钮", "页面自己跳自己" })
            Check("有坑的写法提醒 " + what, pits.Pitfalls.Any(p => p.What == what), string.Join("、", pits.Pitfalls.Select(p => p.What)));
        Check("没坑的不乱报", !Scan("[@main]\n你好。\n<甲/@甲>\n[@甲]\n#IF\nHASBAGSPACE 1\n#ACT\nTAKE 样例石 1\nGIVE 样例药 1\n").Pitfalls.Any());
        Check("报告里有这两段", Report.Html(r).Contains("停用的页面") && Report.Html(pits).Contains("能跑，但有已知的坑"));

        // 上次的结果、备份库，不能当成正式的数据
        string version = r.Version.Root;
        Check("拖 Mir200 结果也放在版本外面", Report.DefaultOutput(Path.Combine(version, "Mir200")).StartsWith(version + "_") && ImportReport.DefaultOutput(Path.Combine(version, "Mir200", "Envir")) == version + "_搬入");
        string old = Path.Combine(version, "Mir200_搬入");
        GameVersion.Mark(old);
        File.WriteAllText(Path.Combine(old, "搬进来的物品.csv"), "Name\r\n假的\r\n", Samples.Gbk);
        File.WriteAllText(Path.Combine(version, "Mud2", "DB", "A怪物备份.csv"), "Name,Lvl\r\n旧怪,1\r\n", Samples.Gbk);
        var again = Scanner.Scan(version);
        Check("上次的结果和备份库不混进来", !again.Database.ItemNames.Contains("假的") && !again.Database.Monsters.Contains("旧怪") && again.Database.Monsters.Contains("样例鸡") && again.Database.Sources.Any(s => s.File.Contains("备份") && s.Result.Contains("没用")), string.Join("；", again.Database.Sources));
    }

    /// <summary>当成加密文件写出去。</summary>
    private const string Locked = "（加密）";

    /// <summary>临时拼一个小版本扫一遍。</summary>
    private static ScanResult Small(string work, Dictionary<string, string> files, string npc, string quest = "", string robot = "", string schedule = "")
    {
        string root = Path.Combine(work, "小版本" + Guid.NewGuid().ToString("N")[..6]), envir = Path.Combine(root, "Mir200", "Envir");
        void Put(string name, string text)
        {
            string path = Path.Combine(envir, name.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text.Replace("\r\n", "\n").Replace("\n", "\r\n"), Samples.Gbk);
        }
        Put("Market_Def/店-3.txt", npc);
        Put("MapInfo.txt", "[3 样例土城 0]\n");
        Put("MapQuest_def/QManage.txt", quest);
        foreach (var (name, text) in files)
                if (text == Locked) { string path = Path.Combine(envir, name.Replace('/', Path.DirectorySeparatorChar)); Directory.CreateDirectory(Path.GetDirectoryName(path)!); var noise = new byte[900]; new Random(7).NextBytes(noise); File.WriteAllBytes(path, noise); }
                else Put(name, text);
        if (robot.Length > 0) { Put("Robot_def/RobotManage.txt", robot); Put("Robot_def/AutoRunRobot.txt", schedule); }
        string db = Path.Combine(root, "Mud2", "DB");
        Directory.CreateDirectory(db);
        File.WriteAllText(Path.Combine(db, "StdItems.csv"), "Name,StdMode,Shape,AniCount\r\n样例剑,5,1,0\r\n样例药,0,0,0\r\n样例石,43,0,0\r\n样例符,31,0,7\r\n样例令甲,31,0,8\r\n样例令乙,31,0,8\r\n", Samples.Gbk);
        File.WriteAllText(Path.Combine(db, "Monster.csv"), "Name,Lvl\r\n样例鸡,1\r\n", Samples.Gbk);
        return Scanner.Scan(root);
    }

    private static string Page(string text, string label)
    {
        int at = text.IndexOf(label + "\r\n", StringComparison.OrdinalIgnoreCase);
        if (at < 0) return "（没有这一页）";
        int end = text.IndexOf("\r\n[@", at + 1, StringComparison.Ordinal);
        return text[at..(end < 0 ? text.Length : end)].Trim();
    }
    private static string Live(string page) => string.Join("|", page.Split("\r\n").Skip(1).Where(l => l.Length > 0 && !l.StartsWith(';')));

    public static void Import(string work, string version, string server, Action<string, bool, string> check)
    {
        void Check(string what, bool good, string detail = "") => check("搬入不漏报：" + what, good, detail);
        string Copy(string from, string name)
        {
            string to = Path.Combine(work, name);
            foreach (string file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
            {
                string target = Path.Combine(to, Path.GetRelativePath(from, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target);
            }
            return to;
        }
        string Throws(Action action) { try { action(); return ""; } catch (UserException error) { return error.Message; } }
        ImportResult Go(string from, string output, bool trial = true, string? to = null)
        {
            var result = Importer.Run(new() { Version = from, Server = to ?? server, Output = output, Trial = trial });
            ImportReport.Write(result);
            return result;
        }

        string bad = Copy(version, "漏报版本"), envir = Path.Combine(bad, "Mir200", "Envir");
        File.AppendAllText(Path.Combine(envir, "MonGen.txt"), "X77 5 5 鹿 1 1 1\r\n3 5 5 鹿 -1 1 1\r\n3 5 5 鹿 1 -3 1\r\n", Samples.Gbk);
        File.AppendAllText(Path.Combine(envir, "Merchant.txt"), "空店 X77 5 5 没图的人 0 12 0\r\n", Samples.Gbk);
        var lost = Go(bad, Path.Combine(work, "漏报结果"));
        Check("没登记的地图、负数，都算进搬不了", lost.Tallies.Single(t => t.Kind == "刷怪和守卫") is { InVersion: 8, Failed: 3, Added: 5 } && lost.Tallies.Single(t => t.Kind == "NPC") is { InVersion: 3, Failed: 1 } && lost.Remarks.Count(m => m.Skipped && m.Name.Contains("X77")) == 2, string.Join(" ", lost.Tallies));
        Check("好的版本结论是绿的", ImportReport.Conclusion(lost).Good);

        var noise = new byte[3000];
        new Random(5).NextBytes(noise);
        File.WriteAllBytes(Path.Combine(envir, "MapQuest_def", "QManage.txt"), noise);
        File.Delete(Path.Combine(bad, "Mir200", "Map", "3.map"));
        var red = Go(bad, Path.Combine(work, "漏报结果"));
        Check("关键脚本加密、出生点没图，结论是红的", !ImportReport.Conclusion(red).Good && red.Broken.Any(b => b.Contains("QManage")) && red.Broken.Any(b => b.Contains("先补这张图：3.map")), string.Join("；", red.Broken));
        File.WriteAllBytes(Path.Combine(bad, "Mud2", "DB", "StdItems.DB"), File.ReadAllBytes(Path.Combine(bad, "Mud2", "DB", "StdItems.DB"))[..3000]);
        Check("物品表坏了就停", Throws(() => Go(bad, Path.Combine(work, "漏报结果"))) is var why && why.Contains("没读到物品数据库") && why.Contains("StdItems"), why);

        // 护身符按张算；两种捆装共用一个拆包编号
        string packs = Copy(version, "捆装版本"), more = Path.Combine(packs, "Mir200", "Envir");
        File.Delete(Path.Combine(packs, "Mud2", "DB", "StdItems.DB"));
        File.WriteAllText(Path.Combine(packs, "Mud2", "DB", "StdItems.csv"), "Name,StdMode,Shape,Weight,DuraMax,Price\r\n样例药,0,0,1,1,10\r\n护身符,25,5,1,10000,1000\r\n样例大捆,31,9,1,1,90\r\n样例小捆,31,9,1,1,30\r\n样例符捆,31,8,1,1,30\r\n", Samples.Gbk);
        File.WriteAllText(Path.Combine(more, "UnbindList.txt"), "9 样例药 6 1\r\n8 护身符 2 1\r\n", Samples.Gbk);
        File.WriteAllText(Path.Combine(more, "ShopItemList.txt"), "1 护身符 200 5 0 0 符\r\n1 样例药 200 5 0 0 药\r\n", Samples.Gbk);
        File.WriteAllText(Path.Combine(more, "MakeItem.txt"), "[护身符]\r\n样例药 1\r\n", Samples.Gbk);
        var pack = Go(packs, Path.Combine(work, "捆装结果"), false);
        string written = File.ReadAllText(Path.Combine(pack.TestServer, "Envir", "NPCs", "00Default.txt"));
        int big = pack.Items.Single(i => i.Name == "样例大捆").Shape, small = pack.Items.Single(i => i.Name == "样例小捆").Shape;
        Check("两种捆装各用各的编号", big == 20009 && small != big && written.Contains($"[@_UseItem({big})]\r\n#IF\r\nHASBAGSPACE >= 6\r\n#ACT\r\nGIVEITEM 样例药 6\r\n#ELSEACT\r\nGIVEITEM 样例大捆 1") && written.Contains($"[@_UseItem({small})]") && written.Contains("GIVEITEM 样例小捆 1"), $"{big} {small}");
        Check("一包护身符拆出来是 100 张", written.Contains("GIVEITEM 护身符 200"));
        Check("打造一份也是一包", File.ReadAllText(Path.Combine(pack.TestServer, "Envir", "Recipe", "护身符.txt")).Contains("Amount 100"));
        using (var box = new Engine())
        {
            File.Copy(Path.Combine(pack.TestServer, "Server.MirDB"), Path.Combine(box.Sandbox, "Server.MirDB"));
            Envir.Main.MagicInfoList.Clear();
            Envir.Main.LoadDB();
            Check("商铺卖一包也是 100 张", Envir.Main.GameShopList.Single(s => s.Info.Name == "护身符").Count == 100 && Envir.Main.GameShopList.Single(s => s.Info.Name == "样例药").Count == 1);
        }

        // 手填的对照表
        string output = Path.Combine(work, "手填结果"), tables = Path.Combine(output, "对照表"), looks = Path.Combine(tables, Tables.Looks);
        Go(version, output);
        File.WriteAllText(looks, File.ReadAllText(looks).TrimEnd() + "\r\n武器外观,8888,4,66,,,,\r\n");
        Go(version, output);
        Check("这次没用到的也留着", File.ReadAllText(looks).Contains("武器外观,8888,66,66,你填的"));
        Check("旧表另存一份", Directory.GetDirectories(tables, "以前的_*").Any(d => File.ReadAllText(Path.Combine(d, Tables.Looks)).Contains("武器外观,8888,4,66")));
        string other = Copy(version, "另一个版本");
        var moved = Go(other, output);
        Check("别的版本填的不拿来用", !File.ReadAllText(looks).Contains("8888") && moved.Warnings.Any(w => w.Contains("另一个版本")));

        // 客户端地图的旧图要换掉；充值和跨服在测试服里关掉；全局脚本拆在别的文件里也接得上；编号记小了也不撞号
        string engine = Copy(server, "拆开的服务端");
        File.WriteAllText(Path.Combine(engine, "Configs", "Recharge.ini"), "[General]\r\nEnabled=True\r\nPort=7100\r\n");
        File.WriteAllText(Path.Combine(engine, "Configs", "CrossSiege.ini"), "[CrossSiege]\r\nEnabled = true\r\n");
        string parts = Path.Combine(engine, "Envir", "SystemScripts", "00Default");
        Directory.CreateDirectory(parts);
        File.WriteAllText(Path.Combine(engine, "Envir", "NPCs", "00Default.txt"), "#INSERT [SystemScripts\\00Default\\Login.txt]\r\n#INSERT [SystemScripts\\00Default\\Other.txt]\r\n");
        File.WriteAllText(Path.Combine(parts, "Login.txt"), "[@_Login]\r\n#IF\r\nLEVEL > 100\r\n#ACT\r\nLOCALMESSAGE \"引擎原来的\" System\r\nBREAK\r\n");
        File.WriteAllText(Path.Combine(parts, "Other.txt"), "[@_Daily]\r\n#ACT\r\nLOCALMESSAGE \"每天\" System\r\n");
        using (var box = new Engine())
        {
            File.Copy(Path.Combine(engine, "Server.MirDB"), Path.Combine(box.Sandbox, "Server.MirDB"));
            Envir.Main.MagicInfoList.Clear();
            Envir.Main.LoadDB();
            (Envir.Main.ItemIndex, Envir.Main.MonsterIndex, Envir.Main.RespawnIndex) = (3, 2, 1);
            Envir.Main.SaveDB();
            File.Copy(Path.Combine(box.Sandbox, "Server.MirDB"), Path.Combine(engine, "Server.MirDB"), true);
        }
        string result = Path.Combine(work, "拆开的结果"), client = Path.Combine(result, "客户端也要放的地图");
        GameVersion.Mark(Path.Combine(result, "对照表"));
        Directory.CreateDirectory(client);
        File.WriteAllBytes(Path.Combine(client, "3.map"), [1, 2, 3]);
        var real = Go(version, result, false, engine);
        Check("编号记小了也接在最大的后面", real.Items[0].Index == 501 && real.Monsters[0].Index == 301);
        Check("客户端的旧图换掉", new FileInfo(Path.Combine(client, "3.map")).Length > 1000 && !Directory.GetFiles(client, "*没写完*").Any());
        string Text(params string[] name) => File.ReadAllText(Path.Combine([real.TestServer, .. name]));
        Check("充值和跨服关掉", Text("Configs", "Recharge.ini") == "[General]\r\nEnabled=False\r\nPort=7100\r\n" && Text("Configs", "CrossSiege.ini").Contains("Enabled =False") && Path.GetFullPath(real.TestServer) != engine && File.ReadAllText(Path.Combine(engine, "Configs", "Recharge.ini")).Contains("Enabled=True"));
        string login = Text("Envir", "SystemScripts", "00Default", "Login.txt");
        Check("全局脚本拆在别的文件里也接得上", login.Contains("LOOPGOTO @_Login_版本 1") && login.Contains("欢迎来到样例区") && login.Contains("引擎原来的") && !Text("Envir", "NPCs", "00Default.txt").Contains("[@_Login]"), login);
        using (var box = new Engine())
        {
            foreach (string file in Directory.EnumerateFiles(Path.Combine(real.TestServer, "Envir"), "*.txt", SearchOption.AllDirectories))
            {
                string target = Path.Combine(box.EnvirFolder, Path.GetRelativePath(Path.Combine(real.TestServer, "Envir"), file));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.WriteAllText(target, File.ReadAllText(file).Replace("SystemScripts\\00Default\\", "SystemScripts/00Default/"));
            }
            var (pages, messages) = box.Load("00Default", true);
            Check("合好的全局脚本引擎收", pages >= 2 && messages.All(m => m.Contains("GomIds.txt")), $"{pages} {string.Join("；", messages)}");
        }
    }
}
