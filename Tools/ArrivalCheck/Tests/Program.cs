using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using ArrivalCheck;
using ArrivalCheck.Tests;
using GomImportCheck;
using Report = ArrivalCheck.Report;

// dotnet run -c Release --project Tools/ArrivalCheck/Tests            全部自检
// dotnet run -c Release --project Tools/ArrivalCheck/Tests -- 造 文件夹   只造四份假版本，给人看
Console.OutputEncoding = Encoding.UTF8;
var fakes = new (string Name, Func<string, string> Make)[] { ("齐全的", Fakes.Complete), ("缺密码文件", Fakes.NoSecrets), ("脚本加密", Fakes.Locked), ("目录乱放", Fakes.Messy) };
if (args is ["造", var target])
{
    foreach (var (name, make) in fakes) Report.Write(Arrival.FromFolder(make(Path.Combine(target, name))), Path.Combine(target, name + "_到货清点"));
    PrepaySheet.Write(null, Path.Combine(target, "付钱前对照单.html"));
    return 0;
}

int passed = 0, failed = 0;
string work = Path.Combine(Path.GetTempPath(), "到货清点自检_" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(work);
void Is(bool ok, string what, string detail = "") { if (ok) passed++; else { failed++; Console.WriteLine($"  ✗ {what}{(detail.Length > 0 ? "　→ " + detail : "")}"); } }
void Same<T>(T got, T want, string what) => Is(EqualityComparer<T>.Default.Equals(got, want), what, $"应该是 {want}，得到 {got}");
string Snapshot(string folder) => string.Join('\n', Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal).Select(f => $"{f}|{File.GetLastWriteTimeUtc(f).Ticks}|{Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f)))}"));
void Section(string name) => Console.WriteLine(name);

try
{
    var arrivals = new Dictionary<string, Arrival>();
    foreach (var (name, make) in fakes)
    {
        string folder = make(Path.Combine(work, name)), before = Snapshot(folder), output = Path.Combine(work, name + "_结果");
        arrivals[name] = Arrival.FromFolder(folder);
        string report = Report.Write(arrivals[name], output), sheet = PrepaySheet.Write(arrivals[name], Path.Combine(output, "对照.html"));
        Same(Snapshot(folder), before, name + "：版本里的文件一个字节都没动");
        // 密码一处都不能出现：报告、明细、对照单、发给卖家的话
        foreach (string file in Directory.EnumerateFiles(output, "*", SearchOption.AllDirectories))
            foreach (string secret in new[] { Fakes.Secret1, Fakes.Secret2, Fakes.Secret3 })
                Is(!File.ReadAllText(file).Contains(secret) && !System.Net.WebUtility.HtmlDecode(File.ReadAllText(file)).Contains(secret), $"{name}：{Path.GetFileName(file)} 里没有密码");
        Is(!arrivals[name].Message().Contains(Fakes.Secret1), name + "：发给卖家的话里没有密码");
    }

    Section("齐全的");
    {
        var a = arrivals["齐全的"];
        Same(a.Conclusion().Good, true, "结论是齐了（" + string.Join("；", a.Gaps.Select(g => g.What)) + "）");
        Same(a.Engine.Name, EngineGuess.NewGom, "认出新 GOM");
        Same(a.Engine.Sure, Sureness.Sure, "有把握");
        Is(a.Engine.Clues.Any(c => c.What.Contains("属性里写着 GameOfMir")), "读到了程序属性");
        Is(a.Server is { Items: true, Monsters: true, Magics: true }, "三张数据表都读到了");
        Is(a.Server.Databases.Any(d => d is { Table: "物品", Rows: 4, Format: "DBC2000" }), "物品表 4 行");
        Same(a.Server.AbsentMaps.Count, 0, "地图不缺");
        Same(a.Server.OddMaps.Count, 0, "地图格式都读得了");
        Same(a.Server.Encrypted.Count, 0, "没有加密脚本");
        Is(a.Tenths is > 5 and < 10, "脚本几成算出来了，有不支持的就不写十成", a.Tenths.ToString());
        Same(a.Launcher.Paks.Count(p => p.State == Secret.Has), 5, "五个 PAK 有密码");
        Same(a.Launcher.Paks.Single(p => p.Name == "NewopUI.pak").State, Secret.MayBeEmpty, "NewopUI 没写密码不算缺");
        Same(a.Patches.Of("WZL").Single().Count, 120, "WZL 的位置数");
        Is(a.Patches.Interface.Select(p => p.File.Stem).Order().SequenceEqual(new[] { "NewopUI", "Prguse", "ui_n" }.Order()), "界面图库认对了", string.Join(",", a.Patches.Interface.Select(p => p.File.Stem)));
        var ui = a.Launcher.Interface.ToDictionary(i => i.File.Name);
        Same(ui["Mir.db"].Positions, 24, "SQLite 界面：6 个窗口 24 处位置");
        Same(ui["Mir.db"].Pictures, 6, "SQLite 界面：6 个图号");
        Same((ui["MirConfigDlg.db"].Positions, ui["MirConfigDlg.db"].Pictures), (5, 2), "文字界面：位置和图号");
        Is(ui["MirConfigDlg.db"].Windows.SequenceEqual(["内挂窗口", "关闭按钮"]), "文字界面：窗口名");
        Is(ui["StateWin.db"] is { Readable: false, Positions: -1 }, "看不懂的格式，只说里面有位置，不编数");
        Is(a.Launcher.Values.Any(v => v is { Key: "ImageIndex", Value: "1520", Window: "内挂窗口", Picture: true }), "抄出来的图号");
        Is(a.Server.Lines.Any(l => l.What == "商店" && l.State == State.Good && l.Text.Contains("1 个 NPC")), "商店", a.Server.Lines.First(l => l.What == "商店").Text);
    }

    Section("缺密码文件");
    {
        var a = arrivals["缺密码文件"];
        Same(a.Conclusion().Good, false, "不算齐");
        Is(a.Must.Count() == 1 && a.Must.Single().Ask.Contains("pak.txt"), "只差 pak.txt 这一样必须的", string.Join("；", a.Must.Select(g => g.What)));
        Is(a.Launcher.Paks.All(p => p.State != Secret.Has), "一个密码都没有");
        Is(a.Message().Contains("pak.txt"), "给卖家的话里要 pak.txt");
    }

    Section("脚本加密");
    {
        var a = arrivals["脚本加密"];
        Same(a.Server.Encrypted.Count, 3, "三个加密的都认出来");
        Same(a.Conclusion().Good, false, "不算齐");
        Is(a.Message().Contains("QFunction-0.txt") && a.Message().Contains("没加密的脚本"), "跟卖家点名要哪几个");
        Is(a.Server.Lines.Any(l => l.What.Contains("QFunction") && l.State == State.Bad && l.Text.Contains("加密")), "QFunction 那一行写着加密");
    }

    Section("目录乱放");
    {
        var a = arrivals["目录乱放"];
        Is(a.Server.Envir.EndsWith("新建文件夹 (2)/脚本"), "脚本藏得深、不叫 Envir，也找得到；没拿备份里的旧的", a.Server.Envir);
        Same(a.Engine.Name, EngineGuess.Gee, "认出 GEE");
        Is(a.Server.Databases.Any(d => d is { Table: "物品", Rows: 900, Format: "SQLite" }) && a.Server.Databases.Any(d => d is { Table: "怪物", Rows: 400 }) && a.Server.Databases.Any(d => d is { Table: "技能", Rows: 40 }), "SQLite 三张表的行数", string.Join("；", a.Server.Databases));
        Same(a.Server.AbsentMaps.Count, 0, "地图不在 Mir200 里也对得上");
        Is(a.Launcher.Paks.Single(p => p.Name == "怪物.pak").State == Secret.Empty, "写了名字没写密码");
        Is(a.Launcher.ListedButAbsent.SequenceEqual(["技能特效.pak"]), "密码文件里有、包里没有", string.Join("、", a.Launcher.ListedButAbsent));
        Is(a.Launcher.Interface.Any(i => i.File.Name == "mir.ui" && i.Kind.Contains("Delphi") && i.Positions == -1), "认出 Delphi 窗口格式");
        Is(a.Launcher.SecretFiles.Any(s => s.File.Name == "GUI_Config.ini"), "GUI_Config.ini 里的密码也算");
        Is(a.Server.Lines.Any(l => l.What == "别的 Envir" && l.Text.Contains("备份")), "提醒还有一个备份的 Envir");
        Is(a.Gaps.Any(g => g.What.Contains("更多补丁.rar") && g.Ask.Length == 0), "没解开的压缩包提醒自己先解");
        Is(a.Gaps.Any(g => g.Ask.Contains("Hum3.wzl")), "少了 wzx 的跟卖家要");
        Is(a.Message().Contains("这几个 PAK 的密码：怪物.pak（"), "我们自己写的话没被遮坏", a.Message());
        Is(!Report.Html(a).Replace("解压密码" + Secrets.Mask, "").Contains(Secrets.Mask), "报告里没有多遮的地方");
        Is(a.Secrets.Hide($"解压密码{Fakes.Secret3}.txt") == "解压密码" + Secrets.Mask + ".txt", "文件名里的密码遮掉", a.Secrets.Hide($"解压密码{Fakes.Secret3}.txt"));
    }

    Section("认引擎");
    {
        EngineGuess Guess(params string[] files) => new(Inventory.FromListing(string.Join('\n', files)));
        foreach (var (want, files) in new (string, string[])[]
        {
            (EngineGuess.OldGom, [@"配置器\UI_0\UI.db", @"配置器\UI_0\StateUI.db", @"配置器\GameOfMir登录器生成器.exe"]),
            (EngineGuess.NewGom, [@"配置器\登录器参数\abc\我的登录器\游戏界面UI\Mir.db"]),
            (EngineGuess.Gee, [@"MirServer\GEEM2.DB", @"登录器\MakeGameLogin.exe"]),
            (EngineGuess.Lf, [@"MirServer\ApexM2.DB", @"登录器\MakeGameLogin.exe", @"登录器\UI\mir.ui"]),
            (EngineGuess.Pc996, [@"Mir200\Envir\Data\cfg_item.xls", @"dev\GUILayout\bag.lua"]),
            (EngineGuess.Et, [@"ET引擎工具和说明书\说明.txt", @"ET登录器配置器.exe"]),
            (EngineGuess.Lf, [@"翎风引擎包\M2Server.exe", @"登录器\GUI_Config.ini"]),
        }) Same(Guess(files).Name, want, "认 " + want);
        Is(Guess(@"登录器\MakeGameLogin.exe", @"登录器\GUI_Config.ini") is { Sure: Sureness.Family, Name: "GEE 系" }, "只有配置器时，只说是 GEE 这一系");
        Is(Guess(@"配置器\GameOfMir登录器生成器.exe") is { Sure: Sureness.Family, Name: "GOM" }, "只知道是 GOM，不硬分新老");
        Is(Guess(@"Mir200\M2Server.exe", @"Mir200\Envir\MapInfo.txt") is { Sure: Sureness.Unknown, Name: "" }, "没有痕迹就说认不准");
        Is(Guess(@"PLANET\reset.exe", @"Data\budget.ini", @"gee-whizz.txt").Clues.Count == 0, "碰巧带这几个字母的不算");
        Is(Guess(@"a\GEEM2.DB", @"b\UI_0\UI.db") is { Sure: Sureness.Unknown }, "两家的痕迹一样重时不硬选");
    }

    Section("卖家清单");
    {
        string tree = "卷 新加卷 的文件夹 PATH 列表\n卷序列号为 1234-5678\nD:.\n├─Mir200\n│  ├─Envir\n│  │  │  MapInfo.txt\n│  │  │  MonGen.txt\n│  │  │  Merchant.txt\n│  │  │\n│  │  ├─Market_Def\n│  │  │      QFunction-0.txt\n│  │  │      药店-3.txt\n│  │  │\n│  │  └─MonItems\n│  │          鹿.txt\n│  └─Map\n│          0.map\n└─登录器\n        pak.txt\n        mir.ui\n";
        var t = Inventory.FromListing(tree);
        Is(t.Files.Any(f => f.Path.EndsWith("Mir200/Envir/Market_Def/药店-3.txt")) && t.Files.Any(f => f.Path.EndsWith("Mir200/Envir/MapInfo.txt")) && t.Files.Any(f => f.Path.EndsWith("登录器/mir.ui")) && t.Files.Any(f => f.Path.EndsWith("Mir200/Map/0.map")), "tree /f", string.Join("；", t.Files.Select(f => f.Path)));
        Same(t.Files.Count(f => f.Ext.Length > 0), 9, "tree /f 一个不多一个不少");
        string dir = " 驱动器 D 中的卷是 新加卷\n 卷的序列号是 1234-5678\n\n D:\\版本\\Mir200\\Envir 的目录\n\n2026/12/01  10:20    <DIR>          .\n2026/12/01  10:20    <DIR>          Market_Def\n2026/12/01  10:20             1,234 MapInfo.txt\n               1 个文件          1,234 字节\n\n D:\\版本\\Mir200\\Envir\\Market_Def 的目录\n\n2026/12/01  10:20            20,480 QFunction-0.txt\n";
        var d = Inventory.FromListing(dir);
        Is(d.Files.Count == 2 && d.Files.Any(f => f.Path == "D:/版本/Mir200/Envir/MapInfo.txt" && f.Size == 1234) && d.Files.Any(f => f.Path.EndsWith("Market_Def/QFunction-0.txt")), "dir /s", string.Join("；", d.Files));
        var b = Inventory.FromListing("D:\\版本\\补丁\\Data\\NewopUI.pak\r\nD:\\版本\\补丁\\Data\r\nD:\\版本\\补丁\\Data\\ui_n.pak  12.5 MB\r\n· Prguse.pak\t3 KB\r\n");
        Is(b.Files.Count == 3 && b.Files.Any(f => f.Path.EndsWith("ui_n.pak") && f.Size == 13107200) && b.Files.Any(f => f.Path == "Prguse.pak" && f.Size == 3072), "dir /s /b 和网盘复制的", string.Join("；", b.Files));
        string zip = Path.Combine(work, "没解开.zip");
        using (var z = new ZipArchive(File.Create(zip), ZipArchiveMode.Create, false, GomImportCheck.Tests.Samples.Gbk)) foreach (string n in new[] { "版本/Mir200/Envir/MapInfo.txt", "版本/补丁/界面.pak", "版本/空的/" }) z.CreateEntry(n);
        Is(Inventory.FromZip(zip).Files.Any(f => f.Path == "版本/补丁/界面.pak"), "zip 不解开也能看名字，中文不乱");

        var a = Arrival.FromListing(tree);
        string html = PrepaySheet.Html(a), blank = PrepaySheet.Html(null);
        Same(System.Text.RegularExpressions.Regex.Count(blank, "type=checkbox"), PrepaySheet.Points.Length, "空白单每样一个勾");
        Same(System.Text.RegularExpressions.Regex.Count(blank, " checked>"), 0, "空白单一个都没先勾");
        Is(System.Text.RegularExpressions.Regex.Count(html, " checked>") is > 0 and < 12, "清单里有的先勾上");
        Is(!html.Contains("@@") && !blank.Contains("@@asks"), "网页里没有没换掉的占位");
        Is(a.Message().Contains("数据库"), "清单里没有数据库，要问");
        foreach (string bad in new[] { "", "   \n  \n" }) Is(Throws(() => Arrival.FromListing(bad)), "空清单说清楚，不出空报告");
    }

    Section("密码文件的各种写法");
    {
        (Launcher, string) Read(string text, string name = "pak.txt")
        {
            string folder = Path.Combine(work, "写法" + Guid.NewGuid().ToString("N")[..6]);
            foreach (string pak in new[] { "甲", "乙 二", "ui_c" }) Fakes.Put(folder, $"Data/{pak}.pak", Fakes.Noise(64, 1));
            Fakes.Put(folder, name, text);
            var all = Inventory.FromFolder(folder);
            var secrets = new Secrets();
            var launcher = new Launcher(all, new Patches(all, "", new HashSet<string>()), secrets);
            return (launcher, string.Join("", launcher.Paks.OrderBy(p => p.Name, StringComparer.Ordinal).Select(p => p.Name[0] + (p.State == Secret.Has ? "有" : "无"))));
        }
        foreach (var (what, text, want) in new[]
        {
            ("竖线", "Data\\甲.pak|abcd1\nData\\乙 二.pak|abcd2\nData\\ui_c.pak|abcd3", "u有乙有甲有"),
            ("逗号和空格", "甲.pak,abcd1\n乙 二.pak   abcd2\nui_c.pak\tabcd3", "u有乙有甲有"),
            ("等号", "甲.pak=abcd1\nui_c.pak = abcd3", "u有乙无甲有"),
            ("带编号", "1=Data\\甲.pak|abcd1\n2=Data\\乙 二.pak\n3=Data\\ui_c.pak|", "u无乙无甲有"),
            ("密码写前面", "abcd1|Data\\甲.pak\n", "u无乙无甲有"),
            ("分段写", "[甲.pak]\nPassword=abcd1\n[ui_c.pak]\nPassword=\n", "u无乙无甲有"),
            ("空的", "", "u无乙无甲无"),
            ("只有说明", "把补丁放到客户端\n", "u无乙无甲无"),
        }) Same(Read(text).Item2, want, what);
        Same(Read("D:\\客户端\\Data\\*.pak|abcd9").Item2, "u有乙有甲有", "一个密码管全部");
        Is(Read("甲.pak 是界面补丁，必须装\n乙 二.pak=abcd5", "登录器/说明.txt").Item2 == "u无乙有甲无", "别的文件里，像密码表的才算，说明文字不算");
        Is(Read("").Item1.SecretFiles.Single().Result.Contains("空的"), "空的 pak.txt 说清楚");
        Is(!Read("甲.pak|abcd1", "补丁密码.txt").Item1.HasPakTxt && Read("甲.pak|abcd1", "补丁密码.txt").Item2.Contains("甲有"), "不叫 pak.txt 的密码文件也认");
    }

    Section("地图格式");
    {
        string folder = Path.Combine(work, "地图");
        Fakes.Put(folder, "Mir200/Envir/MapInfo.txt", "[A 一 0]\n[B 二 0]\n[C 三 0]\n[D 四 0]\n[E|A 副本 0]\n[F 没有 0]\n");
        Fakes.Put(folder, "Mir200/Envir/MonGen.txt", "A 1 1 怪 1 1 1\n");
        Fakes.Put(folder, "Mir200/Envir/Merchant.txt", "");
        Fakes.Put(folder, "Mir200/Map/a.map", Fakes.Map(30, 30));
        Fakes.Put(folder, "Mir200/Map/B.map", Fakes.Map(30, 30, 38, 104));
        Fakes.Put(folder, "Mir200/Map/C.map", Fakes.Map(300, 300)[..200]);
        Fakes.Put(folder, "Mir200/Map/D.map", []);
        var s = Arrival.FromFolder(folder).Server;
        Is(s.AbsentMaps.SequenceEqual(["F"]), "少的地图，大小写不同不算少，副本看原图", string.Join("、", s.AbsentMaps));
        Same(s.OddMaps.Count, 3, "高清、半截、空文件都报");
        Is(s.OddMaps[0].Contains("高清"), "认出 ET 高清地图");
        Is(s.Lines.Any(l => l.What.Contains("Merchant") && l.State == State.Bad && l.Text.Contains("空的")), "空文件不算有");
    }

    Section("只要界面");
    {
        string folder = Path.Combine(work, "只有界面");
        Fakes.Complete(folder);
        Directory.Delete(Path.Combine(folder, "服务端"), true);
        Fakes.Put(folder, "原包.rar", Fakes.Noise(2 * 1024 * 1024, 1));
        Is(Arrival.FromFolder(folder, true).Gaps.Any(g => g.What.Contains("原包.rar")), "没解开的提醒");
        Directory.CreateDirectory(Path.Combine(folder, "原包"));
        Is(!Arrival.FromFolder(folder, true).Gaps.Any(g => g.What.Contains("原包.rar")), "已经解到旁边的不再提醒");
        Same(Arrival.FromFolder(folder, true).Conclusion().Good, true, "只买界面，没有服务端也算齐");
        Is(Arrival.FromFolder(folder).Must.Any(g => g.What.Contains("没有服务端")), "买整套的，没有服务端要说");
    }

    Section("怪东西");
    {
        string folder = Path.Combine(work, "怪");
        Fakes.Complete(folder);
        Fakes.Put(folder, "补丁/Data/ui<img src=x onerror=alert(1)>&.pak".Replace("<", OperatingSystem.IsWindows() ? "(" : "<").Replace(">", OperatingSystem.IsWindows() ? ")" : ">"), Fakes.Noise(10, 1));
        string html = Report.Html(Arrival.FromFolder(folder));
        Is(!html.Contains("<img src=x"), "文件名里的尖括号不会变成网页代码");
        Is(Throws(() => Report.Write(arrivals["齐全的"], Path.Combine(work, "齐全的", "里面"))), "结果不许写进版本文件夹");
        Is(Throws(() => Arrival.FromFolder(Path.Combine(work, "没有这个"))), "找不到文件夹说清楚");
        string empty = Path.Combine(work, "空");
        Directory.CreateDirectory(empty);
        Is(Throws(() => Arrival.FromFolder(empty)), "空文件夹说清楚");
        // 上次的结果放在版本旁边，再扫外面一层时不能算进去
        string outer = Path.Combine(work, "外层");
        Fakes.Complete(Path.Combine(outer, "版本"));
        Report.Write(Arrival.FromFolder(Path.Combine(outer, "版本")), Path.Combine(outer, "版本_到货清点_1"));
        Is(Inventory.FromFolder(outer).Files.All(f => !f.Path.Contains("到货清点_1")), "自己写的结果不算版本的东西");

        // 每个文件随机弄坏一段，什么时候都不许崩
        var random = new Random(20270101);
        for (int round = 0; round < 12; round++)
        {
            string broken = Path.Combine(work, "坏" + round);
            fakes[round % 4].Make(broken);
            foreach (string file in Directory.EnumerateFiles(broken, "*", SearchOption.AllDirectories).ToList())
            {
                byte[] data = File.ReadAllBytes(file);
                int how = random.Next(4);
                if (how == 0) data = data[..random.Next(data.Length + 1)];
                else if (how == 1) for (int i = 0; i < data.Length / 20 + 1 && data.Length > 0; i++) data[random.Next(data.Length)] = (byte)random.Next(256);
                else if (how == 2) data = [];
                File.WriteAllBytes(file, data);
            }
            try { Report.Write(Arrival.FromFolder(broken), broken + "_结果"); passed++; }
            catch (Exception error) when (error is not UserException) { Is(false, $"弄坏的第 {round} 份崩了", error.ToString()); }
            catch (UserException) { passed++; }
        }
    }
}
finally { Directory.Delete(work, true); }
Console.WriteLine($"\n过 {passed}，没过 {failed}");
return failed == 0 ? 0 : 1;

static bool Throws(Action action) { try { action(); return false; } catch (UserException) { return true; } }
