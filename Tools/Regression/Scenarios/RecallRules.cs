using System.Drawing;
using System.Reflection;
using System.Runtime.CompilerServices;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirNetwork;
using Server.MirObjects;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1311, "副本里的召唤和脚本收回")]
    public static async Task<string> RecallRules(string root, string evidence, CancellationToken token)
    {
        string path = Path.Combine(evidence, "副本召唤规则");
        await using (var lab = new Lab(root, path)) await lab.Start(Lab.FirstPort, token, "storage-DungeonRecall");
        string[] rows = File.ReadAllLines(Path.Combine(path, "核对.txt"));
        int bad = rows.Count(x => !x.StartsWith("通过 "));
        Check.That(rows.Length == 11 && bad == 0, $"{rows.Length} 项中 {bad} 项失败：{rows.FirstOrDefault(x => !x.StartsWith("通过 "))}");
        Check.That(new FileInfo(Path.Combine(path, $"server-{Lab.FirstPort}-errors.log")).Length == 0,
            "副本召唤时产生了服务端错误，详见本机记录");
        return $"{rows.Length} 项通过，核对师徒召唤、副本名单、出口带宠规则、死亡命令，以及 NPC 收走后脚本和延时页的处理";
    }

    private sealed class RecallOwner : PlayerObject
    {
        public readonly List<string> Notices = [];
        public override void ReceiveChat(string text, ChatType type)
        {
            if (type == ChatType.System) Notices.Add(text);
            base.ReceiveChat(text, type);
        }
    }

    private sealed class RecallCompanion(MonsterInfo info, bool exempt) : MonsterObject(info)
    {
        public override bool IgnoresNoPetRestriction => exempt;
    }

    internal static void RulesDungeonRecall(Envir world, string report) => WithRuntimeConnection(line => DungeonRecallChecks(world, report, line));

    private static void DungeonRecallChecks(Envir world, string report, MirConnection line)
    {
        var rows = new List<string>();
        void Run(string label, Action check) => RecordContinuity(rows, label, check);
        const BindingFlags inner = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        Map Open(int index, string name)
        {
            var map = new Map(new MapInfo { Index = index, FileName = name }) { Width = 20, Height = 20, Cells = new Cell[20, 20], DoorIndex = new Door[20, 20] };
            for (int x = 0; x < 20; x++) for (int y = 0; y < 20; y++) map.Cells[x, y] = new Cell { Attribute = CellAttribute.Walk };
            return map;
        }
        typeof(Envir).GetField("QuestMissionNPC", inner)!.SetValue(world, RuntimeHelpers.GetUninitializedObject(typeof(NPCScript)));
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "DungeonDefault.txt"),
            Path.Combine(Settings.NPCPath, Settings.DefaultNPCFilename + ".txt"), overwrite: true);
        world.DefaultNPC = NPCScript.GetOrAdd(1_000_000, Settings.DefaultNPCFilename, NPCScriptType.AutoPlayer);
        world.BuffInfoList.Clear();
        world.BuffInfoList.AddRange(BuffInfo.Load());
        Settings.Multithreaded = false; // 本场景在离线地图上直接生成宝宝，没有启动怪物工作线程。
        Map town = Open(9, "验收甲"), cave = Open(10, "验收乙");
        int number = 980;
        RecallOwner Person(string name, Map map)
        {
            var info = new CharacterInfo { Name = name, Index = ++number, Level = 40, AccountInfo = new AccountInfo(), Heroes = new HeroInfo[1], GuildIndex = -1 };
            world.CharacterList.Add(info);
            var player = new RecallOwner { Account = info.AccountInfo, Connection = line, Info = info, Stats = new Stats { [Stat.HP] = 100 }, HP = 100, CurrentMap = map, CurrentLocation = new Point(10, 10) };
            info.Player = player;
            info.Mount = new MountInfo(player);
            player.Node = new LinkedListNode<MapObject>(player);
            player.Report = new Reporting(player);
            world.Players.Add(player);
            map.AddObject(player);
            return player;
        }
        PlayerObject pupil = Person("验收徒弟", town), teacher = Person("验收师父", cave);
        pupil.Info.Mentor = teacher.Info.Index;
        teacher.Info.Mentor = pupil.Info.Index;
        teacher.Info.IsMentor = true;
        var recall = typeof(PlayerObject).GetMethod("RecallMentorPartner", inner)!.CreateDelegate<Action>(pupil);
        bool Called()
        {
            recall();
            return pupil.CurrentMap != town || pupil.LastRecallTime > world.Time;
        }
        var run = new DungeonRun { Map = cave, OwnsMap = true, Members = [teacher] };
        Run("禁止召唤的图叫不过去", () =>
        {
            cave.Info.NoRecall = true;
            Check.That(!Called(), "过去了");
            cave.Info.NoRecall = false;
        });
        Run("没进副本的人叫不进来", () =>
        {
            DungeonSystem.Runs.Add(run);
            try
            {
                Check.That(!Called(), "进去了");
                run.Members.Add(pupil);
                Check.That(Called() && pupil.CurrentMap == cave && cave.GetCell(pupil.CurrentLocation).Objects.Contains(pupil),
                    "已经进来的人没有被召到目标格");
            }
            finally { DungeonSystem.Runs.Remove(run); }
        });
        Run("死了再打死亡命令没反应", () =>
        {
            teacher.Dead = true;
            var queue = (IEnumerable<Packet>)typeof(MirConnection).GetField("_sendList", inner)!.GetValue(line)!;
            int before = queue.OfType<ServerPackets.Death>().Count();
            try { teacher.Chat("@DIE"); } catch (NullReferenceException) { throw new InvalidOperationException("又死了一次"); }
            Check.That(queue.OfType<ServerPackets.Death>().Count() == before, "又死了一次");
            teacher.Dead = false;
        });
        Run("NPC 收走时脚本一起收", () =>
        {
            Directory.CreateDirectory(Settings.NPCPath);
            File.WriteAllText(Path.Combine(Settings.NPCPath, "QaCopy.txt"), "[@MAIN]\r\n#SAY\r\n验收\r\n");
            int before = world.Scripts.Count;
            for (int i = 0; i < 5; i++)
            {
                var npc = (NPCObject)Activator.CreateInstance(typeof(NPCObject), inner, null, [new NPCInfo { Index = 9900 + i, Name = "验收人", FileName = "QaCopy", Location = new Point(5, 5) }, cave], null)!;
                Check.That(world.Scripts.ContainsKey(npc.ScriptID), "脚本没有登记");
                typeof(DungeonSystem).GetMethod("ClearTransientMapObjects", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [cave]);
            }
            Check.That(world.Scripts.Count == before, $"脚本从 {before} 份变成 {world.Scripts.Count} 份");
        });
        NPCObject Stand(string file)
        {
            return (NPCObject)Activator.CreateInstance(typeof(NPCObject), inner, null, [new NPCInfo { Index = 9950, Name = "验收人", FileName = file, Location = new Point(5, 5) }, cave], null)!;
        }
        void Collect() => typeof(DungeonSystem).GetMethod("ClearTransientMapObjects", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [cave]);
        void Later()
        {
            typeof(Envir).GetProperty("Time", inner | BindingFlags.Static)?.SetValue(world, world.Time + 6000);
            DungeonSystem.Process();
        }
        Run("出了副本，延时发的东西照样给", () =>
        {
            File.WriteAllText(Path.Combine(Settings.NPCPath, "QaLater.txt"), "[@MAIN]\r\n#SAY\r\n<买/@PAY>\r\n[@PAY]\r\n#ACT\r\nGIVEGOLD 700\r\n");
            var npc = Stand("QaLater");
            int id = npc.ScriptID;
            uint gold = teacher.Account.Gold;
            var action = new DelayedAction(DelayedType.NPC, world.Time + 9000, npc.ObjectID, id, "[@PAY]");
            teacher.ActionList.Add(action);
            Collect();
            Later();
            action.FlaggedToRemove = true;
            typeof(PlayerObject).GetMethod("CompleteNPC", inner)!.Invoke(teacher, [action.Params, null]);
            Check.That(teacher.Account.Gold == gold + 700, $"到手 {teacher.Account.Gold - gold}");
            teacher.NPCScriptID = 0;
            Later();
            Check.That(!world.Scripts.ContainsKey(id), "跑完了脚本还留着");
        });
        Run("人下线了就不再留着", () =>
        {
            var npc = Stand("QaLater");
            int id = npc.ScriptID;
            var action = new DelayedAction(DelayedType.NPC, world.Time + 900000, npc.ObjectID, id, "[@PAY]");
            teacher.ActionList.Add(action);
            Collect();
            Check.That(world.Scripts.ContainsKey(id), "还有人等着就删了");
            world.Players.Remove(teacher);
            Later();
            Check.That(!world.Scripts.ContainsKey(id), "脚本还留着");
            world.Players.Add(teacher);
            teacher.ActionList.Remove(action);
        });
        Run("脚本收走后，延时页到点就跳过", () =>
            typeof(PlayerObject).GetMethod("CompleteNPC", inner)!.Invoke(teacher, [new object[] { 1u, 987654, "[@MAIN]" }, null]));
        RecallCompanion Bring(RecallOwner owner, bool exempt = false)
        {
            var info = new MonsterInfo { Name = "QaFollower", Index = 8742, Level = 5, Image = Monster.Hen };
            info.Stats[Stat.HP] = 40;
            var pet = new RecallCompanion(info, exempt) { Master = owner };
            Check.That(pet.Spawn(cave, new Point(6 + owner.Pets.Count, 6)), "宝宝未能进入副本");
            owner.Pets.Add(pet);
            owner.Notices.Clear();
            return pet;
        }

        void Arrive(RecallOwner owner) =>
            typeof(PlayerObject).GetMethod("ApplyMapEntryRules", inner)!.Invoke(owner, [true]);

        cave.DungeonInstance = true;
        Run("出口不让带的宝宝收回一次", () =>
        {
            var owner = Person("验收甲方", town);
            town.Info.NoPets = true;
            int monsters = world.MonsterCount, here = cave.MonsterCount;
            var pet = Bring(owner);
            var second = Bring(owner);
            Arrive(owner);
            Collect();
            Collect();
            Check.That(owner.Notices is ["这里不能带宝宝，已经收回。"], "收到的提示：" + string.Join("、", owner.Notices));
            Check.That(!pet.Dead && pet.Master == null && owner.Pets.Count == 0 && pet.Node == null &&
                !second.Dead && second.Master == null && second.Node == null &&
                cave.GetCell(new Point(6, 6)).Objects?.Contains(pet) != true && cave.GetCell(new Point(7, 6)).Objects?.Contains(second) != true &&
                world.MonsterCount == monsters && cave.MonsterCount == here, "收回后宝宝、地图或计数不符");
        });
        foreach (bool exempt in new[] { false, true })
        {
            Run(exempt ? "不受限制的宝宝能跟到出口" : "普通出口照常跟随", () =>
            {
                var owner = Person(exempt ? "验收丙方" : "验收乙方", town);
                town.Info.NoPets = exempt;
                int monsters = world.MonsterCount, outside = town.MonsterCount;
                var pet = Bring(owner, exempt);
                Arrive(owner);
                Collect();
                Check.That(pet.CurrentMap == town && !pet.Dead && !pet.Frozen && pet.Node != null && pet.Master == owner &&
                    owner.Pets.Contains(pet) && town.GetCell(pet.CurrentLocation).Objects.Contains(pet) &&
                    owner.Notices.Count == 0 && world.MonsterCount == monsters + 1 && town.MonsterCount == outside + 1,
                    "宝宝没有正常跟到出口");
            });
        }
        Run("地图还在时保留原地等候", () =>
        {
            var owner = Person("验收丁方", town);
            town.Info.NoPets = true;
            cave.DungeonInstance = false;
            var pet = Bring(owner);
            Arrive(owner);
            Check.That(owner.Notices.Count == 1 && pet.Frozen, "普通地图缺少等候提示");
            owner.Notices.Clear();
            pet.PetRecall();
            Check.That(pet.CurrentMap == cave && pet.Master == owner && pet.Frozen && !pet.Dead &&
                owner.Notices.Count == 1 && !owner.Notices[0].Contains("已经收回"), "原地等候规则不符");
            town.Info.NoPets = false;
            pet.PetRecall();
            Check.That(pet.CurrentMap == town && !pet.Frozen && owner.Pets.Contains(pet), "解除限制以后没有跟回");
        });
        File.WriteAllLines(Path.Combine(report, "核对.txt"), rows);
    }
}
