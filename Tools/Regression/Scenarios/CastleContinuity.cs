using System.Drawing;
using System.Reflection;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(270, "城堡与行会在线存档核对")]
    public static async Task<string> CastleContinuity(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        var path = Path.Combine(evidence, "城堡存档");
        var rows = new List<string>();
        await using (var clock = new Lab(root, path))
            await clock.Start(port, token, "storage-castle-time");
        await using var lab = new Lab(root, path);
        await lab.Start(port, token, "castle-records");
        Task Inspect(string step) => lab.RequestConfiguration(port, "fort-" + step, "QA-FORT-DONE-" + step, token);

        using (var a = await Join(1, port, true, token))
        using (var b = await Join(2, port, true, token))
        using (var c = await Join(3, port, true, token))
        {
            async Task Found(Bot player, string guild)
            {
                await player.Chat("@CREATEGUILD " + guild, token);
                await player.Expect<S.GuildStatus>(token, s => s.GuildName == guild);
            }
            async Task Page(Bot player, string page)
            {
                await player.Select(await OpenGuide(player, token), page, token);
                await player.Ping(token);
            }
            async Task Repair(Bot player, string kind, bool special = false)
            {
                await Inspect("prepare-" + kind);
                var id = player.Bag.Values.Single(x => x.ItemIndex == Fixture.Sword).UniqueID;
                await Page(player, special ? "@SREPAIR" : "@REPAIR");
                if (special)
                {
                    await player.Expect<S.NPCSRepair>(token);
                    await player.Send(new C.SRepairItem { UniqueID = id }, token);
                }
                else
                {
                    await player.Expect<S.NPCRepair>(token);
                    await player.Send(new C.RepairItem { UniqueID = id }, token);
                }
                await player.Expect<S.RepairItem>(token, x => x.UniqueID == id);
                await player.Ping(token);
                bool restored = player.HasBuffered<S.ItemRepaired>(x => x.UniqueID == id && x.MaxDura == x.CurrentDura);
                if (restored) await player.Expect<S.ItemRepaired>(token, x => x.UniqueID == id);
                bool charged = player.HasBuffered<S.LoseGold>(x => x.Gold > 0);
                uint paid = charged ? (await player.Expect<S.LoseGold>(token)).Gold : 0;
                File.WriteAllText(Path.Combine(path, "扣款.txt"), paid.ToString());
                rows.Add(restored == (kind != "short") && charged == restored
                    ? "通过 客户端修理回执 " + kind : "失败 客户端修理回执 " + kind);
                await Inspect("result-" + kind);
            }

            await Found(a, "QaNorth");
            await Found(b, "QaWest");
            await Inspect("init");
            foreach (var page in new[] { "Gate", "Wall", "Archer", "Schedule" })
            {
                await Page(page == "Schedule" ? b : a, "@" + page);
                await Inspect(page);
            }
            await a.Chat("@STARTCONQUEST 1", token);
            await a.Ping(token);
            await Inspect("start");
            await a.Chat("@STARTCONQUEST 1", token);
            await a.Ping(token);
            await Inspect("stop");
            await Repair(a, "owner");
            await Repair(b, "tax");
            await Repair(b, "special", true);
            await Repair(b, "full");
            await Repair(b, "short", true);
            await Repair(b, "daily", true);
            await Repair(b, "daily-full");
            await Repair(b, "last");

            await c.Chat("@ALLOWGUILD", token);
            await c.Ping(token);
            await b.Send(new C.EditGuildMember { Name = c.Name }, token);
            await c.Expect<S.GuildInvite>(token, x => x.Name == "QaWest");
            await Inspect("pending");
            await b.Send(new C.EditGuildMember { Name = b.Name, ChangeType = 1 }, token);
            await b.Ping(token);
            await Inspect("disband");
            await c.Send(new C.GuildInvite { AcceptInvite = true }, token);
            await c.Send(new C.GuildStorageGoldChange { Amount = 7 }, token);
            await c.Ping(token);
            await Inspect("invalid");
            await Found(b, "QaWest");
            if (c.Gold == Fixture.StartingGold && !c.HasBuffered<S.GuildStatus>(x => x.GuildName == "QaWest"))
            {
                await b.Send(new C.EditGuildMember { Name = c.Name }, token);
                await c.Expect<S.GuildInvite>(token, x => x.Name == "QaWest");
                await c.Send(new C.GuildInvite { AcceptInvite = true }, token);
                await c.Expect<S.GuildStatus>(token, x => x.GuildName == "QaWest");
                rows.Add("通过 新邀请入会");
            }
            else rows.Add("失败 新邀请入会");
            await Inspect("paid-before");
            await a.Send(new C.GuildWarReturn { Name = "QaWest" }, token);
            await a.Expect<S.GuildStorageGoldChange>(token, x => x.Type == 2 && x.Amount == 100);
            await Inspect("paid");
            await a.Send(new C.GuildWarReturn { Name = "QaWest" }, token);
            await Task.WhenAll(a.Ping(token), b.Ping(token), c.Ping(token));
            await Inspect("repeat");
        }
        await lab.Stop();
        Check.That(lab.ExitCode(port) == 0, "城堡宿主关服未完成");
        string[] logs = File.ReadAllLines(Path.Combine(path, $"server-{port}.log"));
        foreach (var (label, ai) in new[] { ("城门", 81), ("城墙", 82), ("弓箭手", 80) })
        {
            var messages = logs.Where(x => x.Contains("西城") && x.Contains(label) && x.Contains("AI") &&
                x.Contains(ai.ToString()) && x.Contains("Server.MirDB")).ToArray();
            rows.Add((messages.Length == 1 ? "通过 " : "失败 ") + label + "配置提醒");
        }
        await lab.Start(port, token, "resume-node");
        using (var a = await Join(1, port, false, token))
        using (var b = await Join(2, port, false, token))
        using (var c = await Join(3, port, false, token))
        {
            await Task.WhenAll(a.Ping(token), b.Ping(token), c.Ping(token));
            await Inspect("reopen");
        }
        await lab.Stop();
        Check.That(lab.ExitCode(port) == 0, "城堡重开后未正常退出");
        rows.AddRange(File.ReadAllLines(Path.Combine(path, "核对.txt")));
        File.WriteAllLines(Path.Combine(path, "汇总.txt"), rows);
        int bad = rows.Count(x => !x.StartsWith("通过 "));
        Check.That(rows.Count == 57 && bad == 0, $"城堡与行会 {rows.Count} 项中 {bad} 项失败，详见本机记录");
        return $"{rows.Count} 项通过，三角色在线核对修理与税费、城防、攻城时段、行会邀请与宣战、普通存盘和重启读回";
    }

    internal static void CheckCastleTime(Envir world, string report)
    {
        var rows = new List<string>();
        void Run(string label, Action check) => RecordContinuity(rows, label, check);
        var state = new ConquestGuildInfo { Info = new ConquestInfo { Name = "时段验收", Index = 9 }, AttackerID = 5 };
        var fort = new ConquestObject(state) { ConquestMap = new Map(new MapInfo { Index = 9 }),
            StartType = ConquestType.Request, ScheduleTimer = long.MaxValue };
        void Tick(long ms, bool dirty)
        {
            state.NeedSave = false;
            typeof(Envir).GetProperty(nameof(Envir.Time))!.SetValue(world, ms);
            fort.Process();
            Run($"时段 {ms}", () => Check.That(state.NeedSave == dirty, "保存时机不符"));
        }
        fort.WarIsOn = true;
        Run("开战", () => Check.That(state.NeedSave, "未标记"));
        Tick(59_999, false);
        Tick(60_000, true);
        Tick(119_999, false);
        Tick(120_000, true);
        state.NeedSave = false;
        fort.WarIsOn = false;
        Run("停战", () => Check.That(state.NeedSave && state.AttackerID == -1, "攻方或存档状态不符"));
        Tick(190_000, false);
        var owner = new PlayerObject { Info = new CharacterInfo { Name = "会长", Index = 1 } };
        var old = new GuildObject(new GuildInfo(owner, "城防盟") { GuildIndex = 5 });
        var keep = new GuildObject(new GuildInfo(owner, "守城盟") { GuildIndex = 6 });
        var other = new PlayerObject { PendingGuildInvite = keep };
        world.Players.Add(other);
        world.DeleteGuild(old);
        Run("其他邀请", () => Check.That(other.PendingGuildInvite == keep, "误清其他邀请"));
        var replacement = new GuildObject(new GuildInfo(owner, "城防盟") { GuildIndex = 5 });
        Run("入会确认", () => WithRuntimeConnection(con =>
        {
            var user = new AccountInfo();
            var guest = new PlayerObject { Account = user, Info = new CharacterInfo { Name = "验收来客", Index = 2,
                AccountInfo = user, Heroes = new HeroInfo[1] }, Connection = con, PendingGuildInvite = old };
            guest.GuildInvite(true);
            Check.That(guest.PendingGuildInvite == null && guest.MyGuild == null && guest.Info.GuildIndex == -1 &&
                replacement.Info.Membercount == 1 && old.Info.Membercount == 1, "入会确认未核对现有行会");
        }));
        Run("下线", () =>
        {
            other.StopGame(0);
            Check.That(other.PendingGuildInvite == null, "退出后仍有待办邀请");
        });
        Run("忙时配置告警", () =>
        {
            var queue = MessageQueue.Instance.MessageLog;
            queue.Clear();
            try
            {
                for (int n = 0; n < 100; n++) queue.Enqueue("预置");
                var gate = new ConquestGuildGateInfo { Index = 17, Health = 137, Conquest = fort,
                    Info = new ConquestGateInfo { MobIndex = 97 } };
                gate.Spawn(false);
                Check.That(gate.Gate == null && gate.Health == 137 && queue.Count(x => x.Contains("时段验收") &&
                    x.Contains("城门") && x.Contains("97") && x.Contains("找不到怪物")) == 1 && queue.Count == 101,
                    "预置消息或缺少怪物的记录丢失");
            }
            finally { queue.Clear(); }
        });
        Run("落点检查", () =>
        {
            var queue = MessageQueue.Instance.MessageLog;
            var template = new MonsterInfo { Index = 93, AI = 82, Name = "QaWall" };
            world.MonsterInfoList.Add(template);
            var wall = new ConquestGuildWallInfo { Index = 19, Health = 139, Conquest = fort,
                Info = new ConquestWallInfo { MobIndex = 93, Location = new Point(-1, 24) } };
            wall.Spawn(false);
            Check.That(wall.Wall == null && wall.Health == 139 && queue.Count(x => x.Contains("时段验收") &&
                x.Contains("城墙") && x.Contains("19") && x.Contains("坐标") && x.Contains("-1,24")) == 1,
                "城墙落点或存档值不符");
        });
        File.WriteAllLines(Path.Combine(report, "核对.txt"), rows);
    }

    internal static void PrepareCastleRecords(Envir world)
    {
        var castle = world.ConquestInfoList.Single();
        castle.PalaceIndex = 0;
        int Defense(byte ai)
        {
            var monster = new MonsterInfo { Index = ++world.MonsterIndex, Name = "QaDefense" + ai, AI = ai,
                Image = Monster.Hen, ViewRange = 1, Level = 10, MoveSpeed = 1000, AttackSpeed = 1000 };
            monster.Stats[Stat.HP] = 500;
            world.MonsterInfoList.Add(monster);
            return monster.Index;
        }
        var west = new ConquestInfo { Index = 2, Name = "西城", MapIndex = castle.MapIndex,
            Location = new Point(70, 70), Size = 2, Type = ConquestType.Request };
        int archer = Defense(80), gate = Defense(81), wall = Defense(82);
        foreach (var site in new[] { castle, west })
        {
            bool main = site == castle;
            site.ConquestGates.Add(new ConquestGateInfo { Name = "南门", Index = 1, MobIndex = main ? gate : wall, Location = new Point(44, 40) });
            site.ConquestWalls.Add(new ConquestWallInfo { Name = "南墙", Index = 1, MobIndex = main ? wall : gate, Location = new Point(46, 40) });
            site.ConquestGuards.Add(new ConquestArcherInfo { Name = "守卫", Index = 1, MobIndex = main ? archer : wall, Location = new Point(48, 40) });
        }
        world.ConquestInfoList.Add(west);
        world.ConquestIndex = 2;
        world.ItemInfoList.Single(x => x.Index == Fixture.Sword).Price = 200;
        world.SaveDB();
        Settings.Guild_WarCost = 100;
        using (var writer = new BinaryWriter(File.Create(Path.Combine(Settings.ConquestsPath, "2.mcd"))))
        {
            // 旧格式的城主、弓箭手、城门、城墙、器械及财务。
            writer.Write(1);
            writer.Write(1); writer.Write(1); writer.Write(true);
            writer.Write(1); writer.Write(1); writer.Write(73);
            writer.Write(1); writer.Write(1); writer.Write(71);
            writer.Write(0); writer.Write(137u); writer.Write((byte)3); writer.Write(-1);
        }
        File.WriteAllText(Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), """
            [@Main]
            #SAY
            <城门/@Gate> <城墙/@Wall> <弓箭手/@Archer> <报名/@Schedule> <修理/@REPAIR> <特殊修理/@SREPAIR>

            [@Gate]
            #ACT
            CONQUESTGATE 1 1

            [@Wall]
            #ACT
            CONQUESTWALL 1 1

            [@Archer]
            #ACT
            CONQUESTGUARD 1 1

            [@Schedule]
            #ACT
            SCHEDULECONQUEST 1

            [@REPAIR]
            #SAY
            修理

            [@SREPAIR]
            #SAY
            特殊修理
            """);
    }

    // 仅存在于本项的独立宿主进程。窄余额样本只调整验收角色，按实际交易回包和账簿双向核对。
    private static (uint Treasury, ulong Income, uint Bill, uint Gold, ushort Dura) castleQuote;

    internal static void InspectCastleRecords(Envir world, string report, string step)
    {
        var rows = new List<string>();
        void Run(string label, Action check) => RecordContinuity(rows, label, check);
        void Save(string method) => typeof(Envir).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(world, [false]);
        ConquestGuildInfo Stored(int index)
        {
            using var reader = new BinaryReader(File.OpenRead(Path.Combine(Settings.ConquestsPath, index + ".mcd")));
            return new ConquestGuildInfo(reader);
        }
        GuildInfo Bank()
        {
            int n = world.GuildList.FindIndex(x => x.Name == "QaNorth");
            using var reader = new BinaryReader(File.OpenRead(Path.Combine(Settings.GuildPath, n + ".mgd")));
            return new GuildInfo(reader);
        }
        void VerifyWest()
        {
            var old = Stored(2);
            Check.That(old.Owner == 1 && old.GoldStorage == 137 && old.GateList.Single().Health == 73 &&
                old.WallList.Single().Health == 71 && old.ArcherList.Single().Alive, "未保留原城防、归属和资金");
        }
        lock (world.Connections)
        {
            var main = world.Conquests.Single(x => x.Info.Index == 1);
            var info = main.GuildInfo;
            var a = world.GetPlayer("QaRole001");
            var b = world.GetPlayer("QaRole002");
            var c = world.GetPlayer("QaRole003");
            if (step.StartsWith("prepare-") || step.StartsWith("result-"))
            {
                string kind = step[(step.IndexOf('-') + 1)..];
                bool special = kind is "special" or "short" or "daily";
                var player = kind == "owner" ? a : b;
                var item = player.Info.Inventory.Single(x => x?.ItemIndex == Fixture.Sword);
                if (step.StartsWith("prepare-"))
                {
                    // 前四次由库容控制，随后单测日限和无额外配置时的数值上限。
                    (uint limit, uint daily) = kind switch
                    {
                        "owner" or "tax" => (2u, 0u),
                        "special" or "full" or "short" => (4u, 0u),
                        "daily" or "daily-full" => (0u, 4u),
                        _ => (0u, 0u)
                    };
                    File.WriteAllText(Path.Combine(Settings.ConfigPath, CastleFinance.Filename),
                        $"[Gold]\nTreasuryLimit={limit}\nDailyTaxLimit={daily}\n");
                    typeof(CastleFinance).GetMethod("Load", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, null);
                    if (kind == "last") info.GoldStorage = uint.MaxValue - 1;
                    info.NeedSave = true;
                    Save("SaveConquests");
                    item.CurrentDura = 1000;
                    uint basic = special ? item.SpecialRepairPrice(1, Settings.SpecialRepairPriceMultiplier) : item.RepairPrice();
                    uint tax = kind switch { "tax" or "daily" or "last" => 1u, "special" => 2u, _ => 0u };
                    Check.That(basic > 6 && !info.NeedSave, "基础价格或城库初值不符");
                    uint bill = basic + tax;
                    player.Account.Gold = kind == "short" ? basic - 1 : kind is "special" or "full" ? bill : bill * 2;
                    castleQuote = (info.GoldStorage + tax, info.TodayIncome + tax, kind == "short" ? 0 : bill,
                        player.Account.Gold, item.CurrentDura);
                }
                else
                {
                    var before = castleQuote;
                    Run("修理实扣 " + kind, () => Check.That(player.Account.Gold == before.Gold - before.Bill &&
                        File.ReadAllText(Path.Combine(report, "扣款.txt")) == before.Bill.ToString() &&
                        item.CurrentDura == (before.Bill == 0 ? before.Dura : item.MaxDura), "修理金币或持久不符"));
                    Run("在线入账 " + kind, () =>
                    {
                        Save("SaveConquests");
                        var now = Stored(1);
                        Check.That(info.GoldStorage == before.Treasury && now.GoldStorage == before.Treasury &&
                            info.TodayIncome == before.Income && now.TodayIncome == before.Income && !info.NeedSave,
                            $"城库和日收入 {now.GoldStorage}/{now.TodayIncome} 应为 {before.Treasury}/{before.Income}");
                    });
                }
            }
            else switch (step)
            {
                case "init":
                    var west = world.ConquestList.Single(x => x.Info.Index == 2);
                    west.NeedSave = true;
                    var door = main.GateList.Single().Gate;
                    var wall = main.WallList.Single().Wall;
                    door.SetHP(83);
                    wall.SetHP(81);
                    door.RegenTime = wall.RegenTime = long.MaxValue;
                    main.ArcherList.Single().ArcherMonster.Die();
                    info.NeedSave = true;
                    Save("SaveConquests");
                    Run("旧城文件", () => { Check.That(!west.NeedSave, "未能提交西城记录"); VerifyWest(); });
                    Run("城防初值", () =>
                    {
                        var old = Stored(1);
                        Check.That(!info.NeedSave && old.GateList.Single().Health == 83 &&
                            old.WallList.Single().Health == 81 && !old.ArcherList.Single().Alive, "防御初值不符");
                    });
                    break;
                case "Gate":
                case "Wall":
                case "Archer":
                case "Schedule":
                case "start":
                case "stop":
                    Run("城堡 " + step, () =>
                    {
                        var dirty = info.NeedSave;
                        Save("SaveConquests");
                        var saved = Stored(1);
                        bool correct = step switch
                        {
                            "Gate" => saved.GateList.Single().Health == 500,
                            "Wall" => saved.WallList.Single().Health == 500,
                            "Archer" => saved.ArcherList.Single().Alive,
                            "Schedule" => saved.AttackerID == b.MyGuild.Guildindex,
                            "start" => main.WarIsOn && saved.AttackerID == b.MyGuild.Guildindex,
                            _ => !main.WarIsOn && saved.AttackerID == b.MyGuild.Guildindex
                        };
                        Check.That(dirty && correct && !info.NeedSave, "未更新到普通存盘");
                    });
                    break;
                case "pending":
                    Run("等待答复", () => Check.That(c.PendingGuildInvite == b.MyGuild && b.MyGuild != null, "无邀请"));
                    break;
                case "disband":
                    Run("撤回邀请", () => Check.That(world.GetGuild("QaWest") == null &&
                        b.MyGuild == null && c.PendingGuildInvite == null, "已解散行会或邀请残留"));
                    break;
                case "invalid":
                    Run("过期答复", () => Check.That(c.MyGuild == null && c.Info.GuildIndex == -1 &&
                        c.Account.Gold == Fixture.StartingGold, "成员或捐款有变"));
                    break;
                case "paid-before":
                    a.MyGuild.Gold = 137;
                    a.MyGuild.NeedSave = true;
                    Save("SaveGuilds");
                    Run("会库初值", () => Check.That(Bank().Gold == 137 && !a.MyGuild.NeedSave &&
                        !world.GuildRefreshNeeded, "会库初值未落盘"));
                    break;
                case "paid":
                case "repeat":
                    Run("会库费用 " + step, () =>
                    {
                        bool flag = a.MyGuild.NeedSave;
                        Save("SaveGuilds");
                        Check.That((step == "repeat" || flag) && !a.MyGuild.NeedSave && a.MyGuild.Gold == 37 &&
                            Bank().Gold == 37, "行会扣款未正常提交");
                    });
                    break;
                case "reopen":
                    Run("西城重开", VerifyWest);
                    Run("城防重开", () => Check.That(main.GateList.Single().Gate.HP == 500 &&
                        main.WallList.Single().Wall.HP == 500 && main.ArcherList.Single().ArcherMonster.Dead == false &&
                        info.AttackerID == -1 && info.GoldStorage == uint.MaxValue && info.TodayIncome == 5, "城防或资金变化"));
                    Run("行会重开", () => Check.That(a.MyGuild.Gold == 37 && b.MyGuild != null && c.MyGuild == b.MyGuild &&
                        c.Info.GuildIndex == b.MyGuild.Guildindex && c.Account.Gold == Fixture.StartingGold && c.PendingGuildInvite == null,
                        "重开后行会或金币变化"));
                    break;
                default: throw new InvalidOperationException("未登记的城堡检查");
            }
        }
        File.AppendAllLines(Path.Combine(report, "核对.txt"), rows);
    }
}
