using System.Text.RegularExpressions;

namespace GomImportCheck.Tests;

/// <summary>NPC 窗口排版：位置、字色、字号、没有图时的框、有图时的大小、要导出的图、报告里点名。</summary>
internal static class DialogTests
{
    public static void Run(string work, Action<string, bool, string> check)
    {
        string root = DialogSamples.Create(Path.Combine(work, "窗口版本")), pictures = DialogSamples.Pictures(Path.Combine(work, "窗口图"));
        var bare = Scanner.Scan(root);
        var full = Scanner.Scan(root, null, pictures);
        void Has(string what, ScanResult r, string npc, string page, params string[] lines)
        {
            string text = Page(r, npc, page);
            var missing = lines.Where(l => !text.Split("\r\n").Contains(l)).ToList();
            check("窗口：" + what, missing.Count == 0, $"少了 {string.Join(" ", missing)}　实际 {text}");
        }

        check("窗口：引擎载入没有报错", bare.LoadProblems.Count + full.LoadProblems.Count == 0, string.Join("；", bare.LoadProblems.Concat(full.LoadProblems)));
        check("窗口：没有停用的页", bare.Stopped.Count == 0, string.Join("；", bare.Stopped));

        // 大对话框
        Has("没有图，先用引擎的框", bare, "回收员-3", "@main", "<Panel|width=340|height=292>", "<Img|bg=1|img=GOM\\ui_yl\\100.png>");
        Has("普通文字从 30,20 开始，每行 16", bare, "回收员-3", "@main", "<Text|x=30|y=20|text=你好，>", "<Text|x=66|y=20|color=250|text=<$USERNAME>>", "<Text|x=30|y=36|text=攻击：>");
        Has("坐标、颜色、字号、加粗", bare, "回收员-3", "@main", "<Text|x=230|y=18|color=251|size=16|bold=1|text=一键回收>", "<Text|x=140|y=100|color=#FFD700|text=只收白装和蓝装>");
        Has("没有图的按钮写上字", bare, "回收员-3", "@main", "<Button|x=60|y=250|nimg=GOM\\ui_yl\\120.png|mimg=GOM\\ui_yl\\121.png|pimg=GOM\\ui_yl\\122.png|text=回收装备|link=@回收装备>");
        Has("图片上的字另外放", full, "回收员-3", "@main", "<Button|x=260|y=250|nimg=GOM\\ui_yl\\123.png|pimg=GOM\\ui_yl\\124.png|link=@exit>", "<Text|x=288|y=258|color=255|text=关闭>");
        Has("点过去的页还是这个底图", bare, "回收员-3", "@说明", "<Panel|width=340|height=292>", "<Img|bg=1|img=GOM\\ui_yl\\100.png>", "<Text|x=78|y=68|underline=1|text=关闭|link=@exit>");
        Has("不成立时说的话也带底图", bare, "回收员-3", "@回收装备", "<Img|bg=1|img=GOM\\ui_yl\\100.png>", "TAKEGOLD 100");
        check("窗口：有图就不要框", !Page(full, "回收员-3", "@main").Contains("\n<Panel") && Page(full, "回收员-3", "@main").Contains("bg=1"), Page(full, "回收员-3", "@main"));

        // 普通对话框：往下挪 14
        Has("普通对话框里的物品图标", full, "兑奖员-3", "@main", "<Text|x=30|y=34|text=今天的奖品：>", "<Img|x=30|y=66|img=GOM\\NewopUI\\47.png>", "<Img|x=98|y=72|img=GOM\\Items1\\23.png>", "<Text|x=122|y=92|color=255|text=5>");
        Has("没有物品图先写名字", bare, "兑奖员-3", "@main", "<Text|x=30|y=78|color=251|text=样例剑>");
        Has("倒计时、进度条、动画第一张", full, "兑奖员-3", "@main", "<Countdown:90:60:130:%d 秒:251>", "<ProgressBar:<$LEVEL>:100:33:167:200:12>", "<Img|x=300|y=44|img=GOM\\ui_yl\\140.png>");
        Has("输入框和装备格子", bare, "登记员-3", "@main", "<InputText:1:66:34:80:15:0:249:255:2:10:名字要 2 到 10 个字:写名字:160>", "<InputNum:2:66:66:80:15:0:249:255:1:100:年龄写 1 到 100:写年龄:160>", "<UserItem:1:300:54>", "<UserItem:0:300:104>", "<Text|x=120|y=164|underline=1|text=提交|link=@登记>");
        check("窗口：只有文字的页不动", Page(bare, "登记员-3", "@登记").Contains("记下了。") && !Page(bare, "登记员-3", "@登记").Contains("<Text"), Page(bare, "登记员-3", "@登记"));

        // 容器：GOTO 过去的页、图库是第几号、列表往下排、跨行的标签
        Has("容器里的东西跟着容器走", full, "商人-3", "@货架", "<Img|bg=1|img=GOM\\ui_yl\\101.png>", "<Text|x=20|y=20|underline=1|text=第一页|link=@货架(1)>", "<Text|x=68|y=20|underline=1|text=第二页|link=@货架(2)>",
            "<Img|x=20|y=90|img=GOM\\ui_yl\\150.png>", "<Text|x=80|y=102|underline=1|text=样例药|link=@买药>", "<Text|x=20|y=196|color=70|text=第二行>");
        Has("关掉大对话框以后是普通的", bare, "商人-3", "@买剑", "没货了。", "<返回/@货架>");
        check("窗口：命令留成注释", Page(bare, "商人-3", "@main").Contains("; OPENMERCHANTBIGDLG 1 101") && bare.Findings.Any(f => f.Name == "OPENMERCHANTBIGDLG" && f.Outcome == Outcome.Auto), Page(bare, "商人-3", "@main"));

        // 点名和清单
        foreach (string what in new[] { "鼠标指着的提示", "鼠标指着看物品属性", "动画", "倒计时到点触发", "滚动列表", "怪物外形", "进度条的图和文字" })
            check("窗口：点名 " + what, bare.Windows.Any(w => w.What == what && w.Line > 0 && w.Page.Length > 0 && w.File.StartsWith("Market_Def")), string.Join("；", bare.Windows.Select(w => w.What).Distinct()));
        string List(ScanResult r) => string.Join(" ", r.Pictures.Uses.Select(u => $"{u.Library}/{u.Index}").Distinct().Order(StringComparer.Ordinal));
        check("窗口：要导出的图", List(bare) == "Items/31 Items/64 Items1/23 NewopUI/47 ui_yl/100 ui_yl/101 ui_yl/110 ui_yl/120 ui_yl/121 ui_yl/122 ui_yl/123 ui_yl/124 ui_yl/130 ui_yl/131 ui_yl/140 ui_yl/141 ui_yl/142 ui_yl/150" && List(full) == List(bare), List(bare));

        // 写出来
        string output = Path.Combine(work, "窗口结果"), more = Path.Combine(work, "窗口结果2");
        string html = File.ReadAllText(Report.Write(bare, output)), after = File.ReadAllText(Report.Write(full, more));
        check("窗口：报告", html.Contains("NPC 窗口排版") && html.Contains("要导出的图") && html.Contains("转不了") && after.Contains("都有了"), "");
        string list = File.ReadAllText(Path.Combine(output, "要导出的图.txt"));
        check("窗口：清单合好编号", list.Contains("【ui_yl】一共 14 张") && list.Contains("100-101、110、120-124"), list);
        check("窗口：明细表", File.Exists(Path.Combine(output, "明细", "要导出的图.csv")) && File.Exists(Path.Combine(output, "明细", "窗口里转不了的.csv")), "");
        string picture = Path.Combine(more, "改好的", "客户端", "Data", "NpcUI", "GOM", "ui_yl", "100.png");
        var copy = File.Exists(picture) ? PatchConverter.ImageReader.Read(picture) : null;
        var source = PatchConverter.ImageReader.Read(Path.Combine(pictures, "ui_yl", "000100.png"));
        check("窗口：图片整理好，像素一样", copy != null && copy.Pixels.SequenceEqual(source.Pixels) && !Directory.Exists(Path.Combine(output, "改好的", "客户端")), picture);
        check("窗口：没透明信息的纯黑变透明", PatchPixel(work) == "0,0,0,0 255,9,8,7", PatchPixel(work));

        // 只有一行的写法
        foreach (var (what, say, want) in new[]
        {
            ("夹在文字里的图", "你好<Img:5:0:2:-10>再见", "<Text|x=30|y=34|text=你好> <Img|x=56|y=24|img=GOM\\第0号图库\\5.png> <Text|x=54|y=34|text=再见>"),
            ("图片只写编号", "<Img:10>", "<Img|x=30|y=34|img=GOM\\第0号图库\\10.png>"),
            ("网页颜色和居中", "<&Text:标题:*:20{FCOLOR=#CCFFFF}>", "<Text|x=208|y=34|color=#CCFFFF|text=标题>"),
            ("居中再往右 30", "<Text:标题:*30:20/@exit>", "<Text|x=238|y=34|underline=1|text=标题|link=@exit>"),
            ("一段字几种颜色", "<&Text:{甲/FCOLOR=251}乙{丙|249}:10:10>", "<Text|x=10|y=24|color=251|text=甲> <Text|x=22|y=24|text=乙> <Text|x=34|y=24|color=249|text=丙>"),
            ("文字后面写颜色", "<&text:重要:18:162/FCOLOR=222>", "<Text|x=18|y=176|color=222|text=重要>"),
            ("图库写名字", "<&Img:7:ui_n.pak:1:2/@exit>", "<Button|x=1|y=16|nimg=GOM\\ui_n\\7.png|text=关闭|link=@exit>"),
            ("坐标是变量，照用", "<&Img:7:0:<$STR(N5)>:-14>", "<Img|x=<$STR(U"),
            ("竖线和尖括号换全角", "<&Text:a>b:1:1>", ""),
            ("输入框后面没写全", "<&InputNum:3:10:20:60:15>", "<InputNum:3:10:34:60:15:-1:-1:255:0:0: : :255>"),
            ("输入框编号太大，不搬，别的照放", "<&InputText:30:10:20:60:15><&Text:字:1:1>", "<Text|x=1|y=15|text=字>"),
            ("居中开关", "<C>标题</C>\\<&Img:1:0:0:0>", "<Text|x=208|y=34|text=标题>"),
            ("中间一串空格", "左边      右边<&Img:1:0:0:0>", "<Text|x=30|y=34|text=左边> <Text|x=90|y=34|text=右边>"),
        })
        {
            string one = Path.Combine(work, "一行" + Guid.NewGuid().ToString("N")[..6]), envir = Path.Combine(one, "Envir");
            Directory.CreateDirectory(Path.Combine(envir, "Market_Def"));
            File.WriteAllText(Path.Combine(envir, "Market_Def", "甲-3.txt"), $"[@main]\r\n#SAY\r\n{say}\r\n", Samples.Gbk);
            var r = Scanner.Scan(one);
            string got = string.Join(" ", Page(r, "甲-3", "@main").Split("\r\n").Where(l => l.StartsWith('<')));
            check("窗口一行：" + what, got.StartsWith(want, StringComparison.Ordinal) && r.LoadProblems.Count == 0, got);
        }

        // 几段话：每一种能单独出现的都有底；会一起出现的不叠字
        ScanResult Whole(string script)
        {
            string envir = Path.Combine(work, "几段" + Guid.NewGuid().ToString("N")[..6], "Envir");
            Directory.CreateDirectory(Path.Combine(envir, "Market_Def"));
            File.WriteAllText(Path.Combine(envir, "Market_Def", "甲-3.txt"), script.Replace("\r\n", "\n").Replace("\n", "\r\n"), Samples.Gbk);
            return Scanner.Scan(Path.GetDirectoryName(envir)!);
        }
        const string big = "[@main]\n#IF\n#ACT\nOPENMERCHANTBIGDLG 1 100 1 4 0 0 1 380 8\n";
        foreach (var (what, script, want, warn) in new[]
        {
            ("判断、说一句、BREAK", big + "#IF\nCHECKLEVELEX < 10\n#SAY\n等级不够\n#ACT\nBREAK\n#IF\n#SAY\n<&Text:正文:20:200>\n", "框 底 等级不够@30,20 | 框 底 正文@20,200", false),
            ("BREAK 写在话前面", big + "#IF\nCHECKLEVELEX < 10\n#ACT\nBREAK\n#SAY\n等级不够\\\n#IF\n#SAY\n正文\n", "框 底 等级不够@30,20 | 框 底 正文@30,20", false),
            ("前面一定出现的带过底了", big + "#IF\n#SAY\n头\\\n#IF\nCHECKLEVELEX > 40\n#SAY\n您是会员\\\n#IF\n#SAY\n尾\n", "框 底 头@30,20 | 您是会员@30,36 | 尾@30,52", true),
            ("成立、不成立从同一个地方开始", big + "#IF\nCHECKLEVELEX > 40\n#SAY\n一\\二\\\n#ELSESAY\n三\\\n#IF\n#SAY\n尾\n", "框 底 一@30,20 二@30,36 | 框 底 三@30,20 | 框 底 尾@30,52", false),
            ("停下的那边不占地方", big + "#IF\nCHECKLEVELEX > 40\n#SAY\n好\\\n#ELSEACT\nBREAK\n#ELSESAY\n不行\\不行\\不行\\\n#IF\n#SAY\n尾\n", "框 底 好@30,20 | 框 底 不行@30,20 不行@30,36 不行@30,52 | 框 底 尾@30,36", false),
            ("GOTO 走的不占地方", big + "#IF\nCHECKLEVELEX > 40\n#SAY\n去别处\\\n#ACT\nGOTO @乙\n#IF\n#SAY\n尾\n[@乙]\n乙\n", "框 底 去别处@30,20 | 框 底 尾@30,20", false),
            ("注释隔开的两段接着排", big + "#IF\nCHECKLEVELEX > 40\n#SAY\n一\\\n;说明\n二\\\n", "框 底 一@30,20 二@30,36", false),
            ("列表里按条件的行", big + "#IF\n#SAY\n<&ListView:~#L1:20:50:340:120:0>\n#IF\nCHECKLEVELEX > 40\n#SAY\n<Img:#L1~:150:1:0:0>\n#ELSESAY\n<Img:#L1~:150:1:0:0>\n#IF\n#SAY\n<Img:#L1~:150:1:0:0>\n", "", false),
        })
        {
            var r = Whole(script);
            string got = string.Join(" | ", Page(r, "甲-3", "@main").Split("\r\n").Aggregate(new List<List<string>> { new() }, (all, l) =>
            {
                if (l.StartsWith('#')) { if (all[^1].Count > 0) all.Add([]); }
                else if (l.StartsWith("<Panel")) all[^1].Add("框");
                else if (l.StartsWith("<Img|bg=1")) all[^1].Add("底");
                else if (Regex.Match(l, @"\|x=(\d+)\|y=(\d+).*?\|(?:text|n?img)=([^|>]+)") is { Success: true } m) all[^1].Add($"{m.Groups[3].Value}@{m.Groups[1].Value},{m.Groups[2].Value}");
                return all;
            }).Where(b => b.Count > 0).Select(b => string.Join(" ", b)));
            if (want.Length == 0)
            {
                var rows = Regex.Matches(got, @"150\.png@\d+,(\d+)").Select(m => int.Parse(m.Groups[1].Value)).ToList();
                check("窗口几段：" + what, rows.Count == 3 && rows[0] == rows[1] && rows[2] > rows[0], got);
            }
            else check("窗口几段：" + what, got == want && r.LoadProblems.Count == 0 && r.Windows.Any(w => w.What == "几段话按条件出现") == warn, $"{got}　{string.Join("；", r.Windows.Select(w => w.What))}　{string.Join("；", r.LoadProblems)}");
        }

        // 随便拼的几段：每个条件成立不成立都试一遍，出现的话都有底，字不叠，次序不乱
        var dice = new Random(11);
        var parts = new List<string>();
        for (int n = 0; n < 150; n++)
        {
            var s = new System.Text.StringBuilder($"[@第{n}]\n#ACT\nOPENMERCHANTBIGDLG 1 100 1 4 0 0 1 380 8\n");
            int blocks = dice.Next(1, 5), word = 0;
            for (int b = 0; b < blocks; b++)
            {
                bool when = dice.Next(3) > 0;
                s.Append("#IF\n" + (when ? $"CHECKLEVELEX > {b + 1}\n" : ""));
                foreach (string side in when ? new[] { "", "ELSE" } : [""])
                {
                    if (dice.Next(4) == 0) continue;
                    if (dice.Next(3) == 0) s.Append($"#{side}ACT\nBREAK\n");
                    s.Append($"#{side}SAY\n");
                    for (int l = dice.Next(1, 4); l > 0; l--) s.Append($"字{word++}\\\n");
                }
            }
            parts.Add(s.ToString());
        }
        var mix = Whole("[@main]\n<一/@第0>\n" + string.Join("", parts));
        var odd = new List<string>();
        int tried = 0;
        for (int n = 0; n < parts.Count; n++)
        {
            string[] lines = Page(mix, "甲-3", $"@第{n}").Split("\r\n");
            for (int mask = 0; mask < 16; mask++)
            {
                var seen = new List<string>();
                string section = "SAY";
                bool pass = true, stop = false, condition = false;
                foreach (string line in lines)
                {
                    if (line.StartsWith('#'))
                    {
                        section = line[1..].Trim().ToUpperInvariant();
                        condition = section == "IF";
                        if (condition) { if (stop) break; pass = true; }
                    }
                    else if (condition && Regex.Match(line, @"(\d+)\s*$") is { Success: true } level) pass = (mask >> int.Parse(level.Groups[1].Value) - 1 & 1) == 1;
                    else if (section.StartsWith("ELSE") == pass || line.StartsWith(';')) continue;
                    else if (section.EndsWith("ACT")) stop |= line == "BREAK";
                    else if (line.StartsWith('<')) seen.Add(line);
                }
                var rows = seen.Select(l => Regex.Match(l, @"^<Text\|x=30\|y=(\d+)\|text=字(\d+)>$")).Where(m => m.Success).Select(m => (Y: int.Parse(m.Groups[1].Value), Word: int.Parse(m.Groups[2].Value))).ToList();
                if (seen.Count == 0) continue;
                tried++;
                if (!seen[0].StartsWith("<Panel") || !seen[1].StartsWith("<Img|bg=1") || rows.Count == 0 || rows.Zip(rows.Skip(1)).Any(r => r.Second.Y < r.First.Y + 16 || r.Second.Word <= r.First.Word)) odd.Add($"第{n} {mask}：{string.Join(" ", seen)}");
            }
        }
        check("窗口：随便拼的几段", odd.Count == 0 && tried > 1000 && mix.LaidPages.Count > 100, $"{tried} 种　{string.Join("；", odd.Take(3))}");
        Console.WriteLine($"随便拼的几段：{tried} 种情形");

        // 转好的再转一次，对话一个字不变
        var pages = new[] { ("回收员-3", "@main"), ("兑奖员-3", "@main"), ("登记员-3", "@main"), ("商人-3", "@货架") };
        string twice = Path.Combine(work, "再转一次"), market = Path.Combine(twice, "Envir", "Market_Def");
        Directory.CreateDirectory(market);
        foreach (string npc in pages.Select(p => p.Item1).Distinct()) File.WriteAllText(Path.Combine(market, npc + ".txt"), bare.Output[$"Envir/NPCs/{npc}.txt"], Samples.Gbk);
        var second = Scanner.Scan(twice);
        foreach (var (npc, page) in pages)
        {
            string Tags(ScanResult r) => string.Join("\n", Page(r, npc, page).Split("\r\n").Where(l => l.StartsWith('<')));
            check("窗口：转好的再转一次不变 " + npc, Tags(second) == Tags(bare) && Tags(bare).Length > 0, Tags(second));
        }
        check("窗口：已经是引擎的写法", second.LoadProblems.Count == 0 && second.LaidPages.Count == 0 && second.Findings.Any(f => f.Note.StartsWith("已经是引擎的写法")), string.Join("；", second.LoadProblems));

        // 点名：普通窗口也能到、去哪页是变量、文字里的尖括号
        var named = Whole("[@main]\n<开窗/@大>  <说明/@说明>\n[@大]\n#ACT\nOPENMERCHANTBIGDLG 1 100 1 4 0 0 1 380 8\n#SAY\n价格 5<10 且 3>2\\<领/@<$STR(S$去)>>  <Text:走:1:1/@页(<$STR(N1)>)>  <说明/@说明>\n[@说明]\n说明\\<去/@<$STR(S$去)>>\n[@页(1)]\n好\n");
        check("窗口：普通窗口也能到", named.Windows.Any(w => w.What == "底图不止一种" && w.Page.Contains("@说明")) && !named.Windows.Any(w => w.What == "底图不止一种" && w.Page.Contains("@大")), string.Join("；", named.Windows.Select(w => w.What + w.Page)));
        check("窗口：去哪页写成变量", named.Findings.Count(f => f.Name == "<文字/@变量>" && f.Confirm) == 3, string.Join("；", named.Findings.Where(f => f.Name.Contains("变量")).Select(f => f.Before)));
        check("窗口：文字里的尖括号", named.Windows.Count(w => w.What == "文字里的尖括号") == 1, string.Join("；", named.Windows.Select(w => w.What)));
        check("窗口：普通页去哪页写成变量", Whole("[@main]\n<去/@<$STR(S$去)>>  <好/@好>\n[@好]\n好\n").Findings.Count(f => f.Name == "<文字/@变量>") == 1, "");

        // 坐标全是变量的大文件，不会越扫越慢
        var many = new System.Text.StringBuilder("[@main]\n<开/@页0>\n");
        for (int n = 0; n < 600; n++)
        {
            many.Append($"[@页{n}]\n#ACT\nMOV N$图库 1\nMOV N$横{n} {n % 300}\n#SAY\n");
            for (int k = 0; k < 8; k++) many.Append($"<&Img:{100 + k}:<$STR(N$图库)>:<$STR(N$横{n})>:{k * 20}/@页{(n + 1) % 600}>\n");
        }
        var slow = System.Diagnostics.Stopwatch.StartNew();
        var large = Whole(many.ToString());
        check("窗口：600 页都用变量", large.LaidPages.Count == 600 && slow.Elapsed.TotalSeconds < 15 && Page(large, "甲-3", "@页7").Contains("|x=7|y=14|"), $"{large.LaidPages.Count} 页　{slow.Elapsed.TotalSeconds:0.0} 秒　{Page(large, "甲-3", "@页7")}");
        Console.WriteLine($"600 页都用变量：{slow.Elapsed.TotalSeconds:0.0} 秒");

        // 写坏的标签：不出错，不卡住，引擎也载得进去
        var random = new Random(7);
        string junk = Path.Combine(work, "乱写窗口"), shop = Path.Combine(junk, "Envir", "Market_Def");
        Directory.CreateDirectory(shop);
        string[] bits = ["<", ">", "&", ":", "|", "#", "~", "/", "@页", "{", "}", "\\", " ", "*", "-5", "0", "99999", "251", "Img", "ImgEx", "Text", "ListView", "Layout", "MText", "NewLine", "ItemShow", "InputNum", "CountDown", "ProgressBar", "PlayImg", "<$STR(S1)>", "FCOLOR=", "字", "#L1", "/C", "<&Img:1:1:5:5/@页>", "<Text:甲:1:2>"];
        for (int n = 0; n < 40; n++)
            File.WriteAllText(Path.Combine(shop, $"乱{n}-3.txt"), "[@main]\r\n#ACT\r\nOPENMERCHANTBIGDLG " + bits[random.Next(bits.Length)] + "\r\n#SAY\r\n" + string.Join("\r\n", Enumerable.Range(0, 30).Select(_ => string.Concat(Enumerable.Range(0, random.Next(2, 24)).Select(_ => bits[random.Next(bits.Length)])))) + "\r\n[@页]\r\n好\r\n", Samples.Gbk);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var messy = Scanner.Scan(junk);
        check("窗口：乱写的不出错", messy.LaidPages.Count >= 40 && messy.LoadProblems.Count == 0 && watch.Elapsed.TotalSeconds < 20, $"{messy.LaidPages.Count} 页　{watch.Elapsed.TotalSeconds:0.0} 秒　{string.Join("；", messy.LoadProblems.Take(3))}");

        // M2 里设过的文字微调要算进去；图片文件夹给错了要说清楚
        File.WriteAllText(Path.Combine(root, "Mir200", "!Setup.txt"), "[Setup]\r\nNpcMemoOffSetX=5\r\nNpcMemoOffSetY=-3\r\n", Samples.Gbk);
        Has("M2 里的文字微调", Scanner.Scan(root), "回收员-3", "@main", "<Text|x=35|y=17|text=你好，>", "<Text|x=230|y=18|color=251|size=16|bold=1|text=一键回收>");
        foreach (string wrong in new[] { Path.Combine(work, "没有这个文件夹"), Path.Combine(root, "Mud2") })
        {
            string said = "";
            try { Scanner.Scan(root, null, wrong); } catch (UserException error) { said = error.Message; }
            check("窗口：图片文件夹不对", said.StartsWith("导出的图片文件夹"), said);
        }
    }

    private static string PatchPixel(string work)
    {
        byte[] png = DialogPictures.Png(new() { Width = 2, Height = 1, Pixels = [0, 0, 0, 255, 7, 8, 9, 255], HasAlphaInfo = false });
        string path = Path.Combine(work, "两点.png");
        File.WriteAllBytes(path, png);
        var p = PatchConverter.ImageReader.Read(path).Pixels;
        return $"{p[3]},{p[2]},{p[1]},{p[0]} {p[7]},{p[6]},{p[5]},{p[4]}";
    }

    private static string Page(ScanResult r, string npc, string page)
    {
        string text = r.Output.GetValueOrDefault($"Envir/NPCs/{npc}.txt", "");
        return Regex.Match(text, @"(?ms)^\[" + Regex.Escape(page) + @"\]\r\n(.*?)(?=^\[@|\z)").Groups[1].Value.TrimEnd();
    }
}
