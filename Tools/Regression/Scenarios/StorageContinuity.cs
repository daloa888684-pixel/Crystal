using System.Globalization;
using System.Reflection;
using System.Text.Json;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;
using Shared;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(260, "加强存档异常处理")]
    public static async Task<string> StorageContinuity(string root, string evidence, CancellationToken token)
    {
        string path = Path.Combine(evidence, "存盘复核");
        const int port = Lab.FirstPort;
        await using (var check = new Lab(root, path))
            await check.Start(port, token, "persist-probe");
        var results = File.ReadAllLines(Path.Combine(path, "检查.txt")).ToList();
        await using var lab = new Lab(root, Path.Combine(path, "重启"));
        await lab.Start(port, token, "persist-close");
        ulong left, right;
        using (var a = await Join(1, port, true, token))
        using (var b = await Join(2, port, true, token))
        {
            left = a.Bag.Values.Single(i => i.ItemIndex == Fixture.Sword).UniqueID;
            right = b.Bag.Values.Single(i => i.ItemIndex == Fixture.Sword).UniqueID;
            await a.Ping(token);
            await b.Ping(token);
        }
        await lab.Stop();
        var log = File.ReadAllText(Path.Combine(path, "重启", $"server-{port}.log"));
        string errors = Path.Combine(path, "重启", $"server-{port}-errors.log");
        if (File.Exists(errors)) log += File.ReadAllText(errors);
        File.WriteAllText(Path.Combine(path, "收尾记录.log"), log);
        results.Add((log.Contains("运行异常｜发送数据") ? "失败 " : "通过 ") + "已断开连接的收尾");
        try
        {
            await lab.Start(port, token, "resume-node");
            using var a = await Join(1, port, false, token);
            using var b = await Join(2, port, false, token);
            Check.That(a.Gold == Fixture.StartingGold + 37 && b.Gold == Fixture.StartingGold &&
                       left != right && a.Bag.ContainsKey(left) && b.Bag.ContainsKey(right), "两份存盘读回不同步");
            await a.Ping(token);
            await b.Ping(token);
            results.Add("通过 收尾与重开");
        }
        catch (Exception error) when (!token.IsCancellationRequested)
        {
            results.Add("失败 收尾与重开 " + error.GetBaseException().Message);
        }
        File.WriteAllLines(Path.Combine(path, "汇总.txt"), results);
        int bad = results.Count(line => !line.StartsWith("通过 "));
        Check.That(bad == 0, $"有 {bad} 项未通过，详见本机记录");
        return $"完成 {results.Count} 组保存、回退、备份和重启检查，两角色的余额与装备编号读回一致";
    }

    internal static void StorageBeforeStart(Envir world, string report)
    {
        var checks = new List<string>();
        const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Instance;
        const string details = "Server.MirItemDetails.json";
        world.SaveAccounts();
        world.LoadAccounts();
        world.LoadGuilds();
        Directory.CreateDirectory(Envir.BackUpPath);

        void Run(string name, Action action)
        {
            RecordContinuity(checks, name, action);
            // 旧版本若在故障试验中遗留布尔标志，仅在该项已有失败记录后解除，供其他独立检查使用。
            if (world.Saving && checks[^1].StartsWith("失败 "))
                typeof(Envir).GetField("Saving")?.SetValue(world, false);
        }

        static void Wait(Envir source) =>
            Check.That(SpinWait.SpinUntil(() => !source.Saving, TimeSpan.FromSeconds(6)), "存档没有释放写入状态");
        static int ReadCode(string? path = null)
        {
            using var reader = new BinaryReader(File.OpenRead(path ?? Envir.AccountPath));
            reader.ReadInt32(); reader.ReadInt32();
            return reader.ReadInt32();
        }
        void Invoke(string operation, params object[] arguments) =>
            typeof(Envir).GetMethod(operation, hidden)!.Invoke(world, arguments);
        void Retry(long milliseconds)
        {
            typeof(Envir).GetProperty(nameof(Envir.Time))!.SetValue(world, milliseconds);
            typeof(Envir).GetMethod("CheckSaveRetries", hidden)?.Invoke(world, null);
            Wait(world);
        }

        Run("设置", () => Check.That(Settings.SaveDelay == 1, "配置未按下限取值"));
        Run("副本一", () =>
        {
            string blocked = Envir.AccountsBackUpPath;
            using (File.Open(blocked, FileMode.CreateNew, FileAccess.Write)) { }
            try
            {
                world.NextAccountID++;
                world.BeginSaveAccounts();
                Wait(world);
                Check.That(ReadCode() == world.NextAccountID && !world.Saving, "备份中断影响存盘");
            }
            finally { File.Delete(blocked); }
        });
        Run("副本二", () =>
        {
            string blocked = Envir.DatabaseBackUpPath;
            using (File.Open(blocked, FileMode.CreateNew, FileAccess.Write)) { }
            try
            {
                world.MapIndex++;
                world.SaveDB();
                using var check = new BinaryReader(File.OpenRead(Envir.DatabasePath));
                check.ReadInt32(); check.ReadInt32();
                Check.That(check.ReadInt32() == world.MapIndex, "世界数据未写入");
            }
            finally { File.Delete(blocked); }
        });

        Run("关联文件", () =>
        {
            int old = ReadCode();
            world.NextAccountID = old + 1;
            world.NextUserItemID = 5;
            File.WriteAllText(details, """{"0":{},"1":{"Name":"保留名称"}}""");
            typeof(Envir).Assembly.GetType("Server.MirEnvir.ItemInstanceStore")!
                .GetMethod("Load", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [world.NextUserItemID]);
            File.Move(details, details + ".qa");
            Directory.CreateDirectory(details);
            try
            {
                world.BeginSaveAccounts();
                Wait(world);
                Check.That(ReadCode() == old, "关联文件未就绪时替换了账号");
            }
            finally
            {
                Directory.Delete(details);
                File.Move(details + ".qa", details);
            }
            Retry(59_999);
            Check.That(ReadCode() == old, "未到时间便重复保存");
            Retry(60_001);
            using var parsed = JsonDocument.Parse(File.ReadAllBytes(details));
            Check.That(ReadCode() == world.NextAccountID && !parsed.RootElement.TryGetProperty("0", out _) &&
                parsed.RootElement.GetProperty("1").GetProperty("Name").GetString() == "保留名称", "关联文件重试未完整提交");
        });
        Run("写入回退", () =>
        {
            int old = ReadCode();
            world.NextAccountID = old + 2;
            File.WriteAllText(details, """{"0":{},"1":{"Name":"原配对"}}""");
            typeof(Envir).Assembly.GetType("Server.MirEnvir.ItemInstanceStore")!
                .GetMethod("Load", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [world.NextUserItemID]);
            var before = File.ReadAllBytes(details);
            File.Move(Envir.AccountPath, Envir.AccountPath + ".qa");
            Directory.CreateDirectory(Envir.AccountPath);
            try
            {
                world.BeginSaveAccounts();
                Wait(world);
                Check.That(before.SequenceEqual(File.ReadAllBytes(details)), "账号提交失败后实例数据发生改变");
            }
            finally
            {
                Directory.Delete(Envir.AccountPath);
                File.Move(Envir.AccountPath + ".qa", Envir.AccountPath);
            }
            long now = world.Time;
            Retry(now + Settings.Minute - 1);
            Check.That(ReadCode() == old, "未到时间便改写了旧档");
            Retry(now + Settings.Minute);
            Check.That(ReadCode() == world.NextAccountID, "到期重试没有保存");
        });
        Run("写入中断", () =>
        {
            int old = ReadCode();
            world.NextAccountID = old + 1;
            File.WriteAllText(details, """{"0":{},"1":{"Name":"保留旧值"}}""");
            typeof(Envir).Assembly.GetType("Server.MirEnvir.ItemInstanceStore")!
                .GetMethod("Load", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [world.NextUserItemID]);
            var before = File.ReadAllBytes(details);
            using (var block = new BlockTestFile(Envir.AccountPath, true))
            {
                world.BeginSaveAccounts();
                Wait(world);
                Check.That(before.SequenceEqual(File.ReadAllBytes(details)) && ReadCode(block.Original) == old,
                    "关联写入中断后未恢复上次存档");
            }
            Retry(world.Time + Settings.Minute);
            Check.That(ReadCode() == world.NextAccountID && !before.SequenceEqual(File.ReadAllBytes(details)),
                "关联写入恢复后未重新存档");
        });
        Run("准备阶段", () =>
        {
            world.AccountList.Add(null!);
            try
            {
                world.BeginSaveAccounts();
                Wait(world);
                Check.That(typeof(Envir).GetProperty("SaveAlert")?.GetValue(world) is string message &&
                    message.Contains("账号"), "准备失败未提示");
            }
            finally { world.AccountList.RemoveAt(world.AccountList.Count - 1); }
            Retry(world.Time + Settings.Minute);
            Check.That(!world.Saving, "准备状态未释放");
        });
        Run("轮换", () =>
        {
            void Verify(string folder, string prefix, string source, Action save)
            {
                Directory.CreateDirectory(folder);
                string Sample(DateTime when)
                {
                    string f = Path.Combine(folder, prefix + " " + when.ToString("yyyy-MM-dd HH-mm-ss", CultureInfo.InvariantCulture) + ".bak");
                    File.Copy(source, f);
                    File.SetLastWriteTimeUtc(f, when.AddMinutes(-5));
                    return f;
                }
                var point = world.Now.Date.AddDays(-2);
                var recentA = Sample(world.Now.AddHours(-4));
                var recentB = Sample(world.Now.AddHours(-3));
                var older = Sample(point.AddHours(10));
                var last = Sample(point.AddHours(16));
                var expired = Sample(point.AddDays(-31));
                var userFile = Path.Combine(folder, "手工留存.bak");
                File.WriteAllText(userFile, "个人留档");
                var similar = Path.Combine(folder, prefix + " 2011-05-12 03-20-01.bak");
                File.WriteAllText(similar, "未识别内容");
                string renamed = Path.Combine(folder, prefix + " 2012-01-01 12-00-00.bak");
                File.Copy(source, renamed);
                save();
                Check.That(File.Exists(recentA) && File.Exists(recentB) && !File.Exists(older) &&
                    File.Exists(last) && !File.Exists(expired) && File.ReadAllText(userFile) == "个人留档" &&
                    File.ReadAllText(similar) == "未识别内容" && File.Exists(renamed), "自动保留与其他文件未隔离");
            }
            Verify(Envir.AccountsBackUpPath, "Accounts", Envir.AccountPath, () => { world.BeginSaveAccounts(); Wait(world); });
            Verify(Envir.DatabaseBackUpPath, "Database", Envir.DatabasePath, world.SaveDB);
        });

        Run("收尾等候", () =>
        {
            var gate = (SemaphoreSlim)typeof(Envir).GetField("AccountWriter", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
            Check.That(gate.Wait(TimeSpan.FromSeconds(2)), "写入状态不可用");
            world.NextAccountID++;
            using var started = new ManualResetEventSlim();
            var save = Task.Run(() => { started.Set(); Invoke("SaveFinalAccounts"); });
            try
            {
                Check.That(started.Wait(TimeSpan.FromSeconds(2)) && !save.Wait(100), "收尾未等待前一批保存");
            }
            finally { gate.Release(); }
            Check.That(save.Wait(TimeSpan.FromSeconds(5)) && ReadCode() == world.NextAccountID && !world.Saving,
                "收尾未提交最终状态");
        });
        Run("同步接管", () =>
        {
            var gate = (SemaphoreSlim)typeof(Envir).GetField("AccountWriter", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
            Check.That(gate.Wait(TimeSpan.FromSeconds(2)), "无法构造未释放的上轮写入");
            try
            {
                int old = ReadCode();
                world.NextAccountID = old + 1;
                var timer = System.Diagnostics.Stopwatch.StartNew();
                var ok = (bool)typeof(Envir).GetMethod("TrySaveAccounts", hidden)!.Invoke(world, null)!;
                Check.That(ok && ReadCode() == old + 1 && timer.Elapsed.TotalSeconds is >= 1 and <= 12 &&
                    gate.CurrentCount == 0 && MessageQueue.Instance.MessageLog.Any(line =>
                        line.Contains("【存档报警】") && line.Contains("超时")), "超时未报警并同步写回");
            }
            finally { gate.Release(); }
        });
        Run("旧批次晚到", () =>
        {
            var publish = typeof(Envir).GetField("AccountPublication", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
            int expected = ReadCode() + 2;
            lock (publish)
            {
                world.NextAccountID = expected - 1;
                world.BeginSaveAccounts();
                Check.That(world.Saving, "上轮未进入后台");
                world.NextAccountID = expected;
                Check.That((bool)typeof(Envir).GetMethod("TrySaveAccounts", hidden)!.Invoke(world, null)!,
                    "未能同步接管较早的后台批次");
            }
            Wait(world);
            Check.That(ReadCode() == expected && !File.Exists(Envir.AccountPath + ".pending"),
                "过期保存覆盖了新存档");
        });
        Run("保留独立副本", () =>
        {
            var publish = typeof(Envir).GetField("AccountPublication", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
            int old = ReadCode();
            world.NextAccountID = old + 1;
            lock (publish)
            {
                var save = Task.Run(() => (bool)typeof(Envir).GetMethod("TrySaveAccounts", hidden)!.Invoke(world, null)!);
                Check.That(save.Wait(TimeSpan.FromSeconds(9)) && !save.Result && !world.Saving, "未确认主档时误报成功");
            }
            string copy = Directory.GetDirectories(Path.Combine(Envir.BackUpPath, "应急存档")).Single();
            using var reader = new BinaryReader(File.OpenRead(Path.Combine(copy, Path.GetFileName(Envir.AccountPath))));
            reader.ReadInt32(); reader.ReadInt32();
            using var sidecar = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(copy, details)));
            Check.That(reader.ReadInt32() == world.NextAccountID && ReadCode() == old &&
                sidecar.RootElement.GetProperty("1").GetProperty("Name").GetString() == "保留旧值",
                "应急存档未独立保留账号和物品信息");
            Retry(world.Time + Settings.Minute);
            Check.That(ReadCode() == world.NextAccountID, "独立副本保留后未按时补存");
        });
        Run("中断后恢复", () =>
        {
            int savedId = ReadCode();
            byte[] previous = File.ReadAllBytes(Envir.AccountPath);
            byte[] pair = File.ReadAllBytes(details);
            var batch = Guid.NewGuid();
            string suffix = "." + batch.ToString("N") + ".old";
            string marker = Envir.AccountPath + ".pending";
            File.WriteAllBytes(Envir.AccountPath + suffix, previous);
            File.WriteAllBytes(details + suffix, pair);
            File.WriteAllText(marker, JsonSerializer.Serialize(new
                { Batch = batch, Guilds = 0, Details = true, Created = new string?[2] }));
            File.WriteAllText(Envir.AccountPath, "待恢复");
            File.WriteAllText(details, "{}");
            var view = new Envir();
            view.LoadAccounts();
            Check.That(!File.Exists(marker) && !File.Exists(Envir.AccountPath + suffix) &&
                !File.Exists(details + suffix) && previous.SequenceEqual(File.ReadAllBytes(Envir.AccountPath)) &&
                pair.SequenceEqual(File.ReadAllBytes(details)), "未能找回上次完整配对");
            view.LoadAccounts();
            Check.That(view.NextAccountID == savedId, "重复打开时未保留恢复结果");
        });
        Run("档案完整性", () =>
        {
            var view = new Envir { GuildCount = 1 };
            var original = File.ReadAllBytes(Envir.AccountPath);
            bool rejected = false;
            try { view.LoadGuilds(); }
            catch (InvalidDataException error) when (error.Message.Contains("0.mgd")) { rejected = true; }
            Check.That(rejected && !view.GuildRefreshNeeded && original.SequenceEqual(File.ReadAllBytes(Envir.AccountPath)),
                "未保留缺档的行会清单");
        });
        Run("集合一", () =>
        {
            Directory.CreateDirectory(Settings.GuildPath);
            var owner = new PlayerObject { Info = new CharacterInfo { Name = "QaHead", Index = 1 } };
            string PathAt(int index) => Path.Combine(Settings.GuildPath, index + ".mgd");
            for (int i = 0; i < 3; i++)
            {
                using var writer = new BinaryWriter(File.Create(PathAt(i)));
                new GuildInfo(owner, "原行会" + i) { GuildIndex = i + 1 }.Save(writer);
            }
            var manual = Path.Combine(Settings.GuildPath, "手工留存.mgd");
            File.WriteAllText(manual, "保留");
            var old = File.ReadAllBytes(PathAt(0));
            world.GuildCount = 3;
            world.GuildRefreshNeeded = true;
            world.GuildList.Add(new GuildInfo(owner, "新行会") { GuildIndex = 2 });
            var waiting = new GuildInfo(owner, "后行会") { GuildIndex = 3, Name = null! };
            world.GuildList.Add(waiting);
            try
            {
                Invoke("SaveGuilds", true);
                Check.That(world.GuildRefreshNeeded && File.Exists(PathAt(2)) &&
                    File.ReadAllBytes(PathAt(0)).SequenceEqual(old), "重排未保留原数据");
            }
            finally { waiting.Name = "后行会"; }
        });
        Run("集合二", () =>
        {
            Invoke("SaveGuilds", true);
            using var first = new BinaryReader(File.OpenRead(Path.Combine(Settings.GuildPath, "0.mgd")));
            using var second = new BinaryReader(File.OpenRead(Path.Combine(Settings.GuildPath, "1.mgd")));
            Check.That(!world.GuildRefreshNeeded && new GuildInfo(first).GuildIndex == 2 &&
                new GuildInfo(second).GuildIndex == 3 && !File.Exists(Path.Combine(Settings.GuildPath, "2.mgd")) &&
                File.Exists(Path.Combine(Settings.GuildPath, "手工留存.mgd")), "行会重排或旧文件范围不符");
        });

        Run("分区一", () =>
        {
            Directory.CreateDirectory(Settings.ConquestsPath);
            var data = new ConquestGuildInfo { Info = new ConquestInfo { Index = 75 }, Owner = 12, NeedSave = true };
            world.ConquestList.Add(data);
            string path = Path.Combine(Settings.ConquestsPath, "75.mcd");
            using (var writer = new BinaryWriter(File.Create(path))) new ConquestGuildInfo { Owner = 1 }.Save(writer);
            File.WriteAllText(path + "o", "保留");
            Invoke("SaveConquests", true);
            using var reader = new BinaryReader(File.OpenRead(path));
            Check.That(new ConquestGuildInfo(reader).Owner == 12 && !data.NeedSave &&
                File.ReadAllText(path + "o") == "保留", "归属数据没有持久化");
        });

        Run("分区二", () =>
        {
            Directory.CreateDirectory(Settings.GoodsPath);
            var map = new Map(new MapInfo { FileName = "qa-goods", Index = 1 });
            var npc = new NPCObject(world.NPCInfoList.First(info => info.Index == 1))
                { CurrentMap = map, NeedSave = true };
            map.NPCs.Add(npc);
            world.MapList.Add(map);
            npc.UsedGoods.Add(TestItem());
            string path = Path.Combine(Settings.GoodsPath, "1.msd");
            using (var writer = new BinaryWriter(File.Create(path)))
            {
                writer.Write(9999);
                writer.Write(Envir.Version);
                writer.Write(Envir.CustomVersion);
                writer.Write(0);
            }
            File.WriteAllText(path + "o", "保留");
            Invoke("SaveGoods", true);
            using var reader = new BinaryReader(File.OpenRead(path));
            Check.That(reader.ReadInt32() == 9999 && reader.ReadInt32() == Envir.Version &&
                reader.ReadInt32() == Envir.CustomVersion && reader.ReadInt32() == 1 && !npc.NeedSave &&
                File.ReadAllText(path + "o") == "保留", "商品格式或持久状态不符");
        });
        Run("状态", () =>
        {
            var editor = Envir.Edit;
            var status = typeof(Envir).GetProperty("SaveAlert");
            var update = typeof(Envir).GetMethod("ReportVolumeSpace", hidden);
            update?.Invoke(editor, [5L * 1024 * 1024 * 1024 - 1]);
            Check.That(status?.GetValue(editor) is string label && label.Contains("空间"), "未报告空间不足");
            var m2 = typeof(Envir).GetProperty("ConsoleSaveAlert");
            Check.That(m2?.GetValue(null) is string text && text.Contains("空间"), "M2 漏掉编辑区的磁盘报警");
            update?.Invoke(editor, [5L * 1024 * 1024 * 1024]);
            Check.That(string.IsNullOrEmpty(status!.GetValue(editor) as string), "正常空间告警未复位");
        });
        File.WriteAllLines(Path.Combine(report, "检查.txt"), checks);
    }
}
