using System.Reflection;
using System.Text;
using System.Text.Json;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1417, "脚本变量、二手货和账号同一批存")]
    public static async Task<string> OneBatchSave(string root, string evidence, CancellationToken token)
    {
        string report = Path.Combine(evidence, "同一批");
        await using (var sample = new Lab(root, report))
            await sample.Start(Lab.FirstPort, token, "storage-OneBatchSave");
        string[] rows = await File.ReadAllLinesAsync(Path.Combine(report, "同一批.txt"), token);
        Check.That(rows.Length >= 9 && rows.All(row => row.StartsWith("通过 ", StringComparison.Ordinal)), string.Join("；", rows));
        return $"{rows.Length} 项通过，核对脚本变量、角色扩展、副本次数、攻城登记、二手货跟账号一起写成或一起退回";
    }

    private static string ScriptWarRecord(ConquestObject castle)
    {
        object file = typeof(ConquestObject).GetMethod("CaptureScriptWar", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(castle, null)!;
        return Encoding.UTF8.GetString((byte[])file.GetType().GetProperty("Data")!.GetValue(file)!);
    }

    internal static void RulesOneBatchSave(Envir world, string report)
    {
        const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        const string dungeon = "Server.MirDungeon.json";
        string marker = Envir.AccountPath + ".pending", goods = Path.Combine(Settings.GoodsPath, "1.msd");
        string siege = Path.Combine(Settings.ConquestsPath, "88.script-war.json");
        var rows = new List<string>();
        void Run(string name, Action action) => RecordContinuity(rows, name, action);
        void Wait() => Check.That(SpinWait.SpinUntil(() => !world.Saving, TimeSpan.FromSeconds(8)), "存档没有释放写入状态");
        void Round() { world.BeginSaveAccounts(); Wait(); }
        T Hidden<T>(Type type, string name) => (T)type.GetField(name, hidden)!.GetValue(null)!;

        Directory.CreateDirectory(Envir.BackUpPath);
        world.SaveAccounts();
        world.LoadAccounts();
        world.LoadGuilds();
        ScriptVars.Load();
        CharacterExtraStore.Load();
        var account = new AccountInfo { Index = ++world.NextAccountID, AccountID = "QaBatch", Gold = 1_000 };
        world.AccountList.Add(account);
        var item = new UserItem(world.ItemInfoList.First(info => info.Index == Fixture.Sword))
            { UniqueID = ++world.NextUserItemID, CurrentDura = 1000, MaxDura = 1000 };
        account.Storage[0] = item;
        var map = new Map(new MapInfo { FileName = "qa-goods", Index = 1 });
        var npc = new NPCObject(world.NPCInfoList.First(info => info.Index == 1)) { CurrentMap = map };
        npc.UsedGoods.Clear();
        map.NPCs.Add(npc);
        world.MapList.Add(map);
        var castle = new ConquestObject(new ConquestGuildInfo { Info = new ConquestInfo { Index = 88, Name = "验收城", WarLength = 60 }, AttackerID = -1, Owner = -1 });
        world.Conquests.Add(castle);
        var record = typeof(ConquestObject).GetField("_scriptWar", hidden)!.GetValue(castle)!;
        var applicants = (HashSet<int>)record.GetType().GetProperty("Applicants")!.GetValue(record)!;
        var global = Hidden<ScriptVars.VarFile>(typeof(ScriptVars), "_data").Global;
        var hero = CharacterExtraStore.Get(new CharacterInfo { Index = 71, Name = "QaBatch" });
        var counts = (System.Collections.IDictionary)typeof(DungeonSystem).GetField("_counts", hidden)!.GetValue(null)!;
        string day = (string)typeof(DungeonSystem).GetMethod("DayKey", hidden)!.Invoke(null, null)!;

        // 走到第几步，每一样都记同一个数：领过几次、加了多少钱、转生、副本次数、报名，东西单数在商店、双数在仓库。
        int step = 0;
        void Next()
        {
            step++;
            account.Gold += 100;
            global.Int["G7"] = step;
            hero.Rebirth = step;
            var entry = Activator.CreateInstance(typeof(DungeonSystem).GetNestedType("CountEntry", hidden)!)!;
            entry.GetType().GetProperty("Day")!.SetValue(entry, day);
            entry.GetType().GetProperty("Count")!.SetValue(entry, step);
            var line = (System.Collections.IDictionary)Activator.CreateInstance(counts.GetType().GetGenericArguments()[1])!;
            line["验收副本"] = entry;
            counts[71] = line;
            typeof(DungeonSystem).GetField("_countsChanged", hidden)?.SetValue(null, 1);
            applicants.Clear();
            applicants.Add(step);
            typeof(ConquestObject).GetMethod("SaveScriptWar", hidden)!.Invoke(castle, [record]);
            bool shop = step % 2 == 1;
            account.Storage[0] = shop ? null : item;
            npc.UsedGoods.Clear();
            if (shop) npc.UsedGoods.Add(item);
            npc.NeedSave = true;
        }

        // 读回磁盘上的一整份，每一样各走到第几步
        AccountInfo SavedAccountOnDisk()
        {
            // 读档会把脚本变量和角色扩展也重新读一遍，读完换回正在跑的这一份。
            FieldInfo[] live = [typeof(ScriptVars).GetField("_data", hidden)!, typeof(CharacterExtraStore).GetField("_data", hidden)!];
            object?[] running = live.Select(field => field.GetValue(null)).ToArray();
            var view = new Envir();
            view.LoadDB();
            view.LoadAccounts();
            for (int i = 0; i < live.Length; i++) live[i].SetValue(null, running[i]);
            return view.AccountList.Single(a => a.AccountID == "QaBatch");
        }
        (long Gold, long Var, long Rebirth, long Dungeon, long Siege, int Storage, int Shop) Stored()
        {
            var saved = SavedAccountOnDisk();
            JsonElement Json(string file) => JsonDocument.Parse(File.ReadAllText(file)).RootElement;
            using var reader = new BinaryReader(File.OpenRead(goods));
            reader.ReadInt32(); int version = reader.ReadInt32(), custom = reader.ReadInt32(), count = reader.ReadInt32();
            int shop = Enumerable.Range(0, count).Count(_ => new UserItem(reader, version, custom).UniqueID == item.UniqueID);
            return ((saved.Gold - 1_000) / 100, Json(ScriptVars.FilePath).GetProperty("Global").GetProperty("Int").GetProperty("G7").GetInt64(),
                Json(CharacterExtraStore.FilePath).GetProperty("71").GetProperty("Rebirth").GetInt64(),
                Json(dungeon).GetProperty("71").GetProperty("验收副本").GetProperty("Count").GetInt64(),
                Json(siege).GetProperty("Applicants")[0].GetInt64(),
                saved.Storage.Count(i => i?.UniqueID == item.UniqueID), shop);
        }
        void At(int expected, string when)
        {
            var now = Stored();
            Check.That(now == (expected, expected, expected, expected, expected, expected % 2 == 0 ? 1 : 0, expected % 2), $"{when}，应当都停在第 {expected} 步，实际 {now}");
        }
        string[] files = [Envir.AccountPath, "Server.MirItemDetails.json", ScriptVars.FilePath, CharacterExtraStore.FilePath, dungeon, siege, goods];
        Dictionary<string, byte[]?> Copy() => files.ToDictionary(f => f, f => File.Exists(f) ? File.ReadAllBytes(f) : null);
        void PutBack(Dictionary<string, byte[]?> saved)
        {
            foreach (var (file, data) in saved)
                if (data != null) File.WriteAllBytes(file, data); else File.Delete(file);
        }

        Run("第一次存", () => { Next(); Round(); At(1, "存完"); });
        for (int round = 0; round < 2; round++)
        {
            string way = round == 0 ? "买走" : "卖出";
            Run("账号没写成 " + way, () =>
            {
                int before = step;
                Next();
                using (new BlockTestFile(Envir.AccountPath, true)) Round();
                At(before, "账号没写成");
                Round();
                At(step, "重试以后");
                Check.That(!npc.NeedSave && !File.Exists(marker), "存成以后还有没收尾的");
            });
            Run("停在写账号之前 " + way, () =>
            {
                int before = step;
                object gate = typeof(Envir).GetField("AccountPublication", hidden)!.GetValue(null)!;
                Next();
                Dictionary<string, byte[]?> stop;
                lock (gate) { world.BeginSaveAccounts(); stop = Copy(); }
                Wait();
                var last = Copy();
                PutBack(stop);
                At(before, "停在写账号之前");
                PutBack(last);
                At(step, "全部写完");
            });
            Next(); Round();
        }
        Run("上一份留成备用", () =>
        {
            Check.That(File.ReadAllText(ScriptVars.FilePath + ".bak").Contains($"\"G7\": {step - 1}") && File.ReadAllText(CharacterExtraStore.FilePath + ".bak").Contains($"\"Rebirth\":{step - 1}"), "备用的不是上一份");
            var time = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            File.SetLastWriteTimeUtc(ScriptVars.FilePath, time);
            Round();
            Check.That(File.GetLastWriteTimeUtc(ScriptVars.FilePath) == time, "没变化也重写了");
        });
        var older = Copy();
        Next(); Round();
        var newer = Copy();
        string[] extras = ["Server.MirScriptVars.json", "Server.MirExtra.json", dungeon, "siege/88", "goods/1"];
        string[] extraFiles = [ScriptVars.FilePath, CharacterExtraStore.FilePath, dungeon, siege, goods];
        for (int done = 0; done <= extras.Length; done++)
        {
            int replaced = done;
            Run($"换了 {replaced} 个就断电", () =>
            {
                PutBack(older);
                var batch = Guid.NewGuid();
                string suffix = "." + batch.ToString("N");
                for (int i = 0; i < extras.Length; i++)
                {
                    if (i >= replaced) { File.WriteAllBytes(extraFiles[i] + suffix + ".tmp", newer[extraFiles[i]]!); continue; }
                    File.WriteAllBytes(extraFiles[i] + suffix + ".old", older[extraFiles[i]]!);
                    File.WriteAllBytes(extraFiles[i], newer[extraFiles[i]]!);
                }
                File.WriteAllBytes(Envir.AccountPath + suffix + ".tmp", newer[Envir.AccountPath]!);
                File.WriteAllText(marker, JsonSerializer.Serialize(new { Batch = batch, Guilds = -1, Details = false, Created = new string?[extras.Length + 1],
                    GuildFiles = Array.Empty<int>(), CastleFiles = Array.Empty<int>(), Extras = extras }));
                At(step - 1, "重开以后");
                Check.That(!File.Exists(marker) && older.All(f => f.Value == null || f.Value.SequenceEqual(File.ReadAllBytes(f.Key))) &&
                    !Directory.EnumerateFiles(".", "*" + suffix + "*", SearchOption.AllDirectories).Any(), "没有整批退回");
            });
        }
        Run("认不出的记录", () =>
        {
            foreach (string key in new[] { "../外面.json", "goods/01", "goods/-1", "goods/", "siege/x", "Server.MirDB" })
            {
                PutBack(newer);
                File.WriteAllText(marker, JsonSerializer.Serialize(new { Batch = Guid.NewGuid(), Guilds = -1, Details = false, Created = new string?[2],
                    GuildFiles = Array.Empty<int>(), CastleFiles = Array.Empty<int>(), Extras = new[] { key } }));
                bool refused = false;
                try { new Envir().LoadAccounts(); } catch (Exception error) when (error.GetBaseException() is InvalidDataException) { refused = true; }
                File.Delete(marker);
                Check.That(refused && newer.All(f => f.Value == null || f.Value.SequenceEqual(File.ReadAllBytes(f.Key))), $"{key} 没有停下来");
            }
        });
        PutBack(newer);
        Run("只有旧的小文件", () =>
        {
            // 旧版存过一半的：账号是旧的，小文件是新的。照样能读，下一次存完两边就一致。
            PutBack(older);
            File.WriteAllBytes(ScriptVars.FilePath, newer[ScriptVars.FilePath]!);
            Check.That(Stored().Var == step && Stored().Gold == step - 1, "读回来的不是错开的那一份");
            Next();
            Round();
            At(step, "下一次存完");
        });
        Run("小文件被占用", () =>
        {
            int before = step;
            Next();
            using (new BlockTestFile(goods, true))
            {
                Round();
                Check.That(world.SaveAlert.Contains("1.msd"), "报警没说是哪个文件挡住的 " + world.SaveAlert);
            }
            At(before, "被占用时");
            Round();
            At(step, "放开以后");
            Check.That(world.SaveAlert.Length == 0, "存成以后还在报警 " + world.SaveAlert);
        });
        if (OperatingSystem.IsWindows())
        {
            foreach (var share in new[] { FileShare.None, FileShare.Read })
            {
                Run(share == FileShare.None ? "提交标记读取提示" : "提交标记清理提示", () =>
                {
                    File.WriteAllText(marker, JsonSerializer.Serialize(new
                    {
                        Batch = Guid.NewGuid(), Guilds = 0, Details = false, Created = new string?[1]
                    }));
                    string alert;
                    using (File.Open(marker, FileMode.Open, FileAccess.Read, share))
                    {
                        Round();
                        alert = world.SaveAlert;
                    }
                    Round();
                    At(step, "标记放开后");
                    Check.That(!File.Exists(marker) && world.SaveAlert.Length == 0, "补存后标记或报警没有清除");
                    Check.That(alert.Contains(marker), "存档报警没有指明提交标记 " + alert);
                });
            }
        }
        Run("停服那一次", () =>
        {
            Next();
            typeof(Envir).GetMethod("SaveGoods", hidden)!.Invoke(world, null);
            At(step, "收好二手货以后");
            world.MapList.Clear();
            typeof(Envir).GetMethod("SaveFinalAccounts", hidden)!.Invoke(world, null);
            At(step, "停服以后");
        });
        Run("跨服称号与离线记录按账号批次保存", () =>
        {
            const short title = 301;
            const string zone = "QaBatch";
            var member = new CharacterInfo
            {
                Index = 71, Name = zone, Level = 40, AccountInfo = account,
                CreationIP = "127.0.0.1", CreationDate = DateTime.UtcNow, Heroes = new HeroInfo[1]
            };
            world.CharacterList.Add(member);
            account.Characters.Add(member);
            world.NextCharacterID = Math.Max(world.NextCharacterID, member.Index);
            var rewards = typeof(Envir).Assembly.GetType("Server.MirEnvir.CrossSiegeRewards", true)!;
            var tick = rewards.GetMethod("Tick", hidden)!.CreateDelegate<Action>();
            string ini = Path.Combine(report, "称号.ini");
            File.WriteAllText(ini, $"[CrossSiegeRewards]\nEnabled=True\nWinnerTitleIndex={title}\n");
            bool added = RebirthTitleConfig.Titles.TryAdd(title, new ExtraLookInfo { Index = title, Name = "验收称号" });
            try
            {
                rewards.GetMethod("Load", hidden)!.Invoke(null, [new InIReader(ini), report, zone]);
                Round();
                Check.That(world.SaveAlert.Length == 0 && SavedAccountOnDisk().Characters.Single().Index == member.Index,
                    "验收角色没有存好 " + world.SaveAlert);
                for (int i = 0; i < 2; i++)
                {
                    var start = new DateTimeOffset(2020, 1, 1, 0, i, 0, TimeSpan.Zero);
                    string id = FormattableString.Invariant($"{zone}-{start:yyyyMMddHHmm}");
                    var result = new
                    {
                        Id = id, StartsAt = start, EndsAt = start.AddMinutes(1),
                        Winner = new { Zone = zone, Index = 1, Name = zone },
                        Participants = new[] { new { Zone = zone, Character = member.Index, member.Name, GuildIndex = 1 } }
                    };
                    File.WriteAllText(Path.Combine(report, $"war-{id}.json"), JsonSerializer.Serialize(result));
                    var before = Copy();
                    if (i == 0)
                    {
                        account.Gold -= 100;
                        hero.OfflinePlay = new OfflinePlayRecord { FromUtc = start.UtcDateTime, Minutes = 5, ExpPerMinute = 25 };
                    }
                    else
                    {
                        member.Experience += 125;
                        hero.OfflinePlay = null;
                    }

                    using (new BlockTestFile(Envir.AccountPath, true)) tick();
                    foreach (string path in new[] { Envir.AccountPath, CharacterExtraStore.FilePath })
                        Check.That(File.ReadAllBytes(path).AsSpan().SequenceEqual(before[path]), $"{path} 与上一批不一致");
                    Check.That(!hero.CrossSiegeTitleClaims.Contains(id) && hero.Titles.Contains(title) == (i == 1),
                        "称号或发放记录没有回退");

                    tick();
                    tick();
                    var saved = SavedAccountOnDisk();
                    var extra = JsonSerializer.Deserialize<Dictionary<int, CharacterExtra>>(File.ReadAllText(CharacterExtraStore.FilePath))![71];
                    Check.That(saved.Gold == account.Gold && saved.Characters.Single().Experience == member.Experience &&
                        extra.OfflinePlay?.Minutes == hero.OfflinePlay?.Minutes && extra.Titles.Count(t => t == title) == 1 &&
                        extra.CrossSiegeTitleClaims.Count == i + 1 && extra.CrossSiegeTitleClaims.Contains(id),
                        $"第 {i + 1} 次补发后金币 {saved.Gold}/{account.Gold}，经验 {saved.Characters.Single().Experience}/{member.Experience}，" +
                        $"离线分钟 {extra.OfflinePlay?.Minutes}/{hero.OfflinePlay?.Minutes}，称号 {extra.Titles.Count}，凭据 {extra.CrossSiegeTitleClaims?.Count}，{world.SaveAlert}");
                }
            }
            finally
            {
                rewards.GetMethod("Unload", hidden)!.Invoke(null, null);
                if (added) RebirthTitleConfig.Titles.Remove(title);
            }
        });
        File.WriteAllLines(Path.Combine(report, "同一批.txt"), rows);
    }
}
