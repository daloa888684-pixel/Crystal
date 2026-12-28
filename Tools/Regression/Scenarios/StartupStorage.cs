using System.Diagnostics;
using System.Reflection;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1423, "开服核对账号和配套存档，原件可读后正常恢复")]
    public static async Task<string> StartupStorage(string root, string evidence, CancellationToken token)
    {
        string path = Path.Combine(evidence, "开服读档");
        await using (var lab = new Lab(root, path)) await lab.Start(Lab.FirstPort, token, "storage-StartupStorage");
        var lines = File.ReadAllLines(Path.Combine(path, "核对.txt"));
        Check.That(lines.Length == 35 && lines.All(s => s.StartsWith("通过 ")), string.Join("；", lines));
        return $"完成 {lines.Length} 组开服、重试、停存、原件校验和恢复检查";
    }

    // 只在合成账号的只读流里模拟设备返回错误。出错前推进位置，验证重试不会漏掉字节。
    private sealed class AccountReadProbe(string path, int failures) : FileStream(path, FileMode.Open, FileAccess.Read)
    {
        public int Attempts { get; private set; }

        public override int Read(Span<byte> buffer)
        {
            if (Position > 0 && ++Attempts <= failures)
            {
                Position++;
                throw new IOException("本次读取未完成", unchecked((int)0x8007001E));
            }
            return base.Read(buffer);
        }
    }

    internal static void RulesStartupStorage(Envir world, string report)
    {
        Settings.Multithreaded = false;
        typeof(Envir).GetField("StatusPortEnabled", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(world, false);
        string[] json = [ScriptVars.FilePath, CharacterExtraStore.FilePath, PlayerAttrSystem.FilePath, GomAdminRates.FilePath];
        string account = Envir.AccountPath;
        var lines = new List<string>();
        Directory.CreateDirectory(Envir.AccountsBackUpPath);
        world.AccountList.Add(new AccountInfo { Index = ++world.NextAccountID, AccountID = "QaPrimary", Gold = 375 });
        world.SaveAccounts();
        world.LoadAccounts();
        world.LoadGuilds();
        foreach (string file in json) File.WriteAllBytes(file + ".bak", File.ReadAllBytes(file));
        File.WriteAllText(ScriptVars.FilePath, """{"Global":{"Int":{"G7":821}},"Players":{}}""");
        var keep = json.SelectMany(f => new[] { f, f + ".bak" }).Append(account).ToDictionary(f => f, File.ReadAllBytes);
        string goods = Path.Combine(Settings.GoodsPath, "1.msd");
        string castle = Path.Combine(Settings.ConquestsPath, "1.mcd");
        string guild = Path.Combine(Settings.GuildPath, "0.mgd");
        foreach (string dir in new[] { Settings.GoodsPath, Settings.GuildPath, Settings.ConquestsPath })
            Directory.CreateDirectory(dir);
        var thread = typeof(Envir).GetField("_thread", BindingFlags.NonPublic | BindingFlags.Instance)!;
        void Intact()
        {
            Check.That(keep.All(p => File.ReadAllBytes(p.Key).SequenceEqual(p.Value)) &&
                !File.Exists(account + ".pending"), "存档发生变化");
        }
        void Start()
        {
            world.Start();
            Check.That(SpinWait.SpinUntil(() => thread.GetValue(world) == null || world.NetworkListening,
                TimeSpan.FromSeconds(15)), "开服超时");
        }
        void Verify()
        {
            world.LoadAccounts();
            world.LoadGuilds();
            Check.That(world.SaveAlert.Length == 0 && world.AccountList.Single().Gold == 375 &&
                ScriptVars.ReadM2GlobalVariables().Single(v => v.Key == "G7").Value == "821", "放开后没有读回主档 " + world.SaveAlert);
            Intact();
        }
        void Block(string file, bool denied, bool backup = false)
        {
            string reason = denied ? "没有权限" : "被占用";
            RecordContinuity(lines, Path.GetFileName(file) + " " + reason, () =>
            {
                string main = backup ? file[..^4] : file;
                if (backup) File.WriteAllText(main, "{");
                try
                {
                    var watch = Stopwatch.StartNew();
                    // 同名目录让系统返回拒绝访问，不改宿主机的访问控制。占用则用独占文件句柄。
                    using (denied ? (IDisposable)new BlockTestFile(file, false) :
                        File.Open(file, FileMode.Open, FileAccess.Read, FileShare.None))
                    {
                        Start();
                        string alert = world.SaveAlert;
                        Check.That(!world.Running && !world.NetworkListening && alert.Contains(Path.GetFileName(file)) &&
                            alert.Contains(reason) && !alert.Contains("请恢复") && (denied || alert.Contains("请先关掉")),
                            $"开服状态或提示不符，正在监听 {world.NetworkListening}，提示 {alert}");
                        Check.That(watch.ElapsedMilliseconds is >= 500 and <= 10000, $"等待 {watch.ElapsedMilliseconds} 毫秒");
                        world.SaveAccounts();
                        Check.That(world.SaveAlert == alert, "拦住后保存改写了处理提示");
                    }
                    if (backup) Check.That(File.ReadAllText(main) == "{", "损坏的主档被覆盖");
                }
                finally
                {
                    if (world.Running) world.Stop();
                    if (backup) File.WriteAllBytes(main, keep[main]);
                }
                Intact();
                Verify();
            });
        }

        foreach (string file in json.Append(account))
        {
            Block(file, false);
            if (lines.Any(line => line.StartsWith("失败 "))) break; // 开服状态异常时不继续用这批原件。
            Block(file, true);
            if (file != account) Block(file + ".bak", false, backup: true);
            foreach (bool missing in new[] { false, true })
            {
                RecordContinuity(lines, Path.GetFileName(file) + (missing ? " 缺失" : " 损坏"), () =>
                {
                    if (missing) File.Delete(file); else File.WriteAllText(file, "{");
                    try
                    {
                        if (file == account)
                        {
                            bool refused = false;
                            try { world.LoadAccounts(); }
                            catch (Exception e) when (e is IOException or InvalidDataException) { refused = true; }
                            Check.That(refused && world.SaveAlert.Contains("恢复"), "旧区缺库或坏库时不能新建空档");
                        }
                        else
                        {
                            world.LoadAccounts();
                            Check.That(world.SaveAlert.Length == 0 &&
                                File.ReadAllBytes(file + ".bak").SequenceEqual(keep[file + ".bak"]), "正常备用档不可用或被替换");
                            if (file == ScriptVars.FilePath)
                                Check.That(ScriptVars.ReadM2GlobalVariables().Length == 0, "备用档内容不符");
                        }
                        Check.That(missing ? !File.Exists(file) : File.ReadAllText(file) == "{", "读取期间写了主档");
                    }
                    finally { File.WriteAllBytes(file, keep[file]); }
                    Verify();
                });
            }
        }
        if (lines.Any(line => line.StartsWith("失败 ")))
        {
            File.WriteAllLines(Path.Combine(report, "核对.txt"), lines);
            return;
        }
        foreach (string file in new[] { DungeonSystem.CountFile, "Server.MirMapVisits.json", "Server.MirItemDetails.json",
                     "Server.MirItemTooltip.json", "Server.MirGuildWars.json", goods, castle, guild })
        {
            if (file == guild)
            {
                var leader = new Server.MirObjects.PlayerObject { Info = new CharacterInfo { Index = 1, Name = "QaLeader" } };
                using var output = new BinaryWriter(File.Create(file));
                new GuildInfo(leader, "验收") { GuildIndex = 1 }.Save(output);
            }
            else if (file == goods || file == castle) File.WriteAllBytes(file, new byte[file == goods ? 4 : 29]);
            else File.WriteAllText(file, file == "Server.MirGuildWars.json" ? "[]" : "{}");
            keep.Add(file, File.ReadAllBytes(file));
            try { Block(file, false); }
            finally { keep.Remove(file); File.Delete(file); }
        }
        var inputType = typeof(Envir).Assembly.GetType("Server.MirEnvir.DurableStore+AccountInput", true)!;
        foreach (int failures in new[] { 1, 10 })
        {
            RecordContinuity(lines, failures == 1 ? "从原位置续读" : "持续读写错误保留原档", () =>
            {
                using var probe = new AccountReadProbe(account, failures);
                using var input = (Stream)Activator.CreateInstance(inputType, probe)!;
                Check.That(input.ReadByte() == keep[account][0], "未读到开头");
                byte[] rest = new byte[keep[account].Length - 1];
                if (failures == 1)
                {
                    input.ReadExactly(rest);
                    Check.That(probe.Attempts >= 2 && rest.AsSpan().SequenceEqual(keep[account].AsSpan(1)), "续读位置不符");
                }
                else
                {
                    var recover = typeof(Envir).GetMethod("RecoverAccountBatch", BindingFlags.Instance | BindingFlags.NonPublic)!;
                    bool blocked = false;
                    try { recover.Invoke(world, [(Action)(() => input.ReadExactly(rest))]); }
                    catch (TargetInvocationException e) when (e.InnerException is IOException) { blocked = true; }
                    string warning = world.SaveAlert;
                    Check.That(blocked && probe.Attempts == 5 && warning.Contains(Path.GetFileName(account)) &&
                        warning.Contains("读写出错") && !warning.Contains("恢复"), "磁盘读写提示不符 " + warning);
                    world.SaveAccounts();
                }
                Intact();
                Verify();
            });
        }
        RecordContinuity(lines, "等候中恢复可读，沿用原件", () =>
        {
            using var handle = File.Open(ScriptVars.FilePath, FileMode.Open, FileAccess.Read, FileShare.None);
            var release = Task.Run(() => { Thread.Sleep(400); handle.Dispose(); });
            try
            {
                Start();
                Check.That(world.NetworkListening && world.Running && world.SaveAlert.Length == 0 &&
                    ScriptVars.ReadM2GlobalVariables().Single(v => v.Key == "G7").Value == "821" &&
                    world.AccountList.Single().Gold == 375, "自动重试没有沿用原件 " + world.SaveAlert);
            }
            finally { release.GetAwaiter().GetResult(); world.Stop(); }
        });
        File.WriteAllLines(Path.Combine(report, "核对.txt"), lines);
    }
}
