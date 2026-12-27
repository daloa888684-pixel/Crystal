using System.Drawing;
using System.Reflection;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1301, "攻城的开战时段、停战收尾和归属")]
    public static async Task<string> ConquestRules(string root, string evidence, CancellationToken token)
    {
        string path = Path.Combine(evidence, "攻城规则");
        await using (var lab = new Lab(root, path)) await lab.Start(Lab.FirstPort, token, "storage-ConquestWar");
        string[] rows = File.ReadAllLines(Path.Combine(path, "核对.txt"));
        int bad = rows.Count(x => !x.StartsWith("通过 "));
        Check.That(rows.Length == 21 && bad == 0, $"{rows.Length} 项中 {bad} 项失败：{rows.FirstOrDefault(x => !x.StartsWith("通过 "))}");
        return $"{rows.Length} 项通过，核对各种停战以后的状态、已有报名、跨夜时段、控制点和占山归属、缺皇宫地图和旧存档默认值";
    }

    // 不开网络，直接在服务端对象上走时间。
    internal static void RulesConquestWar(Envir world, string report)
    {
        var rows = new List<string>();
        void Run(string label, Action check) => RecordContinuity(rows, label, check);
        var origin = (DateTime)typeof(Envir).GetField("_startTime", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(world)!;
        void At(DateTime when) =>
            typeof(Envir).GetProperty(nameof(Envir.Time))!.SetValue(world, (long)(when - origin).TotalMilliseconds);
        DateTime monday = origin.Date.AddDays(8 - (int)origin.DayOfWeek + 7);
        Directory.CreateDirectory(Settings.ConquestsPath);
        int number = 40;
        GuildObject NewGuild(string name)
        {
            var leader = new PlayerObject { Info = new CharacterInfo { Name = name + "会长", Index = ++number } };
            var guild = new GuildObject(new GuildInfo(leader, name) { GuildIndex = number });
            guild.Ranks[0].Members[0].Player = null;
            world.Guilds.Add(guild);
            return guild;
        }
        GuildObject north = NewGuild("北盟"), south = NewGuild("南盟"), west = NewGuild("西盟");
        ConquestObject NewCastle(ConquestType type, ConquestGame game, byte hour = 20, int minutes = 60)
        {
            var info = new ConquestInfo { Index = ++number, Name = "验收城" + number, MapIndex = 9, PalaceIndex = 0, FullMap = true,
                Type = type, Game = game, StartHour = hour, WarLength = minutes, Monday = true };
            var castle = new ConquestObject(new ConquestGuildInfo { Info = info, AttackerID = -1, Owner = -1 })
                { ConquestMap = new Map(new MapInfo { Index = 9 }), StartType = type };
            return castle;
        }
        void Pass(ConquestObject castle, DateTime when) { At(when); castle.ScheduleTimer = 0; castle.Process(); }
        void Force(ConquestObject castle)
        {
            castle.StartType = ConquestType.Forced;
            castle.StartWar(castle.Info.Game);
        }

        foreach (bool manual in new[] { true, false })
            Run("强制开战后日程照旧 " + (manual ? "人为停" : "到点停"), () =>
            {
                var castle = NewCastle(ConquestType.Auto, ConquestGame.CapturePalace);
                At(monday.AddHours(10));
                Force(castle);
                Check.That(castle.WarIsOn, "没有开战");
                if (manual) castle.WarIsOn = false;
                Pass(castle, monday.AddHours(11).AddMinutes(1));
                Check.That(!castle.WarIsOn && castle.StartType == ConquestType.Auto, "停战后开战方式没有恢复");
                Pass(castle, monday.AddHours(20).AddMinutes(1));
                Check.That(castle.WarIsOn, "到了时段没有开");
                Pass(castle, monday.AddHours(21).AddMinutes(1));
                Check.That(!castle.WarIsOn, "时段过了没有停");
            });
        Run("强制开战保留已有报名", () =>
        {
            var castle = NewCastle(ConquestType.Request, ConquestGame.KingOfHill);
            castle.GuildInfo.AttackerID = south.Guildindex;
            At(monday.AddHours(10));
            Force(castle);
            Check.That(castle.GuildInfo.AttackerID == south.Guildindex, "开战时改了报名");
            castle.TakeConquest(null, north);
            castle.TakeConquest(null, west);
            Check.That(castle.Guild == west && castle.GuildInfo.AttackerID == south.Guildindex, "换城主时改了报名");
            Pass(castle, monday.AddHours(11).AddMinutes(1));
            Check.That(!castle.WarIsOn && castle.GuildInfo.AttackerID == south.Guildindex, "停战后报名丢了");
            Pass(castle, monday.AddHours(20).AddMinutes(1));
            Check.That(castle.WarIsOn && castle.StartType == ConquestType.Request, "报名的那一场没有开");
            Pass(castle, monday.AddHours(21).AddMinutes(1));
            Check.That(!castle.WarIsOn && castle.GuildInfo.AttackerID == -1, "打完没有清报名");
            west.Conquest = null;
        });
        Run("报名方占下城以后不再是攻方", () =>
        {
            var castle = NewCastle(ConquestType.Request, ConquestGame.KingOfHill);
            castle.GuildInfo.AttackerID = south.Guildindex;
            At(monday.AddHours(10));
            Force(castle);
            castle.TakeConquest(null, south);
            castle.WarIsOn = false;
            Check.That(castle.Guild == south && castle.GuildInfo.AttackerID == -1, "城主还挂在攻方上");
            south.Conquest = null;
        });
        Run("人为停掉的时段不再自动开", () =>
        {
            var castle = NewCastle(ConquestType.Auto, ConquestGame.CapturePalace);
            Pass(castle, monday.AddHours(20).AddMinutes(1));
            Check.That(castle.WarIsOn, "没有按时段开");
            castle.WarIsOn = false;
            Pass(castle, monday.AddHours(20).AddMinutes(30));
            Check.That(!castle.WarIsOn, "停掉以后又开了");
            Pass(castle, monday.AddDays(7).AddHours(20).AddMinutes(1));
            Check.That(castle.WarIsOn, "下个星期没有开");
            castle.WarIsOn = false;
        });
        Run("登记战停掉以后清干净", () =>
        {
            var castle = NewCastle(ConquestType.Request, ConquestGame.CapturePalace);
            At(monday.AddHours(10));
            typeof(ConquestObject).GetMethod("RegisterScriptWar", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(castle, [new[] { north, south }, 0]);
            Pass(castle, monday.AddHours(20).AddMinutes(1));
            Check.That(castle.WarIsOn, "登记战没有开");
            castle.WarIsOn = false;
            Pass(castle, monday.AddHours(20).AddMinutes(5));
            Check.That(!castle.WarIsOn, "停掉以后又开了");
            string saved = File.ReadAllText(Path.Combine(Settings.ConquestsPath, castle.Info.Index + ".script-war.json"));
            Check.That(saved.Contains("\"Applicants\":[]"), "登记名单没有清");
            Pass(castle, monday.AddDays(7).AddHours(20).AddMinutes(1));
            Check.That(!castle.WarIsOn, "没人报名也开了");
        });
        Run("跨过半夜照样到点停", () =>
        {
            var castle = NewCastle(ConquestType.Auto, ConquestGame.CapturePalace, 23, 120);
            Pass(castle, monday.AddHours(23).AddMinutes(1));
            Check.That(castle.WarIsOn && castle.WarEndTime == monday.AddHours(25), "结束时刻不对");
            Pass(castle, monday.AddHours(24).AddMinutes(30));
            Check.That(castle.WarIsOn, "半夜提前停了");
            Pass(castle, monday.AddHours(25).AddMinutes(1));
            Check.That(!castle.WarIsOn, "过了时长还没停");
            Pass(castle, monday.AddHours(47).AddMinutes(1));
            Check.That(!castle.WarIsOn, "没勾的那天开了");
        });
        Run("半夜重开服接上前一天的场", () =>
        {
            var castle = NewCastle(ConquestType.Auto, ConquestGame.CapturePalace, 23, 120);
            Pass(castle, monday.AddHours(24).AddMinutes(20));
            Check.That(castle.WarIsOn && castle.WarEndTime == monday.AddHours(25), "没有接上");
            castle.WarIsOn = false;
        });
        Run("占山积分每场从头算", () =>
        {
            var castle = NewCastle(ConquestType.Auto, ConquestGame.KingOfHill);
            castle.KingPoints[north] = 17;
            var flag = new ConquestGuildFlagInfo { Info = new ConquestFlagInfo { Name = "旗" }, Conquest = castle };
            castle.ControlPoints[flag] = new Dictionary<GuildObject, int> { [north] = 5 };
            Pass(castle, monday.AddHours(20).AddMinutes(1));
            Check.That(castle.WarIsOn && castle.KingPoints.Count == 0 && castle.ControlPoints[flag].Count == 0, "带着上一场的分");
            castle.WarIsOn = false;
        });

        ConquestObject FlagCastle(ConquestType type, params GuildObject?[] holders)
        {
            var castle = NewCastle(type, ConquestGame.ControlPoints);
            castle.GameType = ConquestGame.ControlPoints;
            foreach (var holder in holders)
            {
                var npc = new NPCObject(new NPCInfo { Name = "旗", FileName = "RegressionGuide" }) { CurrentMap = castle.ConquestMap };
                castle.ControlPoints[new ConquestGuildFlagInfo { Info = new ConquestFlagInfo { Name = "旗" }, Conquest = castle,
                    Guild = holder, Flag = npc }] = new Dictionary<GuildObject, int>();
            }
            return castle;
        }
        Run("有旗没人占也能结算", () =>
        {
            var castle = FlagCastle(ConquestType.Auto, null, north, null);
            Pass(castle, monday.AddHours(20).AddMinutes(1));
            Pass(castle, monday.AddHours(21).AddMinutes(1));
            Check.That(!castle.WarIsOn && castle.Guild == north && castle.GuildInfo.Owner == north.Guildindex, "归属不对");
            north.Conquest = null;
        });
        Run("一面旗都没人占", () =>
        {
            var castle = FlagCastle(ConquestType.Auto, null, null);
            Pass(castle, monday.AddHours(20).AddMinutes(1));
            Pass(castle, monday.AddHours(21).AddMinutes(1));
            Check.That(!castle.WarIsOn && castle.Guild == null && castle.GuildInfo.Owner == -1, "凭空有了城主");
        });
        Run("没报名的旗不算数", () =>
        {
            var castle = FlagCastle(ConquestType.Request, west, west, south);
            castle.GuildInfo.AttackerID = south.Guildindex;
            Pass(castle, monday.AddHours(20).AddMinutes(1));
            Pass(castle, monday.AddHours(21).AddMinutes(1));
            Check.That(!castle.WarIsOn && castle.Guild == south && castle.GuildInfo.AttackerID == -1, "归属不对");
            south.Conquest = null;
        });
        Run("没报名的人站旗不加分", () =>
        {
            var castle = FlagCastle(ConquestType.Request, [null]);
            castle.GuildInfo.AttackerID = south.Guildindex;
            Pass(castle, monday.AddHours(20).AddMinutes(1));
            Stand(castle.ConquestMap, west);
            castle.ScoreTimer = 0;
            castle.ScorePoints();
            Check.That(castle.ControlPoints.Values.Single().Count == 0, "没报名也有分");
            Stand(castle.ConquestMap, south);
            castle.ScorePoints();
            Check.That(castle.ControlPoints.Values.Single().ContainsKey(south), "报了名的没有分");
            castle.WarIsOn = false;
        });
        Run("旗上的分扣光也不出错", () =>
        {
            var castle = FlagCastle(ConquestType.Auto, south);
            Pass(castle, monday.AddHours(20).AddMinutes(1));
            Stand(castle.ConquestMap, north);
            Stand(castle.ConquestMap, west);
            for (int i = 0; i < 12; i++) castle.ScorePoints();
            castle.WarIsOn = false;
        });
        Run("经典玩法没填皇宫", () =>
        {
            var castle = NewCastle(ConquestType.Auto, ConquestGame.Classic);
            Pass(castle, monday.AddHours(20).AddMinutes(1));
            castle.ScorePoints();
            Check.That(castle.WarIsOn, "没有开战");
            castle.WarIsOn = false;
        });
        Run("经典玩法只有没行会的人", () =>
        {
            var castle = NewCastle(ConquestType.Auto, ConquestGame.Classic);
            Pass(castle, monday.AddHours(20).AddMinutes(1));
            castle.PalaceMap = new Map(new MapInfo { Index = 8 });
            Stand(castle.PalaceMap, null);
            castle.ScorePoints();
            Check.That(castle.Guild == null && castle.GuildInfo.Owner == -1, "归属变了");
            castle.WarIsOn = false;
        });
        Run("没填皇宫时走进附加地图", () =>
        {
            var castle = NewCastle(ConquestType.Auto, ConquestGame.CapturePalace);
            Pass(castle, monday.AddHours(20).AddMinutes(1));
            var side = new Map(new MapInfo { Index = 7 }) { tempConquest = castle };
            var visitor = Stand(side, north);
            visitor.WarZone = false;
            visitor.CheckConquest(true);
            Check.That(visitor.WarZone && castle.WarIsOn && castle.Guild == null, "战区或归属不对");
            castle.WarIsOn = false;
        });
        Run("占下皇宫的人离开战区状态", () =>
        {
            var castle = NewCastle(ConquestType.Auto, ConquestGame.CapturePalace);
            castle.Info.PalaceIndex = 6;
            var palace = new Map(new MapInfo { Index = 6 });
            world.MapList.Add(palace);
            try
            {
                At(monday.AddHours(10));
                Force(castle);
                castle.Process();
                var taker = Stand(palace, north);
                taker.CheckConquest(true);
                Check.That(castle.Guild == north && !castle.WarIsOn && !taker.WarZone, $"城主 {castle.Guild?.Name}，战区 {taker.WarZone}");
            }
            finally { world.MapList.Remove(palace); north.Conquest = null; }
        });
        Run("新城堡默认没有归属和攻方", () =>
        {
            var fresh = new ConquestGuildInfo();
            Check.That(fresh.Owner == -1 && fresh.AttackerID == -1, "默认值不对");
            var old = ReadBack(new ConquestGuildInfo { Owner = 0, AttackerID = 0 });
            Check.That(old.Owner == -1 && old.AttackerID == -1, "旧存档的 0 没有当成没有");
            var kept = ReadBack(new ConquestGuildInfo { Owner = 3, AttackerID = 5 });
            Check.That(kept.Owner == 3 && kept.AttackerID == 5, "正常编号读错了");
        });
        Run("开服清掉用不上的攻方", () =>
        {
            foreach (var (type, attacker, expected) in new[]
            {
                (ConquestType.Auto, south.Guildindex, -1), (ConquestType.Request, south.Guildindex, south.Guildindex),
                (ConquestType.Request, 99999, -1),
            })
            {
                var castle = NewCastle(type, ConquestGame.CapturePalace);
                castle.GuildInfo.AttackerID = attacker;
                castle.Bind();
                Check.That(castle.GuildInfo.AttackerID == expected && castle.GuildInfo.NeedSave == (expected == -1), $"{type} 剩下 {castle.GuildInfo.AttackerID}");
            }
        });
        Run("旗子只登记一次", () =>
        {
            var castle = NewCastle(ConquestType.Auto, ConquestGame.ControlPoints);
            castle.ConquestMap = new Map(new MapInfo { Index = 9 }) { Width = 4, Height = 4, Cells = new Cell[4, 4] };
            for (int x = 0; x < 4; x++) for (int y = 0; y < 4; y++) castle.ConquestMap.Cells[x, y] = new Cell { Attribute = CellAttribute.Walk };
            castle.Info.ConquestFlags.Add(new ConquestFlagInfo { Index = 1, Name = "旗", FileName = "RegressionGuide", Location = new Point(1, 1) });
            int before = world.Objects.Count;
            castle.Bind();
            Check.That(world.Objects.Count == before + 1 && castle.ConquestMap.NPCs.Count == 1, "登记次数不对");
        });
        File.WriteAllLines(Path.Combine(report, "核对.txt"), rows);

        static ConquestGuildInfo ReadBack(ConquestGuildInfo info)
        {
            using var stream = new MemoryStream();
            using (var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, true)) info.Save(writer);
            stream.Position = 0;
            using var reader = new BinaryReader(stream);
            return new ConquestGuildInfo(reader);
        }
        PlayerObject Stand(Map map, GuildObject? guild)
        {
            var player = new PlayerObject { Info = new CharacterInfo { Name = "验收" + ++number, Index = number }, MyGuild = guild,
                CurrentMap = map, WarZone = true };
            map.Players.Add(player);
            return player;
        }
    }
}
