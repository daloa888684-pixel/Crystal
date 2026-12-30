using System.Security.Cryptography;
using GomImportCheck.Import;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;

namespace GomImportCheck.Tests;

/// <summary>搬入的自动测试：试搬、正式搬、加进现有世界、改对照表再搬、坏路径，最后真的开服让机器人走一遍。</summary>
internal static class ImportTests
{
    public static async Task Run(string work, (string, string[]) self, Action<string, bool, string> check)
    {
        void Check(string what, bool good, string detail = "") => check("搬入：" + what, good, detail);
        string Throws(Action action) { try { action(); return ""; } catch (UserException error) { return error.Message; } }
        static string Prints(string folder) => string.Join("|", Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal).Select(f => f + Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f))) + File.GetLastWriteTimeUtc(f).Ticks));

        string version = ImportSamples.Version(Path.Combine(work, "搬入版本")), server = ImportSamples.Server(Path.Combine(work, "搬入服务端")), output = Path.Combine(work, "搬入结果");
        string shopFile = Path.Combine(version, "Mir200", "Envir", "Market_Def", "样例店-3.txt");
        string shopText = File.ReadAllText(shopFile, Samples.Gbk).Replace("<买东西/@buy>", "<买东西/@buy> <卖东西/@sell>")
            .Replace("[goods]", "[@sell]\r\n可以卖东西。\r\n[goods]");
        File.WriteAllText(shopFile, shopText, Samples.Gbk);
        string versionBefore = Prints(version), serverBefore = Prints(server);
        ImportResult Go(bool trial, bool keep = false, string? to = null, params string[] useGom)
        {
            var result = Importer.Run(new() { Version = version, Server = server, Output = to ?? output, Trial = trial, KeepWorld = keep, UseGom = [.. useGom] });
            ImportReport.Write(result);
            return result;
        }

        // ---------- 对照表和换算 ----------
        var rules = Tables.DefaultFields();
        Check("默认对照表里的引擎字段都存在", rules.All(r => Targets.Known(r.Table, r.To)), string.Join("、", rules.Where(r => !Targets.Known(r.Table, r.To)).Select(r => r.To)));
        Check("换算", new FieldRule("物品", "*", "a", "Luck", "*-1", "").Apply(3) == -3 && new FieldRule("物品", "*", "a", "Luck", "/10 +2", "").Apply(50) == 7 && new FieldRule("物品", "*", "a", "Luck", "-10", "").Apply(15) == 5);
        Check("换算写错看得出来", !new FieldRule("物品", "*", "a", "Luck", "乘二", "").ConvertIsValid && !new FieldRule("物品", "*", "a", "Luck", "/0", "").ConvertIsValid);
        string merged = ServerWriter.Merge("[@_Login]\r\n#ACT\r\nA\r\n\r\n[@X]\r\n#ACT\r\nB\r\n", "; 注释\r\n[@Main]\r\n#ACT\r\nBREAK\r\n\r\n[@_LOGIN]\r\n#ACT\r\nC\r\n\r\n[@Y]\r\n#ACT\r\nD\r\n", []);
        Check("全局脚本合并", merged.Contains("#ACT\r\nA\r\n; ---- 下面是从 GOM 版本搬进来的 ----\r\n#IF\r\n#ACT\r\nC\r\n") && merged.Contains("[@Y]\r\n#ACT\r\nD") && merged.IndexOf("[@X]") > merged.IndexOf("\r\nC\r\n"), merged);

        var book = new LookBook();
        for (int i = 0; i < 30; i++) { book.Use(LookBook.Icon, $"{i}", "物" + i); if (i < 22) book.Learn(LookBook.Icon, $"{i}", i, "物" + i); }
        book.Settle(LookBook.Icon, _ => (0, ""));
        Check("对上名字的全部同号，剩下的才照抄", book[LookBook.Icon, "25"] is { Target: 25, Basis: LookBasis.SameNumbering });
        book = new LookBook();
        for (int i = 0; i < 30; i++) { book.Use(LookBook.Icon, $"{i}", "物" + i); if (i < 22) book.Learn(LookBook.Icon, $"{i}", i < 19 ? i : i + 500, "物" + i); }
        book.Settle(LookBook.Icon, _ => (7, ""));
        Check("同号的不够多就不猜", book[LookBook.Icon, "25"] is { Target: 7, Basis: LookBasis.Unsure });

        // ---------- 试搬 ----------
        var trial = Go(true);
        Check("试搬不写测试服", trial.TestServer.Length == 0 && Directory.GetDirectories(output).Select(d => Path.GetFileName(d)!).Order(StringComparer.Ordinal).SequenceEqual(new[] { "对照表", "明细" }.Order(StringComparer.Ordinal)));
        Check("试搬没有数据库文件", Directory.GetFiles(output, "*.MirDB", SearchOption.AllDirectories).Length == 0);
        Tally Of(ImportResult r, string kind) => r.Tallies.Single(t => t.Kind == kind);
        Check("数量", Of(trial, "物品") is { InVersion: 25, Added: 23, Skipped: 1, Failed: 1, Before: 7, After: 30 } && Of(trial, "怪物") is { Added: 10, Skipped: 1, After: 14 } && Of(trial, "技能") is { Skipped: 2, Failed: 1, Added: 0 }
            && Of(trial, "地图") is { Added: 5, After: 5 } && Of(trial, "NPC") is { Added: 2, After: 2 } && Of(trial, "刷怪和守卫") is { Added: 5, After: 5 }, string.Join(" ", trial.Tallies));
        ItemInfo Item(ImportResult r, string name) => r.Items.Single(i => i.Name == name);
        MonsterInfo Monster(ImportResult r, string name) => r.Monsters.Single(m => m.Name == name);
        Check("编号接在后面", trial.Items.Select(i => i.Index).SequenceEqual(Enumerable.Range(501, 23)) && trial.Monsters.Select(m => m.Index).SequenceEqual(Enumerable.Range(301, 10)));
        var sword = Item(trial, "木剑");
        Check("武器", sword is { Type: ItemType.Weapon, Image: 1040, Shape: 4, Durability: 4000, Weight: 8, Price: 50 } && sword.Stats[Stat.Luck] == 1 && sword.Stats[Stat.Accuracy] == 2 && sword.Stats[Stat.AttackSpeed] == 2 && sword.Stats[Stat.Strong] == 3 && sword.Stats[Stat.MinDC] == 2 && sword.Stats[Stat.MaxDC] == 5 && sword.Stats[Stat.MaxAC] == 0);
        var holy = Item(trial, "样例神剑");
        Check("武器诅咒、神圣、减攻速、同外观", holy.Stats[Stat.Luck] == -2 && holy.Stats[Stat.Holy] == 5 && holy.Stats[Stat.AttackSpeed] == -3 && holy is { Shape: 4, Image: 1040, RequiredType: RequiredType.MaxDC, RequiredAmount: 25 });
        Check("放不下的截住并列出来", holy is { Weight: 255, Durability: 65535 } && trial.Lost.Count(l => l.Name == "样例神剑") == 2 && Item(trial, "样例高级衣").RequiredAmount == 255 && trial.Lost.Any(l => l is { Name: "样例高级衣", Value: "400" }));
        Check("衣服男女", Item(trial, "布衣(男)") is { RequiredGender: RequiredGender.Male, Shape: 2, Image: 1060 } && Item(trial, "样例高级衣").RequiredGender == RequiredGender.Female);
        Check("药", Item(trial, "样例药") is { Type: ItemType.Potion, Shape: 0 } potion && potion.Stats[Stat.HP] == 30 && potion.Stats[Stat.MP] == 40 && Item(trial, "样例神水") is { Shape: 3, Durability: 2 });
        Check("卷轴和书", Item(trial, "回城卷") is { Type: ItemType.Scroll, Shape: 1 } && Item(trial, "样例怪卷").Type == ItemType.Nothing && Item(trial, "火球术") is { Type: ItemType.Book, Shape: (short)Spell.FireBall, RequiredClass: RequiredClass.Wizard, RequiredAmount: 7 } && Item(trial, "样例绝学").Type == ItemType.Nothing);
        Check("两种项链意思不一样", Item(trial, "样例幸运链").Stats[Stat.Luck] == 2 && Item(trial, "样例幸运链").Stats[Stat.MagicResist] == 1 && Item(trial, "样例准确链").Stats[Stat.Accuracy] == 3 && Item(trial, "样例准确链").Stats[Stat.Agility] == 4);
        Check("特戒和职业条件", Item(trial, "样例麻痹戒") is { Unique: SpecialItemMode.Paralize, RequiredClass: RequiredClass.Wizard, RequiredAmount: 40, RequiredType: RequiredType.Level });
        Check("没有对应的条件列出来", trial.Lost.Any(l => l is { Name: "样例转生戒", Field: "Need" }));
        Check("没有对应的字段列出来", trial.Lost.Any(l => l is { Name: "样例怪物件", Field: "Reserved", Value: "9" }) && trial.Lost.Any(l => l is { Table: "怪物", Field: "MP" }) && !trial.Lost.Any(l => l.Field == "WalkStep") && trial.Lost.Any(l => l is { Table: "技能", Field: "Power" }));
        Check("护身符按张", Item(trial, "护身符") is { Type: ItemType.Amulet, Shape: 0, StackSize: 100, Price: 10 });
        Check("缺页令牌保留原物、勋章、叠加", Item(trial, "样例令牌") is { Type: ItemType.Nothing, Shape: 0 } && Item(trial, "样例勋章").Type == ItemType.Medal && Item(trial, "样例矿渣") is { StackSize: 50, Weight: 1 });
        var boss = Monster(trial, "样例教主");
        Check("怪物", boss is { Level: 200, AI: 11, CoolEye: 100, Undead: true, AttackSpeed: 65535, MoveSpeed: 600 } && (int)boss.Image == 34 && boss.Stats[Stat.HP] == 90000 && boss.Stats[Stat.MinAC] == 20 && boss.Stats[Stat.MaxAC] == 20 && boss.Stats[Stat.MaxDC] == 90 && boss.Stats[Stat.Agility] == 15 && boss.Stats[Stat.Accuracy] == 17);
        Check("怪物名带数字也对得上", Monster(trial, "沃玛教主1") is { AI: 11, Image: global::Monster.WoomaTaurus } && Monster(trial, "鹿") is { AI: 2, Image: global::Monster.Deer } && Monster(trial, "样例卫士").AI == 6);
        Check("拿不准的外观都标出来", trial.Looks[LookBook.Monster, "20"].Basis == LookBasis.Unsure && trial.Looks[LookBook.Weapon, "77"].Basis == LookBasis.Unsure && trial.Looks[LookBook.Npc, "977"].Basis == LookBasis.Unsure && trial.Looks[LookBook.MiniMap, "101"] is { Basis: LookBasis.SameName, Target: 55 } && trial.Looks[LookBook.MiniMap, "103"] is { Basis: LookBasis.Unsure, Target: 0 });
        Check("同名列出来默认跳过", trial.SameNames.Select(s => s.Kind + s.Name + s.UseGom).Order(StringComparer.Ordinal).SequenceEqual(new[] { "物品老装备False", "怪物老怪False", "技能火球术False", "技能流星火雨False" }.Order(StringComparer.Ordinal)));
        Check("缺地图文件", trial.MissingMaps.SequenceEqual(["X9"]) && trial.MapFiles.Keys.Order(StringComparer.Ordinal).SequenceEqual(["0", "3", "K01", "N0"]));

        // 原编号换算只针对所选的外观字段。试搬也会在临时目录存盘、读回。
        Check("默认不换盛大编号", !trial.Options.UseShandaNumbers &&
            trial.Looks.Entries.All(e => e.ShandaUses == 0) && !File.ReadAllText(trial.Report).Contains("盛大编号"));
        foreach (string kind in new[] { LookBook.Icon, LookBook.Monster, LookBook.Npc, LookBook.MiniMap, LookBook.Armour, LookBook.Weapon })
        {
            int max = kind is LookBook.Armour or LookBook.Weapon ? 12767 : 45535;
            Check(kind + "的编号边界", Importer.TryShandaNumber(kind, "0", out int zero) && zero == 20000 &&
                Importer.TryShandaNumber(kind, max.ToString(), out int last) && last == max + 20000 &&
                new[] { (max + 1).ToString(), "-1", "1.2", "", "x", "999999999999" }
                    .All(bad => !Importer.TryShandaNumber(kind, bad, out _)));
        }
        Check("盾牌沿用原对照", !Importer.TryShandaNumber(LookBook.Shield, "12", out _));
        string numberedOutput = Path.Combine(work, "盛大编号");
        ImportResult Numbered(string from, string to, bool use, bool keep = false) => Importer.Run(new()
            { Version = from, Server = server, Output = to, KeepWorld = keep, UseShandaNumbers = use });
        var numbered = Numbered(version, numberedOutput, true);
        ImportReport.Write(numbered);
        Check("同名与同号物品按各自字段换算", Item(numbered, "木剑") is { Image: 20030, Shape: 20001 } &&
            Item(numbered, "样例神剑") is { Image: 20030, Shape: 20001 } &&
            Item(numbered, "布衣(男)") is { Image: 20060, Shape: 20000 } && Item(numbered, "样例高级衣").Shape == 20003);
        Check("非外观用途原样保留", Item(numbered, "样例神水") is { Image: 20201, Shape: 3 } &&
            Item(numbered, "回城卷").Shape == 1 && Item(numbered, "火球术").Shape == (short)Spell.FireBall &&
            Item(numbered, "样例捆药").Shape == Item(trial, "样例捆药").Shape);
        Check("原编号不改变怪物行为", Monster(numbered, "样例教主") is { Image: (global::Monster)20034, AI: 11 } &&
            (ushort)Monster(numbered, "鹿").Image == 20021);
        Check("临时库读回六种外观", Envir.Main.ItemInfoList.Any(i => i.Name == "木剑" && i.Image == 20030 && i.Shape == 20001) &&
            Envir.Main.ItemInfoList.Any(i => i.Name == "布衣(男)" && i.Shape == 20000) &&
            Envir.Main.MonsterInfoList.Any(m => m.Name == "样例教主" && (ushort)m.Image == 20034) &&
            Envir.Main.NPCInfoList.Any(n => n.Name == "擂台管事" && n.Image == 20977) &&
            Envir.Main.MapInfoList.Any(m => m.FileName == "0" && m.MiniMap == 20101 && m.BigMap == 56));
        Check("报告按实际字段计数", numbered.Looks.Entries.Sum(e => e.ShandaUses) == 41 &&
            numbered.Looks[LookBook.Weapon, "1"].ShandaUses == 3 &&
            numbered.Looks[LookBook.Monster, "88"].ShandaUses == 0 &&
            numbered.Looks[LookBook.MiniMap, "103"].Target == 20103 &&
            File.ReadAllText(numbered.Report).Contains("共换算 41 处"));
        string numberTable = Path.Combine(numberedOutput, "对照表", Tables.Looks);
        File.WriteAllText(numberTable, File.ReadAllText(numberTable).Replace("武器外观,77,20077,,", "武器外观,77,20077,88,"));
        var keepOriginal = Numbered(version, numberedOutput, true, true);
        Check("保留同名地图不计换号", keepOriginal.Looks[LookBook.MiniMap, "101"].ShandaUses == 0 &&
            Envir.Main.MapInfoList.Any(m => m.FileName == "0" && m.MiniMap == 55));
        Check("手填值保留，取消勾选后恢复", Item(keepOriginal, "样例怪刀").Shape == 20077 &&
            Item(Numbered(version, numberedOutput, false), "样例怪刀").Shape == 88);

        string limits = ImportSamples.Version(Path.Combine(work, "编号边界样例"));
        string config = Path.Combine(limits, "Mir200", "Envir");
        File.AppendAllText(Path.Combine(config, "MiniMap.txt"), "N0 65536\r\nK01 45536\r\n", Samples.Gbk);
        string merchant = Path.Combine(config, "Merchant.txt");
        File.WriteAllText(merchant, File.ReadAllText(merchant, Samples.Gbk).Replace(" 977 ", " 45536 "), Samples.Gbk);
        var limited = Numbered(limits, Path.Combine(work, "编号边界结果"), true);
        Check("超出范围的地图和 NPC 标出原文件原行", limited.Lost.Any(l => l is { Field: "MiniMap.txt 第 3 行", Value: "65536" }) &&
            limited.Lost.Any(l => l is { Field: "MiniMap.txt 第 4 行", Value: "45536" }) &&
            limited.Lost.Any(l => l is { Field: "Merchant.txt 第 2 行", Value: "45536" }) &&
            limited.Looks[LookBook.Npc, "45536"].ShandaUses == 0);

        // ---------- 商铺、限爆、拆包、打造、经验、沙城、说话、参数、套装 ----------
        Feature Of2(string name) => trial.Features.Single(f => f.Name.StartsWith(name));
        bool Why(string kind, string text) => trial.Remarks.Any(m => m.Kind == kind && m.Skipped && (m.Text.Contains(text) || m.Name.Contains(text)));
        Check("每样都有交代", trial.Features.Select(f => f.Name[..2]).Order(StringComparer.Ordinal).SequenceEqual(new[] { "商铺", "限爆", "捆装", "打造", "升级", "沙城", "怪物", "常用", "套装", "编号" }.Order(StringComparer.Ordinal)), string.Join(" ", trial.Features.Select(f => f.Name)));
        Check("商铺数量", Of(trial, "商铺") is { InVersion: 6, Added: 3, Failed: 3, Before: 1, After: 3 } && Why("商铺", "直接加点数") && Why("商铺", "没有的东西") && Why("商铺", "坏行") && trial.Remarks.Any(m => m.Kind == "商铺" && m.Name == "木剑" && !m.Skipped));
        Check("限爆交代", Of2("限爆").State == Importer.Partly && Why("限爆", "多少") && Why("限爆", "没有的东西") && Why("限爆", "前面已经写过"));
        Check("捆装变成脚本物品", Item(trial, "样例捆药") is { Type: ItemType.Script, Shape: 20009 } && Why("拆包", "坏行") && Of2("捆装").Text.Contains("1 种捆装"));
        Check("打造交代", trial.Recipes.SequenceEqual(["样例匕首"]) && Why("打造", "6 格") && Why("打造", "没有这件物品"));
        Check("经验交代", Why("升级经验", "Level3") && Of2("升级").Text.Contains("1 到 4 级"));
        Check("城门城墙的打法", Monster(trial, "样例城门") is { AI: 81, Effect: 1 } && Monster(trial, "样例城墙").AI == 82 && Monster(trial, "样例弓手").AI == 57 && Monster(trial, "样例弓手_攻城") is { AI: 80 } unit && unit.Stats[Stat.HP] == 900);
        Check("沙城交代", trial.Features.Any(f => f.Name == "沙城" && f.Text.Contains("1 个卫士")) && Why("沙城", "没这墙") && trial.Remarks.Any(m => m.Kind == "沙城" && m.Text.Contains("没这图")) && trial.Remarks.Any(m => m.Text.Contains("缩到 119 分钟")));
        Check("说话交代", Why("怪物说话", "不会替换") && Why("怪物说话", "杀了人以后"));
        Check("套装列出来", trial.Suits is [{ Line: 2 } suit, { Line: 3, Items.Count: 0 }, { Line: 4 }] && suit.Items.SequenceEqual(["木剑", "布衣(男)"]) && Of2("套装").State == Importer.Partly && File.ReadAllText(Path.Combine(output, "明细", "套装.csv")).Contains("样例套"));
        Check("编号触发交代", Of2("编号").State == Importer.Partly && Why("编号触发", "样例绝学") && Why("编号触发", "物品 500"), Of2("编号").Text);
        Check("改 ini 只动该动的", Ini.Set("; 说明\r\n[A]\r\nx=1\r\ny = 2\r\n\r\n[B]\r\nx=3\r\n", [("A", "y", "9"), ("A", "z", "8"), ("C", "x", "7")]) == "; 说明\r\n[A]\r\nx=1\r\ny=9\r\nz=8\r\n\r\n[B]\r\nx=3\r\n\r\n[C]\r\nx=7\r\n");

        // ---------- 改对照表，模拟 Excel 另存成 GBK ----------
        void Edit(string name, Func<string, string> change)
        {
            string path = Path.Combine(output, "对照表", name);
            string old = File.ReadAllText(path), now = change(old);
            Check("改得到 " + name, old != now);
            File.WriteAllText(path, now, Samples.Gbk);
        }
        Edit(Tables.Looks, t => t.Replace("武器外观,77,4,,", "武器外观,77,4,88,").Replace("NPC 外观,12,12,,", "NPC 外观,12,12,5,"));
        Edit(Tables.Races, t => t.Replace("51,0,,", "51,0,29,"));
        Edit(Tables.Names, t => string.Join("\r\n", t.Split("\r\n").Select(l => l.StartsWith("怪物,老怪") || l.StartsWith("技能,火球术") ? l + "用GOM的" : l)));
        Edit(Tables.Fields, t => t.Replace("物品,*,Price,Price,,", "物品,*,Price,Price,*2,"));
        Edit(Tables.Parameters, t => string.Join("\r\n", t.Split("\r\n").Select(l => l.StartsWith("KillMonExpMultiple,") ? l.Replace("60,60,,", "60,60,3,") : l.StartsWith("CanShoutMsgLevel,") ? l.Replace("7,7,,", "7,7,不搬,") : l)));
        var real = Go(false);
        string test = real.TestServer;
        Check("填的编号生效", Item(real, "样例怪刀").Shape == 88 && Monster(real, "样例鸡").AI == 29 && Item(real, "木剑").Price == 100, $"{Item(real, "样例怪刀").Shape} {Monster(real, "样例鸡").AI} {Item(real, "木剑").Price}");
        Check("选了用 GOM 的才换", Of(real, "怪物") is { Replaced: 1, Skipped: 0, Added: 10 } && Of(real, "技能") is { Replaced: 1 } && Of(real, "物品") is { Skipped: 1 } && Monster(real, "老怪") is { Index: 300, Level: 5 } && real.Magics.Single() is { Level1: 8, Level2: 11, Level3: 16, Need1: 60, BaseCost: 3, LevelCost: 2 });
        Check("填过的还留在表里", File.ReadAllText(Path.Combine(output, "对照表", Tables.Looks)).Contains("武器外观,77,88,88,你填的") && File.ReadAllText(Path.Combine(output, "对照表", Tables.Names)).Contains("用GOM的,用GOM的"));

        // ---------- 正式搬出来的测试服 ----------
        Check("玩家数据没带过去", !File.Exists(Path.Combine(test, "Server.MirADB")) && !File.Exists(Path.Combine(test, "Server.MirExtra.json")) && !Directory.Exists(Path.Combine(test, "Guilds")) && !Directory.Exists(Path.Combine(test, "Logs")));
        Check("程序和配置带过去了", File.Exists(Path.Combine(test, "雄哥引擎服务端.exe")) && File.Exists(Path.Combine(test, "Configs", "Setup.ini")));
        Check("地图文件", File.ReadAllBytes(Path.Combine(test, "Maps", "0.map")).Length == 52 + 60 * 60 * 12 && File.ReadAllBytes(Path.Combine(test, "Maps", "0.map"))[40] == 1 && File.Exists(Path.Combine(test, "Maps", "K01.map")) && File.Exists(Path.Combine(output, "客户端也要放的地图", "3.map")));
        Check("地图名用版本的", File.ReadAllText(Path.Combine(test, "Localization", "Chinese", "Maps.txt")).TrimEnd().EndsWith("0\t样例省\r\n3\t样例土城"));
        Check("爆率", File.Exists(Path.Combine(test, "Envir", "Drops", "样例鸡.txt")) && File.ReadAllText(Path.Combine(test, "Envir", "Drops", "老怪.txt")).Contains("木剑"));
        string all = File.ReadAllText(Path.Combine(test, "Envir", "NPCs", "00Default.txt"));
        Check("全局脚本两边都在", all.Contains("引擎原来的") && all.Contains("欢迎来到样例区") && all.Split("[@_Login]").Length == 2);
        string Written(string name) => File.ReadAllText(Path.Combine(test, name.Replace('/', Path.DirectorySeparatorChar)));
        Check("限爆表能让引擎读", Written("Configs/MonDropLimitList.txt") == "; 原来的\r\nWoodenSword 5\r\n; 从 GOM 版本搬进来的\r\n样例神剑 3\r\n木剑 0\r\n", Written("Configs/MonDropLimitList.txt"));
        Check("经验表", Written("Configs/ExpList.ini").StartsWith("[Exp]\r\nLevel1=11\r\nLevel2=22\r\nLevel4=5000000000\r\nLevel5=5000000000\r\n") && Written("Configs/ExpList.ini").Contains("Level500=5000000000"));
        string setup = Written("Configs/Setup.ini"), guilds = Written("Configs/GuildSettings.ini"), pk = Written("Configs/PKRules.ini");
        Check("参数搬对地方", Ini.Get(setup, "Game", "ExpRate") == "3" && Ini.Get(setup, "PKTown", "PKTownMapName") == "3" && Ini.Get(setup, "PKTown", "PKTownPositionY") == "21" && Ini.Get(setup, "Optional", "MinimumShoutLevel") == null && Ini.Get(setup, "General", "TestStartLevel") == "10", setup);
        Check("PK 和行会", Ini.Get(pk, "PK", "BrownSeconds") == "30" && Ini.Get(pk, "PK", "DecayIntervalSeconds") == "60" && Ini.Get(pk, "PK", "KillAddPoints") == "60" && Ini.Get(guilds, "Required-0", "Amount") == "5000" && Ini.Get(guilds, "Required-1", "ItemName") == "WoomaHorn" && Ini.Get(guilds, "Guilds", "WarTime") == "60" && Ini.Get(guilds, "Guilds", "WarCost") == null);
        Check("打造配方", Written("Envir/Recipe/样例匕首.txt") == "[Recipe]\r\nAmount 1\r\nChance 100\r\nGold 10\r\n\r\n[Ingredients]\r\n样例铁 1\r\n样例铁 1\r\n样例矿渣 3\r\n" && Written("Envir/NPCs/样例店-3.txt").TrimEnd().EndsWith("[RECIPE]\r\n样例匕首"));
        Check("怪物说话", Written("Envir/MonsterSay.txt").Contains("样例教主|Spawn|样例教主 来了 都跑\r\n样例鸡|Death|咯"));
        Check("拆包脚本", Written("Envir/NPCs/00Default.txt").Contains("[@_UseItem(20009)]\r\n#IF\r\nHASBAGSPACE >= 6\r\n#ACT\r\nGIVEITEM 样例药 6"));
        string suits = Written("Configs/CustomSets.txt"), numbers = Written("Configs/GomIds.txt");
        Check("套装草稿", suits.Contains("; 第 2 行：2 样例套 木剑|布衣(男) 10 20 0 0\r\n;0\t样例套\t2\t木剑|布衣(男)\t无\r\n"), suits);
        Check("套装草稿数对件数，没认出来的写明", suits.Contains("没认出来：丢了的链。") && suits.Contains(";2\t双戒套\t2\t样例麻痹戒\t无\r\n"), suits);
        Check("0 号捡东西的页不动", all.Contains("[@PickUpItem0]"), all);
        Check("编号对照", numbers.EndsWith("技能 58 MeteorStrike\r\n物品 1 样例神剑\r\n"), numbers);
        Check("捡物品的页换成引擎编号", all.Contains($"[@PickUpItem{Item(real, "样例药").Index}]") && all.Contains("[@MagMonFunc58]"), all);
        using (var engine = new Engine())
        {
            // 去掉分号，让引擎自己读一遍
            Directory.CreateDirectory(Settings.ConfigPath);
            File.WriteAllText(CustomEquipmentSets.ConfigFile, suits.Replace(";0\t样例套", "0\t样例套"));
            Check("套装草稿去掉分号引擎就认", CustomEquipmentSets.Load() && CustomEquipmentSets.All.Count == 1 && CustomEquipmentSets.All.Single() is { Id: 0, Name: "样例套", Tiers: [{ Required: 2, Items.Length: 2 }] });
            File.Copy(Path.Combine(test, "Server.MirDB"), Path.Combine(engine.Sandbox, "Server.MirDB"));
            Envir.Main.MagicInfoList.Clear();
            Envir.Main.LoadDB();
            var world = Envir.Main;
            MapInfo Map(string name) => world.MapInfoList.Single(m => m.FileName == name);
            Check("新区里没有引擎原来的世界", world.MapInfoList.Count == 5 && !world.NPCInfoList.Exists(n => n.Name == "OldNpc") && world.MapInfoList.All(m => m.Index > 7));
            Check("连接指到对的地图", Map("3").Movements.Single() is var go && go.MapIndex == Map("0").Index && go.Source == new System.Drawing.Point(60, 60) && Map("0").Movements.Single().MapIndex == Map("3").Index);
            Check("出生点", Map("3").SafeZones.Single() is { StartPoint: true, Size: 5 });
            Check("地图参数没有被读错", Map("N0") is { NoFight: true, Fight: false } && Map("0") is { NoReconnect: true, NoReconnectMap: "N0", MiniMap: 55, BigMap: 56 } && Map("K01").Light == LightSetting.Night);
            Check("刷怪", Map("3").Respawns.Count == 4 && Map("3").Respawns.Exists(r => r.MonsterIndex == Monster(real, "样例鸡").Index && r is { Count: 3, Spread: 1, Delay: 1 }) && Map("0").Respawns.Single().Count == 2);
            Check("NPC", world.NPCInfoList.Single(n => n.Name == "样例掌柜") is { Image: 5, Rate: 100, FileName: "样例店-3" } keeper && keeper.MapIndex == Map("3").Index && world.NPCInfoList.Single(n => n.Name == "擂台管事").MapIndex == Map("N0").Index);
            Check("商铺", world.GameShopList.Count == 3 && world.GameShopList[0] is { GIndex: 4, CreditPrice: 5, GoldPrice: 0, CanBuyCredit: true, CanBuyGold: false, Category: "装饰", Class: "All" } first && first.Info.Name == "样例药" && Written("Configs/GameShopDescriptions.json").Contains("好喝") && Written("Configs/GameShopDescriptions.json").Contains($"\"DateTicks\": {first.Date.Ticks}") && world.GameShopList[1].Category == "其他");
            Check("城堡", world.ConquestInfoList.Single() is { Name: "样例城", StartHour: 22, WarLength: 119, Size: 15, Saturday: true } castle && castle.MapIndex == Map("3").Index && castle.PalaceIndex == Map("N0").Index && castle.ExtraMaps.SequenceEqual([Map("K01").Index, Map("0").Index]) && castle.ConquestGates.Single() is { RepairCost: 777 } door && door.Location == new System.Drawing.Point(80, 30) && castle.ConquestWalls.Count == 1 && castle.ConquestGuards.Count == 2 &&
                castle.ConquestGuards.Any(g => g.Name == "卫士1" && g.Location == new System.Drawing.Point(80, 22) &&
                    world.GetMonsterInfo(g.MobIndex) is { AI: 80, Effect: Server.MirObjects.Monsters.ConquestArcher.MeleeGuardEffect }));
            Check("引擎原有的一件不少", new[] { "WoodenSword", "老装备" }.All(n => world.ItemInfoList.Exists(i => i.Name == n)) && world.ItemInfoList.Single(i => i.Name == "老装备").Stats[Stat.MaxAC] == 1);
        }
        Check("再搬一次不盖旧的", Go(false).TestServer.EndsWith("测试服_2"));

        // ---------- 加进现有的世界 ----------
        var keep = Go(false, true, Path.Combine(work, "搬入结果二"), "物品");
        Check("同名地图跳过，其他加进来", Of(keep, "地图") is { Added: 4, Skipped: 1, Before: 1, After: 5 } && Of(keep, "NPC") is { After: 3 } && Of(keep, "刷怪和守卫") is { After: 6 } && Of(keep, "物品") is { Replaced: 1 });
        Check("加进现有世界：商铺接在后面", Of(keep, "商铺") is { Before: 1, Added: 3, After: 4 });
        Check("跳过的地图文件也不换", File.ReadAllBytes(Path.Combine(keep.TestServer, "Maps", "0.map"))[40] == 0 && keep.Remarks.Any(m => m is { Kind: "地图文件", Skipped: true }));
        Check("跳过的怪物爆率不换", File.ReadAllText(Path.Combine(keep.TestServer, "Envir", "Drops", "老怪.txt")).Contains("Candle"));
        using (var engine = new Engine())
        {
            File.Copy(Path.Combine(keep.TestServer, "Server.MirDB"), Path.Combine(engine.Sandbox, "Server.MirDB"));
            Envir.Main.MagicInfoList.Clear();
            Envir.Main.LoadDB();
            var old = Envir.Main.MapInfoList.Single(m => m.FileName == "0");
            Check("原来的地图连接还在", old is { Index: 7, Title: "Bichon" } && old.Movements.Single().MapIndex == 7 && old.SafeZones.Count == 1 && old.Respawns.Count == 2);
            Check("新地图连到原来的地图", Envir.Main.MapInfoList.Single(m => m.FileName == "3").Movements.Single().MapIndex == 7);
        }

        // ---------- 填错、放错 ----------
        string bad = Path.Combine(work, "搬入结果三");
        Go(true, false, bad);
        string looks = Path.Combine(bad, "对照表", Tables.Looks), fields = Path.Combine(bad, "对照表", Tables.Fields), good = File.ReadAllText(fields);
        File.WriteAllText(looks, File.ReadAllText(looks).Replace("武器外观,77,4,,", "武器外观,77,4,八十,"));
        Check("编号填错说清楚", Throws(() => Go(true, false, bad)).Contains("不是编号"));
        File.Delete(looks);
        File.WriteAllText(fields, good.Replace("Durability", "没这个").Replace("物品,*,Weight,Weight", "物品,*,Weight,重量呀"));
        Check("字段填错说清楚", Throws(() => Go(true, false, bad)).Contains("重量呀"));
        Check("不肯放进正式服", Throws(() => Go(true, false, Path.Combine(server, "结果"))).Contains("正式服文件夹里面"));
        Check("不肯放进版本里", Throws(() => Go(true, false, Path.Combine(version, "结果"))).Contains("版本文件夹里面"));
        Check("不是服务端说清楚", Throws(() => Importer.Run(new() { Version = version, Server = version, Output = bad })).Contains("没有 Server.MirDB"));
        string broken = Path.Combine(work, "坏服务端");
        Directory.CreateDirectory(broken);
        File.WriteAllBytes(Path.Combine(broken, "Server.MirDB"), [117, 0, 0, 0, 2, 0, 0, 0, 9, 9]);
        Check("坏数据库说清楚", Throws(() => Importer.Run(new() { Version = version, Server = broken, Output = Path.Combine(work, "搬入结果四") })).Contains("Server.MirDB 读不出来"));
        string here = Environment.CurrentDirectory;
        Environment.CurrentDirectory = server;
        try { Check("读坏一次以后，再选对的照样能读", Envir.Main.LoadDB()); } finally { Environment.CurrentDirectory = here; }

        string mapless = Path.Combine(work, "没地图的版本");
        ImportSamples.Version(mapless);
        Directory.Delete(Path.Combine(mapless, "Mir200", "Map"), true);
        string mapless2 = Path.Combine(work, "没地图的服务端");
        ImportSamples.Server(mapless2);
        File.Delete(Path.Combine(mapless2, "Maps", "0.map"));
        Check("没有地图文件，试搬就说", ImportReport.Conclusion(Importer.Run(new() { Version = mapless, Server = mapless2, Output = Path.Combine(work, "搬入结果五") })) is { Good: false } blind && blind.Text.Contains(".map"));

        Check("版本一个字没动", Prints(version) == versionBefore);
        Check("正式服一个字没动", Prints(server) == serverBefore);

        SafetyTests.Import(work, version, server, Check);
        ImportReadinessTests.Run(work, server, check);

        // ---------- 真的开服 ----------
        var start = TrialStart.Run(test, self, _ => { });
        Check("试开服", start is { Started: true, Maps: 4, Npcs: 2, StartPoints: 1 } && start.Monsters == start.ExpectedMonsters && start is { Shop: 3, Recipes: 1, Castles: 1, CastleUnits: 4 } && start.Problems.Any(p => p.Contains("没文件的图")), start.ToString() + string.Join("；", start.Problems));
        // 引用文件里的反斜杠只有 Windows 认；在 Linux 上跑测试时换一下
        if (Path.DirectorySeparatorChar == '/')
            foreach (string file in Directory.EnumerateFiles(Path.Combine(test, "Envir", "NPCs"), "*.txt", SearchOption.AllDirectories))
                File.WriteAllLines(file, File.ReadAllLines(file).Select(l => l.StartsWith("#INCLUDE") ? l.Replace('\\', '/') : l));
        var walk = await Walk.Run(test, self, "样例掌柜", "样例药", "样例鸡", "样例药", "样例捆药", "样例匕首", new() { ["样例铁"] = 2, ["样例矿渣"] = 3 });
        Check("机器人出生、买卖对账、拆捆装、打造、打怪、捡物和金币、用药", walk.Count == 11 && walk[0].Contains("样例土城") && walk[^1].StartsWith("用掉"), string.Join(" → ", walk));
        Console.WriteLine("机器人：" + string.Join(" → ", walk));
    }
}
