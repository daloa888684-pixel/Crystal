using System.Reflection;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1313, "行会战重开后接着打")]
    public static async Task<string> GuildWarKeep(string root, string evidence, CancellationToken token)
    {
        string path = Path.Combine(evidence, "行会战接着打");
        await using (var lab = new Lab(root, path)) await lab.Start(Lab.FirstPort, token, "storage-GuildWarKeep");
        string[] rows = File.ReadAllLines(Path.Combine(path, "核对.txt"));
        int bad = rows.Count(x => !x.StartsWith("通过 "));
        Check.That(rows.Length == 4 && bad == 0, $"{rows.Length} 项中 {bad} 项失败：{rows.FirstOrDefault(x => !x.StartsWith("通过 "))}");
        Check.That(new FileInfo(Path.Combine(path, $"server-{Lab.FirstPort}-errors.log")).Length == 0,
            "行会战存盘时产生了服务端错误，详见本机记录");
        return $"{rows.Length} 项通过，核对行会战剩余时间存盘、读回、结束，以及换了新区不误接";
    }

    internal static void RulesGuildWarKeep(Envir world, string report)
    {
        var rows = new List<string>();
        void Run(string label, Action check) => RecordContinuity(rows, label, check);
        world.LoadGuilds();
        int number = 700;
        void Open(params string[] names)
        {
            // 相当于重开服务端：行会对象全部换新
            world.Guilds.Clear();
            world.GuildList.Clear();
            number = 700;
            foreach (string name in names)
            {
                var info = new CharacterInfo { Name = name + "会长", Index = ++number, Level = 60, AccountInfo = new AccountInfo(), Heroes = new HeroInfo[1], GuildIndex = -1 };
                world.CharacterList.Add(info);
                var data = new GuildInfo(new PlayerObject { Account = info.AccountInfo, Info = info }, name) { GuildIndex = number };
                world.GuildList.Add(data);
                new GuildObject(data).Ranks[0].Members[0].Player = null;
            }
            world.NextGuildID = number;
            typeof(Envir).GetMethod("LoadGTInfo", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(world, null);
        }
        Open("验收甲会", "验收乙会", "验收丙会");
        void SaveAndCheckGuilds()
        {
            Check.That(world.TrySaveEditedAccounts(), "没存上");
            var view = new Envir();
            view.LoadDB();
            view.LoadAccounts();
            view.LoadGuilds();
            Check.That(view.GuildList.Select(g => (g.GuildIndex, g.Name)).SequenceEqual(
                world.GuildList.Select(g => (g.GuildIndex, g.Name))), "存回的行会名单不一致");
        }
        long half = Settings.Minute * Settings.Guild_WarTime / 2;
        Run("重开后接着打", () =>
        {
            Check.That(world.Guilds[0].GoToWar(world.Guilds[1]), "没开战");
            world.GuildsAtWar[0].TimeRemaining = half;
            SaveAndCheckGuilds();
            Open("验收甲会", "验收乙会", "验收丙会");
            Check.That(world.GuildsAtWar.Count == 1 && world.GuildsAtWar[0].TimeRemaining == half, $"剩 {world.GuildsAtWar.Count} 场");
            Check.That(world.Guilds[0].WarringGuilds.Contains(world.Guilds[1]) && world.Guilds[1].WarringGuilds.Contains(world.Guilds[0]) && !world.Guilds[2].IsAtWar(), "敌对关系不对");
        });
        Run("同一程序里再开一次不重复", () =>
        {
            Open("验收甲会", "验收乙会", "验收丙会");
            Check.That(world.GuildsAtWar.Count == 1 && world.Guilds[0].WarringGuilds.Count == 1 && world.GuildsAtWar[0].GuildA == world.Guilds[0], "重复了");
        });
        Run("换了行会不误接", () =>
        {
            Open("新区甲会", "新区乙会", "新区丙会");
            Check.That(world.GuildsAtWar.Count == 0 && !world.Guilds[0].IsAtWar(), "接到别的行会头上");
        });
        Run("打完了不再接", () =>
        {
            Open("验收甲会", "验收乙会", "验收丙会");
            Check.That(world.GuildsAtWar.Count == 1, "前面的记录没有了");
            world.GuildsAtWar[0].EndWar();
            world.GuildsAtWar.Clear();
            SaveAndCheckGuilds();
            Open("验收甲会", "验收乙会", "验收丙会");
            Check.That(world.GuildsAtWar.Count == 0, "又打起来了");
        });
        File.WriteAllLines(Path.Combine(report, "核对.txt"), rows);
    }
}
