using GomImportCheck.Import;
using Server;
using Server.MirEnvir;

namespace GomImportCheck.Tests;

internal static class EquipmentMigrationTests
{
    public static ImportResult Run(string work, Action<string, bool, string> check)
    {
        var root = DialogSamples.Create(Path.Combine(work, "装备小样"));
        var server = ImportSamples.Server(Path.Combine(work, "穿戴底板"));
        string env = Path.Combine(root, "Mir200", "Envir");
        void Write(string file, string text) => File.WriteAllText(Path.Combine(env, file), text, Samples.Gbk);
        void Test(string label, bool ok, string note = "") => check("装备试搬 " + label, ok, note);
        File.WriteAllText(Path.Combine(root, "Mud2", "DB", "StdItems.csv"), """
            Idx,Name,StdMode,Shape,Looks,DuraMax,生命,魔法,名字颜色,DC2,AC,AC2,MC2
            31,练习剑,5,7,820,8000,27,0,249,9,2,1,3
            32,练习甲,10,8,821,8000,43,15,250,0,1,7,4
            33,霞衣,66,19,822,8000,11,3,251,0,2,8,1
            34,彩衣,67,20,823,8000,13,2,0,0,1,7,3
            35,影刃,68,21,824,8000,9,6,252,12,2,1,7
            36,轻刃,69,22,825,8000,8,0,0,7,2,1,3
            37,玉指环,22,0,826,8000,0,0,256,0,0,0,0
            38,试用符,25,0,827,200,99,7,0,0,0,0,0
            39,银链,19,0,828,8000,0,0,0,0,0,0,0
            40,银盔,15,0,829,8000,0,0,0,0,0,0,0
            41,银镯,24,0,830,8000,0,0,0,0,0,0,0
            42,银带,54,0,831,8000,0,0,0,0,0,0,0
            43,银靴,52,0,832,8000,0,0,0,0,0,0,0
            """, Samples.Gbk);
        File.WriteAllText(Path.Combine(root, "Mud2", "DB", "Monster.csv"), "Name,Race,RaceImg,Appr,Lvl,HP\n练习鹿,51,19,1,4,42\n", Samples.Gbk);
        File.WriteAllText(Path.Combine(root, "Mud2", "DB", "Magic.csv"), "MagID,MagName,NeedL1,Spell\n1,火球术,7,4\n", Samples.Gbk);
        Write("Merchant.txt", "试穿 D 19 20 试穿掌柜 0 10 0\n");
        Write("Market_Def/试穿-D.txt", """
            [@main]
            #SAY
            <试穿/@Wear>
            [@Wear]
            #ACT
            TAKEGOLD 13
            GIVE 霞衣 1
            GIVE 影刃 1
            GIVE 练习剑 1
            GIVE 练习甲 1
            GIVE 玉指环 1
            GIVE 玉指环 1
            GIVE 银链 1
            GIVE 银盔 1
            GIVE 银镯 1
            GIVE 银镯 1
            GIVE 银带 1
            GIVE 银靴 1
            """);
        Write("Market_Def/QFunction-0.txt", """
            [@TakeOn17]
            #ACT
            SENDMSG 6 QA-DRESS-ON
            [@TakeOn18]
            #ACT
            SENDMSG 6 QA-BLADE-ON
            [@TakeOff18]
            #ACT
            SENDMSG 6 QA-BLADE-OFF
            """);
        Write("MonGen.txt", "D 30 30 练习鹿 1 1 1\n");
        Write("MapInfo.txt", "[C|0 借用图 0]\n[D|C 再借图 0]\n");
        Write("StartPoint.txt", "D 20 20 0 3\n");
        Write("SuitItemList.txt", """
            701 晨光 1 练习剑 生命%:5|魔力%:2
            702 同辉 3 练习甲|玉指环|玉指环 生命:24|攻击:1-3
            703 坏行 2 练习甲|未登记 生命:20
            704 乱数 1 练习甲 9 10
            ;编号 套装名 件数 装备 生命% 魔法% 防御上限
            705 云霞 2 霞衣|影刃 3 0 2
            706 银月 6 练习剑|练习甲|玉指环|银链|银盔 1 0 0
            706 银月 12 练习剑|练习甲|玉指环|银链|银盔|银镯|银带|银靴|霞衣|影刃 2 0 0
            """);
        ImportResult Import(string name, bool mix = false) => Importer.Run(new()
        {
            Version = root, Server = server, Output = Path.Combine(work, name), Trial = false,
            KeepWorld = mix, UseGom = ["地图"]
        });
        // 底板中留着新编号的旧图，也应沿明确的别名找到真正借用的图。
        File.WriteAllBytes(Path.Combine(server, "Maps", "D.map"), ImportSamples.Map(60, 60, 1));
        var r = Import("装备搬入");
        ItemInfo Item(string name) => r.Items.Single(i => i.Name == name);
        string Written(string path)
        {
            string file = Path.Combine(r.TestServer, path);
            return File.Exists(file) ? File.ReadAllText(file) : "";
        }
        var sword = Item("练习剑");
        var armour = Item("练习甲");
        Test("独立生命魔法列，不干扰普通攻防", sword.Stats[Stat.HP] == 27 && sword.Stats[Stat.MaxDC] == 9 &&
            armour.Stats[Stat.HP] == 43 && armour.Stats[Stat.MP] == 15 && armour.Stats[Stat.MaxMC] == 4 && armour.Stats[Stat.MaxAC] == 7);
        Test("非穿戴物不套装备生命魔法", Item("试用符").Stats[Stat.HP] == 0 && Item("试用符").Stats[Stat.MP] == 0);
        string colours = Written("Configs/ItemNameColors.txt");
        Test("颜色用最终编号，品级不变", colours.Contains($"{sword.Index}\t练习剑\t249") && sword.Grade == ItemGrade.None);
        Test("越界颜色指出物品和行号", r.Lost.Any(l => l.Name == "玉指环" && l.Field == "名字颜色" && l.Reason.Contains("第 8 行")));
        var dress = Item("霞衣");
        var blade = Item("影刃");
        Test("时装男衣女衣独立穿戴，防御和性别保留", dress.Type.ToString() == "FashionArmour" &&
            Item("彩衣").Type == dress.Type && dress.RequiredGender == RequiredGender.Male &&
            Item("彩衣").RequiredGender == RequiredGender.Female && dress.Stats[Stat.MaxAC] == 8 && dress.Stats[Stat.HP] == 11);
        Test("两类时装武器独立穿戴，准确幸运不改成防御", blade.Type.ToString() == "FashionWeapon" &&
            Item("轻刃").Type == blade.Type && blade.Stats[Stat.Accuracy] == 1 && blade.Stats[Stat.Luck] == 2);
        Test("时装无同类外观时借底板的衣服和武器", dress.Shape == 2 && blade.Shape == 4, $"{dress.Shape}、{blade.Shape}");
        string extra = Written("Configs/ExtraEquip.ini");
        Test("时装位和普通位分开", extra.Contains("时装衣服") && extra.Contains("时装武器") && extra.Contains("盾牌"));
        string suits = Written("Configs/CustomSets.txt");
        using (var engine = new Engine())
        {
            Directory.CreateDirectory(Settings.ConfigPath);
            File.WriteAllText(CustomEquipmentSets.ConfigFile, suits);
            Test("引擎载入套装、单件和带表头的配置", CustomEquipmentSets.Load() && CustomEquipmentSets.All.Count == 4);
            var tiers = CustomEquipmentSets.All.ToDictionary(s => s.Id, s => s.Tiers[0]);
            Test("取到六件和十二件两档", CustomEquipmentSets.All.Any(s => s.Id == 706 && s.Tiers is [{ Required: 6 }, { Required: 12 }]));
            Test("单件百分比", tiers.TryGetValue(701, out var one) && one.Required == 1 && one.Bonus[Stat.HPRatePercent] == 5 && one.Bonus[Stat.MPRatePercent] == 2);
            Test("两枚同款戒指算两件", tiers.TryGetValue(702, out var group) && group.Required == 3 && group.Items.Length == 2 &&
                group.Bonus[Stat.HP] == 24 && group.Bonus[Stat.MinDC] == 1 && group.Bonus[Stat.MaxDC] == 3);
            Test("表头决定属性列，零值不写入", tiers.TryGetValue(705, out var pair) && pair.Bonus[Stat.HPRatePercent] == 3 &&
                pair.Bonus[Stat.MPRatePercent] == 0 && pair.Bonus[Stat.MaxAC] == 2);
            Test("缺装备和无表头数字串不生效，保留原行", !tiers.ContainsKey(703) && !tiers.ContainsKey(704) &&
                suits.Contains("703 坏行") && suits.Contains("704 乱数"));
        }
        byte[] origin = File.ReadAllBytes(Path.Combine(server, "Maps", "0.map"));
        bool IsMap(string path) => File.Exists(path) && File.ReadAllBytes(path).SequenceEqual(origin);
        Test("从两级别名回查底板地图，服务端和客户端都用新编号", r.Checks.CanStart && r.MissingMaps.Count == 0 &&
            new[] { "C.map", "D.map" }.All(f => IsMap(Path.Combine(r.TestServer, "Maps", f)) &&
                IsMap(Path.Combine(r.Options.Output, "客户端也要放的地图", f))));
        Test("对照组无其他开服错误", ImportReport.Conclusion(r).Good, ImportReport.Conclusion(r).Text);
        r.Start = new TrialStart(true, 1, 2, 0, 0, 0, 0, 8, []);
        string report = File.ReadAllText(ImportReport.Write(r));
        Test("试开监听成功但没有出生点仍标红", !ImportReport.Conclusion(r).Good && report.Contains("verdict red") && !report.Contains("试开成功"));
        Write("MapInfo.txt", "[0 替换地图 0]\n");
        Write("MonGen.txt", "0 30 30 练习鹿 1 1 1\n");
        Write("StartPoint.txt", "");
        var empty = Import("混合无出生", true);
        Test("混合替换掉最后一个出生点时拒绝生成", !empty.Checks.CanStart && !ImportReport.Conclusion(empty).Good && empty.TestServer.Length == 0,
            $"{empty.Checks.CanStart} / {ImportReport.Conclusion(empty).Title} / {empty.TestServer.Length}");
        string slots = Path.Combine(server, "Configs", "ExtraEquip.ini");
        File.WriteAllText(slots, "[ExtraEquip]\nEnabled=true\n" +
            string.Concat(Enumerable.Range(1, 10).Select(i => $"[Slot{i}]\nName=原位{i}\nEnabled=true\nTypes=戒指\n")));
        Write("MapInfo.txt", "[D|0 试穿 0]\n");
        Write("MonGen.txt", "D 30 30 练习鹿 1 1 1\n");
        Write("StartPoint.txt", "D 20 20 0 3\n");
        var full = Import("无空时装位");
        Test("没有空位时不覆盖原位，不生成不可穿戴的收费成品", full.TestServer.Length == 0 &&
            full.Broken.Any(w => w.Contains("ExtraEquip.ini")) && !File.ReadAllText(slots).Contains("时装"));
        return r;
    }
}
