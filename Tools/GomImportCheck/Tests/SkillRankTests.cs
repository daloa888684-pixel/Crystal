// SPDX-License-Identifier: GPL-3.0-only
using GomImportCheck.Import;

namespace GomImportCheck.Tests;

internal static partial class SafetyTests
{
    public static void SkillRanks(string work, Action<string, bool, string> check)
    {
        void Test(string name, bool ok, string detail = "") => check("技能：" + name, ok, detail);
        using (var engine = new Engine())
        {
            var writer = new Rewriter(engine, []);
            foreach (var (name, code) in new[]
            {
                ("狂暴", "Rage"), ("狂风斩", "CrossHalfMoon"), ("捕蝇剑", "Entrapment"),
                ("不灭护体", "ImmortalSkin"), ("嗜血", "Fury"), ("空破闪", "BladeAvalanche"),
                ("魔法护盾", "MagicShield"), ("灭天火", "FlameDisruptor"), ("噬血术", "Vampirism"),
                ("流星打击", "MeteorStrike"), ("冰刺术", "IceThrust"), ("魔力强化", "MagicBooster"),
                ("风暴逃脱", "StormEscape"), ("灵魂护盾", "SoulShield"), ("祝福铠甲", "BlessedArmour"),
                ("群体隐身术", "MassHiding"), ("终极强化", "UltimateEnhancer"), ("召唤圣灵", "SummonHolyDeva"),
                ("毒雾", "PoisonCloud"), ("能量护盾", "EnergyShield"), ("瘟疫术", "Plague"),
                ("阴阳五行阵", "HealingCircle"), ("宠物强化", "PetEnhancer"), ("无极真气", "UltimateEnhancer"),
                ("UltimateEnchancer", "UltimateEnhancer"), ("tHrUsTiNg", "Thrusting")
            })
            {
                string Show(string input, bool cond = false) => string.Join("|", writer.Line(input, cond, false).Lines);
                string actual = Show($"ADDSKILL \"{name}\" 2") + "|" + Show($"DELSKILL \"{name}\"") + "|" +
                    Show($"CHECKMAGIC {name}", true) + "|" + Show($"SKILLLEVEL {name} = 1 1");
                Test(name + " 学删查升一致", actual == $"GIVESKILL {code} 2|REMOVESKILL {code}|CHECKSKILL {code}|SKILLLEVEL {code} = 1 1", actual);
            }
            foreach (string bad in new[] { "SKILLLEVEL 没对上 + 1 1", "SKILLLEVEL 3 + 1 1", "SKILLLEVEL 刺杀剑术 + U3 1",
                "SKILLLEVEL 雷电术 + 1 7", "SKILLLEVEL 雷电术 * 1 1", "SKILLLEVEL 雷电术 = 11 1", "SKILLLEVEL 雷电术 + 1 1 0",
                "CHECKSKILL 烈火剑法 = 0 1 T2", "CHECKSKILL 烈火剑法 = 2 2", "CHECKSKILL 烈火剑法 > 11 1", "ADDSKILL 快速移动 1",
                "CHECKSKILL U32", "CHECKMAGIC <$STR(S2)>", "CHECKSKILL \"\"",
                "CHECKSKILL 217", "CHECKMAGIC 217", "CHECKSKILL 没收录的剑法 = 1 2", "CHECKSKILL 没收录的剑法 = 1 0 S1",
                "ADDSKILL 没收录的剑法 1", "DELSKILL 没收录的剑法", "SKILLLEVEL 没收录的剑法 + 1 1" })
                Test("保留待查 " + bad, writer.Line(bad, bad.StartsWith("CHECK"), false).Outcome == Outcome.No);
            writer.Skills.Register("同名剑法", Spell.Thrusting);
            writer.Skills.Register("同名剑法", Spell.FlamingSword);
            Test("同名多解仍待查", writer.Line("CHECKSKILL 同名剑法", true).Outcome == Outcome.No &&
                writer.Line("NOT CHECKMAGIC 同名剑法", true).Outcome == Outcome.No);
        }

        var lookup = Small(work, new(), """
            [@main]
            #IF
            CHECKMAGIC 没收录的剑法
            #ACT
            GIVE 样例药 1
            #ELSEACT
            SENDMSG 6 QA-NOT-LEARNED
            """, """
            [@Login]
            #ACT
            SENDMSG 6 QA-WELCOME
            #IF
            CHECKSKILL 没收录的剑法
            #ACT
            SENDMSG 6 QA-HAS
            #IF
            NOT CHECKSKILL 没收录的剑法
            #ACT
            SENDMSG 6 QA-MISSING
            """);
        string login = Live(Page(lookup.Output["Envir/NPCs/00Default.txt"], "[@_Login]"));
        string npc = Live(Page(lookup.Output["Envir/NPCs/店-3.txt"], "[@main]"));
        Test("入服保留欢迎和正向查招", login.Contains("QA-WELCOME") && login.Contains("|#IF|CHECKSKILL 没收录的剑法|#ACT|") &&
            login.Contains("QA-HAS"), login);
        Test("未学判断保留取反", login.Contains("|#IF|NOT CHECKSKILL 没收录的剑法|#ACT|") && login.Contains("QA-MISSING"), login);
        Test("商店保留查招的两个分支", npc.Contains("CHECKSKILL 没收录的剑法|#ACT|GIVE 样例药 1|#ELSEACT|") &&
            npc.Contains("QA-NOT-LEARNED") && lookup.Stopped.Count == 0 && lookup.LoadProblems.Count == 0, npc);
        Test("未收录的技能判断逐行提示", lookup.Findings.Count(f => f.Name is "CHECKSKILL" or "CHECKMAGIC" &&
            f.Confirm && f.Line > 0 && f.Outcome != Outcome.No && f.Note.Contains("未学")) == 3);

        var result = Small(work, new()
        {
            ["QuestDiary/穿脱.txt"] = """
                [@脱下]
                {
                #ACT
                DELSKILL 未知加成
                DELSKILL "群体隐身术"
                }
                """
        }, """
            [@main]
            #SAY
            样例
            [@一级]
            #IF
            CHECKSKILL 刺杀剑术 = 0 1 U2 U3
            #ACT
            TAKE 样例石 10
            SKILLLEVEL 刺杀剑术 = 1 1
            [@跨段]
            #IF
            #ACT
            TAKE 样例石 10
            #IF
            #ACT
            SKILLLEVEL 刺杀剑术 + 1 1
            [@先升]
            #ACT
            SKILLLEVEL 刺杀剑术 + 1 1
            TAKE 样例石 10
            [@二次]
            #ACT
            TAKE 样例石 10
            SKILLLEVEL 刺杀剑术 + 1 1
            SKILLLEVEL 烈火剑法 + 1 1
            [@转手]
            #ACT
            TAKE 样例石 10
            GOTO @过页
            [@过页]
            #ACT
            GOTO @升
            [@升]
            #ACT
            SKILLLEVEL 刺杀剑术 + 1 1
            [@先收]
            #ACT
            TAKE 金币 5
            #CALL [\穿脱.txt] @脱下
            """, """
            [@TakeOffEx]
            #ACT
            GOTO @卸装
            [@卸装]
            #ACT
            #CALL [\穿脱.txt] @脱下
            [@TakeOnEx]
            #ACT
            GOTO @穿上
            [@穿上]
            #ACT
            ADDSKILL 未知加成 1
            ADDSKILL 群体隐身术 1
            """);
        string shop = result.Output["Envir/NPCs/店-3.txt"];
        string Menu(string name) => Live(Page(shop, "[@" + name + "]"));
        Test("读重数时保留两个结果", Menu("一级").Contains("CHECKSKILL Thrusting = 0 1 U2 U3") &&
            Menu("一级").Contains("SKILLLEVEL Thrusting = 1 1"), Menu("一级"));
        foreach (string name in new[] { "跨段", "先升", "二次", "转手", "先收" })
            Test(name + " 收取前停用", Menu(name).Contains(ScriptConverter.StoppedMessage) && !Menu(name).Contains("TAKE"), Menu(name));
        string wear = Live(Page(result.Output["Envir/NPCs/00Default.txt"], "[@穿上]"));
        string remove = Live(Page(result.Output["Envir/QuestDiary/穿脱.txt"], "[@脱下]"));
        Test("免费穿脱经过跳页和公用子页，保留成对技能", wear.Contains("GIVESKILL MassHiding 1") &&
            remove.Contains("REMOVESKILL MassHiding") && !remove.Contains("未知加成"), wear + " / " + remove);
        Test("转换结果能载入", result.LoadProblems.Count == 0, string.Join("、", result.LoadProblems.Select(p => p.Message)));

        string subpages = string.Join("\n", Enumerable.Range(1, 6).Select(i =>
            $"[@加成{i}]\n#ACT\nDELSKILL 待核对{i}\nADDSKILL 狂风斩 1\n"));
        string chain = string.Join("\n", Enumerable.Range(1, 6).Select(i => $"#CALL [\\加成.txt] @加成{i}"));
        string ranks = string.Join("\n", Enumerable.Range(0, 10).Select(i =>
            $"#IF\nCHECKSKILL 刺杀剑术 = {i} 1\n#ACT\nTAKE 样例石 10\nSKILLLEVEL 刺杀剑术 = {i + 1} 1\nBREAK"));
        var many = Small(work, new() { ["QuestDiary/加成.txt"] = subpages },
            "[@main]\n#SAY\n样例\n[@逐级]\n" + ranks, "[@TakeOnEx]\n#ACT\n" + chain);
        string levels = Live(Page(many.Output["Envir/NPCs/店-3.txt"], "[@逐级]"));
        string bonus = many.Output["Envir/QuestDiary/加成.txt"];
        Test("十档各自核对后收料", Enumerable.Range(1, 10).All(i =>
            levels.Contains($"CHECKSKILL Thrusting = {i - 1} 1|#ACT|TAKE 样例石 10|SKILLLEVEL Thrusting = {i} 1")), levels);
        Test("穿戴六个加成子页逐页保留已知招", Enumerable.Range(1, 6).All(i =>
            Live(Page(bonus, $"[@加成{i}]")).Contains("GIVESKILL CrossHalfMoon 1")) &&
            !many.Output["Envir/NPCs/00Default.txt"].Contains(ScriptConverter.StoppedMessage) &&
            many.Findings.Count(f => f.Name == "DELSKILL" && f.Note.Contains("跳过")) == 6, bonus);
        Test("十档及加成子页能载入", many.LoadProblems.Count == 0, string.Join("、", many.LoadProblems.Select(p => p.Message)));

        string root = ImportSamples.Version(Path.Combine(work, "同招异名样例"));
        File.WriteAllText(Path.Combine(root, "Mud2", "DB", "Magic.csv"), """
            MagID,MagName,Job,NeedL1
            1,狂风斩,0,21
            2,灭天火,1,22
            3,群体隐身术,2,23
            4,无极真气,2,24
            5,样例剑技,0,25
            6,样例法术,1,26
            7,样例道术,2,27
            8,样例法术,1,28
            9,样例剑技乙,0,29
            10,样例法术乙,1,30
            11,样例道术乙,2,31
            12,无职业样例,,32
            13,217,1,33
            """, Samples.Gbk);
        File.WriteAllText(Path.Combine(root, "Mir200", "Envir", "Market_Def", "店-3.txt"),
            "[@main]\n#ACT\nADDSKILL 样例法术 1\nADDSKILL 样例剑技 1\nADDSKILL 样例法术 1\n#IF\nCHECKSKILL 没收录的剑法\n#ACT\nSENDMSG 6 QA-HAS\n", Samples.Gbk);
        string output = Path.Combine(work, "技能结果");
        var imported = Importer.Run(new() { Version = root, Server = ImportSamples.Server(Path.Combine(work, "技能底板")),
            Output = output, UseGom = ["技能"] });
        Test("只应用唯一对上的四条", imported.Magics.Select(m => m.Spell).SequenceEqual(
            new[] { Spell.CrossHalfMoon, Spell.FlameDisruptor, Spell.MassHiding, Spell.UltimateEnhancer }));
        string html = File.ReadAllText(ImportReport.Write(imported));
        Test("技能表外的查询也列进搬入报告", imported.Remarks.Any(r => !r.Skipped && r.Name.Contains("没收录的剑法") &&
            r.Text.Contains("店-3.txt") && r.Text.Contains("第 7 行") && r.Text.Contains("未学")) &&
            File.ReadLines(Path.Combine(output, "明细", "没搬进来的和要看一眼的.csv"))
                .Any(row => row.Contains("CHECKSKILL 没收录的剑法") && row.Contains("未学")));
        string file = Path.Combine(output, "明细", "待核对技能.csv");
        string[] rows = File.Exists(file) ? File.ReadAllLines(file).Skip(1).ToArray() : [];
        Test("按脚本引用排序，重名归一，职业未知不猜", rows.Length == 8 && rows[0].Contains("样例法术") &&
            rows[0].Contains("法师") && rows[1].Contains("样例剑技") && rows.Any(s => s.Contains("无职业样例") && s.Contains("未标明")) &&
            rows.Count(s => s.Contains("样例法术") && !s.Contains("乙")) == 1, string.Join("|", rows));
        Test("报告列出前五项建议，数字编号另核", rows.Count(s => s.Contains("建议")) == 5 &&
            rows.Any(s => s.Contains("217") && s.Contains("编号") && !s.Contains("建议")) && html.Contains("待核对技能.csv"));
    }
}
