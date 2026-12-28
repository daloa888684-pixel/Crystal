using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirNetwork;
using Server.MirObjects;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(263, "加强读档与配套文件检查")]
    public static async Task<string> StorageValidation(string root, string evidence, CancellationToken token)
    {
        string folder = Path.Combine(evidence, "配套存档");
        var results = new List<string>();
        string[] probes = ["checks", "accounts", "absent", "legacy", "sets", "guild", "guild-extra", "guild-version", "castle", "stock", "stock-version", "stock-reopen", "sidecars",
            "marker-busy", "marker-invalid", "good"];
        foreach (var kind in probes)
        {
            string path = Path.Combine(folder, kind);
            await using var lab = new Lab(root, path);
            await lab.Start(Lab.FirstPort, token, "storage-" + kind);
            results.AddRange(File.ReadAllLines(Path.Combine(path, "核对.txt")));
        }
        File.WriteAllLines(Path.Combine(folder, "汇总.txt"), results);
        int bad = results.Count(line => !line.StartsWith("通过 "));
        Check.That(bad == 0, $"有 {bad} 项未通过，详见本机记录");
        return $"完成 {results.Count} 组读取、拒写、回退、重试、成套备份和开服检查";
    }

    internal static void StorageChecks(Envir world, string report, string profile)
    {
        var lines = new List<string>();
        if (profile.StartsWith("storage-startup-", StringComparison.Ordinal))
            StartupChecks(world, profile["storage-startup-".Length..], lines);
        else if (profile == "storage-checks")
        {
            ValidateMarkerAlarms(lines);
            ValidateMainFile(world, lines);
            ValidateSidecars(world, lines);
            ValidateTimedBackup(world, lines);
            ValidateSetRotation(world, lines);
            ValidateGuildRead(world, lines);
            foreach (Exception fault in new Exception[]
                { new SocketException((int)SocketError.Shutdown), new ObjectDisposedException("连接") })
            {
                RecordContinuity(lines, "连接收尾 " + fault.GetType().Name, () => WithRuntimeConnection(connection =>
                {
                    MessageQueue.Instance.MessageLog.Clear();
                    var end = typeof(MirConnection).GetMethod("EndTransport", BindingFlags.Instance | BindingFlags.NonPublic)!;
                    end.Invoke(connection, ["发送数据", new IOException("会话退出", fault)]);
                    Check.That(connection.Disconnecting && MessageQueue.Instance.MessageLog.Any(x => x.Contains("网络连接已中断")) &&
                        !MessageQueue.Instance.MessageLog.Any(x => x.Contains("运行异常")), "正常断开被算作运行错误");
                }));
            }
        }
        else RecordContinuity(lines, profile, () => CheckBoot(world, profile));
        File.WriteAllLines(Path.Combine(report, "核对.txt"), lines);
    }

    private static void CheckBoot(Envir world, string profile)
    {
        Settings.Multithreaded = false;
        string account = Envir.AccountPath;
        string guild = Path.Combine(Settings.GuildPath, "0.mgd");
        string castle = Path.Combine(Settings.ConquestsPath, "1.mcd");
        string goods = Path.Combine(Settings.GoodsPath, OperatingSystem.IsWindows() && profile == "storage-stock" ? "1.MSD" : "1.msd");
        string script = ScriptVars.FilePath;
        string focus = account;
        foreach (var d in new[] { Settings.GuildPath, Settings.ConquestsPath, Settings.GoodsPath, Envir.AccountsBackUpPath })
            Directory.CreateDirectory(d);
        if (profile != "storage-good") world.SaveAccounts();
        switch (profile)
        {
            case "storage-marker-busy":
                File.WriteAllText(focus = account + ".pending", JsonSerializer.Serialize(new
                {
                    Batch = Guid.NewGuid(), Guilds = 0, Details = false, Created = new string?[1]
                }));
                break;
            case "storage-marker-invalid":
                File.WriteAllText(focus = account + ".pending", "{}");
                break;
            case "storage-accounts":
                File.WriteAllBytes(account, new byte[112]);
                break;
            case "storage-absent":
                File.Delete(account);
                File.WriteAllBytes(guild, new byte[80]);
                break;
            case "storage-legacy":
                File.Move(account, Path.Combine(Envir.AccountsBackUpPath, "Accounts 2024-01-01 12-00-00.bak"));
                break;
            case "storage-sets":
                var set = Directory.CreateDirectory(Path.Combine(Envir.AccountsBackUpPath, "Accounts 2024-01-01 12-00-00"));
                File.Move(account, Path.Combine(set.FullName, Path.GetFileName(account)));
                break;
            case "storage-guild-extra":
                File.WriteAllBytes(focus = guild, new byte[220]);
                break;
            case "storage-guild-version":
            case "storage-guild":
                using (var file = new BinaryWriter(File.OpenWrite(account)))
                {
                    file.BaseStream.Position = 28;
                    file.Write(1);
                }
                focus = guild;
                if (profile == "storage-guild-version")
                {
                    var owner = new PlayerObject { Info = new CharacterInfo { Name = "QaLeader", Index = 1 } };
                    using var writer = new BinaryWriter(File.Create(focus));
                    new GuildInfo(owner, "演示") { GuildIndex = 1 }.Save(writer);
                    writer.BaseStream.Position = 4;
                    writer.Write(Envir.Version + 1);
                }
                else File.WriteAllBytes(focus, new byte[220]);
                break;
            case "storage-castle":
                File.WriteAllBytes(focus = castle, new byte[53]);
                break;
            case "storage-stock-reopen":
            {
                var batch = Guid.NewGuid();
                string tag = "." + batch.ToString("N");
                var sword = world.ItemInfoList.Single(x => x.Index == Fixture.Sword);
                void WriteStock(string path, int count)
                {
                    using var file = new BinaryWriter(File.Create(path));
                    file.Write(9999);
                    file.Write(Envir.Version);
                    file.Write(Envir.CustomVersion);
                    file.Write(count);
                    for (int i = 1; i <= count; i++)
                        new UserItem(sword) { UniqueID = (ulong)i, CurrentDura = 1000, MaxDura = 1000 }.Save(file);
                }
                WriteStock(goods + tag + ".old", 1);
                WriteStock(goods, 2);
                File.WriteAllBytes(account + tag + ".tmp", File.ReadAllBytes(account));
                File.WriteAllText(account + ".pending", JsonSerializer.Serialize(new
                {
                    Batch = batch, Guilds = -1, Details = false, Created = new string?[2],
                    GuildFiles = Array.Empty<int>(), CastleFiles = Array.Empty<int>(), Extras = new[] { "goods/1" }
                }));
                break;
            }
            case "storage-stock-version":
                using (var file = new BinaryWriter(File.Create(focus = goods)))
                {
                    file.Write(9999);
                    file.Write(Envir.Version);
                    file.Write(Envir.CustomVersion + 1);
                    file.Write(0);
                }
                break;
            case "storage-stock":
                File.WriteAllBytes(focus = goods, new byte[16]);
                break;
            case "storage-sidecars":
                File.WriteAllText(focus = script, "{");
                File.WriteAllText(script + ".bak", "null");
                break;
            case "storage-good":
                // 老版本的空城堡和空货单没有头，必须能继续读取。
                File.WriteAllBytes(castle, new byte[29]);
                File.WriteAllBytes(goods, new byte[4]);
                break;
            default: throw new InvalidOperationException("未登记的读档检查");
        }
        string suffix = "." + Guid.NewGuid().ToString("N") + ".tmp";
        Directory.CreateDirectory(Envir.DatabaseBackUpPath);
        string[] remove = [account + suffix, guild + suffix, castle + suffix, goods + suffix, script + suffix,
            Path.Combine(Envir.DatabaseBackUpPath, "Database 2022-12-31 23-50-00.bak" + suffix),
            Path.Combine(Envir.AccountsBackUpPath, "Accounts 2022-12-31 23-50-00-0023123.bak" + suffix)];
        string[] retain = [account + suffix + ".old", account + ".tmp", account + ".abc.tmp", account + ".pending-copy",
            "手工记录" + suffix, guild + "." + new string('x', 32) + ".tmp", Path.Combine(Settings.GuildPath, "留存.mgd" + suffix),
            Path.Combine(Envir.DatabaseBackUpPath, "Database 手工.bak" + suffix)];
        foreach (var file in remove.Concat(retain)) File.WriteAllText(file, "留存");
        bool good = profile is "storage-good" or "storage-stock-reopen";
        var original = File.Exists(focus) ? File.ReadAllBytes(focus) : null;
        MessageQueue.Instance.MessageLog.Clear();
        var thread = typeof(Envir).GetField("_thread", BindingFlags.NonPublic | BindingFlags.Instance)!;
        bool busy = profile == "storage-marker-busy";
        var accountBefore = busy || profile == "storage-marker-invalid" ? File.ReadAllBytes(account) : null;
        try
        {
            using (busy ? File.Open(focus, FileMode.Open, FileAccess.Read, FileShare.None) : null)
            {
                world.Start();
                Check.That(SpinWait.SpinUntil(() => thread.GetValue(world) == null || world.NetworkListening,
                    TimeSpan.FromSeconds(25)), "启动超时");
            }
            Check.That(world.NetworkListening == good && world.Running == good, "启动状态不符");
            if (!good)
            {
                string messages = string.Join("\n", MessageQueue.Instance.MessageLog);
                if (accountBefore != null)
                {
                    string advice = busy ? "请先关掉占用它的程序，再开服，不用恢复备份" : "请恢复同批备份";
                    string wrong = busy ? "请恢复同批备份" : "不用恢复备份";
                    foreach (var text in new[] { messages, world.SaveAlert })
                        Check.That(text.Contains(busy ? focus : account) && text.Contains(advice) && !text.Contains(wrong),
                            "提交标记提示不符 " + world.SaveAlert);
                }
                else Check.That(messages.Contains(Path.GetFileName(focus)) && messages.Contains("恢复"), "读档报警缺路径或恢复提示");
                world.SaveAccounts();
                if (accountBefore != null)
                    Check.That(accountBefore.SequenceEqual(File.ReadAllBytes(account)), "启动失败后账号档发生变化");
                Check.That(original == null ? !File.Exists(focus) : original.SequenceEqual(File.ReadAllBytes(focus)),
                    "失败后原档发生变化");
            }
            else Check.That(File.Exists(account), "新服没有初始化");
            if (profile == "storage-stock-reopen")
            {
                var stock = world.NPCs.Single(npc => npc.Info.Index == 1).UsedGoods;
                Check.That(!File.Exists(account + ".pending") && stock.Count == 1 && stock[0].UniqueID == 1,
                    $"开服后商店应有上一批的 1 件二手货，实际 {stock.Count} 件");
            }
            Check.That(remove.All(path => File.Exists(path) != good) && retain.All(path => File.ReadAllText(path) == "留存"),
                "临时文件清理时机或范围错误");
        }
        finally { world.Stop(); }
    }

    private static void ValidateMarkerAlarms(List<string> lines)
    {
        string file = Envir.AccountPath + ".pending";
        var blocked = typeof(Envir).Assembly.GetType("Server.MirEnvir.DurableStore+BlockedFileException", true)!;
        var recover = typeof(Envir).GetMethod("RecoverAccountBatch", BindingFlags.Instance | BindingFlags.NonPublic)!;

        // 通过恢复时的读取回调提供不同的系统错误，不用改主机权限或真的让磁盘出错。
        Verify(new IOException("文件与另一进程共享冲突", OperatingSystem.IsWindows() ? unchecked((int)0x80070020) : 11),
            "被占用", true);
        Verify(new UnauthorizedAccessException("拒绝删除标记"), "没有权限或被占用", false);
        Verify(new IOException("设备读取失败", unchecked((int)0x8007001E)), "读写出错", false);

        void Verify(Exception cause, string reason, bool close)
        {
            RecordContinuity(lines, "存档标记提示 " + reason, () =>
            {
                var view = new Envir();
                var error = (Exception)Activator.CreateInstance(blocked, file, cause)!;
                MessageQueue.Instance.MessageLog.Clear();
                try { recover.Invoke(view, [(Action)(() => throw error)]); }
                catch (TargetInvocationException ex) when (ex.InnerException == error)
                {
                    string alert = view.SaveAlert;
                    Check.That(alert.Contains(file) && alert.Contains(reason) && alert.EndsWith(cause.Message) &&
                        alert.Contains("请先关掉") == close && alert.Contains("不用恢复备份") == close &&
                        MessageQueue.Instance.MessageLog.Any(line => line.Contains(alert)), "提交标记报警不符 " + alert);
                    return;
                }
                throw new InvalidOperationException("没有拒绝读档");
            });
        }
    }

    private static void ValidateMainFile(Envir world, List<string> lines)
    {
        string path = Envir.AccountPath;
        world.NextAccountID = 19;
        world.SaveAccounts();
        world.LoadAccounts();
        world.LoadGuilds();
        byte[] original = File.ReadAllBytes(path);
        static void Exercise(Envir view)
        {
            view.NextAccountID++;
            view.SaveAccounts();
            view.BeginSaveAccounts();
            Check.That(SpinWait.SpinUntil(() => !view.Saving, TimeSpan.FromSeconds(6)), "保存没有结束");
            typeof(Envir).GetMethod("SaveFinalAccounts", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(view, null);
        }
        RecordContinuity(lines, "未读取", () =>
        {
            var other = new Envir();
            byte[] side = Encoding.UTF8.GetBytes("""{"Global":{"Int":{"G3":98}}}""");
            File.WriteAllBytes(ScriptVars.FilePath, side);
            try
            {
                Exercise(other);
                Check.That(original.SequenceEqual(File.ReadAllBytes(path)) && side.SequenceEqual(File.ReadAllBytes(ScriptVars.FilePath)) &&
                    other.SaveAlert.Contains("账号"), "未读入时允许写入");
            }
            finally { File.WriteAllBytes(path, original); }
        });
        byte[] Alter(int offset, int value)
        {
            byte[] data = original.ToArray();
            BitConverter.GetBytes(value).CopyTo(data, offset);
            return data;
        }
        foreach (var (kind, bytes) in new (string, byte[])[]
        {
            ("基础版本", Alter(0, Envir.Version + 1)), ("定制版本", Alter(4, -1)),
            ("长度", original[..^1]), ("尾部", [..original, 2, 3, 5, 7]), ("数量", Alter(40, -1))
        })
        {
            RecordContinuity(lines, "二次读取 " + kind, () =>
            {
                var view = new Envir();
                view.LoadAccounts();
                File.WriteAllBytes(path, bytes);
                try
                {
                    bool failed = false;
                    try { view.LoadAccounts(); }
                    catch (Exception e) when (e is IOException or InvalidDataException) { failed = true; }
                    Exercise(view);
                    Check.That(failed && bytes.SequenceEqual(File.ReadAllBytes(path)) && view.SaveAlert.Contains("账号"),
                        "读取失败没有锁定保存");
                }
                finally { File.WriteAllBytes(path, original); }
                view.LoadAccounts();
                view.NextAccountID = 91;
                view.SaveAccounts();
                Check.That(BitConverter.ToInt32(File.ReadAllBytes(path), 8) == 91, "恢复后仍不能写入");
                File.WriteAllBytes(path, original);
            });
        }
        RecordContinuity(lines, "同进程重开", () =>
        {
            var view = new Envir();
            view.LoadAccounts();
            File.Move(path, path + ".qa");
            try
            {
                bool rejected = false;
                try { view.LoadAccounts(); }
                catch (InvalidDataException) { rejected = true; }
                Check.That(rejected && !File.Exists(path), "重开时用上一次内存初始化了新库");
            }
            finally { File.Move(path + ".qa", path, true); }
        });
        Directory.CreateDirectory(Envir.AccountsBackUpPath);
        RecordContinuity(lines, "管理窗口提交", () =>
        {
            var save = typeof(Envir).GetMethod("TrySaveEditedAccounts", BindingFlags.Public | BindingFlags.Instance);
            var unopened = new Envir();
            Check.That(save != null && !(bool)save.Invoke(unopened, null)! &&
                File.ReadAllBytes(path).SequenceEqual(original), "编辑窗口未识别不可写状态");
            string[] old = Directory.GetDirectories(Envir.AccountsBackUpPath);
            try
            {
                world.NextAccountID++;
                Check.That((bool)save!.Invoke(world, null)!, "已读档后编辑窗口未保存");
                string copy = Directory.GetDirectories(Envir.AccountsBackUpPath).Except(old).Single();
                Check.That(File.ReadAllBytes(Path.Combine(copy, Path.GetFileName(path))).SequenceEqual(original) &&
                    BitConverter.ToInt32(File.ReadAllBytes(path), 8) == world.NextAccountID, "编辑窗口没有保留修改前的配套文件");
            }
            finally { File.WriteAllBytes(path, original); world.LoadAccounts(); world.LoadGuilds(); }
        });
        RecordContinuity(lines, "旧版本", () =>
        {
            try
            {
                File.WriteAllBytes(path, Alter(0, 116));
                var legacy = new Envir();
                legacy.LoadAccounts();
                Check.That(legacy.NextAccountID == 19, "原版空档无法读取");
            }
            finally { File.WriteAllBytes(path, original); world.LoadAccounts(); world.LoadGuilds(); }
        });
    }

    private static void ValidateSidecars(Envir world, List<string> lines)
    {
        (string Path, Action Read, Action Save, string Sample)[] items =
        [
            (ScriptVars.FilePath, ScriptVars.Load, world.SaveAccounts, """{"Global":{"Int":{"G7":723}},"Players":{}}"""),
            (CharacterExtraStore.FilePath, CharacterExtraStore.Load, world.SaveAccounts, """{"1":{"Rebirth":723}}"""),
            (PlayerAttrSystem.FilePath, PlayerAttrSystem.LoadData, world.SaveAccounts,
                """{"Players":{"1":{"Sources":{"旧配置":{"防御":723}}}}}"""),
            (GomAdminRates.FilePath, GomAdminRates.LoadData, world.SaveAccounts,
                """{"AllMaps":null,"Players":{},"Maps":{"比奇":{"Rate":723}}}""")
        ];
        void Retry(long time)
        {
            typeof(Envir).GetProperty(nameof(Envir.Time))!.SetValue(world, time);
            typeof(Envir).GetMethod("CheckSaveRetries", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(world, null);
            Check.That(SpinWait.SpinUntil(() => !world.Saving, TimeSpan.FromSeconds(6)), "重试没有结束");
        }
        foreach (var (file, read, save, sample) in items)
        {
            string backup = file + ".bak";
            string name = Path.GetFileName(file);
            foreach (string? invalid in new string?[] { "{", "null", null })
            {
                RecordContinuity(lines, name + (invalid == null ? " 缺主" : invalid == "{" ? " 主坏" : " 空值"), () =>
                {
                    File.WriteAllText(backup, sample, new UTF8Encoding(true));
                    var keep = File.ReadAllBytes(backup);
                    if (invalid == null) File.Delete(file); else File.WriteAllText(file, invalid);
                    read();
                    save();
                    Check.That(File.ReadAllText(file).Contains("723") && keep.SequenceEqual(File.ReadAllBytes(backup)),
                        "回读或保留上一份有效备份失败");
                });
            }
            RecordContinuity(lines, name + " 双份不可用", () =>
            {
                File.WriteAllText(file, "{");
                File.WriteAllText(backup, "[]");
                bool failed = false;
                try { read(); }
                catch (Exception error) when (error is IOException or InvalidDataException) { failed = true; }
                save();
                Check.That(failed && File.ReadAllText(file) == "{" && File.ReadAllText(backup) == "[]", "双坏后仍能保存");
            });
            RecordContinuity(lines, name + " 主档优先", () =>
            {
                File.WriteAllText(file, sample);
                File.WriteAllText(backup, sample.Replace("723", "914"));
                read();
                save();
                Check.That(File.ReadAllText(file).Contains("723") && File.ReadAllText(backup) == sample, "未保留可用主档");
            });
            RecordContinuity(lines, name + " 带标记的旧文本", () =>
            {
                File.WriteAllText(file, sample, Encoding.Unicode);
                File.WriteAllText(backup, sample.Replace("723", "914"));
                var keep = File.ReadAllBytes(file);
                read();
                save();
                Check.That(File.ReadAllText(file).Contains("723") && File.ReadAllBytes(backup).SequenceEqual(keep),
                    "旧编码的主文件没有保留");
            });
            RecordContinuity(lines, name + " 非本类记录", () =>
            {
                File.WriteAllText(file, """{"OtherRecord":{"Number":633}}""");
                File.WriteAllText(backup, sample);
                read();
                save();
                Check.That(File.ReadAllText(file).Contains("723") && File.ReadAllText(backup) == sample, "未拒绝其他类别的数据");
            });
            RecordContinuity(lines, name + " 恢复原件", () =>
            {
                File.WriteAllText(file, "{");
                File.WriteAllText(backup, sample);
                read();
                string current = sample.Replace("723", "914");
                File.WriteAllText(file, current);
                save();
                Check.That(File.ReadAllText(file) == current && File.ReadAllText(backup) == sample &&
                    world.SaveAlert.Contains(name), "回退后覆盖了已恢复的原件");
            });
            RecordContinuity(lines, name + " 独立重试", () =>
            {
                long now = world.Time;
                File.WriteAllText(file, sample);
                read();
                using (new BlockTestFile(file, false))
                {
                    save();
                    Check.That(world.SaveAlert.Contains(name), "界面没有存档报警");
                }
                File.WriteAllText(file, sample.Replace("723", "914"));
                Retry(now + Settings.Minute - 1);
                Check.That(File.ReadAllText(file).Contains("914"), "重试提前");
                Retry(now + Settings.Minute);
                Check.That(File.ReadAllText(file).Contains("723") && !world.SaveAlert.Contains(name), "重试或恢复提示失败");
            });
            File.WriteAllText(file, sample);
            read();
        }
    }

    private static void ValidateTimedBackup(Envir world, List<string> lines)
    {
        RecordContinuity(lines, "同批存档", () =>
        {
            var owner = new PlayerObject { Info = new CharacterInfo { Name = "QaLeader", Index = 1 } };
            world.GuildList.Add(new GuildInfo(owner, "演示一") { GuildIndex = 1 });
            world.GuildList.Add(new GuildInfo(owner, "演示二") { GuildIndex = 2 });
            world.GuildRefreshNeeded = true;
            world.SaveAccounts();
            string castle = Path.Combine(Settings.ConquestsPath, "1.mcd");
            string war = Path.Combine(Settings.ConquestsPath, "1.script-war.json");
            string goods = Path.Combine(Settings.GoodsPath, "1.msd");
            Directory.CreateDirectory(Settings.GoodsPath);
            Directory.CreateDirectory(Settings.ConquestsPath);
            using (var writer = new BinaryWriter(File.Create(castle))) new ConquestGuildInfo { Owner = 2 }.Save(writer);
            File.WriteAllText(war, """{"OwnerId":2}""");
            File.WriteAllBytes(goods, new byte[4]);
            File.WriteAllText("Server.MirItemDetails.json", """{"1":{"Name":"旧物品"}}""");
            File.WriteAllText(ScriptVars.FilePath, """{"Global":{"Int":{"G1":819}}}""");
            string[] required = [Envir.AccountPath, Envir.DatabasePath, Path.Combine(Settings.GuildPath, "0.mgd"),
                Path.Combine(Settings.GuildPath, "1.mgd"), castle, war, goods, ScriptVars.FilePath, CharacterExtraStore.FilePath,
                PlayerAttrSystem.FilePath, GomAdminRates.FilePath, "Server.MirItemDetails.json"];
            var previous = required.ToDictionary(path => Path.GetRelativePath(".", path), File.ReadAllBytes);
            Directory.CreateDirectory(Envir.AccountsBackUpPath);
            var old = Directory.GetDirectories(Envir.AccountsBackUpPath);
            world.GuildList.RemoveAt(0);
            world.GuildRefreshNeeded = true;
            world.NextAccountID++;
            world.BeginSaveAccounts();
            Check.That(SpinWait.SpinUntil(() => !world.Saving, TimeSpan.FromSeconds(6)), "运行期未写回");
            var batch = Directory.GetDirectories(Envir.AccountsBackUpPath).Except(old).Single();
            Check.That(previous.All(pair => pair.Value.SequenceEqual(File.ReadAllBytes(Path.Combine(batch, pair.Key)))) &&
                BitConverter.ToInt32(File.ReadAllBytes(Envir.AccountPath), 28) == 1 &&
                !File.Exists(Path.Combine(Settings.GuildPath, "1.mgd")) && !File.ReadAllText(ScriptVars.FilePath).Contains("819"),
                "同一份备份混用了新旧文件");
            var saved = Directory.GetCurrentDirectory();
            try
            {
                Directory.SetCurrentDirectory(batch);
                var readback = new Envir();
                readback.LoadAccounts();
                readback.LoadGuilds();
                Check.That(readback.GuildCount == 2 && readback.GuildList[0].Name == "演示一" &&
                    readback.GuildList[1].Name == "演示二", "同批文件回读失败");
            }
            finally { Directory.SetCurrentDirectory(saved); }
        });
    }

    private static void ValidateGuildRead(Envir world, List<string> lines)
    {
        var owner = new PlayerObject { Info = new CharacterInfo { Name = "QaLeader", Index = 1 } };
        string first = Path.Combine(Settings.GuildPath, "0.mgd");
        string second = Path.Combine(Settings.GuildPath, "1.mgd");
        void Put(string path, int index, string name)
        {
            using var writer = new BinaryWriter(File.Create(path));
            new GuildInfo(owner, name) { GuildIndex = index }.Save(writer);
        }
        RecordContinuity(lines, "行会重载", () =>
        {
            world.LoadGuilds();
            Put(first, 2, "恢复名称");
            world.LoadGuilds();
            typeof(Envir).GetMethod("SaveGuilds", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(world, [true]);
            using var reader = new BinaryReader(File.OpenRead(first));
            Check.That(new GuildInfo(reader).Name == "恢复名称", "同进程仍持有恢复前的对象");
        });
        RecordContinuity(lines, "行会编号一致性", () =>
        {
            world.GuildCount = 2;
            Put(second, 2, "重号");
            bool failed = false;
            try { world.LoadGuilds(); }
            catch (InvalidDataException) { failed = true; }
            Check.That(failed, "存在重复行会编号却仍继续读入");
        });
    }

    private static void ValidateSetRotation(Envir world, List<string> lines)
    {
        RecordContinuity(lines, "配套文件轮换", () =>
        {
            const BindingFlags hidden = BindingFlags.Static | BindingFlags.NonPublic;
            var api = typeof(Envir).Assembly.GetType("Server.MirEnvir.ArchiveSet", true)!;
            var capture = api.GetMethod("Capture", hidden)!;
            var publish = api.GetMethod("Publish", BindingFlags.Instance | BindingFlags.NonPublic)!;
            string At(DateTime time)
            {
                using var snapshot = (IDisposable)capture.Invoke(null, [time])!;
                return (string)publish.Invoke(snapshot, null)!;
            }
            var now = DateTime.UtcNow;
            string keep1 = At(now.AddHours(-2)), keep2 = At(now.AddHours(-3));
            var date = now.Date.AddDays(-3);
            string early = At(date.AddHours(8)), late = At(date.AddHours(14));
            string expired = At(now.AddDays(-31));
            string edited = At(now.AddDays(-34));
            File.AppendAllText(Path.Combine(edited, Path.GetFileName(ScriptVars.FilePath)), " ");
            string personal = At(now.AddDays(-36));
            File.WriteAllText(Path.Combine(personal, "手工记录"), "保留");
            string previous = Path.Combine(Envir.AccountsBackUpPath, "Accounts " +
                date.AddHours(17).ToString("yyyy-MM-dd HH-mm-ss", System.Globalization.CultureInfo.InvariantCulture) + ".bak");
            File.Copy(Envir.AccountPath, previous);
            File.SetLastWriteTimeUtc(previous, date.AddHours(17));
            world.BeginSaveAccounts();
            Check.That(SpinWait.SpinUntil(() => !world.Saving, TimeSpan.FromSeconds(6)), "备份轮换未结束");
            Check.That(Directory.Exists(keep1) && Directory.Exists(keep2) &&
                !Directory.Exists(early) && Directory.Exists(late) && !Directory.Exists(expired) &&
                Directory.Exists(edited) && File.ReadAllText(Path.Combine(personal, "手工记录")) == "保留",
                "配套存档的留存不正确");
        });

        RecordContinuity(lines, "补存期间保留原配对", () =>
        {
            File.WriteAllText(ScriptVars.FilePath, """{"Global":{"Int":{"G2":516}}}""");
            string[] before = Directory.GetDirectories(Envir.AccountsBackUpPath);
            int old = BitConverter.ToInt32(File.ReadAllBytes(Envir.AccountPath), 8);
            world.NextAccountID = old + 21;
            using (var held = new BlockTestFile(Envir.AccountPath, true))
            {
                world.BeginSaveAccounts();
                Check.That(SpinWait.SpinUntil(() => !world.Saving, TimeSpan.FromSeconds(6)) &&
                    BitConverter.ToInt32(File.ReadAllBytes(held.Original), 8) == old, "首次存档未处于打断状态");
            }
            typeof(Envir).GetProperty(nameof(Envir.Time))!.SetValue(world, world.Time + Settings.Minute);
            typeof(Envir).GetMethod("CheckSaveRetries", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(world, null);
            Check.That(SpinWait.SpinUntil(() => !world.Saving, TimeSpan.FromSeconds(6)) &&
                BitConverter.ToInt32(File.ReadAllBytes(Envir.AccountPath), 8) == world.NextAccountID, "补存未完成");
            var saved = Directory.GetDirectories(Envir.AccountsBackUpPath).Except(before).ToArray();
            Check.That((!OperatingSystem.IsWindows() || saved.Length > 0) &&
                saved.All(batch => File.ReadAllText(Path.Combine(batch, Path.GetFileName(ScriptVars.FilePath))).Contains("516")),
                "重试时发布了不同时刻的配套数据");
        });

        RecordContinuity(lines, "缺失配套文件", () =>
        {
            string guild = Path.Combine(Settings.GuildPath, "0.mgd");
            string[] groups = Directory.GetDirectories(Envir.AccountsBackUpPath);
            int changed = ++world.NextAccountID;
            File.Move(guild, guild + ".qa");
            try
            {
                world.BeginSaveAccounts();
                Check.That(SpinWait.SpinUntil(() => !world.Saving, TimeSpan.FromSeconds(6)) &&
                    world.SaveAlert.Contains("账号备份") &&
                    BitConverter.ToInt32(File.ReadAllBytes(Envir.AccountPath), 8) == changed &&
                    Directory.GetDirectories(Envir.AccountsBackUpPath).ToHashSet().SetEquals(groups),
                    "缺配套文件未暂停轮换，或影响了主档");
                Check.That(File.ReadAllBytes(guild).SequenceEqual(File.ReadAllBytes(guild + ".qa")), "运行中丢失的行会文件没有随主档补写");
            }
            finally { File.Move(guild + ".qa", guild, true); }
        });
    }

    // 仅限本批独占的隔离区。Linux 允许替换打开的文件，改用同名目录阻断文件替换。
    private sealed class BlockTestFile : IDisposable
    {
        private readonly string file;
        private readonly FileStream? handle;
        public string Original { get; }

        public BlockTestFile(string file, bool lockOnWindows)
        {
            this.file = file;
            if (lockOnWindows && OperatingSystem.IsWindows())
            {
                Original = file;
                handle = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.Read);
                return;
            }
            Original = file + ".qa-" + Guid.NewGuid().ToString("N");
            if (File.Exists(file)) File.Move(file, Original);
            try { Directory.CreateDirectory(file); }
            catch
            {
                if (File.Exists(Original)) File.Move(Original, file);
                throw;
            }
        }

        public void Dispose()
        {
            if (handle != null) { handle.Dispose(); return; }
            Directory.Delete(file);
            if (File.Exists(Original)) File.Move(Original, file);
        }
    }
}
