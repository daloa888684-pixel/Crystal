using System.Drawing;
using System.Reflection;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirNetwork;
using Server.MirObjects;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1309, "聊天命令、禁言、喇叭和好友")]
    public static async Task<string> SocialRules(string root, string evidence, CancellationToken token)
    {
        string path = Path.Combine(evidence, "聊天和好友规则");
        await using (var lab = new Lab(root, path)) await lab.Start(Lab.FirstPort, token, "storage-SocialTalk");
        string[] rows = File.ReadAllLines(Path.Combine(path, "核对.txt"));
        int bad = rows.Count(x => !x.StartsWith("通过 "));
        Check.That(rows.Length == 9 && bad == 0, $"{rows.Length} 项中 {bad} 项失败：{rows.FirstOrDefault(x => !x.StartsWith("通过 "))}");
        return $"{rows.Length} 项通过，核对按钮命令不算刷屏、禁言时的文字入口、喇叭、掷骰子、好友上限和组队邀请";
    }

    internal static void RulesSocialTalk(Envir world, string report) => WithRuntimeConnection(line => SocialTalkRules(world, report, line));

    private static void SocialTalkRules(Envir world, string report, MirConnection line)
    {
        var rows = new List<string>();
        void Run(string label, Action check) => RecordContinuity(rows, label, check);
        const BindingFlags inner = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        var here = new Map(new MapInfo { Index = 9, FileName = "验收甲" })
            { Width = 20, Height = 20, Cells = new Cell[20, 20], DoorIndex = new Door[20, 20] };
        for (int x = 0; x < 20; x++) for (int y = 0; y < 20; y++) here.Cells[x, y] = new Cell { Attribute = CellAttribute.Walk };
        var solo = new Map(new MapInfo { Index = 10, FileName = "验收乙", NoGroup = true });
        void At(long time) => typeof(Envir).GetProperty("Time")!.SetValue(world, time);
        long now = 500000;
        At(now);
        int number = 950;
        PlayerObject Person(string name)
        {
            var info = new CharacterInfo { Name = name, Index = ++number, Level = 40, AccountInfo = new AccountInfo(), Heroes = new HeroInfo[1], GuildIndex = -1 };
            world.CharacterList.Add(info);
            var player = new PlayerObject { Account = info.AccountInfo, Connection = line, Info = info, Stats = new Stats { [Stat.HP] = 100, [Stat.BagWeight] = 10000 }, HP = 100, CurrentMap = here, CurrentLocation = new Point(10, 10), AllowGroup = true };
            info.Player = player;
            info.Mount = new MountInfo(player);
            player.Node = new LinkedListNode<MapObject>(player);
            player.Report = new Reporting(player);
            world.Players.Add(player);
            return player;
        }
        var queue = (IEnumerable<Packet>)typeof(MirConnection).GetField("_sendList", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(line)!;
        typeof(Envir).GetField("QuestMissionNPC", inner)!.SetValue(world, System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(NPCScript)));
        int Said(string text) => queue.OfType<S.Chat>().Count(x => x.Message?.Contains(text) == true);
        PlayerObject one = Person("验收甲"), two = Person("验收乙");

        Run("连点按钮不会被禁言", () =>
        {
            for (int i = 0; i < 40; i++) { one.Chat("@MAP"); At(now += 300); }
            Check.That(ChatBanStore.GetExpiry(one.Info.Index) == default, "被禁言了");
        });
        Run("一秒里点太多会挡一下", () =>
        {
            At(now += 5000);
            int before = Said("验收甲");
            for (int i = 0; i < 30; i++) one.Chat("@MAP");
            Check.That(Said("验收甲") - before is > 5 and <= 20, $"跑了 {Said("验收甲") - before} 次");
            At(now += 5000);
        });
        Run("刷屏说话照样禁言，命令还能用", () =>
        {
            for (int i = 0; i < 12; i++) one.Chat("验收说话");
            Check.That(ChatBanStore.GetExpiry(one.Info.Index) > DateTime.UtcNow, "没有禁言");
            At(now += 5000);
            int before = Said("验收甲");
            one.Chat("@MAP");
            Check.That(Said("验收甲") == before + 1, "命令也用不了");
        });
        Run("禁言时不能寄带字的信", () =>
        {
            int mails = two.Info.Mail.Count;
            one.SendMail(two.Info.Name, "验收信件");
            At(now += 20000);
            one.SendMail(two.Info.Name, "验收信件", 0, new ulong[5], false);
            Check.That(two.Info.Mail.Count == mails, "寄出去了");
        });
        Run("掷骰子一到六都有", () =>
        {
            two.GroupMembers = [two];
            for (int i = 0; i < 300; i++) { two.Chat("@ROLL"); At(now += 2100); }
            two.GroupMembers = null;
            Check.That(Enumerable.Range(1, 6).All(n => queue.OfType<S.Chat>().Any(x => x.Type == ChatType.Group && x.Message.Contains(n.ToString()))), "掷不出六");
        });
        var horn = new ItemInfo { Index = 9902, Name = "QaHorn", Type = ItemType.Scroll, Shape = 8, StackSize = 10, RequiredClass = (RequiredClass)255, RequiredGender = (RequiredGender)255 };
        Run("喇叭没喊完不能再用", () =>
        {
            var pile = two.Info.Inventory[10] = new UserItem(horn) { UniqueID = 71000, Count = 3 };
            two.UseItem(pile.UniqueID);
            At(now += 5000);
            two.UseItem(pile.UniqueID);
            Check.That(two.HasMapShout && pile.Count == 2, $"还剩 {pile.Count} 个");
        });
        Run("没喊就下线会还回来", () =>
        {
            typeof(PlayerObject).GetMethod("ReturnWaitingHorn", inner)!.Invoke(two, null);
            int held = two.Info.Inventory.Where(x => x?.Info == horn).Sum(x => x.Count);
            Check.That(held == 3 && !two.HasMapShout, $"还剩 {held} 个");
        });
        Run("好友最多一百个，不能加自己", () =>
        {
            for (int i = 0; i < 110; i++)
            {
                var info = new CharacterInfo { Name = "QaFriend" + i, Index = 2000 + i, AccountInfo = new AccountInfo() };
                world.CharacterList.Add(info);
                two.AddFriend(info.Name, i % 2 == 0);
            }
            Check.That(two.Info.Friends.Count == 100, $"加了 {two.Info.Friends.Count} 个");
            var self = Person("QaSelf");
            self.AddFriend("qaself");
            Check.That(self.Info.Friends.Count == 0, "把自己加上了");
        });
        Run("走进单人地图后不能再答应组队", () =>
        {
            var lead = Person("验收队长");
            two.GroupMembers = null;
            two.GroupInvitation = lead;
            two.CurrentMap = solo;
            two.GroupInvite(true);
            Check.That(two.GroupMembers == null && lead.GroupMembers == null && two.GroupInvitation == null, "进队了");
            two.CurrentMap = here;
        });
        File.WriteAllLines(Path.Combine(report, "核对.txt"), rows);
    }
}
