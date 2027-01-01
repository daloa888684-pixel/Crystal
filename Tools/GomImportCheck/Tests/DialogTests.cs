using System.Text.RegularExpressions;

namespace GomImportCheck.Tests;

/// <summary>NPC 窗口排版：位置、字色、字号、没有图时的框、有图时的大小、要导出的图、报告里点名。</summary>
internal static class DialogTests
{
    private const string DialogLayoutName = "左上角写着 NPC 的名字";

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
        Has("没有图，先用引擎的框", bare, "回收员-3", "@main", "<Panel|width=340|height=292|pos=center|move=1|close=476,10>", "<Img|bg=1|img=GOM\\ui_yl\\100.png|pos=center|move=1|close=476,10>");
        Has("普通文字从 30,20 开始，每行 16", bare, "回收员-3", "@main", "<Text|x=30|y=20|text=你好，>", "<Text|x=66|y=20|color=250|text=<$USERNAME>>", "<Text|x=30|y=36|text=攻击：>");
        Has("坐标、颜色、字号、加粗", bare, "回收员-3", "@main", "<Text|x=230|y=18|color=251|size=16|bold=1|text=一键回收>", "<Text|x=140|y=100|color=#FFD700|tips=不收套装^不收绑定|text=只收白装和蓝装>");
        Has("没有图的按钮写上字", bare, "回收员-3", "@main", "<Button|x=60|y=250|nimg=GOM\\ui_yl\\120.png|mimg=GOM\\ui_yl\\121.png|pimg=GOM\\ui_yl\\122.png|text=回收装备|link=@回收装备>");
        Has("图片上的字另外放", full, "回收员-3", "@main", "<Button|x=260|y=250|nimg=GOM\\ui_yl\\123.png|pimg=GOM\\ui_yl\\124.png|link=@exit>", "<Text|x=288|y=258|color=255|text=关闭>");
        Has("点过去的页还是这个底图", bare, "回收员-3", "@说明", "<Panel|width=340|height=292|pos=center|move=1|close=476,10>", "<Img|bg=1|img=GOM\\ui_yl\\100.png|pos=center|move=1|close=476,10>", "<Text|x=78|y=68|underline=1|text=关闭|link=@exit>");
        Has("不成立时说的话也带底图", bare, "回收员-3", "@回收装备", "<Img|bg=1|img=GOM\\ui_yl\\100.png|pos=center|move=1|close=476,10>", "TAKEGOLD 100");
        check("窗口：有图就不要框", !Page(full, "回收员-3", "@main").Contains("\n<Panel") && Page(full, "回收员-3", "@main").Contains("bg=1"), Page(full, "回收员-3", "@main"));

        // 普通对话框：往下挪 14
        Has("普通对话框里的物品图标", full, "兑奖员-3", "@main", "<Text|x=30|y=34|text=今天的奖品：>", "<Img|x=30|y=66|img=GOM\\NewopUI\\47.png>", "<Img|x=98|y=72|img=GOM\\Items1\\23.png|item=样例药>", "<Text|x=122|y=92|color=255|text=5>");
        Has("没有物品图先写名字", bare, "兑奖员-3", "@main", "<Text|x=30|y=78|color=251|item=样例剑|text=样例剑>");
        Has("没有图先用引擎的进度条", bare, "兑奖员-3", "@main", "<ProgressBar:<$LEVEL>:100:33:167:180:14>");
        Has("倒计时、进度条、动画", full, "兑奖员-3", "@main", "<Countdown:90:60:130:%d 秒:251>", "<Img|x=30|y=164|img=GOM\\ui_yl\\130.png>", "<Img|x=33|y=167|img=GOM\\ui_yl\\131.png|value=<$LEVEL>|max=100>", "<Text|x=30|y=164|color=255|text=<$LEVEL>>", "<Img|x=300|y=44|img=GOM\\ui_yl\\140.png|frames=8|speed=100|blend=1>");
        Has("输入框和装备格子", bare, "登记员-3", "@main", "<InputText:1:66:34:80:15:0:249:255:2:10:名字要 2 到 10 个字:写名字:160>", "<InputNum:2:66:66:80:15:0:249:255:1:100:年龄写 1 到 100:写年龄:160>", "<UserItem:1:300:54>", "<UserItem:0:300:104>", "<Text|x=120|y=164|underline=1|text=提交|link=@登记>");
        check("窗口：只有文字的页不动", Page(bare, "登记员-3", "@登记").Contains("记下了。") && !Page(bare, "登记员-3", "@登记").Contains("<Text"), Page(bare, "登记员-3", "@登记"));

        // 容器：GOTO 过去的页、图库是第几号、列表往下排、跨行的标签
        Has("容器里的东西跟着容器走", full, "商人-3", "@货架", "<Img|bg=1|img=GOM\\ui_yl\\101.png|pos=center|move=1|close=380,8>", "<Text|x=20|y=20|underline=1|text=第一页|link=@货架(1)>", "<Text|x=68|y=20|underline=1|text=第二页|link=@货架(2)>",
            "<Img|x=20|y=90|img=GOM\\ui_yl\\150.png>", "<Text|x=80|y=102|underline=1|text=样例药|link=@买药>", "<Text|x=20|y=196|color=70|text=第二行>");
        Has("关掉大对话框以后是普通的", bare, "商人-3", "@买剑", "没货了。", "<返回/@货架>");
        check("窗口：命令留成注释", Page(bare, "商人-3", "@main").Contains("; OPENMERCHANTBIGDLG 1 101") && bare.Findings.Any(f => f.Name == "OPENMERCHANTBIGDLG" && f.Outcome == Outcome.Auto), Page(bare, "商人-3", "@main"));

        // 点名和清单
        foreach (string what in new[] { "倒计时到点触发", "怪物外形", DialogLayoutName })
            check("窗口：点名 " + what, bare.Windows.Any(w => w.What == what && w.Line > 0 && w.Page.Length > 0 && w.File.StartsWith("Market_Def")), string.Join("；", bare.Windows.Select(w => w.What).Distinct()));
        string List(ScanResult r) => string.Join(" ", r.Pictures.Uses.Select(u => $"{u.Library}/{u.Index}").Distinct().Order(StringComparer.Ordinal));
        check("窗口：要导出的图", List(bare) == "Items/31 Items/64 Items1/23 NewopUI/47 ui_yl/100 ui_yl/101 ui_yl/110 ui_yl/120 ui_yl/121 ui_yl/122 ui_yl/123 ui_yl/124 ui_yl/130 ui_yl/131 ui_yl/140 ui_yl/141 ui_yl/142 ui_yl/143 ui_yl/144 ui_yl/145 ui_yl/146 ui_yl/147 ui_yl/150" && List(full) == List(bare), List(bare));

        // 写出来
        string output = Path.Combine(work, "窗口结果"), more = Path.Combine(work, "窗口结果2");
        string html = File.ReadAllText(Report.Write(bare, output)), after = File.ReadAllText(Report.Write(full, more));
        check("窗口：报告", html.Contains("NPC 窗口排版") && html.Contains("要导出的图") && html.Contains("转不了") && after.Contains("都有了"), "");
        string list = File.ReadAllText(Path.Combine(output, "要导出的图.txt"));
        check("窗口：清单合好编号", list.Contains("【ui_yl】一共 19 张") && list.Contains("100-101、110、120-124"), list);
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
        ScanResult Whole(string script, string? pics = null)
        {
            string envir = Path.Combine(work, "几段" + Guid.NewGuid().ToString("N")[..6], "Envir");
            Directory.CreateDirectory(Path.Combine(envir, "Market_Def"));
            File.WriteAllText(Path.Combine(envir, "Market_Def", "甲-3.txt"), script.Replace("\r\n", "\n").Replace("\n", "\r\n"), Samples.Gbk);
            return Scanner.Scan(Path.GetDirectoryName(envir)!, null, pics);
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

        // 新标签：窗口开在哪、关闭按钮、九宫格、动画、提示、滚动列表、进度条
        string Lines(string say, string open = "", string page = "@main", string? pics = null, Action<ScanResult>? also = null)
        {
            var r = Whole($"[@main]\n#IF\n#ACT\n{open}\n#SAY\n{say}\n[@页]\n好\n", pics);
            also?.Invoke(r);
            return (r.LoadProblems.Count > 0 ? "载入报错 " : "") + string.Join(" ", Page(r, "甲-3", page).Split("\r\n").Where(l => l.StartsWith('<')));
        }
        foreach (var (place, want) in new[] { ("0 0 0 1", ">"), ("0 30 40 1", "|pos=30,40>"), ("1 0 20 1", "|pos=-1,20>"), ("1 -30 0 1", "|pos=-30,0>"), ("2 10 -5 1", "|pos=10,-5>"), ("3 0 0 1", "|pos=-1,-1>"), ("4 0 0 1 300 6", "|pos=center|close=300,6>"), ("4 0 0 0", "|pos=center|close=0>"), ("乱 写 的", ">") })
        {
            string got = Lines("<关/@exit>", $"OPENMERCHANTBIGDLG 1 100 0 {place}");
            check("窗口位置：" + place, got.Contains("bg=1|img=GOM\\第1号图库\\100.png" + want), got);
        }
        var stuck = new List<WindowGap>();
        check("窗口：没有关闭的办法就留着按钮", !Lines("字", "OPENMERCHANTBIGDLG 1 100 1 4 0 0 0", also: r => stuck.AddRange(r.Windows)).Contains("close=") && stuck.Any(w => w.What == "关闭按钮"), "");
        string square = Path.Combine(pictures);
        string grid = Lines("<关/@exit>", "OPENMERCHANTBIGDLG ui_yl 100|1|500|400 0 4 0 0 1", pics: square);
        check("窗口：九宫格", Regex.IsMatch(grid, @"^<Img\|bg=1\|img=GOM\\ui_yl\\100\.png\|grid=\d+,\d+,\d+,\d+\|width=500\|height=400\|pos=center>"), grid);
        foreach (var (what, say, want) in new[]
        {
            ("动画放两遍", "<&PlayImg:1:10:4:120:5:6:0:2>", "<Img|x=5|y=20|img=GOM\\第1号图库\\10.png|frames=4|speed=120|loop=2>"),
            ("动画能点", "<&PlayImg:ui_yl:140:3:80:5:6:1/@页>", "<Img|x=5|y=20|img=GOM\\ui_yl\\140.png|frames=3|speed=80|blend=1|link=@页>"),
            ("张数是变量", "<&PlayImg:1:10:<$STR(N1)>:120:5:6:0>", "<Img|x=5|y=20|img=GOM\\第1号图库\\10.png>"),
            ("文字按钮的提示", "<领取|250#每天^一次/@页>", "<Text|x=30|y=34|underline=1|tips=每天^一次|text=领取|link=@页>"),
            ("提示里的变量和颜色", "<&Text:字|你好 <$USERNAME>^{红字|249}:1:1>", "<Text|x=1|y=15|tips=你好 <$USERNAME>^红字|text=字>"),
            ("看物品属性，没有数据库", "<&Text:字|ItemShow#3#0:1:1>", "<Text|x=1|y=15|text=字>"),
        })
        {
            string got = Lines(say, pics: say.Contains("ui_yl") ? pictures : null);
            check("窗口新标签：" + what, got == want, got);
        }

        // 少了收尾的 >：点名，别的照样转；写完整的、分两行写的不点名
        var half = Whole("[@main]\n<&text:没写完:30:40\\\n<&Text:写完了:30:60>\\\n<&Text:分两行:30:80\n{FCOLOR=251}>\\\n攻击 < 100 的看 <说明/@页>\n[@页]\n好\n", pictures);
        var open = half.Windows.Where(w => w.What == "标签没写完").ToList();
        check("窗口：少写大于号要点名", open.Count == 1 && open[0].Text == "<&text:没写完:30:40" && Page(half, "甲-3", "@main").Contains("text=写完了>"), string.Join("；", half.Windows.Select(w => w.What + w.Line + w.Text)) + Page(half, "甲-3", "@main"));

        // 滚动列表：放不下的才滚，里面的东西带 in= 和相对坐标；放得下的照旧
        string Shelf(int count, string more = "") => $"<&ListView:~#L1:20:50:300:100:2{more}>\n" + string.Concat(Enumerable.Range(0, count).Select(i => $"<Img:#L1~#G{i}:150:ui_yl:0:0>\n<&Text:#G{i}~:第{i}样|说明{i}:60:12/@页>\n"));
        string few = Lines(Shelf(2), pics: pictures), many2 = Lines(Shelf(6), pics: pictures), across = Lines(Shelf(12, ":0:1"), pics: pictures);
        check("窗口滚动：放得下的不滚", !few.Contains("list=") && few.Contains("<Img|x=20|y=64|img=GOM\\ui_yl\\150.png>"), few);
        check("窗口滚动：放不下的滚", many2.Contains("<Layout|list=L1|x=20|y=64|width=300|height=100>") && many2.Contains("<Img|in=L1|x=0|y=0|img=") && Regex.Matches(many2, @"\|in=L1\|").Count == 12 && !many2.Contains("<Panel") && many2.Contains("<Text|in=L1|x=60|y=12|underline=1|tips=说明0|text=第0样|link=@页>"), many2);
        check("窗口滚动：横着的照旧摆", !across.Contains("list="), across);
        var five = Whole("[@main]\n" + string.Concat(Enumerable.Range(0, 5).Select(n => Shelf(6).Replace("#L1", "#X" + n).Replace("#G", "#G" + n + "_"))) + "[@页]\n好\n", pictures);
        check("窗口滚动：最多四个", Regex.Matches(Page(five, "甲-3", "@main"), "list=").Count == 4 && five.Windows.Any(w => w.What == "滚动列表" && w.Note.Contains("最多 4 个")), Page(five, "甲-3", "@main") + string.Join("；", five.Windows.Select(w => w.What + w.Note)));

        // 只在一边开的大窗口，另一边是普通对话框；开之前就停了的也是
        string[] Sides(string script) => Page(Whole(script), "甲-3", "@main").Split("\r\n").Where(l => l.StartsWith('<')).ToArray();
        var one1 = Sides("[@main]\n#IF\nCHECKLEVELEX > 40\n#ACT\nOPENMERCHANTBIGDLG 1 100 1 4 0 0 1\n#SAY\n<&Text:行:5:5>\n#ELSESAY\n不行\n");
        check("窗口：只在成立时开", one1.Count(l => l.Contains("bg=1")) == 1 && one1.Contains("<Text|x=30|y=34|text=不行>"), string.Join(" ", one1));
        var early = Sides("[@main]\n#IF\nCHECKLEVELEX < 10\n#SAY\n太低\n#ACT\nBREAK\n#IF\n#ACT\nOPENMERCHANTBIGDLG 1 100 1 4 0 0 1\n#SAY\n<&Text:行:5:5>\n");
        check("窗口：开之前就停了的", early.Count(l => l.Contains("bg=1")) == 1 && early.Contains("<Text|x=30|y=34|text=太低>") && early.Contains("<Text|x=5|y=5|text=行>"), string.Join(" ", early));

        // 只有文字的页再转一次也不并行
        var words1 = Whole("[@main]\n一行\\二行\\<回三/@三>\\\n尾\n[@三]\n#IF\nCHECKGOLD 100\n#ACT\nTAKE 金币 100\n#SAY\n给了\\好\\\n#ELSESAY\n没钱\\<回/@main>\n");
        var words2 = Whole(words1.Output["Envir/NPCs/甲-3.txt"]);
        check("窗口：转好的整个文件再转一次不变", words2.Output["Envir/NPCs/甲-3.txt"] == words1.Output["Envir/NPCs/甲-3.txt"] && words1.Output["Envir/NPCs/甲-3.txt"].Contains("一行\r\n二行\r\n<回三/@三>\r\n尾"), words2.Output["Envir/NPCs/甲-3.txt"]);

        // 挂在屏幕上的面板：命令留着，底图写进内容页，字从脚本写的偏移开始，点过去的页跟着
        ScanResult Panels(string npc, string function, string? pics = null)
        {
            string envir = Path.Combine(work, "面板" + Guid.NewGuid().ToString("N")[..6], "Envir");
            Directory.CreateDirectory(Path.Combine(envir, "Market_Def"));
            File.WriteAllText(Path.Combine(envir, "Market_Def", "甲-3.txt"), npc.Replace("\n", "\r\n"), Samples.Gbk);
            File.WriteAllText(Path.Combine(envir, "Market_Def", "QFunction-0.txt"), function.Replace("\n", "\r\n"), Samples.Gbk);
            return Scanner.Scan(Path.GetDirectoryName(envir)!, null, pics);
        }
        string Said(ScanResult r, string label) => string.Join(" ", Page(r, "00Default", label).Split("\r\n").Where(l => l.StartsWith('<')));
        const string content = "[@活动]\n#SAY\n首充\\<领取/@领>  <&Img:120:1:60:5/@领>\\\n[@领]\n#IF\nCHECKLEVELEX > 40\n#ACT\nDELDLG 1\n#ELSESAY\n级别不够\n";
        const string hang = "[@main]\n#IF\n#ACT\nADDDLG 1 1 100 1 10:20 30:40 0 @活动 0:1\n#SAY\n普通的话<好/@好>\n[@好]\n好\n";
        foreach (bool pictured in new[] { false, true })
        {
            var panel = Panels(pictured ? hang.Replace("ADDDLG 1 1", "ADDDLG 1 ui_yl") : hang, content, pictured ? pictures : null);
            string library = pictured ? "ui_yl" : "第1号图库", box = Said(panel, "@活动"), next = Said(panel, "@领");
            check("面板：命令", Page(panel, "甲-3", "@main").Contains("ADDDLG 1 0 -1 1 10:20 0:0 0 @活动 0:1") && Page(panel, "甲-3", "@main").Contains("普通的话<好/@好>"), Page(panel, "甲-3", "@main"));
            check("面板：内容从偏移开始排", box.Contains($"<Img|bg=1|img=GOM\\{library}\\100.png>") && box.Contains("<Panel|") != pictured && box.Contains("<Text|x=30|y=40|text=首充>") && box.Contains("<Text|x=30|y=56|underline=1|text=领取|link=@领>") && box.Contains("x=60|y=5|nimg="), box);
            check("面板：点过去的页也在面板里", next.Contains("bg=1") && next.Contains("<Text|x=30|y=40|text=级别不够>") && Page(panel, "00Default", "@领").Contains("DELDLG 1"), next);
            check("面板：开关打开，底图进清单，不报缺", panel.Output["Configs/ScriptPanels.ini"].Contains("Enabled=True") && panel.Pictures.Uses.Any(u => u.Index == 100 && u.For == "面板底图") &&
                panel.LoadProblems.Count == 0 && panel.Windows.Count == 0 && !panel.Missing.Any(m => m.Kind == "脚本页面"), string.Join("；", panel.LoadProblems) + string.Join("；", panel.Windows.Select(w => w.What + w.Note)) + string.Join("；", panel.Missing.Select(m => m.Name)));
        }
        var hooked = Panels(hang.Replace("30:40 0 @", "30:40 18 @").Replace("#SAY\n普通", "ADDDLG 2 1 101 0 1:1 1:1 9 @没有\n#SAY\n普通"), content);
        check("面板：挂不了的位置只跳过显示，缺页点名", Page(hooked, "甲-3", "@main").Contains("; [仅跳过显示] ADDDLG 1") && hooked.Findings.Any(f => f.Name == "ADDDLG" && f.Outcome == Outcome.No && f.Note.Contains("18")) &&
            hooked.Missing.Any(m => m.Name == "[@没有]"), Page(hooked, "甲-3", "@main"));
        check("面板：坐标大到装不下也不停", Panels(hang.Replace("30:40", "99999999999:1"), content).Findings.Any(f => f.Name == "ADDDLG" && f.Outcome == Outcome.No), "");
        var both = Panels(hang, content.Replace("级别不够", "级别不够<去/@共用>") + "[@共用]\n共用的话<&Text:格:5:5>\n[@PlayLevelUp]\n#SAY\n<看/@共用>\n");
        check("面板：普通对话也点得到的页不套面板", !Page(both, "00Default", "@共用").Contains("bg=1") && Said(both, "@领").Contains("bg=1") && both.Windows.Any(w => w.What == "面板和普通对话共用一页"), Page(both, "00Default", "@共用"));
        // 同一次打开程序接连扫两个：先扫的开过面板，后扫的触发页照样改名
        const string levelled = "[@StdModeFunc7]\n#SAY\n升了\n";
        string clean = string.Join("\n", Panels("[@main]\n好\n", levelled).Output.Select(o => o.Key + o.Value));
        Panels(hang, content);
        check("面板：扫完一个带面板的，再扫别的结果不变", string.Join("\n", Panels("[@main]\n好\n", levelled).Output.Select(o => o.Key + o.Value)) == clean && clean.Contains("[@_UseItem(7)]"), clean);
        var loose = Panels(hang, "[@活动]\n#SAY\n<领/@领> <查了/@查了> <换/@换>\n[@领]\n#ACT\nGIVE 木剑 1\n[@查了]\n#IF\nCHECK [350] 0\n#ACT\nSET [350] 1\nGIVE 木剑 1\n[@换]\n#ACT\nTAKE 木剑 1\nGIVE 木剑 1\n[@StdModeFunc8]\n#ACT\nGIVE 木剑 1\n").Pitfalls.Where(p => p.What == "面板上的领取没查条件").Select(p => p.Page).ToList();
        check("面板：没查条件就给东西的点名，查了的、先收的、不在面板上的不点", loose is ["[@领]"], string.Join(" ", loose));
        check("面板：没用到就不写开关", !Whole("[@main]\n好\n").Output.ContainsKey("Configs/ScriptPanels.ini"), "");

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
