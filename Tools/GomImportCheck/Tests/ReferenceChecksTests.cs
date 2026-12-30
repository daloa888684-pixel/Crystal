using GomImportCheck.Import;
using Server.MirEnvir;

namespace GomImportCheck.Tests;

internal static class ReferenceChecksTests
{
    public static void Run(string work, string server, Action<string, bool, string> check)
    {
        void Check(string text, bool ok) => check("原表引用：" + text, ok, "");
        string root = DialogSamples.Create(Path.Combine(work, "引用核对"));
        void Write(string file, string text)
        {
            string path = Path.Combine(root, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text, Samples.Gbk);
        }
        void Env(string file, string text) => Write("Mir200/Envir/" + file, text);
        Write("Mud2/DB/StdItems.csv", """
            Idx,Name,StdMode,Shape,Looks,Price,HP,hp,MP,物品颜色
            27,样例矿,43,0,10,60,0,0,0,5
            28,样例矿,43,0,11,120,0,0,0,6
            29,样例甲,10,1,12,900,19,29,3,7
            30,样例链,19,0,13,800,18,18,2,0
            31,样例符,25,0,14,5,7,7,9,4
            32,样例矿石,43,0,15,100,0,0,0,0
            33,老装备,15,0,16,500,0,0,0,0
            34,老装备,15,0,17,900,0,0,0,0
            """);
        Write("Mud2/DB/Monster.csv", """
            Idx,Name,Race,RaceImg,Appr,Lvl,HP
            70,靶怪,187,1,11,10,42
            71,靶怪,187,1,11,10,200
            72,掷斧骷髅,181,1,12,10,30
            73,河边甲,181,1,13,10,41
            74,食人花,182,1,14,10,40
            75,河边乙,182,1,15,10,42
            76,幻影蜘蛛,183,1,16,10,50
            77,河边丙,183,1,17,10,43
            78,BombSpider,184,1,18,10,11
            79,远古甲,185,8,19,10,44
            80,掷斧骷髅1,186,1,20,10,40
            81,食人花1,186,1,21,10,50
            82,河边丁,186,1,22,10,55
            83,祖玛教主,188,1,23,10,60
            84,掷斧骷髅2,101,1,24,10,61
            85,食人花2,,1,25,10,62
            """);
        Env("Merchant.txt", "核对 3 33 33 核对商人 0 12 0\n");
        Env("MonGen.txt", "3 13 12 靶怪 2 1 1\n");
        Env("MonItems/靶怪.txt", "; 其他物品\n1/2 样例矿石\n1/4 样例矿 2\n");
        Env("MakeItem.txt", "[样例甲]\n; 说明\n样例矿 2\n");
        const string page = """
            [@main]
            #SAY
            <ITEMBOX:5:12:40><ITEMBOX:6:48:40><ITEMBOX:7:84:40>
            ; <ITEMBOX:9:99:99>
            #IF
            CHECKITEM 样例矿 2
            #ACT
            TAKE 样例矿 1
            GIVE 样例矿石 2
            MONGEN 靶怪 2
            [goods]
            老装备 1 1
            """;
        Env("Market_Def/核对-3.txt", page);
        string output = Path.Combine(work, "核对引用结果");
        ImportResult RunOnce() => Importer.Run(new() { Version = root, Server = server, Output = output });
        var first = RunOnce();
        string report = File.ReadAllText(ImportReport.Write(first));
        bool Trace(string name, string file, string number) => first.Remarks.Any(m => m.Kind == "重名引用" && m.Name == name &&
            m.Text.Contains(file) && m.Text.Contains("原编号 " + number) && m.Text.Contains("引擎编号"));
        Check("脚本的检测和扣物指到同一条记录", Trace("样例矿", "核对-3.txt 第 6 行", "27") && Trace("样例矿", "核对-3.txt 第 8 行", "27"));
        Check("同前缀物品不误认", !first.Remarks.Any(m => m.Kind == "重名引用" &&
            (m.Text.Contains("靶怪.txt 第 2 行") || m.Text.Contains("核对-3.txt 第 9 行"))));
        Check("爆率与配方列真实原行", Trace("样例矿", "靶怪.txt 第 3 行", "27") && Trace("样例矿", "MakeItem.txt 第 3 行", "27"));
        Check("重名怪物的脚本和自然刷新", Trace("靶怪", "核对-3.txt 第 10 行", "70") && Trace("靶怪", "MonGen.txt 第 1 行", "70"));
        Check("重名去向和未采用编号同时可见", report.Contains("重名引用") && report.Contains("原编号 28") && report.Contains("原编号 71"));
        Check("不推定脚本实际意图", first.Items.Single(i => i.Name == "样例矿").Price == 60 &&
            first.Monsters.Single(m => m.Name == "靶怪").Stats[Stat.HP] == 42 && first.Scan.Output["Envir/Drops/靶怪.txt"].Contains("1/4 样例矿"));
        Check("同一列名重复时核对每列", first.Items.Single(i => i.Name == "样例甲").Stats[Stat.HP] == 0 &&
            first.Lost.Any(l => l.Name == "样例甲" && l.Value == "29" && l.Reason.Contains("第 4 行")));
        Check("相同值一次，护身符不套装备血量", first.Items.Single(i => i.Name == "样例链").Stats[Stat.HP] == 18 &&
            first.Items.Single(i => i.Name == "样例符").Stats[Stat.HP] == 0);
        Check("甲的颜色保留，特殊物品标明原行", first.ItemNameColors.GetValueOrDefault(first.Items.Single(i => i.Name == "样例甲").Index) == 7 &&
            first.Lost.Any(l => l.Name == "样例符" && l.Field == "MP" && l.Reason.Contains("第 6 行")));

        Check("底板原编号和商店原行", first.Remarks.Any(r => r.Kind == "重名引用" && r.Name == "老装备" &&
            r.Text.Contains("核对-3.txt 第 12 行") && r.Text.Contains("保留底板的引擎编号 500") && r.Text.Contains("原编号 33") && r.Text.Contains("未采用")));
        Check("重名怪物的爆率文件名", Trace("靶怪", "靶怪.txt（爆率文件名）", "70"));

        byte Ai(string name) => first.Monsters.Single(m => m.Name == name).AI;
        Check("同一行为组内有远程参照", Ai("掷斧骷髅") == 8 && Ai("河边甲") == 8);
        Check("固定目标使用不移动的行为", Ai("食人花") == 5 && Ai("河边乙") == 5);
        Check("有召唤物时保留召唤行为", Ai("幻影蜘蛛") == 39 && Ai("河边丙") == 39);
        Check("动作号和名字片段不能代替行为", Ai("远古甲") == 0 && Ai("河边丁") == 0 &&
            first.Behaviours.Any(b => b.Race == "186" && b.Basis == "拿不准"));
        Check("行为对照写明依据待复核", first.Behaviours.Any(b => b.Race == "181" && b.Detail.Contains("掷斧骷髅")) &&
            first.Behaviours.Any(b => b.Race == "183" && b.Detail.Contains("召唤")));
        Check("缺召唤物时保留复核", Ai("祖玛教主") == 0 && first.Behaviours.Any(b => b.Race == "188" && b.Basis == "拿不准"));
        Check("已有对照优先", Ai("掷斧骷髅2") == 15);
        Check("缺行为号不推定", Ai("食人花2") == 0);
        Check("八格按原编号搬入，不改扣料", !report.Contains("这个强化要") &&
            first.Scan.Output.Values.Any(t => t.Contains("<ITEMBOX:7:84:40>") && t.Contains("TAKE 样例矿 1")));
        Check("八格读表不误报", !Scanner.Scan(root).Warnings.Any(w => w.Contains("这个强化要")));
        Env("Market_Def/核对-3.txt", "[@main]\n#SAY\n<ITEMBOX:8:12:40>\n; <ITEMBOX:9:20:40>\n");
        const string gap = "这个强化要 9 格，引擎只有 8 格";
        Check("超出八格报告文件和实际行号", Scanner.Scan(root).Warnings.Any(w => w.Contains(gap) && w.Contains("核对-3.txt 第 3 行")));
        Env("Market_Def/核对-3.txt", "[@main]\n#SAY\n<ITEMBOX:5:12:40>\n");
        Check("原六格不误报", !Scanner.Scan(root).Warnings.Any(w => w.Contains("这个强化要")));
    }
}
