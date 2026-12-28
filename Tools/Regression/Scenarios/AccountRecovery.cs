using System.Reflection;
using System.Text.Json;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1418, "副本设置重读与开服恢复次数")]
    public static Task<string> DungeonCountRestore(string root, string evidence, CancellationToken token) =>
        RecoveryChecks(root, evidence, token, "DungeonCountRestore");

    [Scenario(1419, "应急存档同步保留账号配套数据")]
    public static Task<string> ExtraRecovery(string root, string evidence, CancellationToken token) =>
        RecoveryChecks(root, evidence, token, "ExtraRecovery");

    private static async Task<string> RecoveryChecks(string root, string evidence, CancellationToken token, string name)
    {
        string path = Path.Combine(evidence, name);
        await using (var lab = new Lab(root, path)) await lab.Start(Lab.FirstPort, token, "storage-" + name);
        var rows = File.ReadAllLines(Path.Combine(path, "核对.txt"));
        Check.That(rows.Length == 3 && rows.All(r => r.StartsWith("通过 ")), string.Join("；", rows));
        return string.Join("，", rows);
    }

    internal static void RulesDungeonCountRestore(Envir world, string report)
    {
        var rows = new List<string>();
        var player = new PlayerObject { Info = new CharacterInfo { Index = 71, Name = "QaCount" } };
        const string name = "验收副本";
        string file = DungeonSystem.CountFile;
        void Open() => typeof(Envir).GetMethod("ReadAccounts", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(world, [true]);
        int Count() => DungeonSystem.TodayCount(player, name);
        Directory.CreateDirectory(Envir.BackUpPath);
        world.SaveAccounts();
        world.LoadAccounts();
        DungeonSystem.SetTodayCount(player, name, 2);
        world.SaveAccounts();
        var saved = File.ReadAllBytes(file);
        RecordContinuity(rows, "重读副本设置保留今天次数", () =>
        {
            DungeonSystem.SetTodayCount(player, name, 5);
            DungeonSystem.Load();
            Check.That(Count() == 5 && saved.SequenceEqual(File.ReadAllBytes(file)), $"内存 {Count()} 次，应该是 5 次，磁盘仍应是原档");
        });
        RecordContinuity(rows, "先恢复同批文件再读次数", () =>
        {
            DungeonSystem.SetTodayCount(player, name, 7);
            world.SaveAccounts();
            var batch = Guid.NewGuid();
            string suffix = "." + batch.ToString("N");
            File.WriteAllBytes(file + suffix + ".old", saved);
            File.WriteAllBytes(Envir.AccountPath + suffix + ".tmp", File.ReadAllBytes(Envir.AccountPath));
            string marker = Envir.AccountPath + ".pending";
            File.WriteAllText(marker, JsonSerializer.Serialize(new { Batch = batch, Guilds = -1, Details = false,
                Created = new string?[2], GuildFiles = Array.Empty<int>(), CastleFiles = Array.Empty<int>(), Extras = new[] { Path.GetFileName(file) } }));
            DungeonSystem.Load();
            Open();
            Check.That(!File.Exists(marker) && saved.SequenceEqual(File.ReadAllBytes(file)) && Count() == 2, $"恢复后内存 {Count()} 次，应该是 2 次");
        });
        RecordContinuity(rows, "没有副本次数文件的旧档从零开始", () =>
        {
            File.Delete(file);
            Open();
            Check.That(Count() == 0, $"沿用了上次开服的 {Count()} 次");
        });
        File.WriteAllLines(Path.Combine(report, "核对.txt"), rows);
    }

    internal static void RulesExtraRecovery(Envir world, string report)
    {
        const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        var rows = new List<string>();
        Directory.CreateDirectory(Envir.BackUpPath);
        world.SaveAccounts();
        world.LoadAccounts();
        world.LoadGuilds();
        var player = new PlayerObject { Info = new CharacterInfo { Index = 71, Name = "QaSnapshot" } };
        var map = new Map(new MapInfo { FileName = "qa-goods", Index = 1 });
        var npc = new NPCObject(world.NPCInfoList.First(n => n.Index == 1)) { CurrentMap = map };
        map.NPCs.Add(npc);
        world.MapList.Add(map);
        var castle = new ConquestObject(new ConquestGuildInfo { Info = new ConquestInfo { Index = 88, Name = "验收城", WarLength = 60 }, AttackerID = -1, Owner = -1 });
        world.Conquests.Add(castle);
        var record = typeof(ConquestObject).GetField("_scriptWar", hidden)!.GetValue(castle)!;
        var applicants = (HashSet<int>)record.GetType().GetProperty("Applicants")!.GetValue(record)!;
        GuildObject Guild(int id)
        {
            var leader = new PlayerObject { Info = new CharacterInfo { Name = "验收" + id, Index = id } };
            return new GuildObject(new GuildInfo(leader, "验收会" + id) { GuildIndex = id });
        }
        var war = new GuildAtWar(Guild(801), Guild(802));
        world.GuildsAtWar.Add(war);
        void Set(int step)
        {
            DungeonSystem.SetTodayCount(player, "验收副本", step);
            applicants.Clear();
            applicants.Add(step);
            typeof(ConquestObject).GetMethod("SaveScriptWar", hidden)!.Invoke(castle, [record]);
            war.TimeRemaining = 10000 + step;
            npc.UsedGoods.Clear();
            npc.UsedGoods.Add(new UserItem(world.ItemInfoList.First(i => i.Index == Fixture.Sword))
                { UniqueID = (ulong)(900 + step), CurrentDura = 1000, MaxDura = 1000 });
            npc.NeedSave = true;
        }
        void Verify(string directory, int step, bool emergency)
        {
            string account = emergency ? Path.Combine(directory, Path.GetFileName(Envir.AccountPath)) : Envir.AccountPath;
            string goods = Path.Combine(emergency ? Path.Combine(directory, "Goods") : Settings.GoodsPath, "1.msd");
            string siege = Path.Combine(emergency ? Path.Combine(directory, "Conquests") : Settings.ConquestsPath, "88.script-war.json");
            string counts = Path.Combine(directory, "Server.MirDungeon.json"), wars = Path.Combine(directory, "Server.MirGuildWars.json");
            var missing = new[] { account, goods, siege, counts, wars }.Where(f => !File.Exists(f)).Select(Path.GetFileName).ToList();
            Check.That(missing.Count == 0, "缺少 " + string.Join("、", missing));
            using var reader = new BinaryReader(File.OpenRead(goods));
            reader.ReadInt32();
            int version = reader.ReadInt32(), custom = reader.ReadInt32();
            Check.That(reader.ReadInt32() == 1 && new UserItem(reader, version, custom).UniqueID == (ulong)(900 + step), "二手货不是同一批");
            using var a = JsonDocument.Parse(File.ReadAllBytes(counts));
            using var b = JsonDocument.Parse(File.ReadAllBytes(siege));
            using var c = JsonDocument.Parse(File.ReadAllBytes(wars));
            Check.That(a.RootElement.GetProperty("71").GetProperty("验收副本").GetProperty("Count").GetInt32() == step &&
                b.RootElement.GetProperty("Applicants")[0].GetInt32() == step && c.RootElement[0].GetProperty("Left").GetInt64() == 10000 + step, "副本、登记、行会战有旧值");
        }
        string folder = Path.Combine(Envir.BackUpPath, "应急存档");
        void Invoke(string method) => typeof(Envir).GetMethod(method, hidden)!.Invoke(world, null);
        Set(1);
        using (new BlockTestFile(Envir.AccountPath, true)) Invoke("SaveFinalAccounts");
        string first = Directory.GetDirectories(folder).Single();
        RecordContinuity(rows, "停服应急存档收齐待提交的四份数据", () =>
        {
            Check.That(!npc.NeedSave, "二手货没有进入待提交批次");
            Verify(first, 1, true);
        });
        Set(2);
        Invoke("SaveRecoverySnapshot");
        RecordContinuity(rows, "新改动优先且不覆盖前一次应急档", () =>
        {
            Verify(Directory.GetDirectories(folder).Single(f => f != first), 2, true);
            Verify(first, 1, true);
        });
        RecordContinuity(rows, "另存之后仍能正常提交新改动", () =>
        {
            Invoke("SaveFinalAccounts");
            Verify(".", 2, false);
        });
        File.WriteAllLines(Path.Combine(report, "核对.txt"), rows);
    }
}
