using System.Reflection;
using System.Text.Json;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1421, "账号和四份配套数据同时保存与补存")]
    public static async Task<string> JsonBatch(string root, string evidence, CancellationToken token)
    {
        string path = Path.Combine(evidence, "配套存盘");
        await using (var lab = new Lab(root, path)) await lab.Start(Lab.FirstPort, token, "storage-JsonBatch");
        string[] rows = File.ReadAllLines(Path.Combine(path, "核对.txt"));
        Check.That(rows.Length == 8 && rows.All(r => r.StartsWith("通过 ")), string.Join("；", rows));
        return string.Join("，", rows);
    }

    internal static void RulesJsonBatch(Envir world, string report)
    {
        const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        var rows = new List<string>();
        string[] files = [ScriptVars.FilePath, CharacterExtraStore.FilePath, PlayerAttrSystem.FilePath, GomAdminRates.FilePath];
        var waiting = (System.Collections.IDictionary)typeof(Envir).GetField("waitingExtras", hidden)!.GetValue(world)!;
        T Data<T>(Type type) => (T)type.GetField("_data", hidden)!.GetValue(null)!;
        IDisposable Occupy(string path) => OperatingSystem.IsWindows()
            ? File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None) : new BlockTestFile(path, false);
        Dictionary<string, byte[]> Before() => files.Append(Envir.AccountPath).ToDictionary(p => p, File.ReadAllBytes);
        bool Same(Dictionary<string, byte[]> saved) => saved.All(e => e.Value.SequenceEqual(File.ReadAllBytes(e.Key))) &&
            !File.Exists(Envir.AccountPath + ".pending");
        void Invoke(string method) => typeof(Envir).GetMethod(method, hidden)!.Invoke(world, null);
        void Retry(long time)
        {
            typeof(Envir).GetProperty(nameof(Envir.Time))!.SetValue(world, time);
            Invoke("CheckSaveRetries");
            Check.That(SpinWait.SpinUntil(() => !world.Saving, TimeSpan.FromSeconds(8)), "重试没有结束");
        }

        Directory.CreateDirectory(Envir.BackUpPath);
        world.SaveAccounts();
        world.LoadAccounts();
        world.LoadGuilds();
        var account = new AccountInfo { Index = ++world.NextAccountID, AccountID = "QaSide" };
        world.AccountList.Add(account);
        var item = new UserItem(world.ItemInfoList.First(i => i.Index == Fixture.Sword))
            { UniqueID = ++world.NextUserItemID, CurrentDura = 1000, MaxDura = 1000 };
        int step = 0;
        void Next()
        {
            step++;
            account.Gold = (uint)(1000 + step);
            Array.Clear(account.Storage, 0, 3);
            account.Storage[step % 3] = item;
            Data<ScriptVars.VarFile>(typeof(ScriptVars)).Global.Int["G7"] = step;
            CharacterExtraStore.Get(new CharacterInfo { Index = 71, Name = "QaSide" }).Rebirth = step;
            Data<PlayerAttrSystem.DataFile>(typeof(PlayerAttrSystem)).Players[71] =
                new PlayerAttrSystem.PlayerRec { Sources = new() { ["验收"] = new() { ["防御"] = step } } };
            Data<GomAdminRates.DataFile>(typeof(GomAdminRates)).AllMaps = new GomAdminRates.MapRec { Rate = 200 + step };
        }
        void Verify(string directory)
        {
            int Value(string file, params string[] keys)
            {
                using var json = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(directory, Path.GetFileName(file))));
                return keys.Aggregate(json.RootElement, (obj, key) => obj.GetProperty(key)).GetInt32();
            }
            Check.That(Value(files[0], "Global", "Int", "G7") == step && Value(files[1], "71", "Rebirth") == step &&
                Value(files[2], "Players", "71", "Sources", "验收", "防御") == step && Value(files[3], "AllMaps", "Rate") == 200 + step,
                $"四份数据没有一起到第 {step} 步");
        }

        RecordContinuity(rows, "后台整批停存和补存提示一致", () =>
        {
            Next();
            world.SaveAccounts();
            var saved = Before();
            long now = world.Time;
            Next();
            using (Occupy(ScriptVars.FilePath)) world.BeginSaveAccounts();
            string warning = world.SaveAlert;
            Check.That(Same(saved) && warning.Contains(Path.GetFileName(ScriptVars.FilePath)), "后台存盘没有保留整批或指出文件");
            Retry(now + Settings.Minute);
            Verify(".");
            Check.That(!warning.Contains("继续保存主档") && world.SaveAlert.Length == 0,
                $"后台提示不符，停存时 {warning}，补存后 {world.SaveAlert}");
        });

        foreach (string file in files)
        {
            RecordContinuity(rows, Path.GetFileName(file) + " 整批保留并定时补存", () =>
            {
                Next();
                world.SaveAccounts();
                var saved = Before();
                long now = world.Time;
                Next();
                using (new BlockTestFile(Envir.AccountPath, true)) world.SaveAccounts();
                var pending = files.ToDictionary(p => Path.GetFileName(p), p => waiting[Path.GetFileName(p)]);
                Check.That(pending.Values.All(v => v != null), "没有形成上一轮待存队列");
                Next();
                using (Occupy(file)) world.SaveAccounts();
                Check.That(world.SaveAlert.Contains(Path.GetFileName(file)), "红字没有指出文件");
                Check.That(Same(saved), "这一批只存了一部分");
                Check.That(pending.All(p => ReferenceEquals(p.Value, waiting[p.Key])), "上轮待存内容被丢弃或替换");
                Retry(now + Settings.Minute - 1);
                Check.That(Same(saved), "重试提前");
                Retry(now + Settings.Minute);
                Check.That(!world.SaveAlert.Contains(Path.GetFileName(file)) && waiting.Count == 0, "重试没有收尾");
                Verify(".");
                world.LoadAccounts();
                world.LoadGuilds();
                account = world.AccountList.Single(a => a.AccountID == "QaSide");
                Check.That(account.Gold == 1000 + step && account.Storage[step % 3]?.UniqueID == item.UniqueID &&
                    account.Storage.Count(i => i != null) == 1, "重新读档后钱或物品对不上");
            });
        }
        foreach (bool same in new[] { false, true })
        {
            RecordContinuity(rows, "备用档和主档" + (same ? "相同" : "不同") + "时等待核对", () =>
            {
                Next();
                world.SaveAccounts();
                Next();
                world.SaveAccounts();
                string file = ScriptVars.FilePath, backup = file + ".bak";
                if (same) File.WriteAllBytes(backup, File.ReadAllBytes(file));
                var saved = Before();
                saved[backup] = File.ReadAllBytes(backup);
                // 主档暂时缺失才会使用备用档。读完再放回原件，保留原先的重新核对检查。
                File.Move(file, file + ".qa");
                try { ScriptVars.Load(); }
                finally { File.Move(file + ".qa", file); }
                try
                {
                    account.Gold++;
                    world.SaveAccounts();
                    world.SaveAccounts();
                    Check.That(Same(saved) && world.SaveAlert.Contains("核对") && world.SaveAlert.Contains("停服"),
                        "主档重新可读后没有整批停存并提示处理办法");
                }
                finally { ScriptVars.Load(); }
            });
        }
        RecordContinuity(rows, "停服另存账号、配套数据和二手货", () =>
        {
            Next();
            world.SaveAccounts();
            var saved = Before();
            Next();
            world.NextAccountID++;
            var map = new Map(new MapInfo { FileName = "qa-goods", Index = 1 });
            var npc = new NPCObject(world.NPCInfoList.First(n => n.Index == 1)) { CurrentMap = map };
            world.MapList.Add(map);
            map.NPCs.Add(npc);
            npc.UsedGoods.Clear();
            npc.UsedGoods.Add(item);
            account.Storage[step % 3] = null;
            npc.NeedSave = true;
            var elapsed = System.Diagnostics.Stopwatch.StartNew();
            using (Occupy(ScriptVars.FilePath))
            {
                Invoke("SaveGoods");
                world.MapList.Clear();
                Invoke("SaveFinalAccounts");
            }
            Check.That(!world.Saving && elapsed.Elapsed < TimeSpan.FromSeconds(8) && Same(saved) &&
                world.SaveAlert.Contains("停服") && world.SaveAlert.Contains("应急存档"), "停服未及时结束、主档变化或缺少报警");
            string copy = Directory.GetDirectories(Path.Combine(Envir.BackUpPath, "应急存档")).Single();
            Verify(copy);
            string path = Path.Combine(copy, Path.GetFileName(Envir.AccountPath));
            Check.That(BitConverter.ToInt32(File.ReadAllBytes(path), 8) == world.NextAccountID, "应急账号不是最新一批");
            using var reader = new BinaryReader(File.OpenRead(Path.Combine(copy, "Goods", "1.msd")));
            reader.ReadInt32();
            int version = reader.ReadInt32(), custom = reader.ReadInt32();
            Check.That(reader.ReadInt32() == 1 && new UserItem(reader, version, custom).UniqueID == item.UniqueID, "二手货不齐");
        });
        File.WriteAllLines(Path.Combine(report, "核对.txt"), rows);
    }
}
