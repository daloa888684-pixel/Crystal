using System.Collections.Concurrent;
using System.Drawing;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirNetwork;
using Server.MirObjects;
using Shared;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(258, "加强运行时异常处理")]
    public static async Task<string> RuntimeContinuity(string root, string evidence, CancellationToken token)
    {
        string report = Path.Combine(evidence, "运行连续性");
        string startup = Path.Combine(report, "状态");
        await using (var one = new Lab(root, startup))
            await one.Start(Lab.FirstPort, token, "runtime-exit");
        await using var lab = new Lab(root, report);
        await lab.Start(Lab.FirstPort, token, "runtime-checks");
        using var user = await Join(1, Lab.FirstPort, true, token);
        using var watch = await Join(2, Lab.FirstPort, true, token);
        uint id = watch.ObjectId;
        await watch.Ping(token);
        var results = File.ReadAllLines(Path.Combine(report, "检查.txt")).ToList();
        results.AddRange(File.ReadAllLines(Path.Combine(startup, "检查.txt")));
        bool savedDirection = Packet.IsServer;
        int seen = 0;
        try
        {
            var incoming = typeof(Packet).GetMethod("GetClientPacket", BindingFlags.NonPublic | BindingFlags.Static)!;
            byte[] next = new C.KeepAlive { Time = 123 }.GetPacketBytes().ToArray();
            foreach (var value in Enum.GetValues<ClientPacketIds>().Distinct())
            {
                token.ThrowIfCancellationRequested();
                Packet.IsServer = true;
                if (incoming.Invoke(null, [Convert.ToInt16(value)]) is not Packet packet) continue;
                // 按注册表在内存中检查每种输入的完整、分段及相邻帧。线上只使用正常心跳。
                var sample = SupplyFixture(packet);
                var after = RoundTrip(sample, next);
                Check.That(after.Index == sample.Index, "注册类型发生变化");
                Packet.IsServer = savedDirection;
                seen++;
                if (seen % 16 == 0) await watch.Ping(token);
            }
            Packet.IsServer = false;
            RecordContinuity(results, "版本兼容", CheckListAgreement);
            CheckLists(results);
        }
        finally { Packet.IsServer = savedDirection; }

        await lab.RequestConfiguration(Lab.FirstPort, "runtime-display", "QA-DISPLAY", token);
        var live = await user.Expect<S.ReceiveMail>(token, p => p.Mail.Count == 72);
        Check.That(live.Mail[26].Credit == 3 && live.Mail[0].MailID == 1 && live.Mail[^1].MailID == 72 &&
            live.Mail[^1].Message == new string('信', 400) && live.Mail.Sum(m => (long)m.Gold) == 2628,
            "客户端收到的完整清单有变化");
        await user.Ping(token);
        await watch.Ping(token);
        Check.That(id != 0 && watch.ObjectId == id && watch.MapTitle == Fixture.Title && seen > 0, "角色或场景改变");
        File.WriteAllLines(Path.Combine(report, "汇总.txt"), results.Append($"登记 {seen}"));
        var failed = results.Where(x => x.StartsWith("失败 ")).ToArray();
        Check.That(failed.Length == 0, $"未通过 {failed.Length} 项，详见本机检查记录");
        return $"完成 {seen} 个登记输入的离线检查、{results.Count} 组状态检查及双角色持续在线验证";
    }

    private static void RecordContinuity(List<string> results, string label, Action run)
    {
        try
        {
            run();
            results.Add($"通过 {label}");
        }
        catch (Exception error)
        {
            var cause = error.GetBaseException();
            results.Add($"失败 {label} {cause.GetType().Name} {cause.Message.ReplaceLineEndings(" ")} {cause.StackTrace?.Split('\n')[0].Trim()}");
        }
    }

    private static void CheckListAgreement()
    {
        bool saved = Packet.IsServer;
        try
        {
            Packet.IsServer = true;
            byte[] tail = new C.KeepAlive { Time = 11 }.GetDeliveryBytes(false);
            foreach (bool cross in new[] { false, true })
            foreach (bool split in new[] { false, true })
            {
                var version = new C.ClientVersion { VersionHash = [], SupportsCrossSiege = cross, SupportsListParts = split };
                var echoed = (C.ClientVersion)RoundTrip(version, tail);
                Check.That(echoed.SupportsCrossSiege == cross && echoed.SupportsListParts == split &&
                    echoed.ScriptUiVersion == 0, "能力协商影响旧功能");
            }
        }
        finally { Packet.IsServer = saved; }
    }

    internal static void SendRuntimeLetters(Envir world)
    {
        var player = world.GetPlayer("QaRole001") ?? throw new InvalidOperationException("未找到回归角色");
        // 只对回归角色投递合成的显示数据，不改变账号或发放资产。
        player.Enqueue(new S.ReceiveMail
        {
            Mail = Enumerable.Range(1, 72).Select(i => new ClientMail
            {
                MailID = (ulong)i, SenderName = "回归", Message = new string('信', 400),
                Credit = i == 27 ? 3U : 0, Gold = (uint)i
            }).ToList()
        });
    }

    private static void CheckLists(List<string> results)
    {
        var source = Enumerable.Range(1, Globals.StorageGridSize * 2).Select(i =>
        {
            UserItem item = TestItem();
            item.UniqueID = (ulong)i;
            item.Info.Slots = 5;
            item.SetSlotSize();
            foreach (Stat stat in Enum.GetValues<Stat>().Distinct().Take(24)) item.AddedStats[stat] = i;
            for (int j = 0; j < item.Slots.Length; j++)
            {
                var part = new UserItem(new ItemInfo { Name = "QaGem", Index = 2, Type = ItemType.Gem })
                    { UniqueID = (ulong)(1000 + 10 * i + j), Count = 1 };
                foreach (Stat stat in Enum.GetValues<Stat>().Distinct().Take(16)) part.AddedStats[stat] = j + 1;
                item.Slots[j] = part;
            }
            return i % 11 == 0 ? null! : item;
        }).ToArray();
        var letters = Enumerable.Range(1, 72).Select(i => new ClientMail
        {
            MailID = (ulong)i, SenderName = "验收", Message = new string('验', 400),
            Gold = (uint)i, Credit = i % 3 == 0 ? (uint)i : 0, Items = i % 5 == 0 ? [TestItem()] : []
        }).ToList();
        RecordContinuity(results, "列表一", () =>
        {
            var mail = (S.ReceiveMail)Transfer(new S.ReceiveMail { Mail = letters });
            Check.That(mail.Mail.Count == letters.Count && mail.Mail.Zip(letters).All(x =>
                x.First.MailID == x.Second.MailID && x.First.Credit == x.Second.Credit &&
                x.First.Gold == x.Second.Gold && x.First.Items.Count == x.Second.Items.Count &&
                x.First.Message == x.Second.Message), "未完整回读");
        });
        RecordContinuity(results, "列表二", () =>
        {
            var storage = (S.UserStorage)Transfer(new S.UserStorage { Storage = source });
            Check.That(storage.Storage.Select(x => x?.UniqueID).SequenceEqual(source.Select(x => x?.UniqueID)) &&
                storage.Storage[0].Slots[0].UniqueID == source[0].Slots[0].UniqueID &&
                storage.Storage[0].Slots[^1].UniqueID == source[0].Slots[^1].UniqueID, "顺序或镶嵌不同");
        });
        RecordContinuity(results, "列表三", () =>
        {
            var rows = source.Take(112).Select(x => x == null ? null! : new GuildStorageItem { UserId = (long)x.UniqueID, Item = x }).ToArray();
            var guild = (S.GuildStorageList)Transfer(new S.GuildStorageList { Items = rows });
            Check.That(guild.Items.Select(x => (x?.Item.UniqueID, x?.UserId)).SequenceEqual(
                rows.Select(x => (x?.Item.UniqueID, x?.UserId))), "行号不同");
        });
        static Packet Transfer(Packet value)
        {
            // 没有协商时仍遵守单帧约定，新端只有收到全部数据才更新列表。
            ExpectInvalidData(() => value.GetDeliveryBytes(false), "旧端错误接收了超长清单");
            byte[] bytes = value.GetDeliveryBytes(true);
            var reader = new ServerListReader();
            var interrupted = new ServerListReader();
            var small = new S.KeepAlive { Time = 19 };
            Check.That(small.GetPacketBytes().SequenceEqual(small.GetDeliveryBytes(true)), "普通帧有变化");
            int count = 0;
            Packet? result = null;
            while (bytes.Length != 0)
            {
                int size = BitConverter.ToUInt16(bytes);
                var next = Packet.ReceivePacket(bytes, out var rest);
                Check.That(next is S.ListPart && size == bytes.Length - rest.Length &&
                    size <= S.ListPart.BlockSize + 14, "分段帧长度不符");
                if (count++ == 0)
                {
                    Check.That(interrupted.Accept(next) == null, "首段提前显示");
                    ExpectInvalidData(() => interrupted.Accept(small), "不连续列表未清空");
                    Check.That(interrupted.Accept(small) == small, "中断后未恢复");
                    interrupted.Accept(next);
                    interrupted.Reset();
                }
                else if (count == 2)
                    ExpectInvalidData(() => interrupted.Accept(next), "断线后收到了上一次的尾段");
                result = reader.Accept(next);
                Check.That((result == null) == (rest.Length > 0), "未收齐时改变了列表");
                bytes = rest;
            }
            Check.That(count > 1 && result?.GetType() == value.GetType() && reader.Accept(small) == small,
                "没有按顺序完成分段");
            return result!;
        }
    }

    internal static void VerifyRuntimeExit(Envir world, string report, int port)
    {
        var results = new List<string>();
        // 仅在同一隔离宿主中验证启动未完成时的收尾，不修改配置文件。
        using var reserved = new TcpListener(Lab.Address(port), port) { ExclusiveAddressUse = true };
        reserved.Start();
        var thread = typeof(Envir).GetField("_thread", BindingFlags.NonPublic | BindingFlags.Instance)!;
        Settings.Multithreaded = false;
        world.Start();
        try
        {
            Check.That(SpinWait.SpinUntil(() => thread.GetValue(world) == null, TimeSpan.FromSeconds(20)),
                "启动阶段未收尾");
            RecordContinuity(results, "服务状态", () => Check.That(!world.Running, "线程退出但状态未回落"));
        }
        finally { world.Stop(); }
        File.WriteAllLines(Path.Combine(report, "检查.txt"), results);
    }

    internal static void RuntimeChecksBeforeStart(Envir world, string report)
    {
        var results = new List<string>();
        void Run(string label, Action run) => RecordContinuity(results, label, run);
        var map = new Map(new MapInfo { Index = 94, FileName = "qa-runtime" })
        {
            Width = 8, Height = 8, Cells = new Cell[8, 8], DoorIndex = new Door[8, 8]
        };
        for (int i = 0; i < map.Width; i++)
        for (int j = 0; j < map.Height; j++)
            map.Cells[i, j] = new Cell { Attribute = CellAttribute.Walk, FishingAttribute = 0 };
        var actor = new PlayerObject
        {
            Info = new CharacterInfo { Name = "QaRuntime", Level = 55, Heroes = [], AccountInfo = new AccountInfo() },
            Stats = new Stats(), CurrentMap = map, CurrentLocation = new Point(1, 1),
            MarketPanelType = MarketPanelType.GameShop
        };
        actor.Info.Player = actor;
        actor.Info.Mount = new MountInfo(actor);
        actor.Account = actor.Info.AccountInfo;
        actor.Report = new Reporting(actor);
        UserItem item = TestItem();
        actor.Info.Inventory[0] = item;
        Run("距离一", () => Check.That(!Functions.InRange(Point.Empty, new Point(int.MinValue, 0), 3) &&
            !Functions.InRange(new Point(int.MaxValue, 1), new Point(int.MinValue, 1), 1) &&
            Functions.InRange(new Point(1, 2), new Point(3, 2), 2), "范围不符"));
        Run("距离二", () => Check.That(Functions.MaxDistance(Point.Empty, new Point(0, int.MinValue)) == int.MaxValue &&
            Functions.MaxDistance(new Point(1, 5), new Point(3, 2)) == 3, "距离不符"));
        Run("列表范围一", () => actor.MarketPage(-1));
        Run("列表范围二", () => actor.MarketPage(int.MaxValue));
        Run("列表范围三", () => actor.GetGuildTerritories(int.MaxValue / 7 + 1));
        Run("资料索引", () => actor.ChangeHero(-1));
        Run("材料范围", () =>
        {
            var before = Awake.AwakeMaterials;
            try
            {
                Awake.AwakeMaterials = [[new List<byte> { 1 }, new List<byte> { 2 }]];
                actor.AwakeningNeedMaterials(item.UniqueID, AwakeType.DC);
            }
            finally { Awake.AwakeMaterials = before; }
        });
        Run("列表范围四", () => world.GetRanking(null!, (byte)(world.RankClass.Length + 1), 0, true));
        Run("名称", () => WithRuntimeConnection(con =>
        {
            actor.Connection = con;
            try
            {
                var call = typeof(PlayerObject).GetMethod("ProcessChatItems", BindingFlags.NonPublic | BindingFlags.Instance)!;
                var link = new ChatItem { Title = "样品[", UniqueID = item.UniqueID, Grid = MirGridType.Inventory };
                string? result = (string?)call.Invoke(actor, [$"<{link.Title}>", new List<PlayerObject>(), new List<ChatItem> { link }]);
                Check.That(result == $"<{item.FriendlyName}/{item.UniqueID}>", "名称与物品不符");
                actor.Info.Inventory[^1] = TestItem();
                link.Title = "未匹配";
                link.UniqueID++;
                result = (string?)call.Invoke(actor, [$"<{link.Title}>", new List<PlayerObject>(), new List<ChatItem> { link }]);
                Check.That(result == "<未匹配>", "无对应来源的文本发生变化");
            }
            finally { actor.Connection = null!; actor.Info.Inventory[^1] = null!; }
        }));

        Run("场景状态", () => WithRuntimeConnection(con =>
        {
            actor.Connection = con;
            try { actor.RequestMapInfo(int.MaxValue); actor.CheckMapInfo(null!); }
            finally { actor.Connection = null!; }
        }));
        Run("公告", () =>
        {
            var data = new GuildInfo(actor, "QaRuntimeGuild") { GuildIndex = 299, Notice = ["原文"] };
            var guild = new GuildObject(data);
            try
            {
                actor.MyGuild = guild;
                actor.MyGuildRank = data.Ranks.Single();
                actor.EditGuildNotice([new string('字', 300)]);
                Check.That(data.Notice.SequenceEqual(["原文"]), "原公告不应被替换");
                actor.EditGuildNotice(["中文"]);
                Check.That(data.Notice.SequenceEqual(["中文"]), "正常公告未保存");
            }
            finally { world.Guilds.Remove(guild); actor.MyGuild = null!; actor.MyGuildRank = null!; }
        });

        var rod = TestItem();
        rod.Info.Shape = (short)Globals.FishingRodShapes.First();
        rod.Slots = new UserItem[Enum.GetValues<FishingSlot>().Length];
        rod.Slots[(int)FishingSlot.Hook] = new UserItem(new ItemInfo { Type = ItemType.Hook, Name = "QaHook", Index = 997 })
            { CurrentDura = 1000, MaxDura = 1000 };
        actor.Info.Equipment[(int)EquipmentSlot.Weapon] = rod;
        Run("区域", () =>
        {
            actor.CurrentLocation = new Point(map.Width - 3, 1);
            actor.Direction = MirDirection.Right;
            actor.FishingCast(true);
            actor.CurrentLocation = new Point(1, map.Height - 3);
            actor.Direction = MirDirection.Down;
            actor.FishingCast(true);
        });
        Run("装备状态", () => WithRuntimeConnection(con =>
        {
            var model = new MonsterInfo { Index = 998, Name = "QaLake", AI = 3, Image = Monster.Hen, Level = 1 };
            world.MonsterInfoList.Add(model);
            var oldMonster = Settings.FishingMonster;
            var oldChance = Settings.FishingMobSpawnChance;
            try
            {
                Settings.FishingMonster = model.Name;
                Settings.FishingMobSpawnChance = 99;
                actor.Connection = con;
                actor.CurrentLocation = new Point(0, 1);
                actor.Direction = MirDirection.Right;
                actor.FishingChance = 100;
                actor.Fishing = actor.FishingAutocast = actor.FishFound = true;
                actor.FishingCast(false);
                Check.That(!actor.Fishing && !actor.FishingAutocast, "应当结束本轮动作");
            }
            finally
            {
                actor.Connection = null!;
                world.MonsterInfoList.Remove(model);
                Settings.FishingMonster = oldMonster;
                Settings.FishingMobSpawnChance = oldChance;
            }
        }));
        Run("接收隔离", () => WithRuntimeConnection(con =>
        {
            var queue = (ConcurrentQueue<Packet>)typeof(MirConnection)
                .GetField("_receiveList", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(con)!;
            queue.Enqueue(new RuntimeFault { Inbound = true });
            con.Process();
            Check.That(!con.Connected && con.Stage == GameStage.Disconnected, "会话应退出");
        }));
        Run("发送隔离", () => WithRuntimeConnection(con =>
        {
            var final = new RuntimeFault { Succeed = true };
            con.Enqueue(new RuntimeFault());
            con.Enqueue(final);
            con.Process();
            Check.That(con.Connected && final.Written, "后续输出未保留");
        }));
        Run("调度", () =>
        {
            CheckRuntimeSchedule(world, map);
            CheckRuntimeSchedule(world, map);
        });
        Run("对象记录", () =>
        {
            string[] details = MessageQueue.Instance.MessageLog.Where(line => line.Contains("对象撤下｜") &&
                line.Contains("QaRuntime") && line.Contains("qa-runtime") && line.Contains("坐标 3,3") &&
                line.Contains("QaSchedule") && line.Contains("连续三次")).ToArray();
            Check.That(details.Length == 2 && details.Select(line => line.Split("对象 ")[1].Split('｜')[0]).Distinct().Count() == 2,
                "同类异常撤场没有逐个记明对象和原因");
        });
        Run("服务对象记录", () => CheckNpcRecord(world, map));
        Run("错误去重", () =>
        {
            var log = MessageQueue.Instance.MessageLog.ToArray();
            Check.That(log.Count(x => x.Contains("运行异常｜对象处理") && x.Contains("QaSchedule")) == 1 &&
                log.Count(x => x.Contains("运行异常｜处理客户端请求") && x.Contains("QaInbound")) == 1 &&
                log.Count(x => x.Contains("运行异常｜生成下行数据") && x.Contains("QaOutbound")) == 1, "异常未分级或重复输出");
        });
        Run("地图", () =>
        {
            var other = new Map(new MapInfo { Index = 95, FileName = "qa-other" });
            other.Doors.Add(null!);
            var door = new Door { DoorState = DoorState.Open, LastTick = -10000, Location = new Point(2, 2) };
            map.Doors.Add(door);
            foreach (var current in new[] { other, map })
                typeof(Envir).GetMethod("ProcessMap", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [current]);
            Check.That(door.DoorState != DoorState.Open, "后续地图未执行");
        });
        Run("独立任务", () =>
        {
            var future = new DelayedAction(DelayedType.Damage, long.MaxValue);
            map.ActionList.Add(new DelayedAction(DelayedType.Spawn, -1, new object()));
            map.ActionList.Add(future);
            map.ActionList.Add(new DelayedAction(DelayedType.Damage, -1));
            try
            {
                typeof(Envir).GetMethod("ProcessMap", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [map]);
                Check.That(map.ActionList.Count == 1 && map.ActionList[0] == future, "地图遗留未结束的当前任务");
            }
            finally { map.ActionList.Clear(); }
        });
        // 这些对象在工作线程初始化前创建，不加入尚未建立的线程表。
        void RunActor(string label, Action check)
        {
            bool threaded = Settings.Multithreaded;
            try { Settings.Multithreaded = false; Run(label, check); }
            finally { Settings.Multithreaded = threaded; }
        }
        RunActor("对象任务", () =>
        {
            var qa = new RuntimeActor();
            Check.That(qa.Spawn(map, new Point(4, 5)), "任务目标未入图");
            try
            {
                qa.ActionList.Add(new DelayedAction(DelayedType.Magic, -1));
                qa.ActionList.Add(new DelayedAction(DelayedType.Damage, -1));
                qa.ProcessActions();
                Check.That(qa.Completed == 1 && qa.ActionList.Count == 0, "目标后续任务受影响");
            }
            finally { map.RemoveObject(qa); qa.Despawn(); map.MonsterCount--; world.MonsterCount--; }
        });
        RunActor("从属对象", () =>
        {
            int before = world.MonsterCount;
            var one = new RuntimeActor();
            var two = new RuntimeActor();
            Check.That(one.Spawn(map, new Point(5, 3)) && two.Spawn(map, new Point(6, 3)), "未能入图");
            one.Pets.Add(two);
            two.Master = one;
            try
            {
                typeof(Envir).GetMethod("RetireActor", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(world, [one]);
                Check.That(one.Node == null && two.Node == null && !two.Dead && before == world.MonsterCount,
                    "从属对象未同步退出");
            }
            finally
            {
                foreach (var qa in new[] { two, one })
                    if (qa.Node != null)
                    {
                        map.RemoveObject(qa);
                        qa.Despawn();
                        map.MonsterCount--; world.MonsterCount--;
                    }
            }
        });
        RunActor("异常退出", () =>
        {
            var qa = new RuntimeActor();
            Check.That(qa.Spawn(map, new Point(4, 3)), "下属未进图");
            actor.Pets.Add(qa);
            qa.Master = actor;
            int original = actor.Info.CurrentMapIndex;
            try
            {
                typeof(Envir).GetMethod("DetachPlayer", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(world, [actor]);
                Check.That(qa.Node == null && actor.Pets.Count == 0 && !qa.Dead && actor.Info.CurrentMapIndex == original,
                    "退出后仍有关联或原图位置被更改");
            }
            finally
            {
                if (qa.Node != null)
                {
                    actor.Pets.Remove(qa);
                    map.RemoveObject(qa);
                    qa.Despawn();
                    map.MonsterCount--; world.MonsterCount--;
                }
            }
        });
        Run("加载顺序", CheckRuntimeDelivery);
        Run("定时任务", () =>
        {
            var test = new Envir();
            test.Guilds.Add(null!);
            test.Timers.Add("q", new Server.MirEnvir.Timer("q", 0, 0));
            test.Process();
            Check.That(!test.Timers.ContainsKey("q"), "后续定时任务未执行");
        });
        File.WriteAllLines(Path.Combine(report, "检查.txt"), results);
    }

    private static void CheckRuntimeDelivery()
    {
        static Packet Read(TcpClient peer)
        {
            peer.ReceiveTimeout = 3000;
            var stream = peer.GetStream();
            byte[] prefix = new byte[2];
            stream.ReadExactly(prefix);
            byte[] frame = new byte[BitConverter.ToUInt16(prefix)];
            prefix.CopyTo(frame, 0);
            stream.ReadExactly(frame.AsSpan(2));
            var packet = Packet.ReceivePacket(frame, out var rest);
            Check.That(rest.Length == 0 && packet != null, "帧长度有变化");
            return packet!;
        }
        bool before = Packet.IsServer;
        try
        {
            Packet.IsServer = false;
            WithRuntimeConnection((current, reader) => WithRuntimeConnection((legacy, oldReader) =>
            {
                typeof(MirConnection).GetProperty("SupportsListParts", BindingFlags.NonPublic | BindingFlags.Instance)!
                    .SetValue(current, true);
                current.AddObserver(legacy);
                var data = new S.ReceiveMail
                {
                    Mail = Enumerable.Range(1, 72).Select(i => new ClientMail
                    {
                        MailID = (ulong)i, SenderName = "回归", Message = new string('名', 400)
                    }).ToList()
                };
                current.Enqueue(data);
                current.Process();
                legacy.Process();
                current.Enqueue(new S.KeepAlive { Time = 701 });
                current.Process();
                legacy.Process();
                Check.That(Read(reader) is S.Connected && Read(oldReader) is S.Connected, "首帧异常");
                var join = new ServerListReader();
                Packet? completed = null;
                for (int i = 0; i < 4 && completed == null; i++) completed = join.Accept(Read(reader));
                Check.That(completed is S.ReceiveMail received && received.Mail.Count == 72 &&
                    received.Mail[^1].MailID == 72 && Read(reader) is S.KeepAlive { Time: 701 },
                    "列表或后续消息未到");
                Check.That(Read(oldReader) is S.Chat warning && warning.Message.Contains("更新客户端") &&
                    Read(oldReader) is S.KeepAlive { Time: 701 } && legacy.Connected, "旧版接收不兼容");
            }));
        }
        finally { Packet.IsServer = before; }
    }

    private static void WithRuntimeConnection(Action<MirConnection> check) =>
        WithRuntimeConnection((connection, _) => check(connection));

    private static void WithRuntimeConnection(Action<MirConnection, TcpClient> check)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var peer = new TcpClient();
        peer.Connect((IPEndPoint)listener.LocalEndpoint);
        using var socket = listener.AcceptTcpClient();
        var con = new MirConnection(31, socket);
        try { check(con, peer); }
        finally { con.Disconnect(0); }
    }

    private sealed class RuntimeFault : Packet
    {
        public bool Inbound, Succeed, Written;
        public override short Index => Inbound ? throw new InvalidOperationException("QaInbound") : (short)ServerPacketIds.KeepAlive;
        protected override void WritePacket(BinaryWriter writer)
        {
            if (!Succeed) throw new InvalidOperationException("QaOutbound");
            writer.Write(5L);
            Written = true;
        }
        protected override void ReadPacket(BinaryReader reader) => throw new NotSupportedException();
    }

    private sealed class RuntimeActor : MonsterObject
    {
        public int Calls, Completed;
        public void ProcessActions() => base.Process();
        protected override void ProcessAI() { }
        public override void Process(DelayedAction action)
        {
            if (action.Type == DelayedType.Magic) throw new InvalidOperationException("QaDelayed");
            Completed++;
        }
        public RuntimeActor() : base(new MonsterInfo { Name = "QaRuntime", AI = 3, Image = Monster.Hen, Level = 1 })
        {
            Info.Stats[Stat.HP] = 100;
        }
        public override void Process()
        {
            if (++Calls != 3) throw new InvalidOperationException("QaSchedule");
        }
    }

    private static void CheckNpcRecord(Envir world, Map map)
    {
        var dispatch = typeof(Envir).GetMethod("ProcessActor", BindingFlags.Instance | BindingFlags.NonPublic)!;
        int previous = world.NPCs.Count;
        for (int i = 0; i < 2; ++i)
        {
            int x = 3 + i;
            var info = new NPCInfo { Index = 910 + i, Name = "验收商人" + i, FileName = "RegressionGuide",
                MapIndex = map.Info.Index, Location = new Point(x, 4) };
            var npc = new NPCObject(info) { CurrentMap = map, Speech = null! };
            map.AddObject(npc);
            try
            {
                for (int n = 1; n <= 3; ++n)
                {
                    dispatch.Invoke(world, [npc]);
                    Check.That((npc.Node != null) == (n < 3), "服务对象的连续计数不符");
                }
                Check.That(!world.NPCs.Contains(npc) && world.NPCs.Count == previous && !map.NPCs.Contains(npc) &&
                    !map.Cells[x, 4].Objects.Contains(npc), "服务对象仍留在地图中");
            }
            finally
            {
                if (npc.Node != null) { map.RemoveObject(npc); npc.Despawn(); }
                world.NPCs.Remove(npc);
                world.Scripts.Remove(npc.ScriptID);
            }
        }
        var records = MessageQueue.Instance.MessageLog.ToArray();
        for (int i = 0; i < 2; ++i)
        {
            Check.That(records.Count(line => line.Contains("对象撤下｜NPC") && line.Contains("验收商人" + i) &&
                line.Contains("qa-runtime") && line.Contains($"坐标 {3+i},4") && line.Contains("连续三次") &&
                line.Contains("重启服务端") && line.Contains("原因")) == 1, "服务对象没有独立记录位置、原因与恢复说明");
        }
    }

    private static void CheckRuntimeSchedule(Envir world, Map map)
    {
        int count = world.MonsterCount;
        bool threaded = Settings.Multithreaded;
        Settings.Multithreaded = false;
        var target = new RuntimeActor();
        try
        {
            Check.That(target.Spawn(map, new Point(3, 3)), "对象初始化失败");
            for (int i = 1; i <= 6; i++)
            {
                target.OperateTime = -1;
                typeof(Envir).GetMethod("ProcessActor", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(world, [target]);
                Check.That((target.Node != null) == (i != 6), "连续计数重置或撤下状态不符");
            }
            Check.That(target.Calls == 6 && world.MonsterCount == count && map.MonsterCount == 0 &&
                !map.Cells[3, 3].Objects.Contains(target) && !target.Dead, "地图和活动计数不同步");
        }
        finally
        {
            if (target.Node != null)
            {
                map.RemoveObject(target);
                target.Despawn();
                map.MonsterCount--;
                world.MonsterCount--;
            }
            Settings.Multithreaded = threaded;
        }
    }
}
