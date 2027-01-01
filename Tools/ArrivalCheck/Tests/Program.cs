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
        Is(a.Server.Lines.Any(l => l.What == "备份的 Envir" && l.Text.Contains("备份")), "提醒还有一个备份的 Envir");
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
        Is(Guess(@"ET引擎\ET登录器配置器.exe", @"GOM素材\a.pak") is { Name: EngineGuess.Et }, "ET 的包里有个 GOM素材 文件夹，还是 ET");
        Is(Guess(@"ET引擎\ET登录器配置器.exe", @"GOM引擎\a.exe") is { Sure: Sureness.Unknown } both && both.Title.Contains("ET") && both.Title.Contains("GOM"), "ET 和 GOM 一样重，说认不准");
        Is(Guess(@"GOM转凌风教程\a.txt").Sure == Sureness.Unknown, "只有一个教程文件夹，不下结论");
        {
            string named = Path.Combine(work, "【ET引擎】某版本");
            Fakes.Put(named, "a.txt", "1");
            Same(Arrival.FromFolder(named).Engine.Name, EngineGuess.Et, "引擎名只写在最外层也认");
        }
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
        foreach (var (what, list, path, bytes) in new[]
        {
            ("网盘，名字 日期 大小", "文件名\t修改时间\t大小\nNewopUI.pak\t2026-12-01 10:20\t12.5MB\nui_n.pak\t2026-12-01 10:21\t3MB", "NewopUI.pak", 13107200L),
            ("网盘，名字 大小 日期", "NewopUI.pak\t12.5MB\t2026-12-01 10:20", "NewopUI.pak", 13107200L),
            ("大小用一个空格", "NewopUI.pak 12.5MB", "NewopUI.pak", 13107200L),
            ("大小在括号里", "NewopUI.pak（12.5MB）", "NewopUI.pak", 13107200L),
            ("日期粘在后面", "NewopUI.pak  2026/12/1 10:20  12.5 MB", "NewopUI.pak", 13107200L),
            ("7z l", "   Date      Time    Attr         Size   Compressed  Name\n------------------- ----- ------------ ------------  ------------------------\n2026-12-01 10:20:30 D....            0            0  Mir200\\Envir\n2026-12-01 10:20:30 ....A         1234          567  Mir200\\Envir\\Map Info.txt", "Mir200/Envir/Map Info.txt", 1234L),
            ("unrar l", "    ..A....         1234  2026-12-01 10:20  Mir200\\Envir\\MapInfo.txt", "Mir200/Envir/MapInfo.txt", 1234L),
            ("dir 带上午", " D:\\版\\Envir 的目录\n\n2026/12/01 周二 上午 10:20             1,234 MapInfo.txt", "D:/版/Envir/MapInfo.txt", 1234L),
            ("PowerShell", "    目录: D:\\版\\Envir\n\nMode                 LastWriteTime         Length Name\n----                 -------------         ------ ----\nd-----         2026/12/1     10:20                Market_Def\n-a----         2026/12/1     10:20           1234 MapInfo.txt", "D:/版/Envir/MapInfo.txt", 1234L),
            ("tree /a", "D:.\n+---补丁 v1.76\n|   +---Data\n|   |       ui_n.pak\n\\---Mir200\n    \\---Map\n            0.map", "补丁 v1.76/Data/ui_n.pak", -1L),
            ("Linux tree", ".\n├── 补丁 v1.76\n│   └── Data\n│       └── ui_n.pak\n└── a.txt", "补丁 v1.76/Data/ui_n.pak", -1L),
        })
        {
            var got = Inventory.FromListing(list);
            Is(got.Files.Any(f => f.Path.EndsWith(path) && f.Size == bytes) && !got.Files.Any(f => f.Path.Contains("10:20") || f.Path.Contains("Mode")), what, string.Join("；", got.Files.Select(f => $"{f.Path}={f.Size}")));
        }
        Is(Inventory.FromListing("a.pak\n1,717 个文件\n共 20 项").Files.Count == 1, "合计那行不算文件");
        string Ticked(string list) => string.Join("、", PrepaySheet.Points.Where(p => p.Found(Arrival.FromListing(list)).Length > 0).Select(p => p.What));
        Is(!Ticked("a.pak 1KB\nb.pak 1KB\nc.pak 1KB\nd.pak 1KB\ne.pak 1KB").Contains("完整补丁"), "五个 1KB 的图库不算完整补丁");
        Is(!Ticked(@"盛大客户端\Map\0.map").Contains("地图"), "客户端的 Map 不算服务端的地图");
        Is(!Ticked("Mir200\\Envir\\MapInfo.txt\nMir200\\GameLog.mdb").Contains("数据库"), "日志库不算数据库");
        Is(Ticked("Mud2\\DB\\StdItems.DB\nMud2\\DB\\Monster.DB\nMud2\\DB\\Magic.DB").Contains("数据库"), "只贴了数据库也勾得上");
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
            var launcher = new Launcher(all, new Patches(all, "", new HashSet<string>(), secrets), secrets);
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
            ("密码写前面，空格隔开", "Zq71kk 甲.pak\nZq72kk----ui_c.pak\nZq73kk D:\\客户端\\Data\\乙 二.pak", "u有乙有甲有"),
            ("注释掉的不算", ";甲.pak|示例密码\n//ui_c.pak|abcd1\n#乙 二.pak|abcd2", "u无乙无甲无"),
            ("写着没有的不算有", "甲.pak|未知\nui_c.pak|???\n乙 二.pak //衣服补丁", "u无乙无甲无"),
            ("分两行写", "File1=Data\\甲.pak\nPass1=abcd1\nFile2=Data\\ui_c.pak\nPass2=\n", "u无乙无甲有"),
            ("先列名字再列密码", "File1=Data\\甲.pak\nFile2=Data\\ui_c.pak\nPass1=\nPass2=abcd2\n", "u有乙无甲无"),
            ("一行名字一行密码", "甲.pak\nabcd1\nui_c.pak\nabcd2\n", "u有乙无甲有"),
            ("后面还有别的列", "甲.pak|Zq71kk|1\nui_c.pak 密码：Zq72kk //界面", "u有乙无甲有"),
            ("只有说明", "把补丁放到客户端\n", "u无乙无甲无"),
        }) Same(Read(text).Item2, want, what);
        Same(Read("D:\\客户端\\技能\\*.pak|abcd9").Item2, "u无乙无甲无", "别的文件夹的总密码不算这里的");
        Is(Read("甲.pak|没有密码").Item1.Paks.Single(p => p.Name == "甲.pak").State == Secret.NoneNeeded, "写明没设密码");
        var unclear = Read("Zq71kk 不在包里.pak\nData\\另一个.pak|Zq72kk").Item1;
        Is(unclear.ListedButAbsent.SequenceEqual(["另一个.pak"]) && unclear.Unclear == 1, "分不清名字和密码的只报个数", string.Join("、", unclear.ListedButAbsent));
        Same(Read("D:\\客户端\\Data\\*.pak|abcd9").Item2, "u有乙有甲有", "一个密码管全部");
        Is(Read("甲.pak 是界面补丁，必须装\n乙 二.pak=abcd5", "登录器/说明.txt").Item2 == "u无乙有甲无", "别的文件里，像密码表的才算，说明文字不算");
        Is(Read("").Item1.SecretFiles.Single().Result.Contains("空的"), "空的 pak.txt 说清楚");
        Is(!Read("甲.pak|abcd1", "补丁密码.txt").Item1.HasPakTxt && Read("甲.pak|abcd1", "补丁密码.txt").Item2.Contains("甲有"), "不叫 pak.txt 的密码文件也认");
    }

    Section("遮密码");
    {
        var secrets = new Secrets();
        foreach (var (name, want) in new[]
        {
            ("解压密码Kx93pp.txt", "解压密码＊＊＊.txt"), ("提取码 a7k2", "提取码 ＊＊＊"), ("GEE引擎 解压密码Kx93pp", "GEE引擎 解压密码＊＊＊"), ("Kx93pp是解压密码.txt", "＊＊＊是解压密码.txt"), ("pass-abc123", "pass-＊＊＊"),
            ("ui密码Kx93pp.wzl", "ui密码＊＊＊.wzl"), ("密码.txt", "密码.txt"), ("免密码界面", "免密码界面"), ("密码文件.txt", "密码文件.txt"), ("补丁密码表", "补丁密码表"), ("Passion.pak", "Passion.pak"), ("compass.ini", "compass.ini"),
        }) Same(secrets.Hide(name), want, "遮 " + name);
        secrets.Saw("Zq71kk|1"); secrets.Saw("1520");
        Same(secrets.Cover("补丁Zq71kk 有 1520 张"), "补丁＊＊＊ 有 1520 张", "纯数字的不遮掉我们自己的数");
        // 各种写法都造一份，结果里一处都不能漏
        string[] shapes = ["{p}|{s}", "{s} {p}", "{s}----{p}", "{s}:{p}", "D:\\某\\{p}|{s}", "{p}|{s}|1", "{p} 密码{s}", "1={p}|{s}", "{p}|{s} //备注", "[{p}]\nPassword={s}", "{p}\n{s}", "{s},没有这个.pak", "{s} 没有这个.pak", "{s}|Data\\没有这个.pak", "密码{s}={p}",
            // 紧贴在名字前面，中间没隔开
            "{s}丢了4.pak", "{s}丢了.pak|界面补丁", "{s}lost4.pak", "{s}lost.pak|a1b2c3", "{s}{p}", "{s}{p}|", "{s}{p}|a1b2c3", "{s}丢了4.pak|a1b2c3", "File1={s}丢了.pak", "D:\\某\\{s}丢了4.pak", "D:\\某\\{s}丢了4.pak|a1b2c3"];
        for (int i = 0; i < shapes.Length; i++)
        {
            string folder = Path.Combine(work, "漏不漏" + i), secret = "Kq9xW" + i + "vT";
            Fakes.Put(folder, "补丁/Data/ui_x.pak", Fakes.Noise(50, 1));
            Fakes.Put(folder, $"{(i < 15 ? secret : "外层")}/登录器配置器/pak.txt", shapes[i].Replace("{p}", "ui_x.pak").Replace("{s}", secret));
            var a = Arrival.FromFolder(folder);
            string output = folder + "_结果";
            Report.Write(a, output);
            PrepaySheet.Write(a, Path.Combine(output, "对照.html"));
            Is(!Directory.EnumerateFiles(output, "*", SearchOption.AllDirectories).Any(f => File.ReadAllText(f).Contains(secret, StringComparison.OrdinalIgnoreCase)) && !a.Message().Contains(secret), "写法 " + shapes[i].Replace("\n", "⏎") + " 不漏密码");
        }
    }

    Section("没齐就不许说齐");
    {
        Arrival Broken(string name, Action<string> change, bool only = false) { string folder = Path.Combine(work, "差_" + name); Fakes.Complete(folder); change(folder); return Arrival.FromFolder(folder, only); }
        void Empty(string folder, string pattern) { foreach (string f in Directory.EnumerateFiles(folder, pattern, SearchOption.AllDirectories)) File.WriteAllBytes(f, []); }
        string Envir(string f) => Path.Combine(f, "服务端", "Mir200", "Envir");
        foreach (var (name, change) in new (string, Action<string>)[]
        {
            ("界面设置全空", f => Empty(Path.Combine(f, "登录器配置器", "登录器参数"), "*")),
            ("地图全空", f => Empty(Path.Combine(f, "服务端"), "*.map")),
            ("地图全是高清", f => { foreach (string m in Directory.EnumerateFiles(Path.Combine(f, "服务端"), "*.map", SearchOption.AllDirectories)) File.WriteAllBytes(m, Fakes.Map(20, 20, 38, 104)); }),
            ("四张图少两张", f => { File.Delete(Path.Combine(f, "服务端", "Mir200", "Map", "0.map")); File.Delete(Path.Combine(f, "服务端", "Mir200", "Map", "3.map")); }),
            ("只有说明没有数据库", f => { Directory.Delete(Path.Combine(f, "服务端", "Mud2"), true); foreach (string x in new[] { "物品说明.xlsx", "怪物爆率表.xls", "技能介绍.xls" }) Fakes.Put(f, x, Fakes.Noise(500, 1)); }),
            ("脚本全空", f => Empty(Path.Combine(Envir(f), "Market_Def"), "*")),
            ("爆率全空", f => Empty(Path.Combine(Envir(f), "MonItems"), "*")),
            ("地图表刷怪表加密", f => { File.WriteAllBytes(Path.Combine(Envir(f), "MapInfo.txt"), Fakes.Noise(2000, 1)); File.WriteAllBytes(Path.Combine(Envir(f), "MonGen.txt"), Fakes.Noise(2000, 2)); }),
            ("数据库是空文件", f => Empty(Path.Combine(f, "服务端", "Mud2"), "*")),
            ("密码全是未知", f => Fakes.Put(f, "登录器配置器/pak.txt", "ui_n.pak|未知\nPrguse.pak|未知\n")),
            ("只有盛大原版客户端", f =>
            {
                Directory.Delete(Path.Combine(f, "补丁"), true);
                foreach (string n in new[] { "Tiles", "Objects", "Hum", "Weapon", "Mon1", "Prguse" }.Concat(Enumerable.Range(2, 30).Select(i => "Mon" + i))) { Fakes.Put(f, $"盛大客户端/Data/{n}.wzl", Fakes.Noise(50, 1)); Fakes.Put(f, $"盛大客户端/Data/{n}.wzx", Fakes.Index(1)); }
            }),
        })
        {
            var a = Broken(name, change);
            Is(!a.Conclusion().Good, name + "：不算齐");
            Is(a.Message().Length > 40, name + "：知道跟卖家要什么");
        }
        var partly = Broken("两个怪物图没密码", f => Fakes.Put(f, "登录器配置器/pak.txt", "ui_n.pak|a1b2c3\nPrguse.pak|a1b2c3\nHum90.pak|a1b2c3\nItems1.pak|a1b2c3\n"));
        Is(partly.Conclusion() is { Good: true } c && c.Text.Contains("1 个不是界面用的 PAK 没密码") && !c.Text.Contains("密码都在"), "少个把不要紧的密码，话不自相矛盾", partly.Conclusion().Text);
        var outside = Broken("地图只在补丁里", f => Directory.Move(Path.Combine(f, "服务端", "Mir200", "Map"), Path.Combine(f, "补丁", "Map2")));
        Is(outside.Server.Lines.Any(l => l.What == "地图在哪"), "地图不在服务端里，说清在哪");

        var copied = Broken("备份更浅", f =>
        {
            foreach (string file in Directory.EnumerateFiles(Envir(f), "*", SearchOption.AllDirectories)) Fakes.Put(f, "旧备份/Envir/" + Path.GetRelativePath(Envir(f), file), File.ReadAllBytes(file));
            Fakes.Put(f, "服务端/Mir200/Envir/Market_Def/QFunction-0.txt", Fakes.Noise(2000, 3));
        });
        Is(copied.Server.Envir == "服务端/Mir200/Envir" && !copied.Conclusion().Good, "看的是正式的，不是更浅的备份", copied.Server.Envir);
        var two = Broken("两个服务端", f => GomImportCheck.Tests.Samples.Create(Path.Combine(f, "二区")));
        Is(two.Server.Lines.Any(l => l.What == "别的服务端" && l.Text.Contains("二区")), "两个真服务端，说清还有一个没看");

        string inner = Path.Combine(work, "差_四张图少两张", "服务端", "Mir200");
        var layer = Arrival.FromFolder(inner);
        Is(layer.Conclusion().Title == "拖错了一层" && layer.Message().Length == 0, "只拖了 Mir200，让他往外拖，不让他去问卖家", layer.Conclusion().Title);
    }

    Section("没查成、没查完，也不许说齐");
    {
        string At(string name) => Path.Combine(work, "没查成_" + name);
        Arrival Made(string name, Action<string> change, bool only = false) { Fakes.Complete(At(name)); change(At(name)); return Arrival.FromFolder(At(name), only); }
        string All(Arrival a) => string.Join("；", a.Gaps.Select(g => g.What));
        void Npcs(string f, int npcs, int scripts)
        {
            Fakes.Put(f, "服务端/Mir200/Envir/Merchant.txt", string.Concat(Enumerable.Range(1, npcs).Select(i => $"商人{i:000}\t0\t{10 + i % 20}\t10\t商人{i}\t0\t12\t0\n")));
            for (int i = 1; i <= scripts; i++) Fakes.Put(f, $"服务端/Mir200/Envir/Market_Def/商人{i:000}-0.txt", "[@main]\n你好\\\n<关闭/@exit>\n");
        }

        var few = Made("脚本少", f => Npcs(f, 200, 5));
        Is(!few.Conclusion().Good && few.Must.Any(g => g.What.Contains("195 个没有脚本")), "200 个 NPC 只有 5 个脚本，不算齐", All(few));
        Is(few.Message().Contains("商人006-0.txt"), "跟卖家点名要缺的脚本", few.Message());
        Is(!Report.Html(few).Contains("不用找卖家"), "少了一大半，不许写不用找卖家");
        var nearly = Made("脚本少三个", f => Npcs(f, 200, 197));
        Is(nearly.Conclusion().Good && nearly.Gaps.Any(g => !g.Must && g.What.Contains("3 个没有脚本")), "只少三个，写出来，不拦着", All(nearly));

        // C 盘满了、临时文件夹写不进去：检查脚本那一步起不来
        string locked = At("脚本没检查成");
        Fakes.Complete(locked);
        for (int i = 0; i < 30; i++) Fakes.Put(locked, $"服务端/Mir200/Envir/Market_Def/加密{i}-0.txt", Fakes.Noise(2000, i));
        string[] temps = ["TMPDIR", "TMP", "TEMP"];
        var old = temps.Select(Environment.GetEnvironmentVariable).ToArray();
        string blocker = Path.Combine(work, "不是文件夹");
        File.WriteAllText(blocker, "");
        Arrival stopped;
        try { foreach (string t in temps) Environment.SetEnvironmentVariable(t, Path.Combine(blocker, "里面")); stopped = Arrival.FromFolder(locked); }
        finally { for (int i = 0; i < temps.Length; i++) Environment.SetEnvironmentVariable(temps[i], old[i]); }
        Is(stopped.Server.Scan == null && stopped.Conclusion() is { Good: false } s && s.Title.Contains("脚本没检查成"), "脚本检查中途停了，结论说没检查成", stopped.Conclusion().Title);
        Is(stopped.Message().Length == 0 && stopped.Gaps.Any(g => g.Unseen && g.What.Contains("临时文件夹")), "写明为什么，先不去问卖家", All(stopped));
        Is(!stopped.Server.Lines.Any(l => l.What.Contains("QFunction") && l.State == State.Good), "没查成的脚本不打“齐”");
        Is(Arrival.FromFolder(locked) is var again && again.Server.Encrypted.Count == 30 && !again.Conclusion().Good, "弄好再扫，30 个加密的都报");

        // 一个一个锁住，哪一个打不开都不能说齐
        foreach (string one in new[] { "服务端/Mir200/Envir/Market_Def/QFunction-0.txt", "服务端/Mir200/Envir/MapInfo.txt", "服务端/Mir200/Envir/MonItems/*", "服务端/Mir200/Envir/Market_Def/*", "服务端/Mud2/*", "服务端/Mir200/Map/0.map", "登录器配置器/pak.txt", "登录器配置器/登录器参数/*", "补丁/Data/Weapon5.wzx" })
        {
            string f = At("锁住" + one.GetHashCode());
            Fakes.Complete(f);
            string path = one.EndsWith("/*") ? Directory.EnumerateFiles(Path.Combine(f, one[..^2]), "*", SearchOption.AllDirectories).Order().First() : Path.Combine(f, one);
            Arrival a;
            using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) a = Arrival.FromFolder(f);
            Is(!a.Conclusion().Good && a.Conclusion().Title.Contains("打不开") && a.All.Closed.Count == 1 && All(a).Contains(Path.GetFileName(path)), $"{one} 打不开，结论说打不开，写出是哪个", a.Conclusion().Title + "　" + string.Join("、", a.All.Closed));
            Is(a.Message().Length == 0, one + " 打不开，先不去问卖家");
        }
        if (!OperatingSystem.IsWindows())
        {
            string f = At("补丁进不去"), shut = Path.Combine(f, "补丁", "Resources", "Data"), secret = Path.Combine(f, "解压密码Kx93pp");
            Fakes.Complete(f);
            Directory.CreateDirectory(secret);
            foreach (string folder in new[] { shut, secret }) File.SetUnixFileMode(folder, UnixFileMode.None);
            bool works = Throws2(() => Directory.GetFiles(shut));
            var a = Arrival.FromFolder(f);
            if (works)
            {
                Is(!a.Conclusion().Good && a.Conclusion().Title.Contains("打不开") && All(a).Contains(@"补丁\Resources\Data") && All(a).Contains("有 2 个文件或文件夹打不开"), "补丁文件夹进不去，不算齐", All(a));
                Is(!Report.Html(a).Contains("Kx93pp") && !Report.Html(a).Contains(work), "打不开的文件夹名里有密码也遮，不带电脑上的全路径");
            }
            else Console.WriteLine("  （用管理员跑的，文件夹锁不住，这一条没试。换普通用户再跑一遍）");
            foreach (string folder in new[] { shut, secret }) File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            var link = Made("有链接", f => Directory.CreateSymbolicLink(Path.Combine(f, "补丁", "指到别处"), work));
            Is(!link.Conclusion().Good && link.Gaps.Any(g => g.Unseen && g.What.Contains("指到别处")), "链接没跟过去看，说出来", All(link));
        }

        foreach (var (name, change, want) in new (string, Action<string>, string)[]
        {
            ("没下完", f => Fakes.Put(f, "补丁/Data/Mon88.pak.downloading", Fakes.Noise(100, 1)), "没下完"),
            ("分卷少一卷", f => { Directory.CreateDirectory(Path.Combine(f, "原包")); foreach (int n in new[] { 1, 3 }) Fakes.Put(f, $"原包.part{n}.rar", Fakes.Noise(100, n)); }, "原包.part2.rar"),
            ("分卷少一卷7z", f => { Directory.CreateDirectory(Path.Combine(f, "原包")); foreach (int n in new[] { 1, 2, 4 }) Fakes.Put(f, $"原包.7z.00{n}", Fakes.Noise(100, n)); }, "原包.7z.003"),
            ("还有大包没解", f => Fakes.Put(f, "更多补丁.rar", Fakes.Noise(2 * 1024 * 1024, 1)), "更多补丁.rar"),
            ("爆率少一大半", f => Fakes.Put(f, "服务端/Mir200/Envir/MonGen.txt", string.Concat(Enumerable.Range(1, 40).Select(i => $"0 10 10 怪物甲乙{(char)('A' + i % 26)}{(char)('a' + i / 26)} 5 3 10\n"))), "没有爆率"),
            ("数据库拿错了", f => Fakes.Put(f, "服务端/Mir200/Envir/MonGen.txt", string.Concat(Enumerable.Range(1, 40).Select(i => $"0 10 10 怪物甲乙{(char)('A' + i % 26)}{(char)('a' + i / 26)} 5 3 10\n"))), "数据库里没有"),
            ("爆率的物品对不上", f => Fakes.Put(f, "服务端/Mir200/Envir/MonItems/鹿.txt", string.Concat(Enumerable.Range(1, 30).Select(i => $"1/{i} 没有的东西{i}\n"))), "种物品"),
            ("补丁少一大半", f => Fakes.Put(f, "登录器配置器/pak.txt", string.Concat(Enumerable.Range(1, 30).Select(i => $"Data\\特效{i}.pak|a1b2c3\n")) + "ui_n.pak|a1b2c3\nPrguse.pak|a1b2c3\nHum90.pak|a1b2c3\nMon77.pak|a1b2c3\nItems1.pak|a1b2c3\n"), "特效1.pak"),
            ("数据库是 Excel", f => { Directory.Delete(Path.Combine(f, "服务端", "Mud2"), true); foreach (string x in new[] { "cfg_item", "cfg_monster", "cfg_magic" }) Fakes.Put(f, $"服务端/Mir200/Envir/Data/{x}.xls", Fakes.Noise(500, 1)); }, "没看里面"),
        })
        {
            var a = Made(name, change);
            Is(!a.Conclusion().Good && All(a).Contains(want), name + "：不算齐，写明是哪样", a.Conclusion().Title + "　" + All(a));
            Is(!Report.Html(a).Contains("齐了，可以动手"), name + "：网页上也没有齐了");
        }
        // 物品名里带括号、后面带“|@页面”的，数据库里明明有，不许冤枉卖家
        foreach (var (name, item, drop) in new (string, Func<int, string>, Func<int, string>)[]
        {
            ("半角括号", i => $"金创药{i}(小量)", i => $"金创药{i}(小量)"),
            ("全角括号", i => $"金创药{i}（绑定）", i => $"金创药{i}（绑定） 2"),
            ("带页面", i => $"屠龙{i}", i => $"屠龙{i}|@爆出{i}"),
            ("括号加页面", i => $"屠龙{i}(大)", i => $"屠龙{i}(大)|@爆出{i} ; 备注"),
            ("括号是备注", i => $"裁决{i}", i => $"裁决{i}(极品)"),
        })
            foreach (bool there in new[] { true, false })
            {
                var a = Made("物品" + name + there, f =>
                {
                    Directory.Delete(Path.Combine(f, "服务端", "Mir200", "Envir", "MonItems"), true);
                    Fakes.Put(f, "服务端/Mir200/Envir/MonItems/鹿.txt", string.Concat(Enumerable.Range(1, 40).Select(i => $"1/{i} {drop(i)}\n")));
                    File.Delete(Path.Combine(f, "服务端", "Mud2", "DB", "StdItems.DB"));
                    Fakes.Put(f, "服务端/Mud2/DB/StdItems.csv", "Idx,Name,StdMode\n" + string.Concat(Enumerable.Range(1, 40).Select(i => $"{i},{(there ? item(i) : "别的东西" + i)},5\n")));
                });
                bool blamed = a.Gaps.Any(g => g.What.Contains("种物品")) || a.Message().Contains("数据库和版本对不上");
                Is(blamed == !there, $"物品名{name}：数据库里{(there ? "有，不冤枉卖家" : "没有，照样报")}", All(a));
                if (there) Is(a.Conclusion().Good, $"物品名{name}：结论还是齐了", All(a));
            }
        string desk = Path.Combine(work, "桌面");
        Directory.CreateDirectory(Path.Combine(desk, "Mir200"));
        Is(File.Exists(PrepaySheet.Write(null, Path.Combine(desk, "付钱前对照单.html"))), "桌面上正好有个 Mir200，对照单照样出");
        Is(Made("小包没解", f => Fakes.Put(f, "工具.zip", Fakes.Noise(500, 1))) is var small && small.Conclusion().Good && All(small).Contains("工具.zip"), "小压缩包提一句，不拦着", All(small));
        Is(Throws(() => PrepaySheet.Write(null, Path.Combine(At("脚本少"), "服务端", "Mir200", "Envir", "对照.html"))) && Throws(() => PrepaySheet.Write(few, Path.Combine(At("脚本少"), "对照.html"))), "对照单也不许写进版本文件夹");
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

        // 一行特别长的设置，不许卡住
        string longLine = Path.Combine(work, "长行");
        Fakes.Put(longLine, "登录器配置器/a.ini", new string('a', 600_000) + "=1\n" + new string('b', 300_000));
        Fakes.Put(longLine, "登录器配置器/mir.ui", "Left=5\n" + new string('c', 600_000));
        Fakes.Put(longLine, "登录器配置器/pak.txt", new string('d', 300_000) + ".pak|x");
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Arrival.FromFolder(longLine);
        Is(watch.Elapsed.TotalSeconds < 5, "几十万字的长行几秒内看完", watch.Elapsed.ToString());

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

static bool Throws2(Action action) { try { action(); return false; } catch (UnauthorizedAccessException) { return true; } }
static bool Throws(Action action) { try { action(); return false; } catch (UserException) { return true; } }
