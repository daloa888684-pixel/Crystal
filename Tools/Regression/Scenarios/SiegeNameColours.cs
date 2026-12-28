using System.Reflection;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirNetwork;
using Server.MirObjects;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1316, "战区里打人的名字颜色")]
    public static async Task<string> SiegeNames(string root, string evidence, CancellationToken token)
    {
        string path = Path.Combine(evidence, "战区名字");
        await using (var lab = new Lab(root, path)) await lab.Start(Lab.FirstPort, token, "storage-SiegeNames");
        string[] rows = File.ReadAllLines(Path.Combine(path, "核对.txt"));
        int bad = rows.Count(x => !x.StartsWith("通过 "));
        Check.That(rows.Length == 29 && bad == 0, $"{rows.Length} 项中 {bad} 项失败：{rows.FirstOrDefault(x => !x.StartsWith("通过 "))}");
        return $"{rows.Length} 项通过，核对砍人、下毒、打宝宝在战区里外的灰名，和占领喊话的钟点";
    }

    internal static void RulesSiegeNames(Envir world, string report) => WithRuntimeConnection(line => SiegeNamesChecks(world, report, line));

    private static void SiegeNamesChecks(Envir world, string report, MirConnection line)
    {
        var rows = new List<string>();
        int number = 1600;
        typeof(Envir).GetProperty(nameof(Envir.Time))!.SetValue(world, 100000L);
        var map = new Map(new MapInfo { Index = 1609, FileName = "验收战场", Title = "验收战场" }) { Width = 12, Height = 12, Cells = new Cell[12, 12], DoorIndex = new Door[12, 12] };
        for (int x = 0; x < 12; x++) for (int y = 0; y < 12; y++) map.Cells[x, y] = new Cell { Attribute = CellAttribute.Walk };
        PlayerObject Someone(int x, bool zone)
        {
            var account = new AccountInfo { Index = ++number };
            var info = new CharacterInfo { Name = "验收" + number, Index = number, Level = 30, AccountInfo = account, HP = 5000 };
            var player = new PlayerObject { Info = info, Account = account, CurrentMap = map, Connection = line, Stats = new Stats { [Stat.HP] = 5000 }, ArmourRate = 1, DamageRate = 1 };
            info.Player = player;
            info.Mount = new MountInfo(player);
            player.Report = new Reporting(player);
            player.CurrentLocation = new System.Drawing.Point(x, 5);
            player.WarZone = zone;
            player.Node = world.Objects.AddLast(player);
            map.AddObject(player);
            return player;
        }
        void Gone(MapObject one) { map.RemoveObject(one); if (one.Node != null) world.Objects.Remove(one.Node); one.Node = null; }
        MonsterObject Pet(PlayerObject master, byte ai = 0)
        {
            var pet = MonsterObject.GetMonster(new MonsterInfo { Index = ++number, Name = "验收宝宝", AI = ai, Stats = new Stats { [Stat.HP] = 5000 } });
            pet.CurrentMap = map;
            pet.CurrentLocation = new System.Drawing.Point(6, 6);
            pet.Stats = new Stats { [Stat.HP] = 5000 };
            pet.ArmourRate = pet.DamageRate = 1;
            pet.SetHP(5000);
            pet.Master = master;
            pet.Node = world.Objects.AddLast(pet);
            return pet;
        }
        // 攻击的人、挨打的人在不在战区里
        var spots = new[] { (Who: "都在战区", Hitter: true, Victim: true, Brown: false), ("都不在战区", false, false, true), ("挨打的在外面", true, false, true), ("挨打的在战区", false, true, false) };
        void Each(string way, Action<PlayerObject, PlayerObject> hit)
        {
            foreach (var (who, a, b, brown) in spots)
                RecordContinuity(rows, $"{way}，{who}", () =>
                {
                    var hitter = Someone(4, a);
                    var victim = Someone(5, b);
                    try
                    {
                        hit(hitter, victim);
                        Check.That(hitter.BrownTime > world.Time == brown, brown ? "没有灰名" : "变成灰名了");
                    }
                    finally { Gone(hitter); Gone(victim); }
                });
        }
        Each("砍人", (hitter, victim) => Check.That(victim.Attacked(hitter, 50, DefenceType.None, false) > 0, "没打中"));
        Each("下毒", (hitter, victim) => victim.ApplyPoison(new Poison { PType = PoisonType.Green, Owner = hitter, Duration = 5, TickSpeed = 1000, Value = 5 }, hitter, true));
        Each("打别人的宝宝", (hitter, victim) =>
        {
            var pet = Pet(victim);
            pet.Attacked(hitter, 50, DefenceType.None, false);
            bool struck = hitter.BrownTime > world.Time;
            hitter.BrownTime = 0;
            pet.ApplyPoison(new Poison { PType = PoisonType.Green, Owner = hitter, Duration = 5, TickSpeed = 1000, Value = 5 }, hitter, true);
            Check.That(struck == hitter.BrownTime > world.Time, $"砍宝宝 {struck}，给宝宝下毒 {hitter.BrownTime}");
            if (pet.Node != null) world.Objects.Remove(pet.Node);
        });
        (byte Ai, string Kind)[] special = [(3, "Tree"), (79, "HellKeeper"), (89, "IcePillar"), (128, "TucsonEgg")];
        foreach (var (ai, kind) in special)
            Each($"打宝宝 {kind}", (hitter, victim) =>
            {
                var pet = Pet(victim, ai);
                try
                {
                    Check.That(pet.GetType().Name == kind, $"宝宝种类不符，实际是 {pet.GetType().Name}");
                    Check.That(pet.Attacked(hitter, 50, DefenceType.ACAgility, false) > 0, "没打中");
                }
                finally { if (pet.Node != null) world.Objects.Remove(pet.Node); }
            });
        RecordContinuity(rows, "占领喊话的钟点按脚本的时区", () =>
        {
            double? old = ScriptLang.UtcOffset;
            try
            {
                ScriptLang.UtcOffset = 8;
                var castle = new ConquestObject(new ConquestGuildInfo { Info = new ConquestInfo { Index = 1601, Name = "验收城", MapIndex = 1609 }, AttackerID = -1, Owner = -1 }) { WarEndTime = new DateTime(2027, 1, 5, 13, 0, 0) };
                string text = (string)typeof(ConquestObject).GetMethod("SiegeEndText", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(castle, null);
                Check.That(text == "21:00", text);
            }
            finally { ScriptLang.UtcOffset = old; }
        });
        File.WriteAllLines(Path.Combine(report, "核对.txt"), rows);
    }
}
