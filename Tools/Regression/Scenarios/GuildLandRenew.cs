using Server;
using Server.Library.MirDatabase;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirNetwork;
using Server.MirObjects;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1015, "行会领地续租")]
    public static async Task<string> GuildLandRenew(string root, string evidence, CancellationToken token)
    {
        string path = Path.Combine(evidence, "领地续租");
        await using (var lab = new Lab(root, path)) await lab.Start(Lab.FirstPort, token, "storage-GuildLandRenew");
        string[] rows = File.ReadAllLines(Path.Combine(path, "核对.txt"));
        Check.That(rows.Length == 3 && rows.All(row => row.StartsWith("通过 ")), string.Join("；", rows.Where(row => !row.StartsWith("通过 "))));
        return "续租只扣租金、加租期，不改挂牌价；没挂牌的别人买不走，自己挂的价照旧";
    }

    internal static void RulesGuildLandRenew(Envir world, string report) => WithRuntimeConnection(line =>
    {
        var rows = new List<string>();
        int number = 700;
        GuildObject Create(string name, out PlayerObject leader)
        {
            var account = new AccountInfo();
            var info = new CharacterInfo { Name = name + "会长", Index = ++number, Level = 60, AccountInfo = account, Heroes = new HeroInfo[1], GuildIndex = -1 };
            world.CharacterList.Add(info);
            leader = new PlayerObject { Account = account, Info = info, Connection = line };
            var data = new GuildInfo(leader, name) { GuildIndex = ++number };
            world.GuildList.Add(data);
            var guild = new GuildObject(data);
            leader.MyGuild = guild;
            leader.MyGuildRank = guild.Ranks[0];
            leader.MyGuildRank.Index = 0;
            guild.Ranks[0].Members[0].Player = null;
            return guild;
        }
        var home = Create("续租甲会", out var owner);
        var other = Create("续租乙会", out var chief);
        world.GTMapList.Clear();
        var land = new GTMap { Index = 1, Name = "验收领地", Owner = home.Name, Leader = owner.Name, Price = 0 };
        world.GTMapList.Add(land);
        home.GTIndex = 1;
        home.GTRent = world.Now.AddDays(3);
        void Renew()
        {
            var segment = new NPCSegment(new NPCPage("[@续租]"), [], [], [], [], []);
            segment.ParseAct(segment.ActList, "EXTENDGT");
            Check.That(segment.ActList.Count == 1, "续租命令没认出来");
            segment.Check(owner);
        }

        RecordContinuity(rows, "续租只扣租金加租期", () =>
        {
            home.Gold = 5_000_000;
            DateTime rent = home.GTRent;
            Renew();
            Check.That(home.Gold == 5_000_000 - Settings.ExtendGT && home.GTRent == rent.AddDays(Settings.GTDays), $"剩 {home.Gold}，租到 {home.GTRent}");
        });
        RecordContinuity(rows, "续租以后没有挂出去卖", () =>
        {
            other.Gold = 50_000_000;
            int price = land.Price;
            chief.PurchaseGuildTerritory(home.Name);
            Check.That(price == 0 && land.Owner == home.Name && home.GTIndex == 1 && other.Gold == 50_000_000,
                $"挂牌 {price}，买的行会花了 {50_000_000 - other.Gold}，现在主人 {land.Owner}");
        });
        RecordContinuity(rows, "自己挂的价续租后照旧", () =>
        {
            land.Owner = home.Name;
            land.Price = 4321;
            home.GTIndex = 1;
            home.Gold = 5_000_000;
            Renew();
            Check.That(land.Price == 4321, $"挂牌变成 {land.Price}");
        });
        File.WriteAllLines(Path.Combine(report, "核对.txt"), rows);
    });
}
