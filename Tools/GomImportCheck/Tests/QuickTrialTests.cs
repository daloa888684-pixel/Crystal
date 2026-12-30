using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using GomImportCheck.Import;

namespace GomImportCheck.Tests;

internal static class QuickTrialTests
{
    internal static string Version(string work)
    {
        string source = ImportSamples.Version(Path.Combine(work, "一键用例"));
        string envir = Path.Combine(source, "Mir200", "Envir");
        void Write(string file, string text) =>
            File.WriteAllText(Path.Combine(envir, file), text.ReplaceLineEndings("\r\n"), Samples.Gbk);
        Write("MapInfo.txt", "[3 样例土城 0]\n");
        Write("StartPoint.txt", "3 30 30 0 5 0 0 0\n");
        Write("MonGen.txt", "3 39 30 样例鸡 1 2 1\n");
        Write("Merchant.txt", "样例店 3 32 30 样例掌柜 0 12 0\n");
        Write("Market_Def/样例店-3.txt", "%100\n+0\n+5\n[@main]\n欢迎。\\\n<购买/@buy> <卖回/@sell>\\\n[@buy]\n请看。\n[@sell]\n请卖。\n[goods]\n木剑 100 1\n样例药 100 1\n");
        Write("GuardList.txt", "");
        return source;
    }

    public static async Task Run(string work, (string File, string[] Args) self, Action<string, bool, string> check)
    {
        string why = "";
        void Check(string name, bool ok) => check("一键转：" + name, ok, ok ? "" : why);
        string root = Directory.CreateDirectory(Path.Combine(work, "一键流程")).FullName;
        string source = Path.Combine(root, "一键用例"), output = Path.Combine(root, "独立结果");
        string page = Path.Combine(output, QuickTrial.ResultFile);
        string Summary() => File.ReadAllText(page);
        QuickFolders.Job Progress() => JsonSerializer.Deserialize<QuickFolders.Job>(File.ReadAllText(Path.Combine(output, "一键转进度.json")))!;
        static string Contents(string folder) => string.Join("|", Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal).Select(f => Path.GetRelativePath(folder, f) + File.GetLastWriteTimeUtc(f).Ticks +
                Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f)))));

        async Task<int> Run(bool resume = false, string? from = null, string? to = null, string? extra = null)
        {
            var start = new ProcessStartInfo(self.File) { UseShellExecute = false, RedirectStandardOutput = true,
                RedirectStandardError = true, StandardOutputEncoding = System.Text.Encoding.UTF8, StandardErrorEncoding = System.Text.Encoding.UTF8,
                CreateNoWindow = true, WorkingDirectory = root };
            foreach (string a in self.Args.Concat([QuickTrial.Argument, "--源", from ?? source, "--输出", to ?? output]))
                start.ArgumentList.Add(a);
            if (resume) start.ArgumentList.Add(QuickTrial.Resume);
            if (extra != null) start.ArgumentList.Add(extra);
            using var process = Process.Start(start)!;
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync().WaitAsync(TimeSpan.FromMinutes(3));
            why = await stderr + await stdout;
            return process.ExitCode;
        }

        Directory.CreateDirectory(source);
        string other = Directory.CreateDirectory(Path.Combine(root, "其他目录")).FullName;
        string old = Path.Combine(other, "原有的.txt");
        File.WriteAllText(old, "保留");
        string saved = Contents(other);
        Check("已有文件的目录拒绝写入", await Run(to: other) == 2 && Contents(other) == saved);
        Check("不借继续接管普通目录", await Run(true, to: other) == 2 && Contents(other) == saved);
        foreach (string name in new[] { "测试服", "正式服", "任意名字" })
        {
            string dir = Directory.CreateDirectory(Path.Combine(root, name)).FullName;
            if (name == "任意名字") File.WriteAllText(Path.Combine(dir, "Server.MirDB"), "自制标志");
            string child = Path.Combine(dir, "另建");
            Check(name + "的子目录也拒绝", await Run(to: child) == 2 && !Directory.Exists(child));
        }
        string emptyTarget = Directory.CreateDirectory(Path.Combine(root, "已建空目录")).FullName;
        Check("只接收新目录名", await Run(to: emptyTarget) == 2 && !Directory.EnumerateFileSystemEntries(emptyTarget).Any());
        string nested = Path.Combine(source, "结果");
        Check("不写入原版内部", await Run(to: nested) == 2 && !Directory.Exists(nested));
        Check("拒绝盛大编号参数", await Run(extra: "--用盛大编号") == 2 && !Directory.Exists(output));
        Check("拒绝混入正式搬入参数", await Run(extra: "--正式") == 2 && !Directory.Exists(output));
        Check("旧入口不触发试跑", !QuickTrial.Handles(["--检查"]) && !QuickTrial.Handles(["--搬入", "--正式"]));

        string bad = Version(Path.Combine(root, "只读检查")), early = Path.Combine(root, "检查中止");
        string missing = Path.Combine(bad, "Mir200", "Envir", "StartPoint.txt");
        File.WriteAllText(missing, "");
        Check("出生点不够时在搬入前说明", await Run(from: bad, to: early) == 1 &&
            File.ReadAllText(Path.Combine(early, QuickTrial.ResultFile)).Contains("出生点") &&
            !Directory.EnumerateDirectories(early, "搬入-*").Any());
        File.Move(Path.Combine(bad, "Mud2", "DB", "Monster.csv"), Path.Combine(bad, "其他数据.dat"));
        Check("缺怪物表时给出表名且不写库", await Run(true, bad, early) == 1 &&
            File.ReadAllText(Path.Combine(early, QuickTrial.ResultFile)).Contains("Monster") &&
            !Directory.EnumerateFiles(early, "Server.MirDB", SearchOption.AllDirectories).Any());
        Check("缺版本时只停在检查", await Run() == 1 && Progress().Step == QuickStep.Check &&
            Summary().Contains("只读检查") && !Directory.Exists(Path.Combine(output, "搬入-1")));
        Check("禁止串到另一个版本", await Run(true, other) == 2 && Progress().Attempt == 1);
        Version(root);
        string shop = Path.Combine(source, "Mir200", "Envir", "Market_Def", "样例店-3.txt");
        File.WriteAllText(shop, File.ReadAllText(shop, Samples.Gbk).Replace("+0\r\n+5", "+19"), Samples.Gbk);
        string original = Contents(source);
        int previous = await Run(true);
        string server = Path.Combine(output, "搬入-2", "测试服");
        Check("补原版后继续，商店不全先停", previous == 1 && Progress().Step == QuickStep.Play &&
            Summary().Contains("商店") && Summary().Contains("正常停服") && !Summary().Contains("打死"));
        Check("保留检查和独立数据库", File.Exists(Path.Combine(output, "检查-2", "报告.html")) &&
            File.Exists(Path.Combine(server, "Server.MirDB")) && !Directory.Exists(Path.Combine(output, "搬入-2", "客户端也要放的地图")));
        if (previous != 1 || Progress().Step != QuickStep.Play) return;

        string configs = Path.Combine(server, "Configs"), setup = Path.Combine(configs, "Setup.ini");
        string main = File.ReadAllText(setup);
        Check("仅回环动态端口，外部接口关闭", main.Contains("IPAddress=127.0.0.47") && main.Contains("Port=0") &&
            main.Contains("StartHTTPService=False") && main.Contains("EnforceDBChecks=True") &&
            File.ReadAllText(Path.Combine(configs, "Recharge.ini")).Contains("Enabled=False") &&
            File.ReadAllText(Path.Combine(configs, "CrossSiege.ini")).Contains("Enabled=False"));
        Check("没有带入程序和压缩包", !Directory.EnumerateFiles(server, "*", SearchOption.AllDirectories)
            .Any(f => Path.GetExtension(f).ToLowerInvariant() is ".exe" or ".dll" or ".rar" or ".zip"));
        using (var held = QuickFolders.Open(source, output, true))
            Check("同一目录不同时试跑", await Run(true) == 2);
        byte[] data = File.ReadAllBytes(setup);
        var date = File.GetLastWriteTimeUtc(setup);
        File.AppendAllText(setup, "\r\n; 已改动");
        Check("配置变更时不启动", await Run(true) == 2 && Progress().Attempt == 2);
        File.WriteAllBytes(setup, data);
        File.SetLastWriteTimeUtc(setup, date);

        string converted = Path.Combine(server, "Envir", "NPCs", "样例店-3.txt");
        string text = File.ReadAllText(converted);
        int types = text.IndexOf("[TYPES]", StringComparison.Ordinal);
        File.WriteAllText(converted, (types < 0 ? text : text[..types]) + "[TYPES]\r\n1\r\n13\r\n");
        string before = Contents(Path.Combine(output, "检查-2"));
        int result = await Run(true);
        string done = Summary();
        Console.WriteLine(why.Trim());
        Check("返回的中文进度可读", why.Contains("已正常停服") && !why.Contains('\uFFFD'));
        string details = File.ReadAllText(Path.Combine(output, "搬入-2", "搬入报告.html"));
        Check("明细只说明本机试开，不重复写脚本", details.Contains("无需操作其他服务端") && !details.Contains("先关掉正式服") &&
            !Directory.Exists(Path.Combine(output, "检查-2", "改好的")));
        Check("只修试走数据，接着用同一批搬入结果", result == 0 && Progress() is { Step: QuickStep.Finished, Batch: 2, Attempt: 3 } &&
            before == Contents(Path.Combine(output, "检查-2")) && !Directory.Exists(Path.Combine(output, "搬入-3")));
        Check("出生走动、对话、买卖对账和击杀", done.Contains("已走到") && done.Contains("样例掌柜") &&
            done.Contains("买入 20，卖回 10") && done.Contains("背包 0→1→0") && done.Contains("打死“样例鸡”"));
        var port = Regex.Match(done, @"127\.0\.0\.47:(\d+)");
        Check("正常停服并释放实际监听端口", done.Contains("已正常停服") && port.Success &&
            !IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(ep =>
                ep.Address.ToString() == "127.0.0.47" && ep.Port == int.Parse(port.Groups[1].Value)));
        Check("手机一页给结论、三项和明细", done.Contains("width=device-width") && done.Contains("基础玩法已走通") &&
            Regex.Matches(Regex.Match(done, "<ol>(.*?)</ol>").Value, "<li>").Count == 3 && done.Contains("查看搬入明细"));
        Check("完成后禁止覆盖", await Run(true) == 2 && await Run() == 2 && done == Summary());
        Check("原版本路径、内容和时间未变", Contents(source) == original);
    }
}