using System.Reflection;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(267, "补充开服与管理窗口状态检查")]
    public static async Task<string> WorldStartup(string root, string evidence, CancellationToken token)
    {
        var results = new List<string>();
        string folder = Path.Combine(evidence, "开服资料");
        foreach (string part in new[] { "world", "editor", "recover", "fresh" })
        {
            string path = Path.Combine(folder, part);
            await using var lab = new Lab(root, path);
            await lab.Start(Lab.FirstPort, token, "storage-startup-" + part);
            results.AddRange(File.ReadAllLines(Path.Combine(path, "核对.txt")));
        }
        File.WriteAllLines(Path.Combine(folder, "汇总.txt"), results);
        int failed = results.Count(line => !line.StartsWith("通过 "));
        Check.That(failed == 0 && results.Count > 0, $"有 {failed} 项未通过，详见本机记录");
        return $"完成 {results.Count} 项首开、恢复、拒写和账号窗口状态检查";
    }

    private static void StartupChecks(Envir world, string part, List<string> lines)
    {
        string database = Envir.DatabasePath;
        string account = Envir.AccountPath;
        var messages = MessageQueue.Instance.MessageLog;
        byte[] original = File.ReadAllBytes(database);
        bool Reported() => messages.Any(text => text.Contains(Path.GetFileName(database)) &&
            text.Contains("恢复") && text.Contains("备份"));

        if (part == "world")
        {
            string[] evidence =
            [
                account,
                Path.Combine(Settings.GuildPath, "0.mgd"),
                Path.Combine(Envir.DatabaseBackUpPath, "Database 2026-01-01 00-00-00.bak"),
                Path.Combine(Envir.AccountsBackUpPath, "Accounts 2026-01-01 00-00-00", Path.GetFileName(database))
            ];
            foreach (string file in evidence)
            {
                string title = Path.GetFileName(Path.GetDirectoryName(file)) + "/" + Path.GetFileName(file);
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                Check.That(!File.Exists(file), "样本目录不干净");
                byte[] prior = [17, 28, 39];
                File.WriteAllBytes(file, prior);
                File.Delete(database);
                var edit = new Envir();
                RecordContinuity(lines, title + " 读库", () =>
                {
                    messages.Clear();
                    Check.That(!edit.LoadDB() && !File.Exists(database) && Reported(), "读取未正确拒绝或没有说明恢复办法");
                });
                File.Delete(database);
                RecordContinuity(lines, title + " 保存", () =>
                {
                    var other = new Envir();
                    messages.Clear();
                    other.SaveDB();
                    Check.That(!File.Exists(database) && Reported() && File.ReadAllBytes(file).SequenceEqual(prior),
                        "未阻止空库落盘或旧记录被覆盖");
                });
                File.WriteAllBytes(database, original);
                RecordContinuity(lines, title + " 重新读取", () =>
                {
                    edit.SaveDB();
                    Check.That(File.ReadAllBytes(database).SequenceEqual(original),
                        "读取失败的编辑窗口覆盖了刚恢复的世界库");
                    Check.That(edit.LoadDB() && edit.MapInfoList.Count != 0, "有效的恢复库不能重新读取");
                });
                File.Delete(file);
                File.WriteAllBytes(database, original);
            }
            return;
        }

        if (part == "editor")
        {
            // 使用与 M2 关窗相同的入口。旧版直接提交修改。
            static bool Finish(Envir env)
            {
                var finish = typeof(Envir).GetMethod("TryFinishAccountEdit", BindingFlags.Instance | BindingFlags.Public);
                return finish == null ? env.TrySaveEditedAccounts() : (bool)finish.Invoke(env, null)!;
            }

            RecordContinuity(lines, "空目录关闭", () =>
            {
                messages.Clear();
                Check.That(Finish(new Envir()) && !File.Exists(account) && !messages.Any(x => x.Contains("存档报警")),
                    "新服仅查看账号就发生写入或报警");
            });
            if (!File.Exists(account)) world.SaveAccounts();
            byte[] saved = File.ReadAllBytes(account);
            DateTime stamp = File.GetLastWriteTimeUtc(account);
            RecordContinuity(lines, "有档未读取关闭", () =>
            {
                messages.Clear();
                Check.That(Finish(new Envir()) && File.ReadAllBytes(account).SequenceEqual(saved) &&
                    File.GetLastWriteTimeUtc(account) == stamp && !messages.Any(x => x.Contains("存档报警")),
                    "查看未读取的账号列表触发提交或报警");
            });
            RecordContinuity(lines, "未读取但有编辑", () =>
            {
                var view = new Envir();
                view.AccountList.Add(new AccountInfo { Index = 1, AccountID = "QaEdited" });
                Check.That(!Finish(view) && File.ReadAllBytes(account).SequenceEqual(saved),
                    "未读取时的修改不应伪报成功");
            });
            RecordContinuity(lines, "读取失败的窗口", () =>
            {
                var view = new Envir();
                File.WriteAllBytes(account, [1, 2]);
                try
                {
                    bool rejected = false;
                    try { view.LoadAccounts(); }
                    catch (Exception ex) when (ex is IOException or InvalidDataException) { rejected = true; }
                    Check.That(rejected && !Finish(view) && File.ReadAllBytes(account).Length == 2, "失败状态未拦截");
                }
                finally { File.WriteAllBytes(account, saved); }
            });
            RecordContinuity(lines, "正常读取和修改", () =>
            {
                world.LoadAccounts();
                world.LoadGuilds();
                world.NextAccountID++;
                Check.That(Finish(world) && BitConverter.ToInt32(File.ReadAllBytes(account), 8) == world.NextAccountID,
                    "正常编辑未提交");
            });
            return;
        }

        Settings.Multithreaded = false;
        void Boot(bool expected)
        {
            messages.Clear();
            var thread = typeof(Envir).GetField("_thread", BindingFlags.NonPublic | BindingFlags.Instance)!;
            world.Start();
            try
            {
                Check.That(SpinWait.SpinUntil(() => thread.GetValue(world) == null || world.NetworkListening,
                    TimeSpan.FromSeconds(25)), "启动检查超时");
                Check.That(world.NetworkListening == expected && world.Running == expected, "启动状态不符");
                if (!expected) Check.That(Reported(), "没有说明世界库的恢复办法");
            }
            finally { world.Stop(); }
        }

        if (part == "recover")
        {
            world.SaveAccounts();
            byte[] saved = File.ReadAllBytes(account);
            File.Delete(database);
            RecordContinuity(lines, "先检查再开服", () =>
            {
                Boot(false);
                Check.That(!File.Exists(database) && File.ReadAllBytes(account).SequenceEqual(saved), "拒开后存档被改动");
            });
            File.WriteAllBytes(database, original);
            RecordContinuity(lines, "原库恢复后重新启动", () => Boot(true));
        }
        else if (part == "fresh")
        {
            RecordContinuity(lines, "空目录首次初始化", () =>
            {
                File.Delete(database);
                Check.That(new Envir().LoadDB() && File.Exists(database), "首次建库受阻");
            });
            File.WriteAllBytes(database, original);
            RecordContinuity(lines, "新区配置地图后启动", () =>
            {
                Boot(true);
                Check.That(File.Exists(account), "未初始化新区账号库");
            });
        }
        else throw new InvalidOperationException("未登记的开服检查");
    }
}
