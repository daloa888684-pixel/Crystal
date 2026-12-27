using System.Reflection;
using Server;
using Server.MirDatabase;
using Server.Library.MirDatabase;
using Server.MirEnvir;
using Server.MirNetwork;
using Server.MirObjects;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1310, "行会领地的买卖和到期")]
    public static async Task<string> GuildLandRules(string root, string evidence, CancellationToken token)
    {
        string path = Path.Combine(evidence, "行会领地规则");
        await using (var lab = new Lab(root, path)) await lab.Start(Lab.FirstPort, token, "storage-GuildLand");
        string[] rows = File.ReadAllLines(Path.Combine(path, "核对.txt"));
        int bad = rows.Count(x => !x.StartsWith("通过 "));
        Check.That(rows.Length == 11 && bad == 0, $"{rows.Length} 项中 {bad} 项失败：{rows.FirstOrDefault(x => !x.StartsWith("通过 "))}");
        return $"{rows.Length} 项通过，核对领地地图不在时的处理、卖家、挂牌价和倒计时";
    }

    internal static void RulesGuildLand(Envir world, string report) => WithRuntimeConnection(line => GuildLandChecks(world, report, line));

    private static void GuildLandChecks(Envir world, string report, MirConnection line)
    {
        var rows = new List<string>();
        void Run(string label, Action check) => RecordContinuity(rows, label, check);
        int number = 600;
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
        GTMap Land(int index, string owner, int price)
        {
            var land = new GTMap { Index = index, Name = "验收领地" + index, Owner = owner, Leader = "None", Price = price };
            world.GTMapList.Add(land);
            return land;
        }
        void Reset() { world.GTMapList.Clear(); }
        var home = Create("验收甲会", out _);
        var buyer = Create("验收乙会", out var chief);
        var odd = Create("None", out _);

        Run("领地的图不在了也能照常走", () =>
        {
            Reset();
            home.GTIndex = 7;
            home.GTRent = world.Now.AddDays(1);
            home.Process();
            Check.That(home.GTIndex == 7, "没到期就收走了");
            home.GTRent = world.Now.AddDays(-1);
            home.Process();
            Check.That(home.GTIndex == -1, "到期没有收走");
        });
        Run("没主的领地钱不给别人", () =>
        {
            Reset();
            var land = Land(1, "None", 5000);
            buyer.Gold = 20000;
            uint other = odd.Gold;
            chief.PurchaseGuildTerritory("None");
            Check.That(buyer.GTIndex == 1 && buyer.Gold == 15000 && odd.Gold == other && land.Owner == "验收乙会", $"剩 {buyer.Gold}，别人多了 {odd.Gold - other}");
        });
        Run("交接时间按整天算", () => Check.That(world.GTMapList[0].Begin > 80000, $"还有 {world.GTMapList[0].Begin} 秒"));
        Run("从别的行会买，钱给卖家", () =>
        {
            Reset();
            Land(2, "验收甲会", 0);
            home.GTIndex = 2; home.GTRent = world.Now.AddDays(5); home.Gold = 100;
            buyer.EndGT();
            buyer.Gold = 9000;
            Check.That(home.GTForSale(null, 3000), "挂不上");
            chief.PurchaseGuildTerritory("验收甲会");
            Check.That(home.Gold == 3100 && home.GTIndex == -1 && buyer.Gold == 6000 && buyer.GTIndex == 2, $"卖家 {home.Gold}，买家 {buyer.Gold}");
        });
        Run("价钱和看到的不一样就不买，钱不够、已经有领地也不买", () =>
        {
            buyer.EndGT();
            home.EndGT();
            Reset();
            var land = Land(2, "验收甲会", 0);
            home.GTIndex = 2; home.GTRent = world.Now.AddDays(5); home.Gold = 100;
            buyer.Gold = 9000;
            home.GTForSale(null, 3000);
            chief.PurchaseGuildTerritory("验收甲会", 1000);
            Check.That(buyer.Gold == 9000 && buyer.GTIndex == -1 && land.Owner == "验收甲会", "价钱变了还是买了");
            buyer.Gold = 2999;
            chief.PurchaseGuildTerritory("验收甲会", 3000);
            Check.That(buyer.Gold == 2999 && buyer.GTIndex == -1, "钱不够还是买了");
            buyer.Gold = 9000; buyer.GTIndex = 8; buyer.GTRent = world.Now.AddDays(5);
            chief.PurchaseGuildTerritory("验收甲会", 3000);
            Check.That(buyer.Gold == 9000 && home.Gold == 100 && land.Owner == "验收甲会", "已经有领地还是买了");
            buyer.GTIndex = -1; buyer.GTRent = DateTime.MinValue;
            chief.PurchaseGuildTerritory("验收甲会", 3000);
            Check.That(buyer.Gold == 6000 && buyer.GTIndex == 2 && home.Gold == 3100, "价钱对的没买成");
        });
        Run("客户端能发的包服务端都认得", () =>
        {
            var known = typeof(Packet).GetMethod("GetClientPacket", BindingFlags.NonPublic | BindingFlags.Static)!;
            var missing = typeof(ClientPackets.PurchaseGuildTerritory).Assembly.GetTypes()
                .Where(x => x.Namespace == "ClientPackets" && x.IsSubclassOf(typeof(Packet)))
                .Where(x => known.Invoke(null, [((Packet)Activator.CreateInstance(x)!).Index])?.GetType() != x).Select(x => x.Name).ToList();
            Check.That(missing.Count == 0, string.Join(",", missing));
        });
        Run("重开后挂牌价还在", () =>
        {
            Reset();
            var land = Land(3, "None", 1);
            home.GTIndex = 3; home.GTRent = world.Now.AddDays(5); home.GTPrice = 4321;
            typeof(Envir).GetMethod("LoadGTInfo", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(world, null);
            Check.That(land.Price == 4321 && land.Owner == "验收甲会", $"挂牌 {land.Price}");
        });
        Run("到期后领地回到待售", () =>
        {
            home.GTRent = world.Now.AddDays(-1);
            home.Process();
            var land = world.GTMapList[0];
            Check.That(land.Owner == "None" && land.Price == Settings.BuyGTGold && land.Leader2 == "" && home.GTPrice == 0, "没有收干净");
        });
        // 存到盘上再读回来，等于突然断电重开
        world.GuildRefreshNeeded = false;
        world.GuildCount = world.GuildList.Count;
        typeof(Envir).GetField("guildsLoaded", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(world, true);
        void Flush(bool all) => typeof(Envir).GetMethod("SaveGuilds", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(world, [all]);
        GuildInfo OnDisk(GuildObject guild)
        {
            using var stream = File.OpenRead(Path.Combine(Settings.GuildPath, world.GuildList.IndexOf(guild.Info) + ".mgd"));
            using var reader = new BinaryReader(stream);
            return new GuildInfo(reader);
        }
        Run("买完就断电，两边的钱都对", () =>
        {
            Reset();
            Land(4, "验收甲会", 0);
            home.GTIndex = 4; home.GTRent = world.Now.AddDays(5); home.Gold = 100;
            buyer.EndGT();
            buyer.Gold = 9000;
            Flush(true);
            home.GTForSale(null, 3000);
            chief.PurchaseGuildTerritory("验收甲会");
            Flush(false);
            var (sold, bought) = (OnDisk(home), OnDisk(buyer));
            Check.That(sold.Gold == 3100 && sold.GTIndex == -1 && bought.Gold == 6000 && bought.GTIndex == 4,
                $"盘上卖家 {sold.Gold}/{sold.GTIndex}，买家 {bought.Gold}/{bought.GTIndex}");
        });
        Run("改了挂牌价会存盘", () =>
        {
            buyer.GTForSale(null, 2222);
            Flush(false);
            Check.That(OnDisk(buyer).GTPrice == 2222, "挂牌没存");
            buyer.EndGTSale(null);
            Flush(false);
            Check.That(OnDisk(buyer).GTPrice == 0, "撤牌没存");
        });
        Run("行会解散，领地放出来", () =>
        {
            typeof(GuildObject).GetMethod("CloseAffairs", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(buyer, null);
            var land = world.GTMapList[0];
            Check.That(land.Owner == "None" && land.Price == Settings.BuyGTGold && buyer.GTIndex == -1, "名字还占着");
        });
        File.WriteAllLines(Path.Combine(report, "核对.txt"), rows);
    }
}
