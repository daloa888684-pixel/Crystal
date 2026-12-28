using System.Reflection;
using System.Buffers.Binary;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;

namespace Regression;

/// <summary>
/// 脚本样例库的测试台。把 ConfigExamples 里的样例按说明原样装进隔离服，再用真的客户端协议去点。
/// 设了环境变量 ENGINE_SAMPLE_DATA（里面有 Server.MirDB 和 Maps）时，改在真底板和真地图上跑，坐标也一起验。
/// </summary>
internal static class SampleRig
{
    public const string Profile = "script-samples";
    private const string Desk = "验收台";
    public const string MessageFile = "服务端消息.log";
    private static readonly Encoding Utf8 = new UTF8Encoding(true);

    public static string Samples => Path.Combine(AppContext.BaseDirectory, "Samples");

    // ---------------------------------------------------------------- 建区

    public static void Build(int port)
    {
        File.WriteAllText("Configs/Setup.ini", $"""
            [General]
            CheckVersion=False
            EnforceDBChecks=False
            TestServer=True
            TestStartLevel=30
            TestStartGold=1000
            Multithreaded=True
            Language=Chinese
            [Network]
            IPAddress={Lab.Address(port)}
            Port={port}
            TimeOut=60000
            MaxPacket=5000
            MaxUser=65
            MaxIP=65
            StartHTTPService=False
            [Permission]
            AllowNewAccount=True
            AllowNewCharacter=True
            AllowStartGame=True
            """);
        File.WriteAllText("Configs/GuildSettings.ini", "[Guilds]\nMinimumLevel=1\n");
        File.WriteAllText("Configs/MonsterRarity.ini", "[General]\nEnabled=False\n"); // 不随机变异，经验好对
        // 死亡掉落调成必掉，新手保护有没有挡住一眼就能看出来。
        File.WriteAllText("Configs/PKRules.ini", "[RedDeathDrop]\nEquipDropRate=1\nBagDropRate=1\nDropInSafeZone=1\n[PK]\nDecayIntervalSeconds=600\n");
        if (Environment.GetEnvironmentVariable("ENGINE_SAMPLE_PAGES") is { Length: > 0 })
        {
            File.WriteAllText("Configs/CustomBuffs.ini", File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "PlayerAttrBuffConfig.txt"))
                .Replace("BUFF结束触发=0", "BUFF结束触发=1", StringComparison.Ordinal));
            File.WriteAllText("Configs/ScriptVars.ini", "[Triggers]\nAttack=True\nMagic=True\n"); // 这两个默认关着
        }
        CopyTree(Path.Combine(Samples, "Localization"), Path.Combine("Localization", "Chinese"));
        CopyTree(Path.Combine(Samples, "Configs"), "Configs");
        // 引擎里对照表的路径写成 .\Localization\，Linux 会当成一个带反斜杠的名字，照那个名字也放一份。
        if (!OperatingSystem.IsWindows())
            CopyTree(Path.Combine(Samples, "Localization"), Path.Combine(@".\Localization\", "Chinese"));

        string? real = Environment.GetEnvironmentVariable("ENGINE_SAMPLE_DATA");
        if (real != null) File.Copy(Path.Combine(real, "Server.MirDB"), "Server.MirDB");
        Settings.Load();
        Settings.IPBlockSeconds = 0;
        if (real != null)
        {
            foreach (string map in Directory.EnumerateFiles(Path.Combine(real, "Maps")))
                File.Copy(map, Path.Combine(Settings.MapPath, Path.GetFileName(map)), true);
            Check.That(Envir.Main.LoadDB(), "真底板读取失败");
            Envir.Main.NPCInfoList.Clear(); // 底板自己的 NPC 脚本不在验收范围里
        }
        else BuildWorld();
        PlaceGuides();
        InstallScripts();
        // 沃玛教主必掉屠龙，掉落榜好验。
        var boss = Envir.Main.MonsterInfoList.First(info => info.Name == "WoomaTaurus");
        boss.DropPath = "";
        File.WriteAllText(Path.Combine(Settings.DropPath, "WoomaTaurus.txt"), "1/1 DragonSlayer\n");
        Envir.Main.SaveDB();
        Directory.CreateDirectory(Desk);
    }

    private static void BuildWorld()
    {
        var world = Envir.Main;
        foreach (string row in File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Fixtures", "SampleWorld.txt")))
        {
            string[] cells = row.Split('\t');
            switch (cells[0])
            {
                case "物品":
                    var item = new ItemInfo { Index = ++world.ItemIndex, Name = cells[1], Type = Enum.Parse<ItemType>(cells[2]),
                        Price = uint.Parse(cells[3]), StackSize = ushort.Parse(cells[4]), Shape = short.Parse(cells[5]),
                        RequiredAmount = byte.Parse(cells[6]), Durability = ushort.Parse(cells[8]) };
                    item.Stats[Stat.MaxDC] = int.Parse(cells[7]);
                    world.ItemInfoList.Add(item);
                    break;
                case "怪物":
                    var monster = new MonsterInfo { Index = ++world.MonsterIndex, Name = cells[1], Level = ushort.Parse(cells[2]),
                        AI = byte.Parse(cells[4]), Experience = uint.Parse(cells[5]), AttackSpeed = 2500, MoveSpeed = 1800 };
                    monster.Stats[Stat.HP] = int.Parse(cells[3]);
                    if (cells.Length > 6) (monster.Stats[Stat.MinDC], monster.Stats[Stat.MaxDC], monster.Stats[Stat.Accuracy]) = (int.Parse(cells[6]), int.Parse(cells[6]), 50);
                    world.MonsterInfoList.Add(monster);
                    break;
                case "地图":
                    var map = new MapInfo { Index = ++world.MapIndex, FileName = cells[1], Title = cells[2] };
                    if (cells.Length > 5)
                        map.SafeZones.Add(new SafeZoneInfo { Location = new Point(int.Parse(cells[4]), int.Parse(cells[5])),
                            Size = 10, StartPoint = world.MapInfoList.Count == 0, Info = map });
                    world.MapInfoList.Add(map);
                    WriteMap(Path.Combine(Settings.MapPath, cells[1] + ".map"), short.Parse(cells[3]));
                    break;
            }
        }
    }

    /// <summary>每个 NPC 样例在出生点旁边放一个 NPC，名字就是文件名。</summary>
    private static void PlaceGuides()
    {
        var world = Envir.Main;
        var home = world.MapInfoList.First(map => map.SafeZones.Any(zone => zone.StartPoint));
        var start = home.SafeZones.First(zone => zone.StartPoint).Location;
        var ground = new Map(home);
        Check.That(ground.Load(), "出生地图读取失败 " + home.FileName);
        var free = new Queue<Point>(
            from y in Enumerable.Range(-6, 13)
            from x in Enumerable.Range(-6, 13)
            let point = new Point(start.X + x, start.Y + y)
            where (x + y) % 2 == 0 && ground.ValidPoint(point)
            orderby Math.Max(Math.Abs(x), Math.Abs(y))
            select point);
        foreach (string file in Directory.GetFiles(Path.Combine(Samples, "NPCs"), "*.txt").Order(StringComparer.Ordinal))
        {
            string name = Path.GetFileNameWithoutExtension(file);
            world.NPCInfoList.Add(new NPCInfo { Index = ++world.NPCIndex, MapIndex = home.Index,
                FileName = Path.Combine("脚本样例", name), Name = name, Location = free.Dequeue() });
        }
    }

    /// <summary>照样例头部的「装在哪」装：该引进来的引进来，公共触发页各加一行 CALLEX。</summary>
    private static void InstallScripts()
    {
        CopyTree(Path.Combine(Samples, "NPCs"), Path.Combine(Settings.NPCPath, "脚本样例"));
        CopyTree(Path.Combine(Samples, "QuestDiary"), Path.Combine(Settings.EnvirPath, "QuestDiary", "脚本样例"));
        var inserts = new List<string>();
        var hooks = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (string file in Directory.GetFiles(Path.Combine(Samples, "NPCs", "功能"), "*.txt").Order(StringComparer.Ordinal))
        {
            inserts.Add($"#INSERT [{Path.Combine("NPCs", "脚本样例", "功能", Path.GetFileName(file))}]");
            Wire(file);
        }
        // 场景自己带来的页，写法和样例一样，也能写「接线」。
        string extra = Environment.GetEnvironmentVariable("ENGINE_SAMPLE_PAGES") ?? "";
        if (extra.Length > 0) Wire(extra);

        void Wire(string file)
        {
            foreach (string row in File.ReadLines(file).Where(line => line.StartsWith("; 接线：", StringComparison.Ordinal)))
            {
                string[] pair = row["; 接线：".Length..].Split('→', StringSplitOptions.TrimEntries);
                if (!hooks.TryGetValue(pair[0], out var calls)) hooks[pair[0]] = calls = [];
                calls.Add(pair[1]);
            }
        }
        var pages = new StringBuilder();
        foreach (var (page, calls) in hooks)
        {
            pages.AppendLine(page);
            foreach (string call in calls) pages.AppendLine("#IF").AppendLine("#ACT").AppendLine(call);
            // 服里原来就有这一页的：样例的几行加在最前面，原来的内容照跑。
            pages.AppendLine("#IF").AppendLine("LEVEL < 1").AppendLine("#ACT").AppendLine("BREAK")
                .AppendLine("#IF").AppendLine("#ACT").AppendLine("INC N$原来的页 1");
            pages.AppendLine();
        }
        if (extra.Length > 0) pages.AppendLine(File.ReadAllText(extra));
        string main = Path.Combine(Settings.NPCPath, Settings.DefaultNPCFilename + ".txt");
        if (extra.Length > 0)
        {
            File.WriteAllText(Path.Combine(Settings.EnvirPath, "QuestDiary", "对照名单.txt"), "", Utf8); // 名单文件要在载脚本以前就有
            Directory.CreateDirectory(Path.Combine(Settings.NPCPath, "功能"));
            File.WriteAllText(Path.Combine(Settings.NPCPath, "功能", "a.txt"), "[@页]\n#IF\n#ACT\nINC N$对照乙 1\n", Utf8);
        }
        File.WriteAllText(main, pages + string.Join(Environment.NewLine, inserts) + Environment.NewLine, Utf8);

        // 定时页引擎只认写在 RobotManage.txt 里面的，不认 #INSERT，#AutoRun 还得排在所有页前面。
        string timed = Path.Combine(Settings.NPCPath, "脚本样例", "定时");
        if (!Directory.Exists(timed)) return;
        var robot = new StringBuilder(";!RobotSchedulesEnabled=True").AppendLine();
        var files = Directory.GetFiles(timed, "*.txt").Order(StringComparer.Ordinal).ToArray();
        foreach (string file in files)
            foreach (string row in File.ReadLines(file).Where(line => line.StartsWith("; 定时：", StringComparison.Ordinal)))
                robot.AppendLine(row["; 定时：".Length..]);
        foreach (string file in files) robot.AppendLine(File.ReadAllText(file));
        Directory.CreateDirectory(Path.Combine(Settings.EnvirPath, "Robot_def"));
        File.WriteAllText(Path.Combine(Settings.EnvirPath, "Robot_def", "RobotManage.txt"), robot.ToString(), Utf8);
    }

    private static void CopyTree(string source, string target)
    {
        if (!Directory.Exists(source)) return;
        foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            string copy = Path.Combine(target, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            if (!source.Contains("NPCs", StringComparison.Ordinal)) { File.Copy(file, copy, true); continue; }
            // 样例里写的是 Windows 路径，Linux 上只换斜杠，别的一个字不动。
            string text = File.ReadAllText(file);
            if (!OperatingSystem.IsWindows()) text = text.Replace("脚本样例\\", "脚本样例/").Replace("QuestDiary\\", "QuestDiary/");
            // 时段、间隔这类只能等的数字，场景可以像玩家改 ★ 那样改掉再跑。
            foreach (string edit in Edits()) text = text.Replace(edit.Split('=')[0], edit.Split('=')[1]);
            File.WriteAllText(copy, text, Utf8);
        }
    }

    private static string[] Edits() =>
        // 撒宝两千只才出一次，别的场景碰巧撞上会多出金币，平时压到几乎不出。
        (Environment.GetEnvironmentVariable("ENGINE_SAMPLE_EDIT") + "|RANDOM 2000=RANDOM 100000000").Split('|', StringSplitOptions.RemoveEmptyEntries);

    private static void WriteMap(string path, short dimension)
    {
        var tiles = new byte[52 + dimension * dimension * 12];
        BinaryPrimitives.WriteInt16LittleEndian(tiles.AsSpan(0, 2), dimension);
        BinaryPrimitives.WriteInt16LittleEndian(tiles.AsSpan(2, 2), dimension);
        File.WriteAllBytes(path, tiles);
    }

    // ---------------------------------------------------------------- 验收台：让场景能摆出「钱不够、背包满」这些局面

    [ModuleInitializer]
    internal static void Attach()
    {
        if (!Environment.GetCommandLineArgs().Contains("--isolated-host")) return;
        _ = Task.Run(async () =>
        {
            while (!Directory.Exists(Desk) || !Envir.Main.NetworkListening) await Task.Delay(100);
            Envir.Main.Objects.AddLast(new DeskKeeper());
        });
        // 服务端消息最多攒 100 条，装脚本时报的错要边报边收，不然会丢。
        // 只有样例场景建了验收台才收，别的场景要自己看服务端消息，不能抢。
        _ = Task.Run(async () =>
        {
            while (true)
            {
                if (Directory.Exists(Desk))
                    while (MessageQueue.Instance.MessageLog.TryDequeue(out string? line)) File.AppendAllText(MessageFile, line);
                await Task.Delay(5);
            }
        });
    }

    /// <summary>写在这一件上的名字、颜色。存它的类只在服务端里面用，测试从外面读。</summary>
    private static object? Written(UserItem? item, string field)
    {
        var store = typeof(Envir).Assembly.GetTypes().First(type => type.Name == "ItemInstanceStore");
        object? details = item == null ? null : store.GetMethod("Read", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, [typeof(UserItem)])!.Invoke(null, [item]);
        return details?.GetType().GetProperty(field)!.GetValue(details);
    }

    private static string Quicker(PlayerObject player, int type)
    {
        const BindingFlags any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        object? state = typeof(HumanObject).GetProperty("ScriptCombat", any)!.GetValue(player);
        return state != null && (long)state.GetType().GetMethod("GetDelay", any)!.Invoke(state, [type, 1000L])! < 1000 ? "1" : "0";
    }

    /// <summary>挂在世界主循环上的看守，所有动作都在主线程里做，和脚本不会抢。</summary>
    private sealed class DeskKeeper : SpellObject
    {
        private static Envir World => Envir.Main;

        public DeskKeeper()
        {
            CurrentMap = World.MapList[0];
            Decoration = true;
        }

        public override void SetOperateTime() => OperateTime = World.Time + 10;

        public override void Process()
        {
            foreach (string order in Directory.GetFiles(Desk, "*.go"))
            {
                string answer;
                try { answer = Answer(LabFiles.Published(order).Split('\t')); }
                catch (Exception error) { answer = "!" + error; }
                File.WriteAllText(order + ".tmp", answer);
                File.Delete(order);
                File.Move(order + ".tmp", Path.ChangeExtension(order, ".done"));
            }
        }

        private static ItemInfo Item(string name) =>
            World.ItemInfoList.FirstOrDefault(info => info.Name == name || DisplayNames.Item(info.Name, info.BaseName) == name)
            ?? throw new InvalidOperationException("没有这个物品 " + name);

        private static MonsterInfo Monster(string name) =>
            World.MonsterInfoList.FirstOrDefault(info => info.Name == name) ?? throw new InvalidOperationException("没有这个怪 " + name);

        private static IEnumerable<MonsterObject> Beasts(Map map, string name) =>
            World.Objects.OfType<MonsterObject>().Where(mob => !mob.Dead && mob.CurrentMap == map && mob.Info.Name == name);

        private static Map Place(string name) => World.MapList.First(map => map.Info.FileName == name);

        private static string Answer(string[] order)
        {
            if (order[0] == "全服变量")
            {
                var global = ScriptVars.Named(null, ScriptVars.VarScope.Global, order[1]);
                if (order.Length > 2) ScriptVars.SetInt(null, global, long.Parse(order[2]));
                return ScriptVars.GetString(null, global);
            }
            if (order[0] == "改怪名") // 底板把怪物名改成中文以后
            {
                var beast = Envir.Main.MonsterInfoList.Find(x => x.Name == order[1]);
                File.WriteAllText(Path.Combine(Settings.ConfigPath, "GmDatabaseNameAliases.json"), JsonSerializer.Serialize(new { Monsters = new[] { new { beast.Index, OriginalName = order[1], CurrentName = order[2] } } }));
                typeof(Envir).Assembly.GetType("Server.MirEnvir.GmDatabaseNameAliases")!.GetMethod("Load", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!.Invoke(null, new object[] { Settings.ConfigPath });
                beast.Name = order[2];
                return "好";
            }
            if (order[0] == "数怪")
            {
                return Beasts(Place(order[1]), order[2]).Count().ToString();
            }
            var player = World.GetPlayer(order[1]) ?? throw new InvalidOperationException(order[1] + " 不在线");
            var bag = player.Info.Inventory;
            switch (order[0])
            {
                case "看":
                    return JsonSerializer.Serialize(new Look(
                        player.Account.Gold, player.Account.Credit, player.Level, player.Experience, player.CurrentMap.Info.FileName,
                        player.CurrentLocation.X, player.CurrentLocation.Y, player.PKPoints, player.HP, player.Stats[Stat.HP],
                        player.Stats[Stat.MaxDC], bag.Count(slot => slot == null), player.Dead,
                        bag.Where(slot => slot != null).Select(slot => new Thing(
                            DisplayNames.Item(slot.Info.Name, slot.Info.BaseName), slot.Count, slot.UniqueID,
                            slot.AddedStats.Values.ToDictionary(pair => pair.Key.ToString(), pair => pair.Value))).ToArray()));
                case "钱":
                    player.Account.Gold = uint.Parse(order[2]);
                    return "";
                case "元宝":
                    player.Account.Credit = uint.Parse(order[2]);
                    return "";
                case "红名":
                    player.PKPoints = int.Parse(order[2]);
                    return "";
                case "等级":
                    player.Level = ushort.Parse(order[2]);
                    player.LevelUp();
                    return "";
                case "清包":
                    Array.Clear(bag);
                    return "";
                case "查": // 对话里显示不出来的，直接看角色身上
                    var held = player.Info.Equipment[(int)EquipmentSlot.Weapon];
                    return order[2] switch
                    {
                        "武器名" => Written(held, "Name")?.ToString() ?? "",
                        "武器改了颜色" => Written(held, "Color") is int and not 0 ? "1" : "0",
                        "武器持久" => (held?.CurrentDura ?? 0).ToString(),
                        "发型" => player.Info.Hair.ToString(),
                        "死了" => player.Dead ? "1" : "0",
                        "中毒" => string.Join(",", player.PoisonList.Select(poison => poison.PType)),
                        "变身" => player.HasBuff(BuffType.Transform, out _) ? "1" : "0",
                        "宝宝数" => player.Pets.Count.ToString(),
                        "宝宝等级" => string.Join(",", player.Pets.Where(pet => !pet.Dead).Select(pet => pet.PetLevel)),
                        "宝宝离我" => player.Pets.Where(pet => !pet.Dead).Select(pet => Functions.MaxDistance(pet.CurrentLocation, player.CurrentLocation)).DefaultIfEmpty(-1).Max().ToString(),
                        "图名" => GomMovePet.MapTitleOverride(player.CurrentMap.Info) ?? "",
                        "信" => player.Info.Mail.Count.ToString(),
                        "跑步快了" => Quicker(player, 1),
                        "名字颜色" => (player.NameColour.ToArgb() & 0xFFFFFF).ToString("X6"),
                        "地上" => player.CurrentMap.GetCell(player.CurrentLocation) == null ? "0" : World.Objects.OfType<ItemObject>().Count(thing => thing.CurrentMap == player.CurrentMap).ToString(),
                        _ => throw new InvalidOperationException("不会查 " + order[2]),
                    };
                case "清身":
                    Array.Clear(player.Info.Equipment);
                    player.RefreshStats();
                    return "";
                case "塞满":
                    int keep = int.Parse(order[2]);
                    var stone = Item(order[3]);
                    while (bag.Count(slot => slot == null) > keep) player.GainItem(World.CreateFreshItem(stone));
                    return "";
                case "给":
                    for (int left = int.Parse(order[3]); left > 0;)
                    {
                        var info = Item(order[2]);
                        var thing = World.CreateFreshItem(info);
                        thing.Count = (ushort)Math.Min(left, info.StackSize);
                        if (order.Length > 5) thing.AddedStats[Enum.Parse<Stat>(order[4])] = int.Parse(order[5]);
                        left -= thing.Count;
                        Check.That(player.CanGainItem(thing), "背包放不下 " + order[2]);
                        player.GainItem(thing);
                    }
                    return "";
                case "去":
                    Check.That(player.Teleport(Place(order[2]), new Point(int.Parse(order[3]), int.Parse(order[4]))), "传不过去");
                    return "";
                case "变量":
                    var own = ScriptVars.Named(player, ScriptVars.VarScope.Player, order[2]);
                    if (order.Length > 3) ScriptVars.SetInt(player, own, long.Parse(order[3]));
                    return ScriptVars.GetString(player, own);
                case "打死":
                    for (int count = int.Parse(order[3]); count > 0; count--)
                    {
                        var prey = MonsterObject.GetMonster(Monster(order[2]));
                        Check.That(prey.Spawn(player.CurrentMap, player.CurrentLocation), "怪放不下");
                        Slay(player, prey);
                    }
                    return "";
                case "清怪":
                    var targets = Beasts(player.CurrentMap, order[2]).ToArray();
                    foreach (var prey in targets) Slay(player, prey);
                    return targets.Length.ToString();
                case "碰怪":
                    foreach (var prey in Beasts(player.CurrentMap, order[2]).ToArray())
                    {
                        (prey.EXPOwner, prey.EXPOwnerTime) = (player, World.Time + 5000);
                        prey.LastHitter = player;
                    }
                    return "";
                case "宝宝":
                    var pet = MonsterObject.GetMonster(Monster(order[2]));
                    pet.Master = player;
                    Check.That(pet.Spawn(player.CurrentMap, player.CurrentLocation), "宝宝放不下");
                    player.Pets.Add(pet);
                    return "";
                case "杀人":
                    var victim = World.GetPlayer(order[2]);
                    victim.LastHitter = player;
                    victim.LastHitTime = World.Time + 10000;
                    victim.Die();
                    return "";
                case "死":
                    player.LastHitter = null;
                    player.Die();
                    return "";
                case "回血":
                    player.ChangeHP(player.Stats[Stat.HP]);
                    return "";
                case "复活":
                    player.Revive(player.Stats[Stat.HP], true);
                    return "";
                case "建行会":
                    uint gold = player.Account.Gold;
                    player.Account.Gold = 2000000;
                    player.GainItem(World.CreateFreshItem(Item("沃玛号角")));
                    Check.That(player.CreateGuild(order[2]), "建行会失败");
                    player.Account.Gold = gold;
                    return "";
                case "结婚":
                    var partner = World.GetPlayer(order[2]);
                    (player.Info.Married, partner.Info.Married) = (partner.Info.Index, player.Info.Index);
                    player.Info.MarriedDate = partner.Info.MarriedDate = DateTime.Now;
                    return "";
                case "组队":
                    var mate = World.GetPlayer(order[2]);
                    player.SwitchGroup(true);
                    mate.SwitchGroup(true);
                    player.AddMember(order[2]);
                    mate.GroupInvite(true);
                    Check.That(player.GroupMembers?.Contains(mate) == true, "组队没组上");
                    return "";
                case "邮件":
                    return player.Info.Mail.SelectMany(mail => mail.Items)
                        .Where(thing => DisplayNames.Item(thing.Info.Name, thing.Info.BaseName) == order[2]).Sum(thing => thing.Count).ToString();
                case "页":
                    player.NPCDelayed = true;
                    World.DefaultNPC.Call(player, World.DefaultNPC.LoadedObjectID, $"[{order[2]}]");
                    return "";
                default:
                    throw new InvalidOperationException("验收台不认识 " + order[0]);
            }
        }

        private static void Slay(PlayerObject player, MonsterObject prey)
        {
            prey.EXPOwner = player;
            prey.EXPOwnerTime = World.Time + 5000;
            prey.LastHitter = player;
            prey.Die();
        }
    }

    internal sealed record Thing(string Name, int Count, ulong Id, Dictionary<string, int> Extra);

    internal sealed record Look(uint Gold, uint Credit, int Level, long Exp, string Map, int X, int Y, int Pk, int Hp, int MaxHp,
        int Dc, int Free, bool Dead, Thing[] Bag)
    {
        public int Has(string name) => Bag.Where(thing => thing.Name == name).Sum(thing => thing.Count);
    }
}
