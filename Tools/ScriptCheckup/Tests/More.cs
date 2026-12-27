// SPDX-License-Identifier: GPL-3.0-only
using System.Security.Cryptography;
using System.Text;

namespace ScriptCheckup.Tests;

/// <summary>规则以外的：找文件夹、只读、改格式毛病、报告。</summary>
public static class More
{
    public static void Run(string work, Action<string, bool, string> check)
    {
        Folders(Path.Combine(work, "找文件夹"), check);
        ReadOnly(Path.Combine(work, "只读"), work, check);
        Repair(Path.Combine(work, "改格式"), work, check);
        Reports(Path.Combine(work, "报告"), work, check);
        Clicking(work, check);
        Forms(check);
        Waiting(Path.Combine(work, "等合并"), work, check);
        Outside(Path.Combine(work, "外面"), check);
        Codings(Path.Combine(work, "编码"), work, check);
        Busy(Path.Combine(work, "占着"), check);
        Circles(Path.Combine(work, "绕圈"), check);
        // 自己是 NPC、又有一页被别的脚本叫的，两边都要查
        string both = Path.Combine(work, "两边用");
        Samples.Write(both, "NPCs\\商人.txt", ["[@换天]", "#ACT", "LOCALMESSAGE \"换天\" System", "[@MAIN]", "#SAY", "<买/@买,100>", "[@买]", "#ACT", "GIVEEXP 100", "TAKEGOLD <$PARAM1>"]);
        Samples.Write(both, "NPCs\\00Default.txt", ["[@_Login]", "#ACT", "CALLEX NPCs/商人.txt @换天"]);
        var shared = Scanner.Scan(both).Findings;
        check("又是 NPC 又被别人叫的也查到", shared.Any(f => f.Id is "216" or "229" && f.Severity == Severity.严重 && !f.What.Contains("没有入口")) && shared.All(f => f.Id != "505"), string.Join("；", shared.Select(f => f.Id + f.What)));
    }

    /// <summary>
    /// 随手乱拼的页，凡是假玩家真能白拿的，都要报出来。办法和界面编辑器的测试一样：连点十二次，看最后两次还赚不赚。
    /// ROUNDS 是拼多少页，SEED 换一批。
    /// </summary>
    public static void Clicking(string work, Action<string, bool, string> check)
    {
        int rounds = int.TryParse(Environment.GetEnvironmentVariable("ROUNDS"), out int asked) ? asked : 1500;
        var random = new Random(int.TryParse(Environment.GetEnvironmentVariable("SEED"), out int seed) ? seed : 11);
        string[] checks = ["CHECKGOLD >= 100", "CHECKGOLD < 100", "CHECKGOLD > 99", "NOT CHECKGOLD >= 100", "CHECKGOLD >= 50", "CHECKGOLD >= 200", "CHECKGOLD 100", "CHECKCREDIT >= 10", "CHECKCREDIT < 10", "CHECK [500] 0", "CHECK [500] 1", "LEVEL >= 1", "LEVEL > 50",
            "CHKVAR HUMAN 试 == 0", "CHKVAR HUMAN 试 >= 1", "CHKVAR HUMAN 试 < 3", "NOT CHKVAR HUMAN 试 == 0", "CHECKNAMELIST 试.txt", "NOT CHECKNAMELIST 试.txt", "EQUAL U90 0", "LARGE U90 2"];
        string[] acts = ["TAKEGOLD 100", "TAKEGOLD 100", "TAKEGOLD 50", "TAKECREDIT 10", "GIVEGOLD 100", "GIVEGOLD 60", "GIVECREDIT 10", "GIVECREDIT 5", "SET [500] 1", "SET [500] 0", "BREAK", "LOCALMESSAGE \"好\" System",
            "CALCVAR HUMAN 试 = 1", "CALCVAR HUMAN 试 = 0", "CALCVAR HUMAN 试 + 1", "CALCVAR HUMAN 试 - 1", "ADDNAMELIST 试.txt", "DELNAMELIST 试.txt", "MOV U90 0", "INC U90 1", "DEC U90 1"];
        var pages = new List<List<string>>();
        for (int n = 0; n < rounds; n++)
        {
            var page = new List<string>();
            for (int part = random.Next(1, 5); part > 0; part--)
            {
                page.Add(random.Next(8) == 0 ? "#OR" : "#IF");
                for (int i = random.Next(3); i > 0; i--) page.Add(checks[random.Next(checks.Length)]);
                page.Add("#ACT");
                for (int i = random.Next(4); i > 0; i--) page.Add(acts[random.Next(acts.Length)]);
                if (random.Next(2) == 0) { page.Add("#ELSEACT"); for (int i = random.Next(1, 4); i > 0; i--) page.Add(acts[random.Next(acts.Length)]); }
            }
            pages.Add(page);
        }
        // 一页一个文件，一次扫完
        string server = Path.Combine(work, "乱拼");
        for (int n = 0; n < rounds; n++) Samples.Write(server, $"NPCs\\乱{n}.txt", ["[@MAIN]", "#SAY", "<点/@点>", "[@点]", .. pages[n]]);
        var told = Scanner.Scan(server).Findings.Where(f => f.Id is "203" or "216" or "222" or "224" or "229" or "234").ToLookup(f => f.File);
        uint[] golds = [0, 1, 49, 50, 99, 100, 150, 200, 300], credits = [0, 5, 9, 10, 30];
        int free = 0, warned = 0;
        var missed = new List<string>();
        using (var engine = new EngineHost())
        {
            Directory.CreateDirectory(Path.Combine(engine.Envir, "NameLists"));
            File.WriteAllText(Path.Combine(engine.Envir, "NameLists", "试.txt"), "");
            var clean = engine.Prepare(["#IF", "#ACT", "VAR Integer HUMAN 试", "CALCVAR HUMAN 试 = 0", "MOV U90 0", "DELNAMELIST 试.txt"]);
            for (int n = 0; n < rounds; n++)
            {
                bool gain = false;
                var page = engine.Prepare(pages[n]);
                foreach (uint gold in golds)
                    foreach (uint credit in credits)
                    {
                        if (gain) break;
                        // 前几次可能是正当领的（次数最多数到三，钱最多够扣六次），看后面两次还赚不赚
                        engine.Rehearse(clean, 0, 0, 1);
                        var first = engine.Rehearse(page, gold, credit, 10);
                        var last = engine.Rehearse(page, first.Gold, first.Credit, 2, fresh: false);
                        gain = last.Gold >= first.Gold && last.Credit >= first.Credit && last != first;
                    }
                bool said = told[$"Envir\\NPCs\\乱{n}.txt"].Any();
                if (gain) free++;
                if (said) warned++;
                if (gain && !said) missed.Add(string.Join(" / ", pages[n]));
            }
        }
        check("真能白拿的页都要报", missed.Count == 0, $"漏了 {missed.Count} 页：\n" + string.Join("\n", missed.Take(5)));
        Console.WriteLine($"乱拼 {rounds} 页，真能白拿的 {free} 页，一共报了 {warned} 页");
    }

    /// <summary>
    /// 等合并的命令表里写的「样子」对不对，拿已经合进来的引擎核对：随手拼参数，表说对的引擎要收，引擎当成老写法收下的表也要说对。
    /// 还没合的几批没有引擎可比，等合进来那天这里自己就查到了。
    /// </summary>
    private static void Forms(Action<string, bool, string> check)
    {
        // 这几条比引擎严一点：引擎读的时候收下，跑起来才说不对
        string[] stricter = ["EQUAL", "LARGE", "SMALL", "INC", "DEC", "CHECKHUM", "GETDBMONSTERFIELDVALUE", "TAKEBAGITEM", "GOTOLABEL"];
        string[] pool = ["0", "1", "2", "3", "5", "8", "11", "16", "17", "50", "100", "101", "300", "1000", "40000", "100001", "-1", "-5", "abc", "屠龙", "*", "+", "-", "=", "+30", ">=", "@页", "N1", "N$数", "S1", "U1", "T1", "<$STR(N1)>", "<$STR(S1)>", "<$CSTR(S1)>", "<$LEVEL>",
            "HP", "LVL", "LEVEL", "Hen", "201|205", "3|1", "250|251", "*251", "<$CONST(5)>", "男", "MALE", "MAN"];
        var random = new Random(7);
        using var engine = new EngineHost();
        var later = new Upcoming { Known = engine.IsCommand };
        int compared = 0;
        foreach (var (word, forms) in later.Forms)
        {
            if (!later.Merged(later.All.First(a => a.Word == word).Batch)) continue;
            bool test = engine.Knows("判", word);
            var tries = new HashSet<string>();
            for (int n = 0; n < 1200; n++)
            {
                // 一半照着样子的长短拼，一半随便拼
                int count = n % 2 == 0 ? forms[random.Next(forms.Count)].Count(f => f != "[") - random.Next(2) : random.Next(12);
                tries.Add(string.Join(' ', Enumerable.Range(0, Math.Max(0, count)).Select(_ => pool[random.Next(pool.Length)])));
                // 照样子一段一段填对的，再随手弄坏一段
                var form = forms[random.Next(forms.Count)].Where(f => f is not ("[" or "…")).ToList();
                var good = form.ConvertAll(f => pool.OrderBy(_ => random.Next()).FirstOrDefault(p => later.Fits(f, p.Trim('"'))) ?? "1");
                tries.Add(string.Join(' ', good));
                if (good.Count > 0) { good[random.Next(good.Count)] = pool[random.Next(pool.Length)]; tries.Add(string.Join(' ', good)); }
            }
            var lines = tries.Select(t => (word + " " + t).TrimEnd()).ToList();
            var page = engine.Parse(["[@试]", "#IF", .. test ? lines : ["#ACT", .. lines], ""]);
            var wrong = new List<string>();
            int first = test ? 2 : 3;
            for (int i = 0; i < lines.Count; i++)
            {
                var taken = page.Commands.GetValueOrDefault(i + first);
                bool old = taken?.Any(e => e.Type.StartsWith("ClassicGom") && e.Params is not ["INVALID", ..]) == true, accepted = taken is { Count: > 0 } && taken.All(e => e.Params is not ["INVALID", ..]) && !page.Complaints.ContainsKey(i + first);
                bool fits = later.Fits(word, EngineHost.Tokens(lines[i])[1..]);
                compared++;
                if (fits && !accepted) wrong.Add($"表说对，引擎不收：{lines[i]}");
                else if (!fits && old && !stricter.Contains(word)) wrong.Add($"引擎收，表说不对：{lines[i]}");
            }
            check($"{word} 的样子和引擎一致", wrong.Count == 0, $"{wrong.Count} 处：" + string.Join("；", wrong.Take(8)));
        }
        check("每条新写法都写了样子", later.All.Where(a => a.Kind == Upcoming.Kind.新写法).All(a => later.Forms.ContainsKey(a.Word)), "");
        Console.WriteLine($"等合并的样子 {later.Forms.Count} 条命令，和引擎比了 {compared} 行");
    }

    /// <summary>写错了的行不能叫人等合并，也不能算进最上面的合计；写对了的才算。</summary>
    private static void Waiting(string server, string database, Action<string, bool, string> check)
    {
        string[] bad = ["CHECKHUM 1 EM002", "GENDER MALE", "EQUAL 5 3", "LARGE 等级 5"], good = ["CHECKHUM 3 300", "GENDER MAN", "EQUAL N1 5", "LARGE <$STR(N1)> 5"];
        foreach (var (name, lines, waits) in new[] { ("写错的", bad, false), ("写对的", good, true) })
        {
            string at = Path.Combine(server, name);
            Samples.Write(at, "NPCs\\普通.txt", ["[@MAIN]", "#IF", .. lines, "#ACT", "GIVEGOLD 1"]);
            File.Copy(Path.Combine(database, "Server.MirDB"), Path.Combine(at, "Server.MirDB"));
            var result = Scanner.Scan(at);
            using var engine = new EngineHost();
            foreach (string line in lines)
            {
                bool told = result.Findings.Any(f => f.Text == line && (f.What + f.Fix).Contains("PR #")), merged = engine.Probe(line, true) is { Taken: true, Message: "" };
                check($"{line} {(waits && !merged ? "要说等合并" : "不能说等合并")}", told == (waits && !merged), string.Join("；", result.Findings.Where(f => f.Text == line).Select(f => f.What + f.Fix)));
            }
            if (!waits) check("写错的不算进等合并的合计", result.Notes.All(n => !n.Contains("合进来才有用")), string.Join("；", result.Notes));
        }
        // 数字前面是 Tab、全角空格的，说是空格的事，也能替他改
        string tab = Path.Combine(server, "空格");
        Samples.Write(tab, "NPCs\\普通.txt", ["[@MAIN]", "#ACT", "PARAM1 0 0", "PARAM2 10", "PARAM3 10", "MONGEN Hen\t1", "GIVE 屠龙\u30001"]);
        File.Copy(Path.Combine(database, "Server.MirDB"), Path.Combine(tab, "Server.MirDB"));
        var spaces = Scanner.Scan(tab);
        check("名字和数字中间的 Tab、全角空格说得清楚", spaces.Findings.Count(f => f.What.Contains("Tab 或者全角空格")) == 2, string.Join("；", spaces.Findings.Select(f => f.Text + f.What)));
        Fixer.Apply(spaces);
        check("改完就认得了", File.ReadAllText(Path.Combine(tab, "Envir", "NPCs", "普通.txt")).Contains("MONGEN Hen 1\r\nGIVE 屠龙 1\r\n") && Scanner.Scan(tab).Findings.All(f => f.Id is not ("301" or "214")), "");
    }

    private static string Refuses(Action action) { try { action(); return ""; } catch (UserException error) { return error.Message; } }

    private static void Folders(string root, Action<string, bool, string> check)
    {
        string server = Path.Combine(root, "外面一层", "我的服务端");
        Samples.Write(server, "NPCs\\普通.txt", ["[@MAIN]", "#SAY", "你好"]);
        foreach (string way in new[] { server, Path.Combine(server, "Envir"), Path.Combine(server, "Envir", "NPCs"), root, Path.Combine(server, "Envir", "NPCs", "普通.txt"), $"\"{server}\" " })
        {
            var result = Scanner.Scan(way);
            check("选哪一层都找得到：" + way[root.Length..], result.Server == server && result.Files == 1, result.Server);
        }
        check("没有数据库要说明", Scanner.Scan(server).Notes.Any(n => n.Contains("Server.MirDB")), "");
        string empty = Path.Combine(root, "空的");
        Directory.CreateDirectory(empty);
        check("没有脚本的文件夹要说清楚", Refuses(() => Scanner.Scan(empty)).Contains("Envir"), "");
        check("不存在的文件夹要说清楚", Refuses(() => Scanner.Scan(Path.Combine(root, "没有"))).Contains("找不到"), "");
        // 数据库坏了不能停下来
        File.WriteAllText(Path.Combine(server, "Server.MirDB"), "坏的");
        var broken = Scanner.Scan(server);
        check("数据库坏了照样查脚本，并且说明", broken.Files == 1 && broken.Notes.Any(n => n.Contains("数据库没有读成")), string.Join("；", broken.Notes));
    }

    private static string Fingerprint(string folder) => string.Join("\n", Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)
        .Select(f => $"{Path.GetRelativePath(folder, f)} {Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f)))} {File.GetLastWriteTimeUtc(f).Ticks}"));

    private static void ReadOnly(string server, string database, Action<string, bool, string> check)
    {
        Samples.Write(server, "NPCs\\普通.txt", ["[@MAIN]", "#IF", "CHECKGOLD 100", "#ACT", "GIVEGOLD 100"]);
        Samples.Write(server, "NPCs\\没人用.txt", ["[@MAIN]", "#IF", "CHECKGOLD 100", "#ACT", "GIVEGOLD 100"]);
        File.Copy(Path.Combine(database, "Server.MirDB"), Path.Combine(server, "Server.MirDB"));
        string before = Fingerprint(server), here = Environment.CurrentDirectory;
        var result = Scanner.Scan(server);
        check("检查不改任何文件", Fingerprint(server) == before, "");
        check("检查完回到原来的文件夹", Environment.CurrentDirectory == here, Environment.CurrentDirectory);
        check("没有 NPC 用的文件不报毛病，单独列出来", result.Unused.SequenceEqual(["Envir\\NPCs\\没人用.txt"]) && result.Findings.All(f => !f.File.Contains("没人用")), string.Join("；", result.Unused));
        check("再查一次结果一样", Scanner.Scan(server).Findings.SequenceEqual(result.Findings), "");
        string home;
        using (var engine = new EngineHost()) home = engine.Home;
        check("临时文件夹用完就清掉", home.Contains(EngineHost.TempPrefix) && !Directory.Exists(home), home);
    }

    private static void Repair(string server, string database, Action<string, bool, string> check)
    {
        string[] lines = ["[@MAIN]", "#SAY", "<领奖/@领奖>　这里的全角空格不动", "[@领奖] ", "#IF", "CHECKGOLD\t>=　100", " #ACT", "LOCALMESSAGE \"中间\t和　里面不动\" System", "#if", "LEVEL > 1", "#ACT", "GIVEGOLD 100", "TAKEITEM 祖玛头像"];
        string[] right = ["[@MAIN]", "#SAY", "<领奖/@领奖>　这里的全角空格不动", "[@领奖]", "#IF", "CHECKGOLD >= 100", "#ACT", "LOCALMESSAGE \"中间\t和　里面不动\" System", "#IF", "LEVEL > 1", "#ACT", "GIVEGOLD 100", "TAKEITEM 祖玛头像"];
        Samples.Write(server, "NPCs\\普通.txt", lines, gbk: true);
        File.Copy(Path.Combine(database, "Server.MirDB"), Path.Combine(server, "Server.MirDB"));
        string file = Path.Combine(server, "Envir", "NPCs", "普通.txt");
        byte[] original = File.ReadAllBytes(file);

        var result = Scanner.Scan(server);
        var changes = Fixer.Preview(result);
        check("先看不改文件", File.ReadAllBytes(file).SequenceEqual(original), "");
        string backup = Fixer.Apply(result);
        string now = File.ReadAllText(file, new UTF8Encoding(false, true));
        check("格式改对了，别的一个字不动", now == string.Join("\r\n", right) + "\r\n", now);
        check("备份和原来一模一样", File.ReadAllBytes(Path.Combine(backup, "Envir", "NPCs", "普通.txt")).SequenceEqual(original), backup);
        check("列出来的和改的一样多", changes.Count(c => !c.Example) == 5, string.Join("；", changes.Select(c => $"{c.Line} {c.Before}→{c.After}")));
        var after = Scanner.Scan(server);
        check("改完再查，格式毛病没有了", !after.Findings.Any(Fixer.Can), string.Join("；", after.Findings.Where(Fixer.Can).Select(f => f.Id + f.Text)));
        check("拿不准的不替他改", after.Findings.Any(f => f.Text == "TAKEITEM 祖玛头像"), "");
        check("备份的脚本不会被当成脚本查", after.Files == 1, after.Files.ToString());
        check("没有要改的就不建备份", Fixer.Apply(after) == "", "");

        // 检查完又动过的文件不能照老结果改
        Samples.Write(server, "NPCs\\普通.txt", ["[@MAIN]", "#SAY", "你好", "[@领奖] ", "#ACT", "GIVEGOLD 1"]);
        var stale = Scanner.Scan(server);
        Samples.Write(server, "NPCs\\普通.txt", ["[@MAIN]", "#SAY", "你好", "多了一行", "[@领奖] ", "#ACT", "GIVEGOLD 1"]);
        check("检查完又改过的行不动", Fixer.Preview(stale).Count == 0, "");
    }

    /// <summary>引擎读到名单、存数值的命令会当场建文件。写到 Envir 外面去的，一个文件、一个文件夹都不能多出来。</summary>
    private static void Outside(string root, Action<string, bool, string> check)
    {
        string server = Path.Combine(root, "一", "二", "三", "服务端"), away = Path.Combine(root, "别处");
        Directory.CreateDirectory(away);
        string temp = Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar), mark = "外泄_" + Guid.NewGuid().ToString("N")[..8];
        string[] paths = [away + Path.DirectorySeparatorChar + "名单.txt", "../../" + mark + ".txt", "../../../" + mark + ".txt", "../../../../../" + mark + "/深/名单.txt", "好/../../../" + mark + ".txt", "\"../../../" + mark + " 带空格/名单.txt\"", "\"" + away + "/带 空格/名单.txt\""];
        string[] commands = ["ADDNAMELIST {0}", "DELNAMELIST {0}", "CLEARNAMELIST {0}", "ADDGUILDNAMELIST {0}", "DELGUILDNAMELIST {0}", "CLEARGUILDNAMELIST {0}", "SAVEVALUE {0} 段 键 1", "LOADVALUE U1 {0} 段 键", "ADDIPLIST {0}", "ADDACCOUNTLIST {0}", "CREATEFILE {0}", "FORCEDIRECTORIES {0}", "DROP {0}"];
        string[] checks = ["CHECKNAMELIST {0}", "CHECKGUILDNAMELIST {0}", "CHECKIPLIST {0}"];
        var body = paths.SelectMany(p => new[] { "#IF" }.Concat(checks.Select(c => string.Format(c, p))).Append("#ACT").Concat(commands.Select(c => string.Format(c, p)))).ToList();
        Samples.Write(server, "NPCs\\普通.txt", ["[@MAIN]", "#SAY", $"<带参数/@带({away}/参数/名单.txt)>", .. body, "CALL ../Market_Def/公共", "[@带()]", "#ACT", "ADDNAMELIST %ARG(0)"]);
        Samples.Write(server, "Market_Def\\公共.txt", ["[@MAIN]", .. body]);
        Samples.Write(server, "SystemScripts\\别的.txt", ["[@MAIN]", .. body]);
        Samples.Write(server, "NPCs\\00Default.txt", ["[@_LOGIN]", "#INSERT [SystemScripts/别的.txt]", .. body]);
        Samples.Write(server, "Robot_def\\RobotManage.txt", ["[@MAIN]", .. body]);
        string All() => string.Join("\n", Directory.EnumerateFileSystemEntries(root, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)) + "\n" + Fingerprint(root);
        string before = All();
        var result = Scanner.Scan(server);
        check("脚本里写到外面去的路径，不会真的建出来", All() == before, "");
        string[] leaked = new DirectoryInfo(temp).EnumerateFileSystemInfos("*" + mark + "*").Concat(new DirectoryInfo(Path.GetDirectoryName(temp) ?? temp).EnumerateFileSystemInfos("*" + mark + "*")).Select(f => f.FullName).ToArray();
        check("临时文件夹旁边也没有多出来", leaked.Length == 0, string.Join("；", leaked));
        check("报告里还是写原来的路径", result.Findings.All(f => !(f.What + f.Fix + f.Text).Contains("工具占位")), string.Join("；", result.Findings.Select(f => f.What + f.Fix).Where(t => t.Contains("工具占位")).Take(2)));
        foreach (var (line, inside) in new[] { ("ADDNAMELIST 领奖\\名单.txt", true), ("ADDNAMELIST ..\\QuestDiary\\名单.txt", true), ("ADDNAMELIST ..\\..\\名单.txt", false), ("ADDNAMELIST C:名单.txt", false), ("ADDNAMELIST \\\\别的电脑\\共享\\名单.txt", false),
            ("SAVEVALUE \"a\\.. \\..\\..\\b.txt\" 段 键 1", false), ("<进去/@进去>", true), ("说一句 /@页>", true), ("GIVEGOLD 100", true) })
            check("认得出哪些路径跑到外面：" + line, (EngineHost.StayInside(line) == line) == inside, EngineHost.StayInside(line));
    }

    /// <summary>编码认不准的一个字节都不能动，认得准的转完要能一字不差地转回去。</summary>
    private static void Codings(string server, string database, Action<string, bool, string> check)
    {
        Encoding gbk = Encoding.GetEncoding(936), big5 = Encoding.GetEncoding(950), utf8 = new UTF8Encoding(false);
        string file = Path.Combine(server, "Envir", "NPCs", "普通.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.Copy(Path.Combine(database, "Server.MirDB"), Path.Combine(server, "Server.MirDB"));
        string[] simple = ["[@MAIN]", "#SAY", "欢迎来到比奇城，这里卖武器和药水。", "<买东西/@买>", "[@买] ", "#SAY", "你想买什么？看看我的货吧。"];
        string traditional = "[@MAIN]\r\n#SAY\r\n歡迎來到比奇城，這裡賣武器和藥水。\r\n<買東西/@買>\r\n[@買] \r\n#SAY\r\n你想買什麼？\r\n";
        byte[] mixed = [.. utf8.GetBytes(string.Join("\r\n", simple[..3]) + "\r\n"), .. gbk.GetBytes(simple[3] + "\r\n"), .. utf8.GetBytes(string.Join("\r\n", simple[4..]) + "\r\n")];

        foreach (var (name, bytes, line) in new[] { ("两种编码混着", mixed, 4), ("繁体", big5.GetBytes(traditional), 0), ("很短的繁体", big5.GetBytes("[@MAIN] \r\n#SAY\r\n功能\r\n"), 0), ("韩文", Encoding.GetEncoding(949).GetBytes("[@MAIN] \r\n#SAY\r\n안녕하세요 무엇을 도와드릴까요\r\n"), 0),
            ("西文", Encoding.GetEncoding(1252).GetBytes("[@MAIN] \r\n#SAY\r\nBienvenue à la forêt, qu'est-ce que vous désirez ?\r\n"), 0), ("断了半个字", [.. gbk.GetBytes(string.Join("\r\n", simple)), 0xC4], 0) })
        {
            File.WriteAllBytes(file, bytes);
            var result = Scanner.Scan(server);
            var told = result.Findings.FirstOrDefault(f => f.Id == "101");
            check($"{name}：要报，不替他改", told != null && !result.Findings.Any(Fixer.Can) && Fixer.Preview(result).Count == 0 && Fixer.Apply(result) == "", string.Join("；", result.Findings.Select(f => f.Id + f.What)));
            check($"{name}：文件一个字节没动", File.ReadAllBytes(file).SequenceEqual(bytes) && Directory.GetDirectories(server).Length == 1, "");
            if (line > 0) check($"{name}：说得出是哪几行", told!.Line == line && told.What.Contains($"第 {line} 行"), told!.What);
        }

        // 整个都是简体老编码的，转完再转回去一字不差
        foreach (string text in new[] { string.Join("\r\n", simple), string.Join("\n", simple) + "\n", string.Join("\r\n", simple).Replace("比奇", "喆奇") + string.Concat(Enumerable.Repeat("\r\n多说几句话凑够字数，免得一个生僻字就认不准了。", 4)) })
        {
            File.WriteAllBytes(file, gbk.GetBytes(text));
            var result = Scanner.Scan(server);
            var changes = Fixer.Preview(result);
            check("转编码会举几行例子给人看", changes.Any(c => c.Example && (c.After.Contains("欢迎来到") || c.After.Contains("多说几句"))), string.Join("；", changes));
            string backup = Fixer.Apply(result);
            check("转完能一字不差地转回去", gbk.GetBytes(File.ReadAllText(file, new UTF8Encoding(false, true)).Replace("[@买]", "[@买] ")).SequenceEqual(gbk.GetBytes(text)) && File.ReadAllBytes(Path.Combine(backup, "Envir", "NPCs", "普通.txt")).SequenceEqual(gbk.GetBytes(text)), backup);
            check("文件夹里没有留下半截文件", Directory.GetFiles(Path.GetDirectoryName(file)!).Length == 1, "");
            Directory.Delete(backup, true);
        }
    }

    /// <summary>别的程序占着的文件跳过，说一声，别的照查。</summary>
    private static void Busy(string server, Action<string, bool, string> check)
    {
        Samples.Write(server, "NPCs\\普通.txt", ["[@MAIN]", "#INSERT [NPCs/占着.txt]", "[@领] ", "#ACT", "GIVEGOLD 1"]);
        Samples.Write(server, "NPCs\\占着.txt", ["[@别的]", "#SAY", "你好"]);
        using (new FileStream(Path.Combine(server, "Envir", "NPCs", "占着.txt"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var result = Scanner.Scan(server);
            check("占着的文件说一声，别的照查", result.Notes.Any(n => n.Contains("占着.txt") && n.Contains("读不了")) && result.Findings.Any(f => f.Id == "104") && result.Findings.All(f => f.Id != "102"), string.Join("；", result.Notes.Concat(result.Findings.Select(f => f.Id + f.What))));
        }
        string file = Path.Combine(server, "Envir", "NPCs", "普通.txt");
        byte[] original = File.ReadAllBytes(file);
        var found = Scanner.Scan(server);
        string said;
        using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read)) said = OperatingSystem.IsWindows() ? Refuses(() => Fixer.Apply(found)) : "都还是原来的样子";
        check("写不进去就不改，脚本还是原来的", said.Contains("原来的样子") && File.ReadAllBytes(file).SequenceEqual(original), said);
        File.WriteAllBytes(Path.Combine(server, "Envir", "很大.txt"), new byte[20_000_001]);
        check("太大没看的也要说", Scanner.Scan(server).Notes.Any(n => n.Contains("很大.txt")), "");
    }

    /// <summary>几个文件用 #INSERT 绕成一圈，也要查到，还要说出绕圈了。</summary>
    private static void Circles(string root, Action<string, bool, string> check)
    {
        string[] bad = ["[@领] ", "#ACT", "GIVEGOLD 1"];
        foreach (var (name, files) in new (string, (string, string)[])[] { ("自己引用自己", [("甲", "甲")]), ("两个互相引用", [("甲", "乙"), ("乙", "甲")]), ("三个绕一圈", [("甲", "乙"), ("乙", "丙"), ("丙", "甲")]) })
        {
            string server = Path.Combine(root, name);
            foreach (var (from, to) in files) Samples.Write(server, $"NPCs\\{from}.txt", ["[@MAIN]", "#SAY", "你好", $"#INSERT [NPCs/{to}.txt]", .. bad]);
            var found = Scanner.Scan(server).Findings;
            check($"{name}：每个文件都查到了", files.All(f => found.Any(x => x.Id == "104" && x.File.EndsWith($"\\{f.Item1}.txt"))), string.Join("；", found.Select(f => f.File + f.Id)));
            check($"{name}：说出来是绕圈", found.Any(f => f.Id == "102" && f.What.Contains("循环引用") && f.Fix.Contains("绕了一圈")), string.Join("；", found.Select(f => f.What)));
        }
    }

    private static void Reports(string root, string database, Action<string, bool, string> check)
    {
        string server = Path.Combine(root, "服务端");
        Samples.Write(server, "NPCs\\普通.txt", ["[@MAIN]", "#SAY", "你好"]);
        File.Copy(Path.Combine(database, "Server.MirDB"), Path.Combine(server, "Server.MirDB"));
        var clean = Scanner.Scan(server);
        var (title, text) = Report.Conclusion(clean);
        check("没查出来不能说没有问题", title == "没查出问题" && text.Contains("不等于"), title + text);
        string page = Report.Html(clean);
        check("报告里写明查不到什么", Limits.All.All(l => page.Contains(l.What)), "");

        Samples.Write(server, "NPCs\\普通.txt", ["[@MAIN]", "#IF", "CHECKGOLD 100", "#ACT", "GIVEGOLD 100", "#IF", "CHECKGOLD >= 10", "#ACT", "TAKEGOLD 10", "GIVEGOLD 100", "LOCALMESSAGE \"<script>alert(1)</script>\" 红字"]);
        var found = Scanner.Scan(server);
        string file = Report.Write(found, Path.Combine(root, "结果", "报告"));
        string html = File.ReadAllText(file);
        check("报告写成网页", file.EndsWith("报告.html") && html.StartsWith("<!DOCTYPE html>"), file);
        check("脚本里的尖括号不会变成网页代码", !html.Contains("<script") && html.Contains("&lt;script&gt;"), "");
        check("报告不用联网", !html.Contains("http://") && !html.Contains("https://"), "");
        check("严重的排在最前面", found.Findings[0].Severity == Severity.严重 && Report.Conclusion(found).Title.Contains("严重"), "");
        check("默认放在服务端旁边，不放进去", Path.GetDirectoryName(Report.DefaultOutput(server)) == root, Report.DefaultOutput(server));
    }
}
