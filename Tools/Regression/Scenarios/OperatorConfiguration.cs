using Server;
using Server.MirEnvir;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(272, "管理配置和角色会话检查")]
    public static async Task<string> OperatorConfiguration(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        var results = new List<string>();
        foreach (bool configured in new[] { false, true })
        {
            string profile = configured ? "operator-custom" : "operator-default";
            string folder = Path.Combine(evidence, profile);
            await using var lab = new Lab(root, folder);
            await lab.Start(port, token, profile);
            using var first = await Join(1, port, true, token);
            using var second = await Join(2, port, true, token);
            await lab.RequestConfiguration(port, "operator-review", "QA-OPERATOR-OK", token);
            await Task.WhenAll(first.Ping(token), second.Ping(token));
            await lab.Stop();
            Check.That(lab.ExitCode(port) == 0, "管理配置检查停服异常");
            results.AddRange(File.ReadAllLines(Path.Combine(folder, "核对.txt")));
            var log = File.ReadAllLines(Path.Combine(folder, $"server-{port}.log"));
            int notices = log.Count(x => x.Contains("【管理配置】") && x.Contains("Setup.ini") && x.Contains("已禁用"));
            results.Add((notices == (configured ? 0 : 1) ? "通过 " : "失败 ") +
                (configured ? "正常配置开服" : "管理配置开服提示"));
            // 只编辑隔离区的配置，真实停服、换进程和角色重登。临时内容不输出。
            string file = Path.Combine(lab.NodeDirectory(port), "Configs", "Setup.ini");
            string setting = configured ? "   " : Guid.NewGuid().ToString("N");
            var setup = new InIReader(file);
            setup.Write("General", "GMPassword", setting);
            int line = Array.FindIndex(File.ReadAllLines(file), v => v.StartsWith("GMPassword=")) + 1;
            Check.That(line > 0, "隔离设置未写入");
            await lab.Start(port, token, "resume-node");
            using (var returned = await Join(1, port, false, token))
            using (var peer = await Join(2, port, false, token))
                await Task.WhenAll(returned.Ping(token), peer.Ping(token));
            await lab.Stop();
            Check.That(lab.ExitCode(port) == 0, "管理配置重启后未正常停止");
            var again = File.ReadAllLines(Path.Combine(folder, $"server-{port}-reopen.log"));
            var warnings = again.Where(msg => msg.Contains("【管理配置】")).ToArray();
            bool correct = configured
                ? warnings.Length == 1 && warnings[0].Contains($"第 {line} 行") && warnings[0].Contains("已禁用")
                : warnings.Length == 0 && !again.Any(msg => msg.Contains(setting));
            results.Add((correct ? "通过 " : "失败 ") + profile + " 重启后开服检查");
            results.Add((new InIReader(file).ReadExisting("General", "GMPassword") == setting ? "通过 " : "失败 ") +
                profile + " 保留旧配置");
        }
        File.WriteAllLines(Path.Combine(evidence, "管理检查.txt"), results);
        int bad = results.Count(line => !line.StartsWith("通过 "));
        Check.That(bad == 0 && results.Count == 17, $"管理配置 {results.Count} 项中有 {bad} 项未通过");
        return $"双端核对 {results.Count} 项管理配置、状态清理、正常权限及开服日志";
    }

    internal static void InspectOperator(Envir world, string report, bool configured)
    {
        List<string> rows = [];
        void Record(string name, bool ok) => rows.Add((ok ? "通过 " : "失败 ") + name);
        lock (world.Connections)
        {
            var a = world.GetCharacterInfo("QaRole001").Player;
            var b = world.GetCharacterInfo("QaRole002").Player;
            var current = Settings.GMPassword;
            var temp = Guid.NewGuid().ToString("N");
            try
            {
                if (!configured)
                {
                    Record("缺项保持缺项", !File.ReadLines("Configs/Setup.ini").Any(l => l.StartsWith("GMPassword=")));
                    foreach (var (label, value) in new[] { ("未设置", current), ("空值", ""), ("空白", "   ") })
                    {
                        Settings.GMPassword = value;
                        a.Chat("@LOGIN");
                        Record(label, !a.GMLogin && !a.IsGM);
                        a.GMLogin = false;
                    }
                    Settings.GMPassword = temp;
                    b.Chat("@LOGIN");
                    bool entered = b.GMLogin;
                    Settings.GMPassword = current;
                    b.Chat(temp);
                    Record("中途关闭", entered && !b.GMLogin && !b.IsGM);
                    Record("管理应答未写入聊天", !MessageQueue.Instance.ChatLog.Any(x => x.Contains(temp)));
                }
                else
                {
                    a.Chat("@LOGIN");
                    Record("正常进入", a.GMLogin && !a.IsGM);
                    a.Chat(current);
                    Record("本次确认完成", a.IsGM && !a.GMLogin);
                    b.Chat("@LOGIN");
                    Settings.GMPassword = temp;
                    b.Chat(current);
                    Record("更新后状态", !b.IsGM && !b.GMLogin);
                    b.Chat("@LOGIN");
                    b.Chat(temp);
                    Record("更新后正常使用", b.IsGM && !b.GMLogin);
                    Record("自定义内容不入聊天", !MessageQueue.Instance.ChatLog.Any(x => x.Contains(temp) || x.Contains(current)));
                }
            }
            finally { Settings.GMPassword = current; }
        }
        File.WriteAllLines(Path.Combine(report, "核对.txt"), rows);
    }
}
