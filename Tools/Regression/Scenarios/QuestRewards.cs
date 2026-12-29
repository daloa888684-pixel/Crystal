using System.Drawing;
using System.Reflection;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirNetwork;
using Server.MirObjects;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1433, "任务杀怪的同名判定和计数")]
    public static Task<string> QuestKills(string root, string evidence, CancellationToken token) =>
        RunQuestCase(root, evidence, token, nameof(QuestKills));

    [Scenario(1435, "任务交付时的角色状态")]
    public static Task<string> QuestLife(string root, string evidence, CancellationToken token) =>
        RunQuestCase(root, evidence, token, nameof(QuestLife));

    [Scenario(1436, "共用任务物品的进度和扣除")]
    public static Task<string> QuestShared(string root, string evidence, CancellationToken token) =>
        RunQuestCase(root, evidence, token, nameof(QuestShared));

    [Scenario(1437, "任务奖励的背包容量和堆叠")]
    public static Task<string> QuestCapacity(string root, string evidence, CancellationToken token) =>
        RunQuestCase(root, evidence, token, nameof(QuestCapacity));

    [Scenario(1438, "男女固定奖励的预览和领取")]
    public static Task<string> QuestGender(string root, string evidence, CancellationToken token) =>
        RunQuestCase(root, evidence, token, nameof(QuestGender));

    [Scenario(1439, "任务物品堆叠配置和报错")]
    public static Task<string> QuestConfig(string root, string evidence, CancellationToken token) =>
        RunQuestCase(root, evidence, token, nameof(QuestConfig));

    private static async Task<string> RunQuestCase(string root, string evidence, CancellationToken token, string name)
    {
        string path = Path.Combine(evidence, name);
        await using (var lab = new Lab(root, path)) await lab.Start(Lab.FirstPort, token, "storage-" + name);
        string[] rows = File.ReadAllLines(Path.Combine(path, "核对.txt"));
        string[] failed = rows.Where(x => !x.StartsWith("通过 ")).ToArray();
        Check.That(rows.Length > 0 && failed.Length == 0, $"核对 {rows.Length} 项，{string.Join("，", failed)}");
        return $"通过 {rows.Length} 项，{string.Join("，", rows.Select(row => row[3..]))}";
    }

    private sealed class QuestCase
    {
        public const BindingFlags Inner = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
        public readonly Envir World;
        public readonly PlayerObject Player;
        public readonly NPCObject Guide;
        public readonly List<string> Rows = [];
        private int _item, _quest = 21000;

        public QuestCase(Envir world, MirConnection line, string script)
        {
            World = world;
            _item = world.ItemInfoList.Select(i => i.Index).DefaultIfEmpty().Max();
            if (world.MonsterInfoList.Count == 0) world.MonsterInfoList.Add(new MonsterInfo { Index = 1, Name = "QaQuest" });
            Directory.CreateDirectory(Settings.NPCPath);
            File.WriteAllText(Path.Combine(Settings.NPCPath, "QaGuide.txt"), "[@MAIN]\r\n#SAY\r\n验收\r\n");
            File.WriteAllText(Path.Combine(Settings.NPCPath, Settings.DefaultNPCFilename + ".txt"), script);
            var map = new Map(new MapInfo { Index = 9, FileName = "QaQuest" })
                { Width = 20, Height = 20, Cells = new Cell[20, 20], DoorIndex = new Door[20, 20] };
            for (int x = 0; x < 20; x++)
                for (int y = 0; y < 20; y++) map.Cells[x, y] = new Cell { Attribute = CellAttribute.Walk };
            world.MapList.Add(map); // 默认脚本载入时就要在地图上登记触发坐标。
            world.DefaultNPC = NPCScript.GetOrAdd(62991, Settings.DefaultNPCFilename, NPCScriptType.AutoPlayer);
            var mission = NPCScript.GetOrAdd(62991, "Market_Def/QMission-0", NPCScriptType.QuestMission);
            typeof(Envir).GetField("QuestMissionNPC", Inner)!.SetValue(world, mission);

            var role = new CharacterInfo { Name = "任务验收", Index = 951, Level = 40, AccountInfo = new AccountInfo(), Heroes = new HeroInfo[1], GuildIndex = -1 };
            world.CharacterList.Add(role);
            Player = new PlayerObject { Account = role.AccountInfo, Connection = line, Info = role, Stats = new Stats { [Stat.HP] = 100 }, HP = 100,
                CurrentMap = map, CurrentLocation = new Point(10, 10) };
            role.Player = Player;
            role.Mount = new MountInfo(Player);
            Player.Node = new LinkedListNode<MapObject>(Player);
            Player.Report = new Reporting(Player);
            world.Players.Add(Player);
            line.Stage = GameStage.Game;
            line.Player = Player;
            var info = new NPCInfo { Index = 9100, Name = "任务员", FileName = "QaGuide", Location = new Point(10, 11) };
            Guide = (NPCObject)Activator.CreateInstance(typeof(NPCObject), Inner, null, [info, map], null)!;
            Guide.VisibleLog[role.Index] = true;
        }

        public void Run(string label, Action test) => RecordContinuity(Rows, label, test);

        public QuestInfo NewQuest()
        {
            var quest = new QuestInfo { Index = ++_quest, Name = "验收" + _quest, FileName = "QaQuest" + _quest,
                NpcIndex = Guide.ObjectID, GoldReward = 100, RequiredMaxLevel = 80 };
            World.QuestInfoList.Add(quest);
            return quest;
        }

        public ItemInfo Item(string name, ItemType type = ItemType.Ring, ushort stack = 1)
        {
            var info = new ItemInfo { Index = ++_item, Name = name, Type = type, StackSize = stack, Durability = 1000 };
            World.ItemInfoList.Add(info);
            return info;
        }

        public QuestProgressInfo Accept(QuestInfo quest)
        {
            Player.AcceptQuest(quest.Index);
            return Player.CurrentQuests.Single(p => p.Index == quest.Index);
        }

        public int QuestCount(ItemInfo item) => Player.Info.QuestInventory.Where(i => i?.Info == item).Sum(i => i.Count);
        public int Count(ItemInfo item) => Player.Info.Inventory.Where(i => i?.Info == item).Sum(i => i.Count);
    }

    private static void WithQuestCase(Envir world, string report, Action<QuestCase> check, string script = "[@_Client]\r\n#SAY\r\n验收\r\n")
    {
        WithRuntimeConnection(line =>
        {
            try
            {
                var test = new QuestCase(world, line, script);
                check(test);
                File.WriteAllLines(Path.Combine(report, "核对.txt"), test.Rows);
            }
            finally
            {
                line.Player = null;
                line.Stage = GameStage.Login;
            }
        });
    }

    internal static void RulesQuestKills(Envir world, string report) => WithQuestCase(world, report, t =>
    {
        var quest = t.NewQuest();
        void Add(string name) => quest.KillTasks.Add(new QuestKillTask { Monster = new MonsterInfo { Name = name, Index = quest.KillTasks.Count + 1 }, Count = 1 });
        Add("黑野猪[171]");
        Add("黑野猪");
        Add("黑野猪王[999]");
        Add("Boar");
        var progress = t.Accept(quest);
        var p = t.Player;
        t.Run("英文带编号仍按原名开头匹配", () =>
        {
            var english = t.NewQuest();
            english.KillTasks.Add(new QuestKillTask { Monster = new MonsterInfo { Name = "Oma[2]" }, Count = 1 });
            var task = t.Accept(english);
            Check.That(task.NeedKill(new MonsterInfo { Name = "OMA[2]Chief" }) &&
                !task.NeedKill(new MonsterInfo { Name = "Oma[3]" }), "英文前缀规则变了");
        });
        t.Run("同名分两行逐只计数", () =>
        {
            var mob = new MonsterInfo { Name = "黑野猪[172]" };
            p.CheckNeedQuestKill(mob);
            Check.That(progress.KillTaskCount.Select(q => q.Count).SequenceEqual([1, 0, 0, 0]), "第一只没有只记到第一行");
            p.CheckNeedQuestKill(new MonsterInfo { Name = "黑野猪[171]" });
            Check.That(progress.KillTaskCount.Select(q => q.Count).SequenceEqual([1, 1, 0, 0]) && !progress.NeedKill(mob), "重复的行多计或少计");
        });
        t.Run("首领另算，英文前缀不变", () =>
        {
            var other = t.NewQuest();
            other.KillTasks.Add(new QuestKillTask { Monster = new MonsterInfo { Name = "黑野猪" }, Count = 1 });
            var ordinary = t.Accept(other);
            foreach (var name in new[] { "黑野猪王[1]", "黑野猪[甲]", "黑野猪[7]变种", "黑野猪[]" })
                Check.That(!ordinary.NeedKill(new MonsterInfo { Name = name }), name + " 算成了黑野猪");
            p.CheckNeedQuestKill(new MonsterInfo { Name = "黑野猪王[1]" });
            p.CheckNeedQuestKill(new MonsterInfo { Name = "bOArKing" });
            Check.That(progress.KillTaskCount[2].Count == 1 && progress.KillTaskCount[3].Count == 1 && !ordinary.Completed, "首领或英文计数不对");
            p.CheckNeedQuestKill(new MonsterInfo { Name = "黑野猪[2]" });
            Check.That(ordinary.Completed && progress.Completed, "任务没有完成");
        });
    });

    internal static void RulesQuestLife(Envir world, string report) => WithQuestCase(world, report, t =>
    {
        var p = t.Player;
        var quest = t.NewQuest();
        var bone = t.Item("QaQuestBone", ItemType.Quest, 20);
        var ring = t.Item("QaQuestRing");
        quest.ItemTasks.Add(new QuestItemTask { Item = bone, Count = 1 });
        quest.FixedRewards.Add(new QuestItemReward { Item = ring, Count = 1 });
        t.Accept(quest);
        p.CheckNeedQuestItem(world.CreateFreshItem(bone));
        t.Run("倒下时保留凭证和任务", () =>
        {
            p.Dead = true;
            p.FinishQuest(quest.Index);
            Check.That(p.CurrentQuests.SingleOrDefault()?.Completed == true && t.QuestCount(bone) == 1 && t.Count(ring) == 0 && p.Account.Gold == 0, "任务、凭证或奖励有变动");
        });
        t.Run("复活后只领一次", () =>
        {
            p.Dead = false;
            p.FinishQuest(quest.Index);
            p.FinishQuest(quest.Index);
            Check.That(p.CurrentQuests.Count == 0 && t.QuestCount(bone) == 0 && t.Count(ring) == 1 && p.Account.Gold == 100, "交付和奖励不符");
        });
    });

    internal static void RulesQuestShared(Envir world, string report) => WithQuestCase(world, report, t =>
    {
        var p = t.Player;
        var bone = t.Item("QaQuestBone", ItemType.Quest, 10);
        QuestProgressInfo Take(ushort need)
        {
            var quest = t.NewQuest();
            quest.ItemTasks.Add(new QuestItemTask { Item = bone, Count = need });
            return t.Accept(quest);
        }
        var a = Take(2);
        var b = Take(3);
        bool Pick(bool gain = true) => p.CheckNeedQuestItem(world.CreateFreshItem(bone), gain);
        t.Run("预判不收，实收一份，两个任务都更新", () =>
        {
            Check.That(Pick(false) && t.QuestCount(bone) == 0 && b.ItemTaskCount[0].Count == 0, "预判改变了任务包");
            Check.That(Pick() && t.QuestCount(bone) == 1 && a.ItemTaskCount[0].Count == 1 && b.ItemTaskCount[0].Count == 1, "两项进度与实际件数不一致");
        });
        t.Run("先交一个，余数立即刷新", () =>
        {
            Check.That(Pick() && Pick() && !Pick() && a.Completed && b.Completed && t.QuestCount(bone) == 3, "多收、少收或进度错误");
            p.FinishQuest(a.Index);
            Check.That(t.QuestCount(bone) == 1 && !b.Completed && b.ItemTaskCount[0].Count == 1 && p.Account.Gold == 100, "扣除后仍显示已齐");
            p.FinishQuest(b.Index);
            Check.That(t.QuestCount(bone) == 1 && p.Account.Gold == 100 && Pick() && Pick(), "缺件时扣了物品或发了奖");
            p.FinishQuest(b.Index);
            p.FinishQuest(b.Index);
            Check.That(t.QuestCount(bone) == 0 && p.Account.Gold == 200 && p.CurrentQuests.Count == 0, "余数或奖励错误");
        });
    });

    internal static void RulesQuestCapacity(Envir world, string report) => WithQuestCase(world, report, t =>
    {
        var p = t.Player;
        var quest = t.NewQuest();
        var herb = t.Item("QaQuestHerb", ItemType.Potion, 10);
        var filler = t.Item("QaQuestFiller");
        var bone = t.Item("QaQuestBone", ItemType.Quest, 10);
        quest.ItemTasks.Add(new QuestItemTask { Item = bone, Count = 1 });
        quest.FixedRewards.Add(new QuestItemReward { Item = herb, Count = 2 });
        quest.SelectRewards.Add(new QuestItemReward { Item = herb, Count = 1 });
        t.Accept(quest);
        p.CheckNeedQuestItem(world.CreateFreshItem(bone));
        var bag = p.Info.Inventory;
        for (int i = 0; i < bag.Length; i++) bag[i] = world.CreateFreshItem(i < 2 ? herb : filler);
        bag[0].Count = bag[1].Count = 9;
        t.Run("少一份空间整笔不动", () =>
        {
            p.FinishQuest(quest.Index, 0);
            Check.That(t.Count(herb) == 18 && t.QuestCount(bone) == 1 && p.CurrentQuests.Count == 1 && p.Account.Gold == 0, "发了一部分或扣了凭证");
        });
        t.Run("两堆刚好装下固定和自选", () =>
        {
            bag[1].Count = 8;
            p.FinishQuest(quest.Index, 0);
            p.FinishQuest(quest.Index, 0);
            Check.That(t.Count(herb) == 20 && t.QuestCount(bone) == 0 && p.CurrentQuests.Count == 0 && p.Account.Gold == 100, $"到手 {t.Count(herb)}，金币 {p.Account.Gold}");
            Check.That(bag.Skip(2).All(i => i?.Info == filler), "占用了别的格子");
        });
    });

    internal static void RulesQuestGender(Envir world, string report) => WithQuestCase(world, report, t =>
    {
        var p = t.Player;
        var male = t.Item("QaCoat(M)", ItemType.Armour);
        var female = t.Item("QaCoat(F)", ItemType.Armour);
        male.RequiredGender = RequiredGender.Male;
        female.RequiredGender = RequiredGender.Female;
        var ring = t.Item("QaQuestRing");
        var choice = t.Item("QaQuestChoice");
        foreach (var gender in new[] { MirGender.Male, MirGender.Female })
        {
            p.Info.Gender = gender;
            var quest = t.NewQuest();
            quest.ParseFile(["[@FIXEDREWARDS]", "QaCoat 1", "QaQuestRing 1", "[@SELECTREWARDS]", "QaQuestRing 1", "QaQuestChoice 1"]);
            var wanted = gender == MirGender.Male ? male : female;
            string who = gender == MirGender.Male ? "男" : "女";
            t.Run(who + "角色预览", () =>
            {
                var preview = quest.CreateClientQuestInfo(p);
                Check.That(preview.RewardsFixedItem.Select(i => i.Item).SequenceEqual([wanted, ring]) &&
                    preview.RewardsSelectItem.Select(i => i.Item).SequenceEqual([ring, choice]), "显示了另一件或改变了自选顺序");
            });
            t.Run(who + "角色交付", () =>
            {
                Array.Clear(p.Info.Inventory);
                t.Accept(quest);
                p.FinishQuest(quest.Index, 1);
                p.FinishQuest(quest.Index, 1);
                Check.That(t.Count(wanted) == 1 && t.Count(male) + t.Count(female) == 1 && t.Count(ring) == 1 && t.Count(choice) == 1, "固定或自选数量不对");
            });
        }
    });

    internal static void RulesQuestConfig(Envir world, string report) => WithQuestCase(world, report, t =>
    {
        var p = t.Player;
        Directory.CreateDirectory(Settings.QuestPath);
        var good = t.Item("QaQuestGood", ItemType.Quest, 10);
        var ring = t.Item("QaQuestRing");
        foreach (string section in new[] { "CARRYITEMS", "FIXEDREWARDS", "SELECTREWARDS" })
        {
            t.Run(section + " 错行和重读", () =>
            {
                bool carry = section == "CARRYITEMS";
                var bad = t.Item("QaBad" + section, carry ? ItemType.Quest : ItemType.Ring, 0);
                var quest = t.NewQuest();
                string file = Path.Combine(Settings.QuestPath, quest.FileName + ".txt");
                string first = carry ? good.Name : ring.Name;
                File.WriteAllLines(file, [$"[@{section}]", first + " 1", "; 失效引用｜验收", bad.Name + " 1", "[@GOLDREWARD]", "100"]);
                quest.LoadInfo();
                // 先检查加载报错，旧程序不能直接尝试发放堆叠上限为零的物品。
                Check.That(MessageQueue.Instance.MessageLog.Any(m => m.Contains(quest.FileName + ".txt") && m.Contains("第 4 行") &&
                    m.Contains(bad.Name) && m.Contains("堆叠")), "未指出物品和原行号");
                p.AcceptQuest(quest.Index);
                if (carry)
                    Check.That(p.CurrentQuests.Count == 0 && t.QuestCount(good) == 0, "接取失败却发了前一件");
                else
                {
                    p.FinishQuest(quest.Index, 1);
                    Check.That(p.CurrentQuests.Count == 1 && t.Count(ring) == 0 && p.Account.Gold == 0, "交付失败却扣任务或发了奖");
                }
                bad.StackSize = 1;
                quest.LoadInfo(true);
                if (carry) t.Accept(quest);
                if (carry) Check.That(t.QuestCount(good) == 1 && t.QuestCount(bad) == 1, "重读后携带物品重复或缺失");
                p.FinishQuest(quest.Index, 1);
                Check.That(p.CurrentQuests.Count == 0 && p.Account.Gold == 100 && t.Count(bad) == (carry ? 0 : 1) &&
                    t.Count(ring) == (section == "FIXEDREWARDS" ? 1 : 0), "配置改好后不能正常交付");
                p.Account.Gold = 0;
                Array.Clear(p.Info.Inventory);
            });
        }
    });
}
