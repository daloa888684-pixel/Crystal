using System.Reflection;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirNetwork;
using Server.MirObjects;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1314, "自动攻城占皇宫打到点才算完")]
    public static async Task<string> SiegeUntilTime(string root, string evidence, CancellationToken token)
    {
        string path = Path.Combine(evidence, "攻城打到点");
        await using (var lab = new Lab(root, path)) await lab.Start(Lab.FirstPort, token, "storage-SiegeUntilTime");
        string[] rows = File.ReadAllLines(Path.Combine(path, "核对.txt"));
        int bad = rows.Count(x => !x.StartsWith("通过 "));
        Check.That(rows.Length == 16 && bad == 0, $"{rows.Length} 项中 {bad} 项失败：{rows.FirstOrDefault(x => !x.StartsWith("通过 "))}");
        return $"{rows.Length} 项通过，核对中途易主、两家对峙、到点归属、没人占、断线、停服重开、跨零点、连续开战、新手行会、金库上锁，以及申请和强制开战照旧";
    }

    internal static void RulesSiegeUntilTime(Envir world, string report) => WithRuntimeConnection(line => SiegeUntilTimeChecks(world, report, line));

    private static void SiegeUntilTimeChecks(Envir world, string report, MirConnection line)
    {
        var rows = new List<string>();
        const BindingFlags inner = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        var origin = (DateTime)typeof(Envir).GetField("_startTime", inner)!.GetValue(world)!;
        void At(DateTime when) => typeof(Envir).GetProperty(nameof(Envir.Time))!.SetValue(world, (long)Math.Ceiling((when - origin).TotalMilliseconds));
        DateTime monday = origin.Date.AddDays(8 - (int)origin.DayOfWeek + 7), open = monday.AddHours(20);
        Directory.CreateDirectory(Settings.ConquestsPath);
        int number = 1400;
        GuildObject NewGuild(string name)
        {
            var leader = new PlayerObject { Info = new CharacterInfo { Name = name + "会长", Index = ++number } };
            var guild = new GuildObject(new GuildInfo(leader, name) { GuildIndex = number });
            guild.Ranks[0].Members[0].Player = null;
            if (!world.Guilds.Contains(guild)) world.Guilds.Add(guild);
            return guild;
        }
        GuildObject north = NewGuild("北盟"), south = NewGuild("南盟");
        Map palace = null!;
        ConquestObject castle = null!;
        ConquestObject Castle(ConquestType type, int hour = 20, int minutes = 60)
        {
            var info = new ConquestInfo { Index = ++number, Name = "验收城" + number, MapIndex = 9, PalaceIndex = 6, FullMap = true,
                Type = type, Game = ConquestGame.CapturePalace, StartHour = (byte)hour, WarLength = minutes, Monday = true };
            return new ConquestObject(new ConquestGuildInfo { Info = info, AttackerID = -1, Owner = -1 })
                { ConquestMap = new Map(new MapInfo { Index = 9 }), StartType = type };
        }
        var tick = typeof(ConquestObject).GetMethod("ProcessPalace", inner);
        void Pass(DateTime when) { At(when); castle.ScheduleTimer = 0; tick?.Invoke(castle, null); castle.Process(); }
        PlayerObject Enter(GuildObject? guild, bool walk = true)
        {
            var player = new PlayerObject { Info = new CharacterInfo { Name = "验收" + ++number, Index = number }, MyGuild = guild,
                CurrentMap = palace, WarZone = true, Connection = line };
            palace.Players.Add(player);
            world.Players.Add(player);
            if (walk) player.CheckConquest(true);
            return player;
        }
        void Leave(PlayerObject player) { palace.Players.Remove(player); world.Players.Remove(player); }
        int Heard(string part) => ((IEnumerable<Packet>)typeof(MirConnection).GetField("_sendList", inner)!.GetValue(line)!)
            .OfType<ServerPackets.Chat>().Count(p => p.Message.Contains(castle.Info.Name) && p.Message.Contains(part));
        void Run(string label, Action check) => RecordContinuity(rows, label, () =>
        {
            palace = new Map(new MapInfo { Index = 6 });
            world.MapList.Add(palace);
            try { check(); }
            finally
            {
                if (castle.WarIsOn) castle.WarIsOn = false;
                foreach (var player in palace.Players.ToArray()) world.Players.Remove(player);
                world.MapList.Remove(palace);
                north.Conquest = south.Conquest = null;
            }
        });

        Run("中途占下只换城主，不停也不重开", () =>
        {
            castle = Castle(ConquestType.Auto);
            Pass(open.AddMinutes(1));
            Enter(north);
            Check.That(castle.Guild == north && castle.WarIsOn, $"城主 {castle.Guild?.Name}，还在打 {castle.WarIsOn}");
            DateTime started = castle.WarStartTime;
            for (int minute = 2; minute < 60; minute++)
            {
                Pass(open.AddMinutes(minute));
                Check.That(castle.WarIsOn && castle.WarStartTime == started && castle.Guild == north, $"第 {minute} 分钟停了或重开了");
            }
            Check.That(Heard("占领") == 1 && Heard("结束，") == 0, $"占领报了 {Heard("占领")} 次，结束报了 {Heard("结束，")} 次");
        });
        Run("皇宫里还有城主的人，冲进去不算占", () =>
        {
            castle = Castle(ConquestType.Auto);
            Pass(open.AddMinutes(1));
            var guard = Enter(north);
            Enter(south);
            Check.That(castle.Guild == north, "冲进去就抢走了");
            guard.Dead = true;
            Pass(open.AddMinutes(2));
            Check.That(castle.Guild == south && castle.WarIsOn && north.Conquest == null && south.Conquest == castle, $"守的人死光了，城主还是 {castle.Guild?.Name}");
        });
        Run("死人和没行会的人不算", () =>
        {
            castle = Castle(ConquestType.Auto);
            Pass(open.AddMinutes(1));
            Enter(null);
            Check.That(castle.Guild == null, "没行会的人占了城");
            Enter(south, walk: false).Dead = true;
            Enter(north);
            Check.That(castle.Guild == north, "死人或没行会的人挡住了");
        });
        Run("新手行会的人不算，也挡不住别人", () =>
        {
            var rookies = NewGuild(Settings.NewbieGuild.ToUpperInvariant());
            castle = Castle(ConquestType.Auto);
            Pass(open.AddMinutes(1));
            Enter(rookies);
            Pass(open.AddMinutes(2));
            Check.That(castle.Guild == null, "城归了新手行会");
            Enter(south);
            Check.That(castle.Guild == south, "新手挡住了别人占城");
            world.Guilds.Remove(rookies);
        });
        void Take(PlayerObject player, string line)
        {
            var segment = new NPCSegment(new NPCPage("[@取钱]"), [], [], [], [], []);
            segment.ParseAct(segment.ActList, line);
            Check.That(segment.ActList.Count == 1, line + " 没认出来");
            world.Conquests.Insert(0, castle);
            try { segment.Check(player); }
            finally { world.Conquests.Remove(castle); }
        }
        void Locked(PlayerObject player, bool locked, string when)
        {
            foreach (string line in new[] { "TAKECONQUESTGOLD " + castle.Info.Index, "TAKECASTLEGOLD 400" })
            {
                castle.GuildInfo.GoldStorage = 1000;
                uint had = player.MyGuild.Gold;
                int heard = Heard("金库的钱");
                Take(player, line);
                uint left = castle.GuildInfo.GoldStorage, got = player.MyGuild.Gold - had;
                bool own = line.StartsWith("TAKECONQUEST");
                Check.That(locked ? left == 1000 && got == 0 && Heard("金库的钱") == heard + 1
                    : left == (own ? 0u : 600u) && got == (own ? 1000u : 0u) && Heard("金库的钱") == heard,
                    $"{when} {line}：金库剩 {left}，行会多了 {got}，提示 {Heard("金库的钱") - heard} 次");
            }
        }
        Run("没打完不能从金库取钱，打完归谁谁取", () =>
        {
            castle = Castle(ConquestType.Auto);
            Pass(open.AddMinutes(-5));
            castle.Guild = north;
            castle.GuildInfo.Owner = north.Guildindex;
            north.Conquest = castle;
            var chief = Enter(north, walk: false);
            world.Players.Remove(chief); // 人只留在皇宫里，开战和停战时不给他们发外观
            Locked(chief, false, "开打以前");
            Pass(open.AddMinutes(1));
            Locked(chief, true, "刚开打");
            chief.Dead = true;
            var raider = Enter(south);
            world.Players.Remove(raider);
            Check.That(castle.Guild == south, "没有换城主");
            Locked(raider, true, "中途占下");

            using var stream = new MemoryStream();
            using (var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, true)) castle.GuildInfo.Save(writer);
            stream.Position = 0;
            using var reader = new BinaryReader(stream);
            var info = castle.Info;
            At(open.AddMinutes(20));
            castle = new ConquestObject(new ConquestGuildInfo(reader) { Info = info }) { ConquestMap = new Map(new MapInfo { Index = 9 }), Guild = south };
            south.Conquest = castle;
            castle.Bind();
            Check.That(!castle.WarIsOn, "重开服还没接着打才对");
            Locked(raider, true, "刚重开服");
            Pass(open.AddMinutes(20).AddSeconds(1));
            Check.That(castle.WarIsOn, "重开服没有接着打");
            Locked(raider, true, "重开服接着打");
            Pass(open.AddMinutes(60));
            Check.That(!castle.WarIsOn, "到点没停");
            Locked(raider, false, "打完以后");
        });
        Run("别的攻城不锁金库，管理员提前停战也马上解开", () =>
        {
            foreach (var type in new[] { ConquestType.Request, ConquestType.Forced, ConquestType.Auto })
            {
                castle = Castle(type == ConquestType.Forced ? ConquestType.Auto : type);
                castle.GuildInfo.AttackerID = south.Guildindex;
                if (type == ConquestType.Forced)
                {
                    At(monday.AddHours(10));
                    castle.StartType = type;
                    castle.StartWar(castle.Info.Game);
                }
                else Pass(open.AddMinutes(1));
                Check.That(castle.WarIsOn, "没有开战");
                castle.Guild = north;
                castle.GuildInfo.Owner = north.Guildindex;
                var chief = Enter(north, walk: false);
                if (type == ConquestType.Auto) castle.WarIsOn = false;
                Locked(chief, false, type.ToString());
                if (castle.WarIsOn) castle.WarIsOn = false;
                Leave(chief);
            }
        });
        Run("到点停，归最后占着的", () =>
        {
            castle = Castle(ConquestType.Auto);
            Pass(open.AddMinutes(1));
            var first = Enter(north);
            Leave(first);
            Pass(open.AddMinutes(59));
            Enter(south);
            At(open.AddMinutes(60));
            tick?.Invoke(castle, null);
            Check.That(!castle.WarIsOn && castle.Guild == south && castle.GuildInfo.Owner == south.Guildindex, $"还在打 {castle.WarIsOn}，城主 {castle.Guild?.Name}");
            Check.That(Heard("占领") == 2 && Heard("归「南盟」") == 1, "占领或结束没有报对");
            Pass(open.AddMinutes(61));
            Check.That(!castle.WarIsOn, "又开了一场");
        });
        Run("过了点再进皇宫不算", () =>
        {
            castle = Castle(ConquestType.Auto);
            Pass(open.AddMinutes(1));
            Leave(Enter(north));
            At(open.AddMinutes(60).AddMilliseconds(300));
            Enter(south);
            Check.That(castle.Guild == north, "过了点还能抢");
            Pass(open.AddMinutes(60).AddSeconds(1));
            Check.That(!castle.WarIsOn && castle.Guild == north, "到点没停或换了城主");
        });
        Run("没人占，原来的城主留着；没城主还是没有", () =>
        {
            foreach (var owner in new[] { north, null })
            {
                castle = Castle(ConquestType.Auto);
                castle.Guild = owner;
                castle.GuildInfo.Owner = owner?.Guildindex ?? -1;
                if (owner != null) owner.Conquest = castle;
                Pass(open.AddMinutes(1));
                Leave(Enter(null));
                var ear = Enter(south, walk: false); // 只听消息
                ear.Dead = true;
                Pass(open.AddMinutes(60));
                Check.That(!castle.WarIsOn && castle.Guild == owner && castle.GuildInfo.Owner == (owner?.Guildindex ?? -1), "归属变了");
                Check.That(Heard(owner == null ? "没有城主" : "归「北盟」") == 1, "结束没有报对");
                Leave(ear);
            }
        });
        Run("占着的人断线，城还是他们的", () =>
        {
            castle = Castle(ConquestType.Auto);
            Pass(open.AddMinutes(1));
            Leave(Enter(north));
            Pass(open.AddMinutes(30));
            Check.That(castle.Guild == north && castle.WarIsOn, "人一断线城就没了");
            Pass(open.AddMinutes(60));
            Check.That(!castle.WarIsOn && castle.Guild == north, "到点归属不对");
        });
        Run("停服重开接着打，城主不变，还到原来的点停", () =>
        {
            castle = Castle(ConquestType.Auto);
            Pass(open.AddMinutes(1));
            Leave(Enter(north));
            Check.That(castle.GuildInfo.NeedSave, "占下以后没有标要存盘");
            using var stream = new MemoryStream();
            using (var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, true)) castle.GuildInfo.Save(writer);
            stream.Position = 0;
            using var reader = new BinaryReader(stream);
            var info = castle.Info;
            castle = new ConquestObject(new ConquestGuildInfo(reader) { Info = info }) { ConquestMap = new Map(new MapInfo { Index = 9 }), Guild = north };
            north.Conquest = castle;
            castle.Bind();
            Pass(open.AddMinutes(20));
            Check.That(castle.WarIsOn && castle.WarEndTime == open.AddMinutes(60) && castle.GuildInfo.Owner == north.Guildindex, $"到 {castle.WarEndTime:HH:mm} 停，城主编号 {castle.GuildInfo.Owner}");
            Enter(south);
            Check.That(castle.Guild == south && castle.WarIsOn, "重开以后占不了");
            Pass(open.AddMinutes(60));
            Check.That(!castle.WarIsOn && castle.Guild == south, "到点归属不对");
        });
        Run("跨过零点照样打到点", () =>
        {
            castle = Castle(ConquestType.Auto, 23, 120);
            Pass(monday.AddHours(23).AddMinutes(30));
            Leave(Enter(north));
            Pass(monday.AddHours(24).AddMinutes(1));
            Check.That(castle.WarIsOn && castle.Guild == north, "过了零点就停了");
            Enter(south);
            Pass(monday.AddHours(25));
            Check.That(!castle.WarIsOn && castle.Guild == south, "到一点没停或归属不对");
            Pass(monday.AddHours(25).AddMinutes(1));
            Check.That(!castle.WarIsOn, "又开了一场");
        });
        Run("打的时候改长时长，停了不再开", () =>
        {
            castle = Castle(ConquestType.Auto);
            Pass(open.AddMinutes(1));
            Leave(Enter(north));
            castle.Info.WarLength = 120;
            Pass(open.AddMinutes(60));
            Pass(open.AddMinutes(62));
            Check.That(!castle.WarIsOn && castle.Guild == north, "停了又开");
        });
        Run("每天一场，收场后按时开下一场", () =>
        {
            castle = Castle(ConquestType.Auto, 20, 1440);
            castle.Info.Tuesday = castle.Info.Wednesday = true;
            Pass(open.AddMinutes(1));
            for (int day = 1; day <= 2; day++)
            {
                var next = open.AddDays(day);
                Pass(next.AddSeconds(1));
                Pass(next.AddMinutes(1));
                Check.That(castle.WarIsOn && castle.WarStartTime == next && castle.WarEndTime == next.AddDays(1),
                    $"第 {day + 1} 天没有按时开战");
            }
        });
        Run("在交接时停战，只停这一场", () =>
        {
            castle = Castle(ConquestType.Auto, 20, 1440);
            castle.Info.Tuesday = true;
            Pass(open.AddMinutes(1));
            At(open.AddDays(1));
            castle.WarIsOn = false;
            Pass(open.AddDays(1).AddMinutes(1));
            Check.That(castle.WarIsOn && castle.WarStartTime == open.AddDays(1), "下一场没开");
        });
        Run("申请开战和强制开战，占下还是马上算完", () =>
        {
            foreach (var type in new[] { ConquestType.Request, ConquestType.Forced })
            {
                castle = Castle(type == ConquestType.Forced ? ConquestType.Auto : type);
                castle.GuildInfo.AttackerID = north.Guildindex;
                if (type == ConquestType.Forced)
                {
                    At(monday.AddHours(10));
                    castle.StartType = type;
                    castle.StartWar(castle.Info.Game);
                }
                else Pass(open.AddMinutes(1));
                Check.That(castle.WarIsOn, "没有开战");
                Leave(Enter(north));
                Check.That(castle.Guild == north && !castle.WarIsOn, $"{type} 占下以后没停");
                north.Conquest = null;
            }
        });
        File.WriteAllLines(Path.Combine(report, "核对.txt"), rows);
    }
}
