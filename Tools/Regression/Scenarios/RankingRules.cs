using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirNetwork;
using Server.MirObjects;
using System.Reflection;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1307, "排行榜的名次和翻页")]
    public static async Task<string> RankingRules(string root, string evidence, CancellationToken token)
    {
        string path = Path.Combine(evidence, "排行榜规则");
        await using (var lab = new Lab(root, path)) await lab.Start(Lab.FirstPort, token, "storage-RankingOrder");
        string[] rows = File.ReadAllLines(Path.Combine(path, "核对.txt"));
        int bad = rows.Count(x => !x.StartsWith("通过 "));
        Check.That(rows.Length == 7 && bad == 0, $"{rows.Length} 项中 {bad} 项失败：{rows.FirstOrDefault(x => !x.StartsWith("通过 "))}");
        return $"{rows.Length} 项通过，核对升级、掉级、转职、删除后的名次，只看在线时的翻页，和没升级时的经验";
    }

    internal static void RulesRankingOrder(Envir world, string report) => WithRuntimeConnection(line => RankingOrderRules(world, report, line));

    private static void RankingOrderRules(Envir world, string report, MirConnection line)
    {
        var rows = new List<string>();
        void Run(string label, Action check) => RecordContinuity(rows, label, check);
        world.RankTop.Clear();
        for (int i = 0; i < world.RankClass.Length; i++) world.RankClass[i] = [];
        int number = 800;
        CharacterInfo Role(ushort level, MirClass job = MirClass.Warrior)
        {
            var info = new CharacterInfo { Name = "验收排名" + ++number, Index = number, Level = level, Class = job, AccountInfo = new AccountInfo(), Heroes = [] };
            world.CharacterList.Add(info);
            world.CheckRankUpdate(info);
            return info;
        }
        var roles = Enumerable.Range(0, 6).Select(i => Role((ushort)(50 - i))).ToList();
        void Sound(string when)
        {
            foreach (var (list, type) in new[] { (world.RankTop, 0), (world.RankClass[0], 1), (world.RankClass[1], 1) })
            {
                Check.That(list.Select(x => x.PlayerId).Distinct().Count() == list.Count, when + "有人占两行");
                for (int i = 0; i < list.Count; i++)
                    Check.That(((CharacterInfo)list[i].info).Rank[type] == i + 1, $"{when}第 {i + 1} 行记的名次是 {((CharacterInfo)list[i].info).Rank[type]}");
                for (int i = 1; i < list.Count; i++)
                    Check.That(list[i - 1].level > list[i].level || list[i - 1].level == list[i].level && list[i - 1].Experience >= list[i].Experience, when + "顺序不对");
            }
        }
        Run("升级往上走", () => { roles[4].Level = 60; world.CheckRankUpdate(roles[4]); Sound("升级后"); Check.That(roles[4].Rank[0] == 1, "没到第一"); });
        Run("掉级往下走", () => { roles[4].Level = 48; world.CheckRankUpdate(roles[4]); Sound("掉级后"); Check.That(roles[4].Rank[0] is 3 or 4 && roles[0].Rank[0] == 1, $"名次 {roles[4].Rank[0]}"); });
        Run("拿掉第一名", () =>
        {
            world.RemoveRank(roles[0]);
            Sound("拿掉后");
            Check.That(world.RankTop.Count == 5 && world.RankClass[0].Count == 5, $"总榜 {world.RankTop.Count}，职业榜 {world.RankClass[0].Count}");
            foreach (var role in roles.Skip(1)) world.CheckRankUpdate(role);
            Sound("再刷一次后");
            Check.That(world.RankTop.Count == 5, "再刷一次多出来一行");
        });
        Run("转职换职业榜", () =>
        {
            roles[2].Class = MirClass.Wizard;
            world.CheckRankUpdate(roles[2]);
            Sound("转职后");
            Check.That(world.RankClass[0].All(x => x.PlayerId != roles[2].Index) && world.RankClass[1].Count == 1, "原来的职业榜还留着");
        });
        Run("改名后跟着变", () =>
        {
            roles[3].Name = "验收新名";
            world.CheckRankUpdate(roles[3]);
            Sound("改名后");
            Check.That(world.RankTop.Count(x => x.Name == "验收新名") == 1 && world.RankTop.Count == 5, "名单里没换名字");
        });
        Run("只看在线翻页", () =>
        {
            var many = Enumerable.Range(0, 60).Select(i => Role((ushort)(40 - i / 2), MirClass.Taoist)).ToList();
            for (int i = 0; i < many.Count; i += 2) world.Players.Add(new PlayerObject { Info = many[i], Account = many[i].AccountInfo });
            world.OnlineRankingCount[3] = 30;
            var queue = (IEnumerable<Packet>)typeof(MirConnection).GetField("_sendList", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(line)!;
            var seen = new List<long>();
            foreach (int page in new[] { 0, 20 })
            {
                world.GetRanking(line, 3, page, true);
                seen.AddRange(queue.OfType<S.Rankings>().Last().Listings);
            }
            Check.That(seen.Count == 30 && seen.Distinct().Count() == 30, $"两页共 {seen.Count} 行，不重复的 {seen.Distinct().Count()} 行");
        });
        Run("没升级时一小时刷一次", () =>
        {
            typeof(Envir).GetProperty("Time")!.SetValue(world, 1000L);
            var info = roles[1];
            var player = new PlayerObject { Info = info, Account = info.AccountInfo, Connection = line, Stats = new Stats(), CurrentMap = new Map(new MapInfo()), MaxExperience = 1000000 };
            player.Node = new LinkedListNode<MapObject>(player);
            info.Player = player;
            long Shown() => world.RankTop.Single(x => x.PlayerId == info.Index).Experience;
            player.GainExp(100);
            Check.That(player.Experience == 100 && Shown() == 0, "刚上线就刷了");
            typeof(Envir).GetProperty("Time")!.SetValue(world, 1000L + 3600 * 1000);
            player.GainExp(100);
            Check.That(Shown() == 200, $"榜上经验 {Shown()}");
        });
        File.WriteAllLines(Path.Combine(report, "核对.txt"), rows);
    }
}
