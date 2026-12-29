using System.Drawing;
using System.Reflection;
using System.Text.Json;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirNetwork;
using Server.MirObjects;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal class GuildSupplies : FixtureProfile
{
    public override string Name => "guild-supplies";
    protected virtual string Horn => "WoomaHorn";
    protected virtual bool English => false;

    public override void Config()
    {
        File.WriteAllText("Configs/GuildSettings.ini", $"""
            [Guilds]
            MinimumLevel=1
            [Required-0]
            ItemName=
            Amount=1000000
            [Required-1]
            ItemName={Horn}
            Amount=1
            """);
        if (!English)
            File.WriteAllText("Configs/GmDatabaseNameAliases.json", JsonSerializer.Serialize(new { Items = new[]
            {
                new { Index = Fixture.Potion + 1, OriginalName = "WoomaHorn", CurrentName = "沃玛号角" },
                new { Index = Fixture.Potion + 2, OriginalName = "GoldOre", CurrentName = "金矿石" }
            } }));
    }

    public override void World(Envir world)
    {
        var horn = Item(world, English ? "Wooma Horn" : "沃玛号角", ItemType.CraftingMaterial);
        var gold = Item(world, English ? "Gold Ore" : "金矿石", ItemType.Ore);
        Check.That(horn.Index == Fixture.Potion + 1 && gold.Index == Fixture.Potion + 2, "验收库物品编号有变");
        Role(world, 1, false, 40, horn, horn).AccountInfo.Gold = 1_000_050;
    }

    public override void Scripts() => GuideScript("""
        [@Main]
        #SAY
        <建会/@CreateGuild>

        [@CreateGuild]
        #SAY
        建会
        """);
}

internal sealed class EnglishSupplies : GuildSupplies
{
    public override string Name => "english-supplies";
    protected override bool English => true;
}

internal sealed class MissingSupplies : GuildSupplies
{
    public override string Name => "missing-supplies";
    protected override string Horn => "QaUnknownHorn";
}

internal sealed class OreSupplies : GuildSupplies
{
    public override string Name => "storage-OreSupplies";

    public override void Config()
    {
        base.Config();
        File.WriteAllText("Configs/Mines.ini", """
            [Mine0]
            SpotRegenRate=1
            TotalSlots=1
            D0-ItemName=GoldOre
            D0-MinSlot=0
            D0-MaxSlot=0
            D0-MinDura=7
            D0-MaxDura=7
            D1-ItemName=QaUnknownOre
            D1-MinSlot=1
            D1-MaxSlot=1
            D0-BonusChance=0
            """);
    }

    public override void World(Envir world)
    {
        base.World(world);
        world.MapInfoList[0].MineIndex = 1;
    }
}

internal sealed class GuildRoster : FixtureProfile
{
    public override string Name => "storage-GuildRoster";

    public override void World(Envir world)
    {
        world.LoadGuilds();
        GuildInfo Guild(int id)
        {
            var leader = Role(world, id, false, 40);
            leader.GuildIndex = ++world.NextGuildID;
            var guild = new GuildInfo(new PlayerObject { Info = leader }, "验收会" + id) { GuildIndex = leader.GuildIndex };
            world.GuildList.Add(guild);
            return guild;
        }

        var group = Guild(1);
        var member = Role(world, 2, false, 30);
        member.GuildIndex = group.GuildIndex;
        member.Mail.Add(new MailInfo(member.Index, true) { Sender = "验收", Message = "留件", Gold = 31, DateSent = world.Now });
        group.Ranks.Add(new GuildRank { Name = "会员", Index = 1, Members = { new GuildMember { Id = member.Index, Name = member.Name } } });
        group.Membercount++;
        Guild(3).Gold = 702;
        Guild(4).StoredItems[0] = new GuildStorageItem { Item = world.CreateFreshItem(world.GetItemInfo(Fixture.Sword)) };
        Guild(5);
        Guild(6).Gold = 603;
        var old = world.AccountList.Last().Characters.Single();
        old.Deleted = true;
        old.DeleteDate = world.Now;

        var shared = Guild(7);
        var second = Role(world, 8, false, 40);
        second.GuildIndex = shared.GuildIndex;
        shared.Ranks[0].Members.Add(new GuildMember { Id = second.Index, Name = second.Name });
        shared.Membercount++;
        shared.Gold = 807;
        shared.StoredItems[0] = new GuildStorageItem { Item = world.CreateFreshItem(world.GetItemInfo(Fixture.Sword)) };
    }
}

internal static partial class Scenarios
{
    [Scenario(1427, "中英文建会材料和金币结算")]
    public static async Task<string> GuildMaterials(string root, string evidence, CancellationToken token)
    {
        await CheckMaterials(root, evidence, token, "english-supplies", true);
        await CheckMaterials(root, evidence, token, "guild-supplies", true);
        return "中英文库各收一个号角和一百万金币，核对另一个号角的编号与存档";
    }

    [Scenario(1428, "建会配置提示与材料保留")]
    public static async Task<string> GuildRequirements(string root, string evidence, CancellationToken token)
    {
        await CheckMaterials(root, evidence, token, "missing-supplies", false);
        return "开服提示配置位置，材料、金币留在原处";
    }

    private static async Task CheckMaterials(string root, string evidence, CancellationToken token, string profile, bool valid)
    {
        const int port = Lab.FirstPort;
        string path = Path.Combine(evidence, profile);
        await using var lab = new Lab(root, path);
        await lab.Start(port, token, profile);
        ulong[] horns;
        using (var player = await Join(1, port, false, token))
        {
            horns = player.Bag.Values.Where(i => i.ItemIndex == Fixture.Potion + 1).Select(i => i.UniqueID).Order().ToArray();
            Check.That(horns.Length == 2 && player.Gold == 1_000_050, "验收材料未备好");
            await player.Select(await OpenGuide(player, token), "@CreateGuild", token);
            await player.Expect<S.GuildNameRequest>(token);
            await player.Send(new C.GuildNameReturn { Name = "验收会" }, token);
            await player.Ping(token);
            int left = horns.Count(player.Bag.ContainsKey);
            Check.That(player.Gold == (valid ? 50 : 1_000_050) && left == (valid ? 1 : 2) &&
                player.HasBuffered<S.GuildStatus>(p => p.GuildName == "验收会") == valid,
                $"{profile} 剩余金币 {player.Gold}、原号角 {left}");
            if (!valid) Check.That(player.HasBuffered<S.Chat>(m => m.Message.Contains("建会要的东西没配好，请联系管理员")), "未提示配置错误");
        }
        await lab.Stop();
        var saved = ReadAccounts(lab).Single();
        var remaining = saved.Characters.Single().Items.Where(i => i.ItemIndex == Fixture.Potion + 1).ToArray();
        Check.That(saved.Gold == (valid ? 50 : 1_000_050) && remaining.All(i => i.Count == 1) &&
            remaining.Select(i => i.UniqueID).Order().SequenceEqual(horns.Skip(valid ? 1 : 0)), "存档的材料或金币不符");
        if (!valid) Check.That(File.ReadLines(Path.Combine(path, $"server-{port}.log")).Any(line =>
            line.Contains("GuildSettings.ini") && line.Contains("第 7 行") && line.Contains("QaUnknownHorn")), "未记录原配置位置和名称");
    }

    [Scenario(1429, "矿区按原名发放中文矿石")]
    public static async Task<string> MineMaterials(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, evidence);
        await lab.Start(Lab.FirstPort, token, "storage-OreSupplies");
        return "核对矿区、原名、矿石编号、数量、纯度和配置提示";
    }

    internal static void RulesOreSupplies(Envir world, string report) => WithRuntimeConnection(connection =>
    {
        Check.That(world.LoadDB(), "读取矿区库失败");
        var map = new Map(world.MapInfoList[0]);
        Check.That(map.Load(), "读取矿区地图失败");
        var info = new CharacterInfo { Index = 41, Name = "验收矿工", AccountInfo = new AccountInfo(), Heroes = [] };
        var miner = new PlayerObject { Info = info, Account = info.AccountInfo, Connection = connection, CurrentMap = map,
            CurrentLocation = new Point(15, 15), Stats = new Stats { [Stat.BagWeight] = 500 } };
        info.Player = miner;
        info.Mount = new MountInfo(miner);
        miner.Report = new Reporting(miner);
        // 所有落点都指向同一条矿石记录，直接走采矿命中后的发放流程。
        miner.GetMinePayout(map.Mine[16, 16].Mine);
        var ore = info.Inventory.SingleOrDefault(i => i != null);
        Check.That(ore?.Info.Name == "金矿石" && ore.ItemIndex == Fixture.Potion + 2 && ore.Count == 1 && ore.CurrentDura == 7000,
            $"矿石入包数量 {info.Inventory.Count(i => i != null)}，纯度 {ore?.CurrentDura}");
        Check.That(MessageQueue.Instance.MessageLog.Any(line => line.Contains("Mines.ini") &&
            line.Contains("第 9 行") && line.Contains("QaUnknownOre")), "未记录矿石所在行");
    });

    [Scenario(1430, "选人界面核对行会职位和仓库")]
    public static async Task<string> GuildRoleSelection(string root, string evidence, CancellationToken token)
    {
        string path = Path.Combine(evidence, "行会职位");
        await using (var lab = new Lab(root, path)) await lab.Start(Lab.FirstPort, token, "storage-GuildRoster");
        var rows = File.ReadAllLines(Path.Combine(path, "核对.txt"));
        Check.That(rows.Length == 9 && rows.All(x => x.StartsWith("通过 ")), string.Join("，", rows.Where(x => !x.StartsWith("通过 "))));
        return "会长、会员、空行会、金币、物品、旧角色与停服存档均核过";
    }

    internal static void RulesGuildRoster(Envir world, string report)
    {
        world.LoadAccounts();
        world.LoadGuilds();
        var rows = new List<string>();
        CharacterInfo Role(int id) => world.GetCharacterInfo($"QaRole{id:D3}");
        void CheckRole(int id, byte? expected, Func<bool> kept) => RecordContinuity(rows, $"角色 {id}", () =>
            WithRuntimeConnection(line =>
            {
                var role = Role(id);
                line.Account = role.AccountInfo;
                line.Stage = GameStage.Select;
                const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
                typeof(MirConnection).GetMethod("DeleteCharacter", hidden)!.Invoke(line, [new C.DeleteCharacter { CharacterIndex = role.Index }]);
                var sent = (IEnumerable<Packet>)typeof(MirConnection).GetField("_sendList", hidden)!.GetValue(line)!;
                bool reply = expected.HasValue ? sent.OfType<S.DeleteCharacter>().SingleOrDefault()?.Result == expected
                    : sent.OfType<S.DeleteCharacterSuccess>().SingleOrDefault()?.CharacterIndex == role.Index;
                Check.That(reply && role.Deleted == !expected.HasValue && kept(), $"角色 {id} 的结果或行会不符");
            }));

        ulong sword = world.GetGuild("验收会4").StoredItems[0].Item.UniqueID;
        CheckRole(1, 2, () => world.GetGuild("验收会1").Info.Membercount == 2);
        CheckRole(2, null, () => Role(2).GuildIndex == -1 && world.GetGuild("验收会1").Info.Membercount == 1 &&
            world.GetGuild("验收会1").FindRank(Role(2).Name) == null);
        CheckRole(3, 3, () => world.GetGuild("验收会3").Gold == 702);
        CheckRole(4, 3, () => world.GetGuild("验收会4").StoredItems[0].Item.UniqueID == sword);
        CheckRole(5, null, () => Role(5).GuildIndex == -1 && world.GetGuild("验收会5") == null);
        ulong sharedSword = world.GetGuild("验收会7").StoredItems[0].Item.UniqueID;
        bool OtherLeaderKept()
        {
            var guild = world.GetGuild("验收会7");
            return guild != null && Role(7).Deleted && Role(7).GuildIndex == -1 && !Role(8).Deleted &&
                Role(8).GuildIndex == guild.Info.GuildIndex && guild.Info.Membercount == 1 &&
                guild.Ranks[0].Members.Single().Id == Role(8).Index && guild.FindRank(Role(7).Name) == null &&
                guild.Gold == 807 && guild.StoredItems[0].Item.UniqueID == sharedSword;
        }
        CheckRole(7, null, OtherLeaderKept);
        CheckRole(8, 3, OtherLeaderKept);
        RecordContinuity(rows, "旧资料", () => Check.That(Role(6).Deleted && world.GetGuild("验收会6").Gold == 603 &&
            MessageQueue.Instance.MessageLog.Any(line => line.Contains("验收会6") && line.Contains(Role(6).Name) && line.Contains("已删")), "旧资料或提示不符"));
        world.SaveAccounts();
        world.LoadAccounts();
        world.LoadGuilds();
        RecordContinuity(rows, "读回", () => Check.That(world.GuildList.Count == 5 && OtherLeaderKept() && !Role(1).Deleted &&
            Role(2).Deleted && Role(2).GuildIndex == -1 && Role(2).Mail.Single().Gold == 31 &&
            world.GetGuild("验收会1").Info.Membercount == 1 && world.GetGuild("验收会3").Gold == 702 &&
            world.GetGuild("验收会4").StoredItems[0].Item.UniqueID == sword && world.GetGuild("验收会5") == null &&
            world.GetGuild("验收会6").Gold == 603, "角色、行会、仓库或留件存档不符"));
        File.WriteAllLines(Path.Combine(report, "核对.txt"), rows);
    }
}
