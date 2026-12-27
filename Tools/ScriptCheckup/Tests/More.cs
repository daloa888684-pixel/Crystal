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
        // 自己是 NPC、又有一页被别的脚本叫的，两边都要查
        string both = Path.Combine(work, "两边用");
        Samples.Write(both, "NPCs\\商人.txt", ["[@换天]", "#ACT", "LOCALMESSAGE \"换天\" System", "[@MAIN]", "#SAY", "<买/@买,100>", "[@买]", "#ACT", "TAKEGOLD <$PARAM1>", "GIVEEXP 100"]);
        Samples.Write(both, "NPCs\\00Default.txt", ["[@_Login]", "#ACT", "CALLEX NPCs/商人.txt @换天"]);
        var shared = Scanner.Scan(both).Findings;
        check("又是 NPC 又被别人叫的也查到", shared.Any(f => f.Id == "216" && f.Severity == Severity.严重 && !f.What.Contains("没有入口")) && shared.All(f => f.Id != "505"), string.Join("；", shared.Select(f => f.Id + f.What)));
    }

    /// <summary>
    /// 随手乱拼的页，凡是假玩家真能白拿的，都要报出来。办法和界面编辑器的测试一样：连点三次，看后两次还赚不赚。
    /// ROUNDS 是拼多少页，SEED 换一批。
    /// </summary>
    public static void Clicking(string work, Action<string, bool, string> check)
    {
        int rounds = int.TryParse(Environment.GetEnvironmentVariable("ROUNDS"), out int asked) ? asked : 1500;
        var random = new Random(int.TryParse(Environment.GetEnvironmentVariable("SEED"), out int seed) ? seed : 11);
        string[] checks = ["CHECKGOLD >= 100", "CHECKGOLD < 100", "CHECKGOLD > 99", "NOT CHECKGOLD >= 100", "CHECKGOLD >= 50", "CHECKGOLD >= 200", "CHECKGOLD 100", "CHECKCREDIT >= 10", "CHECKCREDIT < 10", "CHECK [500] 0", "CHECK [500] 1", "LEVEL >= 1", "LEVEL > 50"];
        string[] acts = ["TAKEGOLD 100", "TAKEGOLD 100", "TAKEGOLD 50", "TAKECREDIT 10", "GIVEGOLD 100", "GIVEGOLD 60", "GIVECREDIT 10", "GIVECREDIT 5", "SET [500] 1", "SET [500] 0", "BREAK", "LOCALMESSAGE \"好\" System"];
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
        var told = Scanner.Scan(server).Findings.Where(f => f.Id is "203" or "216" or "222" or "224").ToLookup(f => f.File);
        uint[] golds = [0, 1, 49, 50, 99, 100, 150, 200, 1000], credits = [0, 5, 9, 10, 1000];
        int free = 0, warned = 0;
        var missed = new List<string>();
        using (var engine = new EngineHost())
            for (int n = 0; n < rounds; n++)
            {
                bool gain = false;
                var page = engine.Prepare(pages[n]);
                foreach (uint gold in golds)
                    foreach (uint credit in credits)
                    {
                        if (gain) break;
                        // 第一次可能是正当领的，看后面两次还赚不赚
                        var first = engine.Rehearse(page, gold, credit, 1);
                        var last = engine.Rehearse(page, first.Gold, first.Credit, 2, fresh: false);
                        gain = last.Gold >= first.Gold && last.Credit >= first.Credit && last != first;
                    }
                bool said = told[$"Envir\\NPCs\\乱{n}.txt"].Any();
                if (gain) free++;
                if (said) warned++;
                if (gain && !said) missed.Add(string.Join(" / ", pages[n]));
            }
        check("真能白拿的页都要报", missed.Count == 0, $"漏了 {missed.Count} 页：\n" + string.Join("\n", missed.Take(5)));
        Console.WriteLine($"乱拼 {rounds} 页，真能白拿的 {free} 页，一共报了 {warned} 页");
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
        check("列出来的和改的一样多", changes.Count == 5, string.Join("；", changes.Select(c => $"{c.Line} {c.Before}→{c.After}")));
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

        Samples.Write(server, "NPCs\\普通.txt", ["[@MAIN]", "#IF", "CHECKGOLD 100", "#ACT", "GIVEGOLD 100", "LOCALMESSAGE \"<script>alert(1)</script>\" 红字"]);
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
