using System.Reflection;
using System.Text.Json;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1101, "加强行会、城堡与账号同批存档")]
    public static async Task<string> GuildSaveConsistency(string root, string evidence, CancellationToken token)
    {
        string path = Path.Combine(evidence, "同批存档");
        await using (var check = new Lab(root, path))
            await check.Start(Lab.FirstPort, token, "guild-save-probe");
        var results = File.ReadAllLines(Path.Combine(path, "同批检查.txt"));
        int bad = results.Count(line => !line.StartsWith("通过 "));
        Check.That(bad == 0 && results.Length >= 10, $"有 {bad} 项未通过，详见本机记录");
        return $"完成 {results.Length} 项行会、城堡与账号同批提交和恢复检查";
    }

    internal static void GuildSaveBeforeStart(Envir world, string report)
    {
        const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        const int castleIndex = 76;
        string guildFile(int n) => Path.Combine(Settings.GuildPath, n + ".mgd");
        string castleFile = Path.Combine(Settings.ConquestsPath, castleIndex + ".mcd");
        string marker = Envir.AccountPath + ".pending";
        const string details = "Server.MirItemDetails.json";
        var rows = new List<string>();
        void Run(string name, Action action) => RecordContinuity(rows, name, action);
        void Invoke(string method, params object[] arguments) => typeof(Envir).GetMethod(method, hidden)!.Invoke(world, arguments);
        void Wait() => Check.That(SpinWait.SpinUntil(() => !world.Saving, TimeSpan.FromSeconds(8)), "存档没有释放写入状态");
        // 主循环每一轮自动存盘做的事
        void Round()
        {
            world.BeginSaveAccounts();
            Invoke("SaveGuilds", false);
            Invoke("SaveConquests", false);
            Wait();
        }

        Directory.CreateDirectory(Envir.BackUpPath);
        Directory.CreateDirectory(Settings.ConquestsPath);
        world.SaveAccounts();
        world.LoadAccounts();
        world.LoadGuilds();
        var owner = new PlayerObject { Info = new CharacterInfo { Name = "QaHead", Index = 1 } };
        var account = new AccountInfo { Index = ++world.NextAccountID, AccountID = "QaSaver", Gold = 100_000 };
        world.AccountList.Add(account);
        var other = new GuildInfo(owner, "同批甲") { GuildIndex = 1, Gold = 700 };
        var guild = new GuildInfo(owner, "同批乙") { GuildIndex = 2, Gold = 5_000 };
        world.GuildList.AddRange([other, guild]);
        world.NextGuildID = 2;
        world.GuildRefreshNeeded = true;
        var castle = new ConquestGuildInfo { Info = new ConquestInfo { Index = castleIndex }, Owner = 2, GoldStorage = 900, NeedSave = true };
        world.ConquestList.Add(castle);
        var item = new UserItem(world.ItemInfoList.First(info => info.Index == Fixture.Sword))
            { UniqueID = ++world.NextUserItemID, CurrentDura = 1000, MaxDura = 1000 };
        account.Storage[0] = item;
        Round();

        // 读回磁盘上的一整份，数一遍钱和那件东西
        (long Gold, int Items, uint Guild, uint Castle) Stored()
        {
            var view = new Envir();
            view.LoadDB();
            view.LoadAccounts();
            view.LoadGuilds();
            using var reader = new BinaryReader(File.OpenRead(castleFile));
            uint tax = new ConquestGuildInfo(reader).GoldStorage;
            long gold = view.AccountList.Sum(a => (long)a.Gold) + view.GuildList.Sum(g => (long)g.Gold) + tax;
            int items = view.AccountList.Sum(a => a.Storage.Count(i => i?.UniqueID == item.UniqueID)) +
                view.GuildList.Sum(g => g.StoredItems.Count(i => i?.Item?.UniqueID == item.UniqueID));
            return (gold, items, view.GuildList.Single(g => g.GuildIndex == 2).Gold, tax);
        }
        string[] Files() => [Envir.AccountPath, details, guildFile(0), guildFile(1), castleFile];
        Dictionary<string, byte[]?> Copy() => Files().ToDictionary(f => f, f => File.Exists(f) ? File.ReadAllBytes(f) : null);
        void PutBack(Dictionary<string, byte[]?> files)
        {
            foreach (var (file, data) in files)
                if (data != null) File.WriteAllBytes(file, data); else File.Delete(file);
        }
        bool Same(Dictionary<string, byte[]?> files) =>
            files.All(f => (f.Value == null) == !File.Exists(f.Key) && (f.Value == null || f.Value.SequenceEqual(File.ReadAllBytes(f.Key))));
        var start = Stored();
        void Whole(string when)
        {
            var now = Stored();
            Check.That(now.Gold == start.Gold && now.Items == 1, $"{when}，钱 {start.Gold}→{now.Gold}，东西 {now.Items} 件");
        }
        // 存进或取出一次：账号、行会、城堡三边都动
        void Move(uint gold, bool deposit)
        {
            uint tax = gold / 10;
            if (deposit)
            {
                account.Gold -= gold + tax; guild.Gold += gold; castle.GoldStorage += tax;
                guild.StoredItems[3] = new GuildStorageItem { Item = item, UserId = 1 }; account.Storage[0] = null;
            }
            else
            {
                guild.Gold -= gold; castle.GoldStorage -= tax; account.Gold += gold + tax;
                account.Storage[0] = item; guild.StoredItems[3] = null;
            }
            guild.NeedSave = castle.NeedSave = true;
        }

        Run("初始一份", () => Check.That(start == (105_700 + 900, 1, 5_000u, 900u), $"初始存档不符 {start}"));
        foreach (bool deposit in new[] { true, false })
        {
            string way = deposit ? "存入" : "取出";
            Run("主档没写成 " + way, () =>
            {
                var before = Copy();
                Move(3_000, deposit);
                using (new BlockTestFile(Envir.AccountPath, true)) Round();
                Check.That(Same(before), "主档没写成，配套文件却变了");
                Whole("主档没写成");
                Check.That(guild.NeedSave && castle.NeedSave, "没提交成却清掉了待存标记");
                Round();
                Whole("重试以后");
                Check.That(Stored().Guild == guild.Gold && Stored().Castle == castle.GoldStorage && !guild.NeedSave && !castle.NeedSave, "重试没有存进新值");
            });
            Run("主档替换之前 " + way, () =>
            {
                object gate = typeof(Envir).GetField("AccountPublication", hidden)!.GetValue(null)!;
                Move(4_000, deposit);
                var stops = new List<Dictionary<string, byte[]?>>();
                lock (gate) // 后台那一份停在这里，正好是断开的时刻
                {
                    world.BeginSaveAccounts();
                    stops.Add(Copy());
                    Invoke("SaveGuilds", false); stops.Add(Copy());
                    Invoke("SaveConquests", false); stops.Add(Copy());
                }
                Wait();
                var last = Copy();
                foreach (var stop in stops) { PutBack(stop); Whole("停在替换之前"); }
                PutBack(last);
                Whole("全部写完");
            });
            Run("单独补存 " + way, () => { Move(1_000, deposit); world.SaveAccounts(); Whole("只叫了补存"); Round(); });
        }
        Run("没有标记也要存", () =>
        {
            guild.Gold += 50; account.Gold -= 50; guild.NeedSave = false;
            Round();
            Whole("没标记");
            Check.That(Stored().Guild == guild.Gold, "改过的行会没有存");
        });
        Run("没变的不重写", () =>
        {
            var time = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            File.SetLastWriteTimeUtc(guildFile(0), time);
            Move(100, true); Round();
            Check.That(File.GetLastWriteTimeUtc(guildFile(0)) == time, "没改过的行会也重写了");
        });

        // 替换到一半停下：行会、城堡已经是新的，主档还是旧的
        void HalfWay(string json, Guid batch, Dictionary<string, byte[]?> old, Dictionary<string, byte[]?> fresh, params string[] replaced)
        {
            PutBack(old);
            string suffix = "." + batch.ToString("N");
            foreach (string file in replaced)
            {
                File.WriteAllBytes(file + suffix + ".old", old[file]!);
                File.WriteAllBytes(file, fresh[file]!);
            }
            File.WriteAllBytes(Envir.AccountPath + suffix + ".tmp", fresh[Envir.AccountPath]!);
            File.WriteAllText(marker, json);
        }
        var older = Copy();
        Move(100, false); Round();
        var newer = Copy();
        Run("替换到一半", () =>
        {
            var batch = Guid.NewGuid();
            HalfWay(JsonSerializer.Serialize(new { Batch = batch, Guilds = -1, Details = false, Created = new string?[3], GuildFiles = new[] { 1 }, CastleFiles = new[] { castleIndex } }),
                batch, older, newer, guildFile(1), castleFile);
            Whole("恢复以后");
            Check.That(Same(older) && !File.Exists(marker), "没有整批退回");
        });
        Run("旧版留下的记录", () =>
        {
            var batch = Guid.NewGuid();
            HalfWay(JsonSerializer.Serialize(new { Batch = batch, Guilds = 2, Details = false, Created = new string?[3] }), batch, older, newer, guildFile(0), guildFile(1));
            Stored();
            Check.That(older.Where(f => f.Key != castleFile).All(f => f.Value == null || f.Value.SequenceEqual(File.ReadAllBytes(f.Key))) && !File.Exists(marker), "旧记录没有退回");
        });
        Run("认不出的记录", () =>
        {
            foreach (string wrong in new[] { "\"Guilds\":-1", "\"Guilds\":-1,\"GuildFiles\":[1,1],\"CastleFiles\":[]", "\"Guilds\":-1,\"GuildFiles\":[-3],\"CastleFiles\":[]" })
            {
                PutBack(newer);
                File.WriteAllText(marker, $"{{\"Batch\":\"{Guid.NewGuid()}\",{wrong},\"Details\":false,\"Created\":[null,null,null]}}");
                bool refused = false;
                try { new Envir().LoadAccounts(); } catch (Exception error) when (error.GetBaseException() is InvalidDataException) { refused = true; }
                Check.That(refused && Same(newer) && File.Exists(marker), "认不出的记录没有停下来");
                File.Delete(marker);
            }
        });
        PutBack(newer);
        Run("留下的旧文件", () =>
        {
            string stale = guildFile(1) + "." + Guid.NewGuid().ToString("N") + ".old", mine = guildFile(1) + ".手工.old";
            File.WriteAllText(stale, "x"); File.WriteAllText(mine, "x");
            var clean = typeof(Envir).Assembly.GetType("Server.MirEnvir.DurableStore")!.GetMethod("CleanInterruptedWrites", hidden)!;
            File.WriteAllText(marker, "{}");
            clean.Invoke(null, null);
            Check.That(File.Exists(stale), "还没恢复就清掉了旧文件");
            File.Delete(marker);
            clean.Invoke(null, null);
            Check.That(!File.Exists(stale) && File.Exists(mine), "旧文件清理范围不符");
        });
        Run("停服没写成", () =>
        {
            var before = Copy();
            Move(200, true);
            using (new BlockTestFile(Envir.AccountPath, true)) Invoke("SaveFinalAccounts");
            Check.That(Same(before), "停服没写成，配套文件却变了");
            string folder = Path.Combine(Envir.BackUpPath, "应急存档");
            string? kept = Directory.Exists(folder) ? Directory.GetDirectories(folder).Max() : null;
            Check.That(kept != null && File.Exists(Path.Combine(kept, "Guilds", "1.mgd")) && File.Exists(Path.Combine(kept, "Conquests", castleIndex + ".mcd")) &&
                File.Exists(Path.Combine(kept, Path.GetFileName(Envir.AccountPath))), "没有留下整份应急存档");
            Invoke("SaveFinalAccounts");
            Whole("停服");
            Check.That(Stored().Guild == guild.Gold, "停服没有存进新值");
        });
        File.WriteAllLines(Path.Combine(report, "同批检查.txt"), rows);
    }
}
