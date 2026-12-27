using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirNetwork;
using Server.MirObjects;
using Server.MirObjects.Monsters;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1315, "离开战区、行会升级和宝宝跳过去")]
    public static async Task<string> SiegeLeaving(string root, string evidence, CancellationToken token)
    {
        string path = Path.Combine(evidence, "离开战区");
        await using (var lab = new Lab(root, path)) await lab.Start(Lab.FirstPort, token, "storage-SiegeLeaving");
        string[] rows = File.ReadAllLines(Path.Combine(path, "核对.txt"));
        int bad = rows.Count(x => !x.StartsWith("通过 "));
        Check.That(rows.Length == 7 && bad == 0, $"{rows.Length} 项中 {bad} 项失败：{rows.FirstOrDefault(x => !x.StartsWith("通过 "))}");
        return $"{rows.Length} 项通过，核对离开战区以后的状态、行会升级扣经验、主人或目标不在时宝宝不跳，技能打到已经下线的人";
    }

    internal static void RulesSiegeLeaving(Envir world, string report) => WithRuntimeConnection(line => SiegeLeavingChecks(world, report, line));

    private static void SiegeLeavingChecks(Envir world, string report, MirConnection line)
    {
        var rows = new List<string>();
        int number = 1500;
        PlayerObject Someone(Map map, bool online = true)
        {
            var player = new PlayerObject { Info = new CharacterInfo { Name = "验收" + ++number, Index = number, Level = 1 }, CurrentMap = map, Connection = line };
            if (online) player.Node = world.Objects.AddLast(player);
            return player;
        }
        void Gone(MapObject one) { if (one.Node != null) world.Objects.Remove(one.Node); one.Node = null; }

        Map Ground(int index, string name)
        {
            var map = new Map(new MapInfo { Index = index, FileName = name, Title = name }) { Width = 12, Height = 12, Cells = new Cell[12, 12], DoorIndex = new Door[12, 12] };
            for (int x = 0; x < 12; x++) for (int y = 0; y < 12; y++) map.Cells[x, y] = new Cell { Attribute = CellAttribute.Walk };
            return map;
        }
        Map field = Ground(1509, "验收战场"), palace = Ground(1506, "验收皇宫"), town = Ground(1501, "验收城里");
        var castle = new ConquestObject(new ConquestGuildInfo { Info = new ConquestInfo { Index = 1500, Name = "验收城", MapIndex = 1509, PalaceIndex = 1506, FullMap = true,
            Type = ConquestType.Request, Game = ConquestGame.Classic, WarLength = 60 }, AttackerID = -1, Owner = -1 }) { ConquestMap = field };
        world.MapList.AddRange([field, palace, town]);
        field.Conquest.Add(castle);
        castle.GameType = ConquestGame.Classic;
        castle.StartType = ConquestType.Forced;
        castle.StartWar(ConquestGame.Classic);

        foreach (var (label, start) in new[] { ("死在攻城地图，回城复活", field), ("死在皇宫，回城复活", palace) })
            RecordContinuity(rows, label, () =>
            {
                var player = Someone(start);
                player.Info.AccountInfo = new AccountInfo { Index = number };
                player.Account = player.Info.AccountInfo;
                player.Info.Player = player;
                player.Info.Mount = new MountInfo(player);
                player.Report = new Reporting(player);
                player.Stats = new Stats { [Stat.HP] = 100 };
                player.BindMapIndex = town.Info.Index;
                player.BindLocation = new System.Drawing.Point(5, 5);
                player.CurrentLocation = new System.Drawing.Point(3, 3);
                start.AddObject(player);
                player.CheckConquest();
                Check.That(castle.WarIsOn && player.WarZone, $"打着 {castle.WarIsOn}，进了攻城地图却不算战区");
                player.Dead = true;
                player.TownRevive();
                Check.That(player.CurrentMap == town && !player.Dead, $"没有回城，在 {player.CurrentMap.Info.FileName}");
                Check.That(!player.WarZone, "回了城还算在战区");
                town.RemoveObject(player);
                Gone(player);
            });
        castle.WarIsOn = false;
        world.MapList.RemoveAll(map => map == field || map == palace || map == town);

        RecordContinuity(rows, "行会升一级扣掉这一级的经验", () =>
        {
            var old = Settings.Guild_ExperienceList.ToArray();
            float rate = Settings.Guild_ExpRate;
            try
            {
                Settings.Guild_ExpRate = 1;
                Settings.Guild_ExperienceList.Clear();
                Settings.Guild_ExperienceList.AddRange([100, 1000, 2000]);
                var guild = new GuildObject(new GuildInfo(Someone(town, online: false), "验收升级会") { GuildIndex = ++number });
                guild.Ranks[0].Members[0].Player = null;
                guild.Info.Level = 0;
                guild.Info.Experience = 0;
                guild.Info.MaxExperience = 100;
                guild.Info.NeedSave = false;
                guild.GainExp(150);
                Check.That(guild.Info.Level == 1 && guild.Info.Experience == 50 && guild.Info.MaxExperience == 1000, $"{guild.Info.Level} 级，剩 {guild.Info.Experience}/{guild.Info.MaxExperience}");
                Check.That(guild.Info.NeedSave, "涨了经验没有标要存盘");
                guild.GainExp(900);
                Check.That(guild.Info.Level == 1 && guild.Info.Experience == 950, $"没攒够就升了：{guild.Info.Level} 级，{guild.Info.Experience}");
                guild.GainExp(3000);
                Check.That(guild.Info.Level == 3 && guild.Info.Experience == 950 && guild.Info.MaxExperience == 0, $"连升两级后 {guild.Info.Level} 级，剩 {guild.Info.Experience}/{guild.Info.MaxExperience}");
            }
            finally
            {
                Settings.Guild_ExpRate = rate;
                Settings.Guild_ExperienceList.Clear();
                Settings.Guild_ExperienceList.AddRange(old);
            }
        });

        foreach (byte ai in new byte[] { 60, 61 })
            RecordContinuity(rows, $"宝宝 {ai} 等着跳过去时主人或目标不在了", () =>
            {
                var pet = MonsterObject.GetMonster(new MonsterInfo { Index = ++number, Name = "验收宝宝", AI = ai });
                pet.CurrentMap = field;
                var master = Someone(field);
                var target = Someone(field);
                pet.Master = master;
                Action jump = pet is VampireSpider spider ? () => spider.PetRecall(target) : () => ((SpittingToad)pet).PetRecall(target);
                Gone(target);
                target.Info = null;
                jump();
                Gone(master);
                master.Info = null;
                jump();
                Check.That(pet.CurrentMap == field, "跳走了");
            });
        RecordContinuity(rows, "目标到了别的地图就不跳", () =>
        {
            var pet = (VampireSpider)MonsterObject.GetMonster(new MonsterInfo { Index = ++number, Name = "验收宝宝", AI = 60 });
            pet.CurrentMap = field;
            var master = Someone(field);
            var target = Someone(town);
            pet.Master = master;
            pet.PetRecall(target);
            Check.That(pet.CurrentMap == field && pet.CurrentLocation == default, "跳到了不相干的位置");
            Gone(master);
            Gone(target);
        });
        RecordContinuity(rows, "技能还没到，人已经下线", () =>
        {
            var caster = Someone(field);
            var target = Someone(field);
            var pet = MonsterObject.GetMonster(new MonsterInfo { Index = ++number, Name = "验收宝宝" });
            pet.Node = world.Objects.AddLast(pet);
            pet.Master = caster;
            Gone(target);
            target.Info = null;
            foreach (AttackMode mode in new[] { AttackMode.RedBrown, AttackMode.Guild, AttackMode.All })
            {
                caster.AMode = mode;
                Check.That(!target.IsAttackTarget(caster) && !target.IsAttackTarget(pet) && !target.IsFriendlyTarget(caster), $"{mode} 还把下线的人当目标");
            }
            Gone(pet);
            Gone(caster);
        });
        File.WriteAllLines(Path.Combine(report, "核对.txt"), rows);
    }
}
