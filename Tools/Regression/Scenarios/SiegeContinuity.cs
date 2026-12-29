using System.Drawing;
using System.Reflection;
using System.Text.Json;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1468, "攻城登记的续打、到点收场和旧档")]
    public static Task<string> RegisteredSiegeTimes(string root, string evidence, CancellationToken token) =>
        CheckSiegeRecord(root, evidence, token, "RegisteredSiege", 4, "登记、到点、跨夜和旧档，原城主及双方资金不变");

    [Scenario(1469, "强制开战与人工停战的原定时段")]
    public static Task<string> ForcedSiegeTimes(string root, string evidence, CancellationToken token) =>
        CheckSiegeRecord(root, evidence, token, "ForcedSiege", 4, "强制开战续打、过点、停战及下一期报名核对");

    private static async Task<string> CheckSiegeRecord(string root, string evidence, CancellationToken token,
        string name, int expected, string result)
    {
        string folder = Path.Combine(evidence, name);
        await using (var lab = new Lab(root, folder))
            await lab.Start(Lab.FirstPort, token, "storage-" + name);
        string[] rows = File.ReadAllLines(Path.Combine(folder, "攻城核对.txt"));
        var errors = rows.Where(s => !s.StartsWith("通过 ")).ToArray();
        Check.That(rows.Length == expected && errors.Length == 0, $"{rows.Length} 项中 {errors.Length} 项未过 {errors.FirstOrDefault()}");
        return $"{rows.Length} 项，{result}";
    }

    private static ConquestGuildInfo SavedCastle(ConquestGuildInfo data)
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true)) data.Save(writer);
        stream.Position = 0;
        using var reader = new BinaryReader(stream);
        return new ConquestGuildInfo(reader) { Info = data.Info };
    }

    internal static void RulesRegisteredSiege(Envir world, string report) => InspectSiegeTimes(world, report, false);
    internal static void RulesForcedSiege(Envir world, string report) => InspectSiegeTimes(world, report, true);

    private static void InspectSiegeTimes(Envir world, string report, bool force)
    {
        var rows = new List<string>();
        const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        var origin = (DateTime)typeof(Envir).GetField("_startTime", hidden)!.GetValue(world)!;
        void At(DateTime when) =>
            typeof(Envir).GetProperty(nameof(Envir.Time))!.SetValue(world, (long)Math.Ceiling((when - origin).TotalMilliseconds));
        Directory.CreateDirectory(Settings.ConquestsPath);
        var monday = origin.Date.AddDays(15 - (int)origin.DayOfWeek);
        int counter = 710;
        GuildObject Guild(string name, uint gold)
        {
            var leader = new PlayerObject { Info = new CharacterInfo { Name = name + "会长", Index = ++counter } };
            var guild = new GuildObject(new GuildInfo(leader, name) { GuildIndex = counter, Gold = gold });
            guild.Ranks[0].Members[0].Player = null;
            world.Guilds.Add(guild);
            return guild;
        }
        var owner = Guild("原城主", 917);
        var challenger = Guild("报名行会", 862);
        foreach (var test in force ? new[] { "强开", "过点", "人为停战", "计划内停战" } :
            new[] { "续打", "过点", "跨夜", "旧档" })
        {
            RecordContinuity(rows, test, () =>
            {
                bool manual = test is "人为停战" or "计划内停战";
                byte hour = (byte)(test == "跨夜" ? 23 : 20);
                DateTime planned = monday.AddHours(hour);
                DateTime opened = force && !manual ? monday.AddHours(13) : planned.AddMinutes(2);
                var type = manual ? ConquestType.Auto : ConquestType.Request;
                var settings = new ConquestInfo { Index = ++counter, Name = "验收城", MapIndex = 9, FullMap = true,
                    Monday = true, Type = type, StartHour = hour, WarLength = 90, Game = ConquestGame.CapturePalace };
                var data = new ConquestGuildInfo { Info = settings, Owner = owner.Guildindex, GoldStorage = 751,
                    AttackerID = force && !manual ? challenger.Guildindex : -1 };
                string path = Path.Combine(Settings.ConquestsPath, settings.Index + ".script-war.json");
                ConquestObject Read(ConquestGuildInfo state)
                {
                    var castle = new ConquestObject(state) { ConquestMap = new Map(new MapInfo { Index = 9 }), Guild = owner };
                    owner.Conquest = castle;
                    castle.Bind();
                    return castle;
                }
                void Process(ConquestObject city)
                {
                    city.ScheduleTimer = 0;
                    city.Process();
                }
                void Assets(ConquestObject city)
                {
                    Check.That(city.Guild == owner && city.GuildInfo.Owner == owner.Guildindex && city.GuildInfo.GoldStorage == 751 &&
                        owner.Gold == 917 && challenger.Gold == 862, "城主、金库或会金不符");
                }
                At(monday.AddHours(10));
                if (test == "旧档")
                    File.WriteAllText(path, JsonSerializer.Serialize(new { StartsAt = planned, Applicants = new[] { challenger.Guildindex } }));
                var first = Read(data);
                if (!force && test != "旧档")
                    typeof(ConquestObject).GetMethod("RegisterScriptWar", hidden)!.Invoke(first, [new[] { challenger }, 0]);
                At(opened);
                if (force && test != "计划内停战")
                {
                    first.StartType = ConquestType.Forced;
                    first.StartWar(settings.Game);
                }
                else Process(first);
                Check.That(first.WarIsOn, "开战失败");
                DateTime start = first.WarStartTime, end = first.WarEndTime;
                Check.That(end == start.AddMinutes(90), "第一次开战时长不符");
                if (manual)
                {
                    At(opened.AddMinutes(4));
                    first.WarIsOn = false;
                }
                string saved = ScriptWarRecord(first);
                File.WriteAllText(path, saved);
                var copy = SavedCastle(data);
                At(test == "过点" ? end.AddMinutes(1) : opened.AddMinutes(test == "跨夜" ? 66 : 18));
                var again = Read(copy);
                Process(again);
                Assets(again);
                if (manual)
                {
                    Check.That(!again.WarIsOn, "人工停掉的时段又开了");
                    At(planned.AddDays(7).AddMinutes(1));
                    Process(again);
                    Check.That(again.WarIsOn && again.WarStartTime == planned.AddDays(7), "下一场未如期开");
                    Assets(again);
                    return;
                }
                if (test != "过点")
                {
                    Check.That(again.WarIsOn && again.WarStartTime == start && again.WarEndTime == end &&
                        again.StartType == (force ? ConquestType.Forced : ConquestType.Request), "重开后场次或结束时间不符");
                    if (!force)
                    {
                        var eligible = typeof(ConquestObject).GetMethod("EligibleScriptAttacker", hidden)!;
                        Check.That((bool)eligible.Invoke(again, [challenger.Guildindex])! &&
                            !(bool)eligible.Invoke(again, [9999])!, "报名名单不符");
                    }
                    At(end);
                    Process(again);
                }
                Check.That(!again.WarIsOn && again.GuildInfo.AttackerID == (force ? challenger.Guildindex : -1),
                    "过点未收场或已有报名变了");
                Assets(again);
                if (!force)
                {
                    using var closed = JsonDocument.Parse(ScriptWarRecord(again));
                    Check.That(closed.RootElement.GetProperty("Applicants").GetArrayLength() == 0, "收场未清报名");
                    File.WriteAllText(path, closed.RootElement.GetRawText());
                    var last = Read(SavedCastle(copy));
                    Process(last);
                    Check.That(!last.WarIsOn, "收场后再读又开了");
                    Assets(last);
                }
                else
                {
                    At(planned.AddMinutes(1));
                    Process(again);
                    Check.That(again.WarIsOn && again.StartType == ConquestType.Request, "强开后原定报名场次没有打");
                    Assets(again);
                }
            });
        }
        File.WriteAllLines(Path.Combine(report, "攻城核对.txt"), rows);
    }

    [Scenario(1470, "攻城器械血量与维修入账")]
    public static Task<string> SiegeHealth(string root, string evidence, CancellationToken token) =>
        CheckSiegeRecord(root, evidence, token, "SiegeHealth", 7, "受伤、损毁及维修后的剩余血量和会金核对");

    [Scenario(1471, "城门城墙的维修报价和会金")]
    public static Task<string> WallCosts(string root, string evidence, CancellationToken token) =>
        CheckSiegeRecord(root, evidence, token, "WallCosts", 12, "城门、城墙逐点报价、支付与余额核对");

    internal static void RulesSiegeHealth(Envir world, string report) => CheckDefenceRepairs(world, report, true);
    internal static void RulesWallCosts(Envir world, string report) => CheckDefenceRepairs(world, report, false);

    private static void CheckDefenceRepairs(Envir world, string report, bool siege) => WithRuntimeConnection(line =>
    {
        Settings.Multithreaded = false;
        var rows = new List<string>();
        foreach (byte ai in new byte[] { 81, 82 })
        {
            var kind = new MonsterInfo { Index = 900 + ai, Name = "QaKind" + ai, AI = ai, Level = 10,
                ViewRange = 1, MoveSpeed = 1000, AttackSpeed = 1000, Effect = 1 };
            kind.Stats[Stat.HP] = 900;
            world.MonsterInfoList.Add(kind);
        }
        var info = new ConquestInfo { Index = 61, Name = "验收城", MapIndex = 9, FullMap = true, Type = ConquestType.Request };
        info.ConquestGates.Add(new ConquestGateInfo { Index = 2, Name = "城门", MobIndex = 981, Location = new Point(5, 5) });
        info.ConquestWalls.Add(new ConquestWallInfo { Index = 3, Name = "城墙", MobIndex = 982, Location = new Point(12, 12) });
        info.ConquestSieges.Add(new ConquestSiegeInfo { Index = 4, Name = "器械", MobIndex = 981, Location = new Point(20, 20) });
        var actor = new PlayerObject { Info = new CharacterInfo { Name = "守方", Index = 71 }, Connection = line };
        var guild = new GuildObject(new GuildInfo(actor, "守城行会") { GuildIndex = 71 });
        guild.Ranks[0].Members[0].Player = null;
        world.Guilds.Add(guild);
        actor.MyGuild = guild;
        var foe = new PlayerObject { Info = new CharacterInfo { Name = "攻方", Index = 72 } };
        var other = new GuildObject(new GuildInfo(foe, "攻城行会") { GuildIndex = 72, Gold = 859 });
        world.Guilds.Add(other);
        ConquestObject Read(ConquestGuildInfo data)
        {
            var map = new Map(new MapInfo { Index = 9, FileName = "验收" }) { Width = 30, Height = 30, Cells = new Cell[30, 30] };
            for (int x = 0; x < 30; x++) for (int y = 0; y < 30; y++) map.Cells[x, y] = new Cell { Attribute = CellAttribute.Walk };
            var city = new ConquestObject(data) { ConquestMap = map, Guild = guild };
            guild.Conquest = city;
            city.Bind();
            return city;
        }
        void Run(string label, string part, int price, int hp, uint funds, int expected, bool readBack = false)
        {
            RecordContinuity(rows, part + " " + label, () =>
            {
                var city = Read(new ConquestGuildInfo { Info = info, GoldStorage = 1024, Owner = 71, AttackerID = 72 });
                guild.Gold = funds;
                guild.NeedSave = false;
                city.GuildInfo.NeedSave = false;
                string id = part switch { "GATE" => "2", "WALL" => "3", _ => "4" };
                MonsterObject Obj() => part switch
                {
                    "GATE" => city.GateList.Single().Gate,
                    "WALL" => city.WallList.Single().Wall,
                    _ => city.SiegeList.Single().Gate,
                };
                int Quote() => part switch
                {
                    "GATE" => city.GateList.Single().GetRepairCost(),
                    "WALL" => city.WallList.Single().GetRepairCost(),
                    _ => city.SiegeList.Single().GetRepairCost(),
                };
                void Price(int value)
                {
                    if (part == "GATE") info.ConquestGates.Single().RepairCost = value;
                    else if (part == "WALL") info.ConquestWalls.Single().RepairCost = value;
                    else info.ConquestSieges.Single().RepairCost = value;
                }
                void State(int health, uint gold)
                {
                    Check.That(city.Guild == guild && city.GuildInfo.Owner == 71 && city.GuildInfo.AttackerID == 72 &&
                        city.GuildInfo.GoldStorage == 1024 && other.Gold == 859, "城主、报名、城库或攻方会金变了");
                    Check.That(Obj().HP == health && Obj().Dead == (health == 0) && guild.Gold == gold,
                        $"血量 {Obj().HP}/{health}，倒地 {Obj().Dead}，会金 {guild.Gold}/{gold}");
                }
                Check.That(Obj().HP == 900, "初始血量不符");
                if (label == "逐点报价")
                {
                    foreach (int total in new[] { 0, 1, 37, 900, int.MaxValue })
                    {
                        Price(total);
                        for (int live = 900; live >= 0; live--)
                        {
                            Obj().HP = live;
                            int cost = (int)decimal.Ceiling((decimal)total * (900 - live) / 900);
                            Check.That(Quote() == cost, $"标价 {total}，剩 {live}，报价 {Quote()} 应为 {cost}");
                        }
                    }
                    Obj().HP = 900;
                    State(900, funds);
                    return;
                }
                Price(price);
                Obj().SetHP(hp);
                if (hp == 0 && !Obj().Dead) Obj().Die();
                State(hp, funds);
                if (readBack)
                {
                    city = Read(SavedCastle(city.GuildInfo));
                    State(hp, funds);
                }
                actor.CurrentMap = city.ConquestMap;
                world.Conquests.Insert(0, city);
                try
                {
                    var segment = new NPCSegment(new NPCPage("[@修理]"), [], [], [], [], []);
                    segment.ParseCheck($"AFFORD{part} 61 {id}");
                    bool can = hp < 900 && funds >= expected;
                    Check.That(segment.CheckList.Count == 1 && segment.Check(actor) == can, "维修条件不符");
                    string display = segment.ReplaceValue(actor, $"<$CONQUEST{part}(61,{id})>");
                    Check.That(display.Contains(hp < 900 ? expected.ToString("#,##0") :
                        GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoRepairRequired)), "报价显示不对 " + display);
                    Check.That(Quote() == expected, $"报价 {Quote()}，应为 {expected}");
                    var repair = new NPCSegment(new NPCPage("[@执行]"), [], [], [], [], []);
                    repair.ParseAct(repair.ActList, $"CONQUEST{part} 61 {id}");
                    Check.That(repair.ActList.Count == 1, "维修动作未解析");
                    repair.Check(actor);
                    int left = can ? 900 : hp;
                    uint balance = can ? funds - (uint)expected : funds;
                    State(left, balance);
                    if (can) Check.That(city.GuildInfo.NeedSave && (expected == 0 || guild.NeedSave), "未标记城防或会金待存");
                    repair.Check(actor);
                    State(left, balance);
                    var restored = Read(SavedCastle(city.GuildInfo));
                    Check.That(restored.GuildInfo.AttackerID == 72 && restored.GuildInfo.GoldStorage == 1024 &&
                        restored.GuildInfo.Owner == 71 && (part switch { "GATE" => restored.GateList.Single().Gate.HP,
                            "WALL" => restored.WallList.Single().Wall.HP, _ => restored.SiegeList.Single().Gate.HP }) == left, "再读城档不符");
                }
                finally { world.Conquests.Remove(city); }
            });
        }
        if (siege)
        {
            RecordContinuity(rows, "器械修理命令", () =>
            {
                var page = new NPCSegment(new NPCPage("[@修理]"), [], [], [], [], []);
                page.ParseAct(page.ActList, "CONQUESTSIEGE 61 4");
                Check.That(page.ActList.Count == 1 && page.ActList[0].Type == Server.MirObjects.ActionType.ConquestSiege,
                    "未解析器械维修动作");
            });
            Run("差一金", "SIEGE", 37, 449, 18, 19);
            Run("伤后读回", "SIEGE", 900, 678, 500, 222, true);
            Run("轻伤维修", "SIEGE", 37, 899, 10, 1);
            Run("损毁后重建", "SIEGE", 37, 0, 37, 37, true);
            Run("免收会金", "SIEGE", 0, 850, 0, 0);
            Run("满血", "SIEGE", 37, 900, 100, 0);
        }
        else foreach (var part in new[] { "GATE", "WALL" })
        {
            Run("逐点报价", part, 0, 900, 100, 0);
            Run("一滴血", part, 37, 899, 100, 1);
            Run("过半", part, 37, 449, 19, 19);
            Run("差一金", part, 37, 449, 18, 19);
            Run("免收会金", part, 0, 449, 0, 0);
            Run("满血", part, 37, 900, 100, 0);
        }
        File.WriteAllLines(Path.Combine(report, "攻城核对.txt"), rows);
    });

    [Scenario(1472, "占山、经典和控制点的参战资格")]
    public static Task<string> SiegeGuilds(string root, string evidence, CancellationToken token) =>
        CheckSiegeRecord(root, evidence, token, "SiegeGuilds", 12, "三个玩法的占领、得分、城库和双方会金核对");

    internal static void RulesSiegeGuilds(Envir world, string report) => WithRuntimeConnection(line =>
    {
        var rows = new List<string>();
        int id = 800;
        GuildObject Add(string name)
        {
            var leader = new PlayerObject { Info = new CharacterInfo { Name = "验收" + ++id, Index = id } };
            var guild = new GuildObject(new GuildInfo(leader, name) { GuildIndex = id, Gold = 311 });
            guild.Ranks[0].Members[0].Player = null;
            world.Guilds.Add(guild);
            return guild;
        }
        var owner = Add("原盟");
        var challenger = Add("新盟");
        var rookie = Add(Settings.NewbieGuild.ToUpperInvariant());

        foreach (var mode in new[] { ConquestGame.KingOfHill, ConquestGame.Classic, ConquestGame.ControlPoints })
        foreach (var people in new[] { "新手", "无会", "参战与新手", "参战与无会" })
        {
            RecordContinuity(rows, mode + " " + people, () =>
            {
                owner.Conquest = rookie.Conquest = challenger.Conquest = null;
                var map = new Map(new MapInfo { Index = 9 });
                var info = new ConquestInfo { Index = ++id, Name = "验收城", MapIndex = 9, FullMap = true,
                    Type = ConquestType.Auto, Game = mode, KingSize = 4 };
                var castle = new ConquestObject(new ConquestGuildInfo { Info = info, Owner = owner.Guildindex, GoldStorage = 809,
                    AttackerID = -1 }) { Guild = owner, ConquestMap = map, GameType = mode, StartType = ConquestType.Auto };
                owner.Conquest = castle;
                var flag = new ConquestGuildFlagInfo { Info = new ConquestFlagInfo { Name = "旗" }, Conquest = castle,
                    Flag = new NPCObject(new NPCInfo { Name = "旗", FileName = "RegressionGuide" }) { CurrentMap = map } };
                if (mode == ConquestGame.ControlPoints) castle.ControlPoints[flag] = new();
                castle.StartWar(mode);
                if (mode == ConquestGame.Classic) castle.PalaceMap = map;
                void Stand(GuildObject? guild) => map.Players.Add(new PlayerObject
                {
                    Info = new CharacterInfo { Name = "验收" + ++id, Index = id }, MyGuild = guild,
                    CurrentMap = map, WarZone = true, Connection = line,
                });
                bool taking = people.StartsWith("参战");
                if (taking) Stand(challenger);
                Stand(people.EndsWith("新手") ? rookie : null);
                castle.ScorePoints();
                var expected = taking ? challenger : owner;
                if (mode != ConquestGame.Classic)
                {
                    var scores = mode == ConquestGame.KingOfHill ? castle.KingPoints : castle.ControlPoints[flag];
                    Check.That(!scores.ContainsKey(rookie) && scores.GetValueOrDefault(challenger) == (taking ? 1 : 0),
                        "非参战行会得分或影响了正常分数");
                }
                if (mode == ConquestGame.ControlPoints)
                    Check.That(flag.Guild == (taking ? challenger : null), "占旗不符");
                map.Players.Clear();
                castle.EndWar(mode);
                Check.That(castle.Guild == expected && castle.GuildInfo.Owner == expected.Guildindex &&
                    castle.GuildInfo.GoldStorage == 809 && castle.GuildInfo.AttackerID == -1 &&
                    new[] { owner, rookie, challenger }.All(g => g.Gold == 311), "城主、城库、会金或报名不符");
            });
        }
        File.WriteAllLines(Path.Combine(report, "攻城核对.txt"), rows);
    });
}
