using GomImportCheck.Import;
using Server.MirDatabase;
using Server.MirEnvir;

namespace GomImportCheck.Tests;

internal static class IdentityChecks
{
    public static void Run(string work, string sample, Action<string, bool, string> check)
    {
        string server = Directory.CreateDirectory(Path.Combine(work, "对照底板")).FullName;
        using (var engine = new Engine())
        {
            File.Copy(Path.Combine(sample, "Server.MirDB"), "Server.MirDB");
            var world = Envir.Main;
            world.MagicInfoList.Clear();
            if (!world.LoadDB()) throw new InvalidOperationException("自制底板读回失败");
            world.MonsterInfoList.Clear();
            void Add(int id, string name, ushort image, byte ai, byte view = 7, byte effect = 0)
            {
                var monster = new MonsterInfo { Index = id, Name = name, Image = (Monster)image, AI = ai, ViewRange = view, Effect = effect };
                monster.Stats[Stat.HP] = 80;
                world.MonsterInfoList.Add(monster);
            }
            Add(3, "卫士[3]", 0, 6);
            Add(5, "卫士[5]", 123, 6);
            Add(257, "沃玛教主[257]", 34, 11, 7);
            Add(256, "沃玛教主[256]", 34, 11, 14);
            Add(258, "沃玛教主[258]", 34, 11, 14);
            Add(259, "试验教主", 34, 11, 8, 2);
            Add(11, "神兽[11]", 80, 18);
            Add(10, "神兽[10]", 79, 18);
            Add(2, "弓箭守卫[2]", 120, 57);
            Add(1, "弓箭守卫[1]", 139, 57);
            Add(558, "骷髅刀斧手[558]", 0, 0);
            Add(347, "骷髅刀斧手[347]", 91, 0);
            Add(62, "巡逻者[62]", 23, 6);
            Add(95, "巡逻者", 23, 2);
            Add(70, "测试兽[70]", 28, 4, 9, 3);
            Add(71, "测试兽[71]", 28, 4, 9, 1);
            world.MonsterIndex = 558;
            world.SaveDB();
            File.Copy("Server.MirDB", Path.Combine(server, "Server.MirDB"));
        }

        string root = ImportSamples.Version(Path.Combine(work, "同名怪样例"));
        File.WriteAllText(Path.Combine(root, "Mud2", "DB", "Monster.csv"), """
            Name,Race,RaceImg,Appr,Lvl,HP
            沃玛教主,220,0,61,10,100
            试验教主,220,0,61,8,100
            教主学徒,220,0,61,5,100
            测试兽,220,0,62,7,100
            卫士,221,0,63,7,100
            弓箭守卫,222,0,64,7,100
            神兽,223,0,65,7,100
            骷髅刀斧手,224,0,66,7,100
            巡逻者,225,0,67,7,100
            陌生怪,223,0,68,7,100
            """, Samples.Gbk);
        string output = Path.Combine(work, "同名怪结果");
        ImportResult Trial() => Importer.Run(new() { Version = root, Server = server, Output = output, UseGom = ["怪物"] });
        var result = Trial();
        void Expect(string name, string appr, int image, byte ai, bool unclear)
        {
            var m = result.Monsters.Single(i => i.Name == name);
            var entry = result.Looks[LookBook.Monster, appr];
            check($"怪物对照：{name}外观和打法", (int)m.Image == image && m.AI == ai, $"{(int)m.Image}/{m.AI}");
            check($"怪物对照：{name}确定程度", (entry.Basis == LookBasis.Unsure) == unclear &&
                (!unclear || entry.Target == image && result.Remarks.Any(r => r.Name == name && r.Text.Contains("拿不准"))),
                $"{entry.Basis} {entry.Target}");
        }
        Expect("沃玛教主", "61", 34, 11, false);
        Expect("教主学徒", "61", 34, 11, false);
        Expect("测试兽", "62", 28, 4, false);
        Expect("卫士", "63", 0, 6, true);
        Expect("弓箭守卫", "64", 139, 57, true);
        Expect("神兽", "65", 79, 18, true);
        Expect("骷髅刀斧手", "66", 91, 0, true);
        Expect("巡逻者", "67", 23, 2, true);
        check("怪物对照：临时选择不替整组定打法", result.Monsters.Single(m => m.Name == "陌生怪").AI == 0, "");
        check("怪物对照：同组视野和特效有差别仍可沿用同图同打法的样本",
            result.Monsters.Single(m => m.Name == "教主学徒").ViewRange == 14, "");
        check("怪物对照：默认仍不套盛大编号", result.Looks.Entries.All(e => e.ShandaUses == 0), "");

        string looks = Path.Combine(output, "对照表", Tables.Looks), races = Path.Combine(output, "对照表", Tables.Races);
        File.WriteAllText(looks, File.ReadAllText(looks).Replace("怪物外观,65,79,,", "怪物外观,65,79,80,"), System.Text.Encoding.UTF8);
        File.WriteAllText(races, File.ReadAllText(races).Replace("223,0,,", "223,0,4,"), System.Text.Encoding.UTF8);
        var filled = Trial();
        var chosen = filled.Monsters.Single(m => m.Name == "神兽");
        check("怪物对照：手填两项后优先采用且不再报同名待核实", (int)chosen.Image == 80 && chosen.AI == 4 &&
            !filled.Remarks.Any(r => r.Name == "神兽" && r.Text.Contains("拿不准")), $"{(int)chosen.Image}/{chosen.AI}");
    }
}