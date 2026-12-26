using System.Diagnostics;
using System.Text;

namespace GomImportCheck.Tests;

/// <summary>
/// 压力样例：很多脚本、很多爆率、编码混乱、大小写对不上、缺文件、坏行、怪文件。全部是程序生成的，不含任何版本里的内容。
/// 埋了多少个问题是知道的，扫完要一个不少地报出来。
/// </summary>
internal static class Stress
{
    public sealed record Planted(int Commands, int Checks, int Calls, int Pages, int Items, int DropItems, int DropLines, int Encrypted, int Spawns, int Scripts, int DropFiles);

    public static Planted Create(string root, int scripts, int monsters, int dropsEach)
    {
        var random = new Random(7);
        string envir = Path.Combine(root, "MirServer", "Mir200", "ENVIR"), db = Path.Combine(root, "MirServer", "mud2", "db");
        foreach (string folder in new[] { "market_def", "Npc_Def", "monitems", "questdiary/公共", "MAPQUEST_DEF" }) Directory.CreateDirectory(Path.Combine(envir, folder));
        Directory.CreateDirectory(db);
        Encoding[] encodings = [Samples.Gbk, Samples.Utf8, new UTF8Encoding(true), Encoding.Unicode];
        int written = 0;
        void Put(string name, string text, Encoding? encoding = null)
        {
            string path = Path.Combine(envir, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var use = encoding ?? encodings[written++ % encodings.Length];
            // 换行也混着来：\r\n、\n、\r
            string end = (written % 7) switch { 0 => "\n", 1 => "\r", _ => "\r\n" };
            File.WriteAllBytes(path, [.. use.GetPreamble(), .. use.GetBytes(text.Replace("\n", end))]);
        }

        const int items = 3000, maps = 200, shared = 200;
        File.WriteAllText(Path.Combine(db, "stditems.csv"), "Idx,Name,StdMode,Shape,Looks,DuraMax,Price\r\n" + string.Concat(Enumerable.Range(0, items).Select(i => $"{i},压测物品{i}号,{(i % 3 == 0 ? 0 : 5)},1,{i % 500},1000,10\r\n")), Samples.Gbk);
        File.WriteAllText(Path.Combine(db, "MONSTER.csv"), "Name,Race,Appr,Lvl,Exp,HP,WALK_SPD,ATTACK_SPD\r\n" + string.Concat(Enumerable.Range(0, monsters).Select(i => $"压测怪{i}号,81,{i % 300},10,10,100,1000,2000\r\n")), Samples.Gbk);
        Put("mapinfo.TXT", string.Concat(Enumerable.Range(0, maps).Select(i => $"[Y{i} 压测图{i} 0] {(i % 2 == 0 ? "DARK" : "")}\n")) + string.Concat(Enumerable.Range(0, 3000).Select(i => $"y{i % maps} {i % 90 + 1},{i % 80 + 1} -> Y{(i * 7) % maps} 10,10\n")));
        int spawns = 0;
        Put("mongen.txt", string.Concat(Enumerable.Range(0, 10000).Select(i => i % 1000 == 5 ? $"Y{i % maps} 坏坐标 {spawns++} 压测怪1号 5 1 1\n" : $"y{i % maps} {i % 90 + 1} {i % 80 + 1} 压测怪{i % monsters}号 10 {i % 9 + 1} {i % 30 + 1}\n")));
        Directory.CreateDirectory(Path.Combine(root, "MirServer", "Mir200", "MAP"));
        for (int i = 0; i < maps; i++) File.WriteAllBytes(Path.Combine(root, "MirServer", "Mir200", "MAP", $"{(i % 2 == 0 ? "y" : "Y")}{i}.MAP"), ImportSamples.Map(100, 100));
        Put("startpoint.txt", "y0 50 50 0 10 0 0 0\n");

        // 公共页面八个一组互相调用，绕成圈
        static int Next(int i) => i / 8 * 8 + (i % 8 + 1) % 8;
        for (int i = 0; i < shared; i++)
            Put($"questdiary/公共/Shared{i}.TXT", $"[@公共{i}]\n{{\n#IF\nRANDOM 3\n#ACT\nSENDMSG 5 公共{i}号\n#CALL [\\公共\\shared{Next(i)}.txt] @公共{Next(i)}\n}}\n");

        int commands = 0, checks = 0, calls = 0, pages = 0, missingItems = 0, encrypted = 0;
        var merchants = new StringBuilder();
        for (int i = 0; i < scripts; i++)
        {
            string name = $"压测{(i % 50 == 0 ? " 带空格" : "")}店{i}";
            merchants.Append($"{(i % 50 == 0 ? $"\"{name}\"" : name)} y{i % maps} {i % 90 + 1} {i % 80 + 1} 店主{i} 0 {i % 100} 0\n");
            if (i % 97 == 13)
            {
                var noise = new byte[4000];
                random.NextBytes(noise);
                File.WriteAllBytes(Path.Combine(envir, "market_def", $"{name}-Y{i % maps}.txt"), noise);
                encrypted++;
                continue;
            }
            var text = new StringBuilder($"%100\n+5\n[@main]\n欢迎来到{i}号店，<$USERNAME>\\\n<买/@buy> <领奖/@领奖{i}> <说话/@聊天>\\\n<离开/@exit>\n[@buy]\n看看。\n[goods]\n");
            for (int g = 0; g < 10; g++) text.Append($"压测物品{random.Next(items)}号 100 1\n");
            text.Append($"[@领奖{i}]\n#IF\nCHECKLEVELEX > {i % 60}\nCHECKITEM 压测物品{i % items}号 1\n");
            if (i % 11 == 3) { text.Append("NOSUCHCHECK 1 2\n"); checks++; }
            text.Append($"#ACT\nTAKE 压测物品{i % items}号 1\nGIVE 压测物品{(i + 1) % items}号 1\nSENDMSG 6 恭喜 %s\nINC P1 1\nMOV S1 你好\n");
            if (i % 5 == 1) { text.Append("NOSUCHCMD 1 2 3\n"); commands++; }
            if (i % 13 == 2) { text.Append($"GIVE 不存在的物品{i} 1\n"); missingItems++; }
            // 大小写故意和硬盘上的不一样
            text.Append($"#CALL [\\公共\\sHaReD{i % shared}.txt] @公共{i % shared}\n");
            if (i % 17 == 4) { text.Append($"#CALL [\\没有这个文件{i}.txt] @没有\n"); calls++; }
            if (i % 19 == 5) { text.Append("GOTO @没有这一页\n"); pages++; }
            text.Append("BREAK\n#ELSESAY\n条件不够\\\n");
            text.Append("[@聊天]\n");
            for (int line = 0; line < 20; line++) text.Append($"这是第{line}句话，没什么意思，凑长度用的 {{红字/FCOLOR=249}} <$LEVEL>\\\n");
            Put($"market_def/{(i % 2 == 0 ? name : name.ToUpperInvariant())}-{(i % 3 == 0 ? "y" : "Y")}{i % maps}.txt", text.ToString());
        }
        Put("MERCHANT.TXT", merchants.ToString());

        int dropItems = 0, dropLines = 0;
        for (int m = 0; m < monsters; m++)
        {
            var text = new StringBuilder();
            for (int d = 0; d < dropsEach; d++)
            {
                if (d % 100 == 50) { text.Append($"1/10 掉不出来的{m}_{d}\n"); dropItems++; }
                else if (d % 100 == 70) { text.Append("一百分之一 压测物品1号\n"); dropLines++; }
                else text.Append($"1/{random.Next(1, 5000)}{(d % 4 == 0 ? "\t" : " ")}压测物品{random.Next(items)}号{(d % 10 == 0 ? "   " : "")}\n");
            }
            Put($"monitems/压测怪{m}号.{(m % 2 == 0 ? "txt" : "TXT")}", text.ToString());
        }

        // 怪文件：不许卡住，不许整个停下来
        Put("market_def/怪一-Y1.txt", "[@main]\n" + new string('<', 200_000) + "\n" + string.Concat(Enumerable.Repeat("<Text:", 30_000)) + "\n" + string.Concat(Enumerable.Repeat("{a/", 30_000)) + "\n", Samples.Gbk);
        Put("market_def/怪二-Y1.txt", "[@main]\n#IF\n" + string.Concat(Enumerable.Repeat("EQUAL ", 40_000)) + "\n#ACT\nSENDMSG 6 " + new string('字', 100_000) + "\nGIVE \"\"\" \" \"\n", Samples.Gbk);
        Put("market_def/怪三-Y1.txt", "[@main\n[@\n[]\n#IF\n#\n##IF\n#ACT\n#ACT #IF\nGOTO\nGIVE\nSET\nSET [\nMOV\nINC P\n<$STR(\n", Samples.Gbk);
        Put("market_def/怪四-Y1.txt", string.Concat(Enumerable.Range(0, 5000).Select(i => $"[@页{i}]\n#IF\nRANDOM 2\n#ACT\nGOTO @页{(i + 1) % 5000}\n")), Samples.Gbk);
        Put("market_def/空的-Y1.txt", "");
        Put("monitems/坏括号.txt", "#CHILD 1/2 RANDOM\n(\n(\n1/2 压测物品1号\n#CALL\n#CALL [] @\n#CHILD\n", Samples.Gbk);
        Put("monitems/绕圈.txt", "#CALL [\\绕圈.txt] @圈\n", Samples.Gbk);
        Put("questdiary/绕圈.txt", "[@圈]\n{\n1/2 压测物品1号\n#CALL [\\绕圈.txt] @圈\n}\n", Samples.Gbk);
        Put("ShopItemList.txt", string.Concat(Enumerable.Range(0, 2000).Select(i => $"{i % 6} 压测物品{i}号 1 {i + 1}|0 0 0 说明{i}\n")));
        Put("MakeItem.txt", string.Concat(Enumerable.Range(0, 500).Select(i => $"[压测物品{i}号]\n压测物品{i + 1}号 1\n")));
        return new(commands, checks, calls, pages, missingItems, dropItems, dropLines, encrypted, spawns, scripts - encrypted, monsters);
    }

    public static void Run(string root, int scripts, int monsters, int dropsEach, int limitSeconds, Action<string, bool, string> check)
    {
        var planted = Create(root, scripts, monsters, dropsEach);
        var watch = Stopwatch.StartNew();
        var result = Scanner.Scan(root);
        double seconds = watch.Elapsed.TotalSeconds;
        void Same(string what, int wanted, int got) => check("压测：" + what, wanted == got, $"埋了 {wanted}，报了 {got}");
        int No(string name, string category) => result.Findings.Count(f => f.Outcome == Outcome.No && f.Name == name && f.Category == category);
        Same("不认识的命令", planted.Commands, No("NOSUCHCMD", "命令"));
        Same("不认识的条件", planted.Checks, No("NOSUCHCHECK", "检测"));
        Same("调用的文件不存在", planted.Calls, result.Findings.Count(f => f.Name == "#CALL" && f.Outcome == Outcome.No && f.Before.Contains("没有这个文件")));
        Same("大小写不一样的调用都找得到", 0, result.Findings.Count(f => f.Name == "#CALL" && f.Outcome == Outcome.No && f.Before.Contains("sHaReD")));
        Same("跳去的页面不存在", planted.Pages, result.Missing.Count(m => m.Name.Contains("没有这一页")));
        Same("脚本里的物品不存在", planted.Items, result.Missing.Count(m => m.Name.StartsWith("不存在的物品")));
        Same("爆率里的物品不存在", planted.DropItems, result.Missing.Count(m => m.Name.StartsWith("掉不出来的")));
        Same("爆率坏行", planted.DropLines, result.BadLines.Count(b => b.Text.Contains("一百分之一")));
        Same("刷怪坏行", planted.Spawns, result.BadLines.Count(b => b.Text.Contains("坏坐标")));
        Same("加密脚本", planted.Encrypted, result.Encrypted.Count(e => e.Name.Contains("压测")));
        int own = result.Output.Keys.Count(k => k.StartsWith("Envir/NPCs/", StringComparison.OrdinalIgnoreCase) && k.Contains("压测"));
        Same("脚本一个不少", planted.Scripts, own);
        Same("爆率文件一个不少", planted.DropFiles, result.Output.Keys.Count(k => k.StartsWith("Envir/Drops/压测怪", StringComparison.OrdinalIgnoreCase)));
        check("压测：改好的脚本引擎载入没有报错", !result.LoadProblems.Any(p => p.File.Contains("压测")), string.Join("；", result.LoadProblems.Where(p => p.File.Contains("压测")).Take(5)));
        check("压测：没有乱码", !result.Output.Values.Any(t => t.Contains('\uFFFD')), "");
        check($"压测：{limitSeconds} 秒内扫完", seconds < limitSeconds, $"用了 {seconds:0.0} 秒");
        string maps = result.Output["导入用/MapInfo.txt"], spawns = result.Output["导入用/MonGen.txt"];
        check("压测：地图大小写统一了", !maps.Contains("\r\ny") && !maps.Contains("-> y") && maps.Contains("STARTZONE(Y0,") && !spawns.Contains("\r\ny") && !result.Output["导入用/NPC.csv"].Contains(",y"), "");
        watch.Restart();
        string saved = Report.Write(result, Path.Combine(Path.GetDirectoryName(root)!, "压测结果"));
        Console.WriteLine($"压测：{scripts:N0} 个脚本、{monsters * dropsEach:N0} 行爆率，扫描 {seconds:0.0} 秒，写报告 {watch.Elapsed.TotalSeconds:0.0} 秒（{new FileInfo(saved).Length / 1024:N0} KB）");
    }
}
