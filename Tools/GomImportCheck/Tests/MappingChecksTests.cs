using GomImportCheck.Import;

namespace GomImportCheck.Tests;

internal static class MappingChecksTests
{
    public static void Run(string work, string server, Action<string, bool, string> check)
    {
        IdentityChecks.Run(work, server, check);
        void Check(string name, bool ok) => check("对照：" + name, ok, "");
        string root = DialogSamples.Create(Path.Combine(work, "核对名字"));
        void Table(string name, string text) => File.WriteAllText(Path.Combine(root, "Mud2", "DB", name + ".csv"), text, Samples.Gbk);
        Table("StdItems", """
            Idx,Name,StdMode,Shape,Looks,Price,体力,魔法,HP,MP,AC,MAC,MC,MC2,物品颜色

            31,青铜甲,10,1,31,121,38,17,38,17,5,7,1,2,4
            32,青 铜 甲,10,1,32,999,1000,1000,,,1,1,1,2,8
            33,样例药,0,1,33,12,1234,5678,1234,5678,29,11,0,0,0
            34,青铜戒,22,0,34,5,11,33,22,33,1,2,3,4,0
            35,坏数值,15,0,35,10,五,3.4,,,1,2,3,4,0
            36,雷 电 术,4,1,36,20,,,,,0,0,0,0,0
            37,旧名烈焰,4,1,37,20,,,,,0,0,0,0,0
            38,两招同名,4,1,38,20,,,,,0,0,0,0,0
            39,老 装备,15,0,39,7,1,2,,,1,2,0,0,0
            40,简写鞋,52,0,40,8,,,12,9,0,0,0,0,0
            41,普通卷,3,3,41,10,5,9,,,0,0,0,0,0
            42,青铜链,19,0,41,70,1,2,,,0,0,0,0,0
            42,青铜帽,15,0,42,900,3,4,,,0,0,0,0,0
            """);
        Table("Monster", """
            Idx,Name,Race,RaceImg,Appr,Lvl,HP
            41,鹿,78,0,21,2,92
            42,沃玛教主,78,0,21,10,198
            43,未知甲,78,0,21,2,81
            44,未 知甲,78,0,99,2,7
            45,未知乙,78,0,21,3,64
            46,未知丙,78,0,21,4,50
            47,鹿2,79,0,22,2,91
            48,新小怪,79,0,22,2,90
            """);
        Table("Magic", """
            MagID,MagName,NeedL1,Spell,DefSpell,Descr
            3,雷 电 术,21,8,1,普通
            4,旧名烈焰,22,12,2,普通
            5,两招同名,23,8,1,普通
            6,217,24,8,1,普通
            7,雷电术,25,8,1,普通
            8,样例未实现,26,8,1,普通
            3,ThunderBolt,39,12,2,英雄
            9,旧名烈焰,18,8,1,普通
            9,FireBall,30,12,2,英雄
            10,FireBall,31,8,1,普通
            10,雷电术,32,12,1,英雄
            10,火球术,33,16,2,普通
            11,样例未实现,31,8,1,普通
            11,火球术,32,12,1,英雄
            """);
        string triggers = Path.Combine(root, "Mir200", "Envir", "Market_Def", "QFunction-0.txt");
        string pages = string.Concat(new[] { "PickUpItem0", "PickUpItem31", "PickUpItem32", "DropItem31", "DropItem32",
            "DropItem42", "PickUpItem42", "MagSelfFunc3", "MagSelfFunc5", "MagSelfFunc7", "MagMonFunc3",
            "MagTagFunc9", "MagTagFuncEx9", "MagSelfFunc10", "MagSelfFunc11" }.Select(page => $"[@{page}]\n#ACT\nBREAK\n"));
        File.WriteAllText(triggers, pages, Samples.Gbk);
        var baseline = File.ReadAllBytes(Path.Combine(server, "Server.MirDB"));
        var output = Path.Combine(work, "核对结果");
        ImportResult Trial() => Importer.Run(new() { Version = root, Server = server, Output = output, UseGom = ["技能"] });
        var r = Trial();
        string html = File.ReadAllText(ImportReport.Write(r));
        var armour = r.Items.Single(i => i.Name == "青铜甲");
        var drug = r.Items.Single(i => i.Name == "样例药");
        var ring = r.Items.Single(i => i.Name == "青铜戒");
        var shoe = r.Items.Single(i => i.Name == "简写鞋");
        Check("装备同值一次，原有魔攻保留", armour.Stats[Stat.HP] == 38 && armour.Stats[Stat.MP] == 17 &&
            armour.Stats[Stat.MinMC] == 1 && armour.Stats[Stat.MaxMC] == 2);
        Check("药只用原来药效", drug.Stats[Stat.HP] == 29 && drug.Stats[Stat.MP] == 11 && drug.Price == 12);
        Check("非装备不加属性", r.Items.Single(i => i.Name == "普通卷").Stats[Stat.HP] == 0);
        Check("英文列落到装备上", shoe.Stats[Stat.HP] == 12 && shoe.Stats[Stat.MP] == 9);
        Check("两列不一致只留无冲突一项", ring.Stats[Stat.HP] == 0 && ring.Stats[Stat.MP] == 33 &&
            r.Lost.Any(l => l.Name == "青铜戒" && l.Reason.Contains("不一致") && l.Reason.Contains("第 6 行")));
        Check("模板颜色按实际编号独立保留", r.ItemNameColors.GetValueOrDefault(armour.Index) == 4 && armour.Grade == ItemGrade.None);
        Check("错误数值定位到原文件行", r.Lost.Count(l => l.Name == "坏数值" && l.Reason.Contains("StdItems.csv 第 7 行")) == 2);
        Check("重名装备不改价不另发号", armour.Price == 121 && !r.Items.Any(i => i.Name == "青 铜 甲") &&
            r.Remarks.Any(m => m.Skipped && m.Text.Contains("第 3 行") && m.Text.Contains("第 4 行") && m.Text.Contains("31") && m.Text.Contains("32")));
        Check("底板物品按原查找处理", !r.Items.Any(i => i.Name == "老 装备") && r.SameNames.Any(s => s.Name == "老 装备"));
        Check("怪物重名保留两处原编号", !r.Monsters.Any(i => i.Name == "未 知甲") &&
            r.Remarks.Any(m => m.Skipped && m.Text.Contains("Monster.csv") && m.Text.Contains("43") && m.Text.Contains("44")));
        Check("同号多解不跟第一个", r.Looks[LookBook.Monster, "21"].Basis == LookBasis.Unsure &&
            r.Monsters.Single(i => i.Name == "未知甲").AI == 0);
        Check("自己能对上仍用自己", r.Monsters.Single(i => i.Name == "鹿").AI == 2 &&
            r.Monsters.Single(i => i.Name == "沃玛教主").AI == 11);
        Check("唯一同号照用", r.Monsters.Single(i => i.Name == "新小怪").AI == 2 &&
            r.Looks[LookBook.Monster, "22"].Basis == LookBasis.SameName);
        Check("只合计实际用了占位的三种", html.Contains("3 种怪物") && html.Contains("未知甲") && html.Contains("占位"));
        Check("技能书和技能共用中文及空格", r.Items.Any(i => i.Name == "雷 电 术" && i.Type == ItemType.Book && i.Shape == (int)Spell.ThunderBolt) &&
            r.Magics.Any(m => m.Spell == Spell.ThunderBolt && m.Level1 == 21));
        Check("读底板自己的技能别名", r.Items.Any(i => i.Name == "旧名烈焰" && i.Type == ItemType.Book && i.Shape == (int)Spell.FireBall) &&
            r.Magics.Any(m => m.Spell == Spell.FireBall && m.Level1 == 22));
        Check("多解、纯编号和未实现不能套招", r.Magics.Count == 2 && r.Items.Single(i => i.Name == "两招同名").Type == ItemType.Nothing &&
            r.Remarks.Any(m => m.Name == "两招同名" && m.Skipped && m.Text.Contains("多个")) &&
            r.Remarks.Any(m => m.Name == "217" && m.Skipped) && r.Remarks.Any(m => m.Name == "样例未实现" && m.Skipped));
        Check("重复技能列出原始位置", r.Remarks.Any(m => m.Kind == "技能" && m.Skipped && m.Text.Contains("第 2 行") && m.Text.Contains("第 6 行")));
        string outputPages = string.Join("\n", r.Scan.Output.Values);
        string ids = r.Edits.Single(e => e.Path == "Configs/GomIds.txt").Change("");
        Check("重名跳过的原编号不能触发首件物品", ids.Contains("物品 31 青铜甲") && !ids.Contains("物品 32 ") &&
            outputPages.Contains($"[@PickUpItem{armour.Index}]") && outputPages.Contains("[@PickUpItem0]") &&
            !outputPages.Contains("[@PickUpItem32]") && !outputPages.Contains("[@DropItem32]"));
        Check("同编号不同物品两页均停用", !ids.Contains("物品 42 ") && !outputPages.Contains("[@DropItem42]") &&
            !outputPages.Contains("[@PickUpItem42]") && r.Remarks.Any(m => m.Kind == "编号触发" && m.Text.Contains("原编号重复")));
        Check("同号同技能保留首行和普通触发", ids.Split("技能 3 ThunderBolt").Length == 2 &&
            outputPages.Contains("[@MagSelfFunc3]") && outputPages.Contains("[@MagMonFunc3]") &&
            r.Magics.Single(m => m.Spell == Spell.ThunderBolt).Level1 == 21);
        Check("同技能的别号可单独触发", ids.Contains("技能 7 ThunderBolt") && outputPages.Contains("[@MagSelfFunc7]"));
        Check("同号别名按同一招处理", ids.Contains("技能 9 FireBall") && ids.Contains("9 号是“旧名烈焰”") &&
            outputPages.Contains("[@MagTagFunc9]") && outputPages.Contains("[@MagTagFuncEx9]"));
        Check("同号不同技能、未确认技能和多解均保留停用提示", new[] { 5, 10, 11 }.All(id =>
            !ids.Contains($"技能 {id} ") && outputPages.Contains($"[@GomDisabled_MagSelfFunc{id}]")));
        Check("停用的页标明原因，原文件不改", r.Remarks.Any(m => m.Kind == "编号触发" && m.Text.Contains("停用") && m.Skipped) &&
            File.ReadAllText(triggers, Samples.Gbk) == pages);

        Table("Monster", "Idx,Name,Race,RaceImg,Appr,Lvl,HP\n" +
            string.Concat(Enumerable.Range(1, 235).Select(i => $"{i},试验怪{i},78,0,21,4,50\n")));
        var large = Trial();
        string report = File.ReadAllText(ImportReport.Write(large));
        Check("两百条以后仍按实际数量统计", large.Monsters.Count == 235 && report.Contains("235 种怪物") &&
            report.Contains("共 235 种") && report.Contains("等 235 个"));
        Check("重读对照表不重复加属性", large.Items.Single(i => i.Name == "青铜甲").Stats[Stat.HP] == 38);
        var looks = new LookBook();
        for (int i = 0; i < 25; i++)
        {
            looks.Use(LookBook.Monster, i.ToString(), "已知" + i);
            looks.Learn(LookBook.Monster, i.ToString(), i, "已知" + i);
        }
        looks.Learn(LookBook.Monster, "4", 7, "另一种");
        looks.Learn(LookBook.Monster, "4", 4, "又一种");
        looks.Settle(LookBook.Monster, _ => (12, "待核对"));
        Check("整批同号不能覆盖少数冲突", looks[LookBook.Monster, "4"] is { Basis: LookBasis.Unsure, Target: 12 } &&
            looks[LookBook.Monster, "3"] is { Basis: LookBasis.SameName, Target: 3 });
        Check("底板原数据库不变，默认不换图", File.ReadAllBytes(Path.Combine(server, "Server.MirDB")).SequenceEqual(baseline) &&
            r.Looks.Entries.All(e => e.ShandaUses == 0));
    }
}