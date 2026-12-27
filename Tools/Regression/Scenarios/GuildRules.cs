using System.Reflection;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1303, "行会职位、权限、邀请和解散")]
    public static async Task<string> GuildRules(string root, string evidence, CancellationToken token)
    {
        string path = Path.Combine(evidence, "行会规则");
        await using (var lab = new Lab(root, path)) await lab.Start(Lab.FirstPort, token, "storage-GuildManagement");
        string[] rows = File.ReadAllLines(Path.Combine(path, "核对.txt"));
        int bad = rows.Count(x => !x.StartsWith("通过 "));
        Check.That(rows.Length == 9 && bad == 0, $"{rows.Length} 项中 {bad} 项失败：{rows.FirstOrDefault(x => !x.StartsWith("通过 "))}");
        return $"{rows.Length} 项通过，核对调职位的上下级、权限开关、行会战时的邀请和退出，以及解散后城堡、报名、行会战和联盟";
    }

    internal static void RulesGuildManagement(Envir world, string report)
    {
        var rows = new List<string>();
        void Run(string label, Action check) => RecordContinuity(rows, label, check);
        Directory.CreateDirectory(Settings.ConquestsPath);
        int number = 500;
        PlayerObject Person(string name)
        {
            var account = new AccountInfo();
            var info = new CharacterInfo { Name = name, Index = ++number, Level = 60, AccountInfo = account, Heroes = new HeroInfo[1], GuildIndex = -1 };
            world.CharacterList.Add(info);
            return new PlayerObject { Account = account, Info = info };
        }
        GuildObject Create(string name, out PlayerObject leader)
        {
            leader = Person(name + "会长");
            var info = new GuildInfo(leader, name) { GuildIndex = ++number };
            world.GuildList.Add(info);
            var guild = new GuildObject(info);
            leader.MyGuild = guild;
            leader.MyGuildRank = guild.Ranks[0];
            leader.Info.GuildIndex = info.GuildIndex;
            guild.Ranks[0].Members[0].Player = leader;
            return guild;
        }
        PlayerObject Join(GuildObject guild, string name, int rank)
        {
            var player = Person(name);
            guild.Ranks[rank].Members.Add(new GuildMember { Name = name, Id = player.Info.Index, Player = player, Online = true });
            guild.Info.Membercount++;
            player.MyGuild = guild;
            player.MyGuildRank = guild.Ranks[rank];
            player.Info.GuildIndex = guild.Guildindex;
            return player;
        }
        string RankOf(GuildObject guild, PlayerObject player) => guild.FindRank(player.Info.Name)?.Name ?? "没有";

        var home = Create("验收甲", out var boss);
        while (home.Ranks.Count < 4) home.Ranks.Add(new GuildRank { Name = "职位" + home.Ranks.Count, Index = home.Ranks.Count });
        for (int i = 0; i < 4; i++) { home.Ranks[i].Index = i; home.Ranks[i].Name = "职位" + i; }
        home.Ranks[1].Options = GuildRankOptions.CanChangeRank;
        var second = Join(home, "验收副手", 1);
        var peer = Join(home, "验收同级", 1);
        var third = Join(home, "验收三级", 2);
        var member = Join(home, "验收会员", 3);
        var boss2 = Join(home, "验收会长二", 0);
        var boss3 = Join(home, "验收会长三", 0);

        Run("副手能动低级会员", () =>
        {
            Check.That(home.ChangeRank(second, member.Info.Name, 2) && RankOf(home, member) == "职位2", "调不上去");
            Check.That(home.ChangeRank(second, member.Info.Name, 3) && RankOf(home, member) == "职位3", "调不回来");
        });
        Run("副手动不了会长和同级", () =>
        {
            Check.That(!home.ChangeRank(second, boss2.Info.Name, 3) && !home.ChangeRank(second, peer.Info.Name, 2) &&
                RankOf(home, boss2) == "职位0" && RankOf(home, peer) == "职位1", "越级调了职位");
        });
        Run("副手提不到自己这一级", () =>
        {
            Check.That(!home.ChangeRank(second, member.Info.Name, 1) && !home.ChangeRank(second, member.Info.Name, 0) &&
                !home.ChangeRank(second, second.Info.Name, 0) && RankOf(home, member) == "职位3" && RankOf(home, second) == "职位1", "提过头了");
        });
        Run("会长照常调", () =>
        {
            Check.That(home.ChangeRank(boss, peer.Info.Name, 0) && home.ChangeRank(boss, peer.Info.Name, 1) && RankOf(home, peer) == "职位1", "会长调不动");
        });
        Run("关权限只会关", () =>
        {
            var rank = home.Ranks[2];
            rank.Options = GuildRankOptions.CanKick;
            int bit = System.Numerics.BitOperations.TrailingZeroCount((int)GuildRankOptions.CanKick), other = bit == 0 ? 1 : 0;
            home.ChangeRankOption(boss, 2, other, "false");
            Check.That(rank.Options == GuildRankOptions.CanKick, "关着的被打开了");
            home.ChangeRankOption(boss, 2, bit, "false");
            home.ChangeRankOption(boss, 2, bit, "false");
            Check.That(rank.Options == 0, "关两次又开了");
            home.ChangeRankOption(boss, 2, bit, "true");
            home.ChangeRankOption(boss, 2, bit, "true");
            Check.That(rank.Options == GuildRankOptions.CanKick, "打不开");
        });

        var solo = Create("验收乙", out var captain);
        solo.Ranks[0].Options |= GuildRankOptions.CanKick;
        var guest = Person("验收来客");
        Run("行会战时不能把自己请出去", () =>
        {
            Check.That(solo.GoToWar(home), "没有宣战成功");
            captain.EditGuildMember(captain.Info.Name, "", 0, 1);
            Check.That(captain.MyGuild == solo && world.Guilds.Contains(solo), "开战时解散了");
        });
        Run("行会战时不收人", () =>
        {
            guest.PendingGuildInvite = solo;
            guest.GuildInvite(true);
            Check.That(guest.MyGuild == null && guest.PendingGuildInvite == null && solo.Info.Membercount == 1, "开战了还能进");
        });
        Run("解散后各处都不留", () =>
        {
            var info = new ConquestInfo { Index = 91, Name = "验收城", MapIndex = 9, FullMap = true, Type = ConquestType.Request };
            ConquestObject City(int owner, int attacker) => new(new ConquestGuildInfo { Info = info, Owner = owner, AttackerID = attacker, GoldStorage = 777, NPCRate = 20 })
                { ConquestMap = new Map(new MapInfo { Index = 9 }) };
            var owned = City(solo.Guildindex, home.Guildindex);
            owned.Guild = solo;
            solo.Conquest = owned;
            var target = City(home.Guildindex, solo.Guildindex);
            target.KingPoints[solo] = 3;
            var flag = new ConquestGuildFlagInfo { Info = new ConquestFlagInfo { Name = "旗" }, Conquest = target, Guild = solo };
            target.ControlPoints[flag] = new Dictionary<GuildObject, int> { [solo] = 2, [home] = 1 };
            typeof(ConquestObject).GetMethod("RegisterScriptWar", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(target, [new[] { solo }, 1]);
            world.Conquests.Add(owned);
            world.Conquests.Add(target);
            solo.AllyGuilds.Add(home);
            home.AllyGuilds.Add(solo);
            solo.Ranks[0].Members[0].Player = null;
            Check.That(solo.DeleteMember(captain, captain.Info.Name) && !world.Guilds.Contains(solo), "没有解散");
            Check.That(owned.Guild == null && owned.GuildInfo.Owner == -1 && owned.GuildInfo.NPCRate == 0 && owned.GuildInfo.GoldStorage == 777 &&
                owned.GuildInfo.AttackerID == home.Guildindex && owned.GuildInfo.NeedSave, "城堡还记着它，或者动了城库");
            Check.That(target.GuildInfo.AttackerID == -1 && target.GuildInfo.Owner == home.Guildindex && target.KingPoints.Count == 0 &&
                flag.Guild == null && target.ControlPoints[flag].Keys.Single() == home, "攻方、积分或旗子还留着");
            Check.That(File.ReadAllText(Path.Combine(Settings.ConquestsPath, "91.script-war.json")).Contains("\"Applicants\":[]"), "登记名单还留着");
            Check.That(world.GuildsAtWar.Count == 0 && home.WarringGuilds.Count == 0 && home.AllyGuilds.Count == 0, "行会战或联盟还留着");
        });
        Run("还有别人时唯一的会长不能走", () =>
        {
            var pair = Create("验收丙", out var only);
            pair.Ranks.Add(new GuildRank { Name = "会员", Index = pair.Ranks.Count });
            Join(pair, "验收丙员", pair.Ranks.Count - 1);
            Check.That(!pair.DeleteMember(only, only.Info.Name) && only.MyGuild == pair, "会长走了，剩下没有会长的行会");
        });
        File.WriteAllLines(Path.Combine(report, "核对.txt"), rows);
    }
}
