using System.Reflection;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1103, "补齐任务文件核对、宠物计时和下线目标判断")]
    public static async Task<string> QuestPets(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, evidence);
        await lab.Start(port, token, "smith-quest");
        using var a = await Join(1, port, false, token);
        using var b = await Join(2, port, false, token);
        await Task.WhenAll(a.Ping(token), b.Ping(token));
        await lab.RequestConfiguration(port, "quest-live", "QA-QUEST-OK-live", token);
        b.Dispose();
        await a.Ping(token);
        await lab.RequestConfiguration(port, "quest-left", "QA-QUEST-OK-left", token);
        using (var again = await Join(2, port, false, token))
        {
            await again.Ping(token);
            await lab.RequestConfiguration(port, "quest-back", "QA-QUEST-OK-back", token);
        }
        await a.Ping(token);
        await lab.RequestConfiguration(port, "quest-gone", "QA-QUEST-OK-gone", token);
        a.Dispose();
        await lab.Stop();
        Check.That(lab.ExitCode(port) == 0, "停服异常");
        var rows = File.ReadAllLines(Path.Combine(evidence, "任务宠物核对.txt"));
        int bad = rows.Count(row => !row.StartsWith("通过 "));
        Check.That(bad == 0 && rows.Length >= 9, $"任务宠物核对 {rows.Length} 项，未通过 {bad} 项，详见本机记录");
        return $"{rows.Length} 项任务文件、宠物计时和下线目标检查";
    }

    private static PlayerObject? questLeaver;

    internal static void InspectQuestPets(Envir world, string report, string step)
    {
        const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Instance;
        var rows = new List<string>();
        void Run(string name, Action action) => RecordContinuity(rows, name, action);
        var one = world.GetCharacterInfo("QaRole001");
        if (step is "left" or "gone")
            Check.That(SpinWait.SpinUntil(() => { lock (world.Connections) return world.Players.Count == 1; }, 5000), "等待下线超时");
        lock (world.Connections)
        {
            var a = one.Player;
            if (step == "live")
            {
                questLeaver = world.GetCharacterInfo("QaRole002").Player;
                string ore = world.ItemInfoList.First(i => i.Index == 33).Name, ring = world.ItemInfoList.First(i => i.Index == 34).Name;
                string beast = world.MonsterInfoList.First().Name;
                File.WriteAllLines(Path.Combine(Settings.QuestPath, "核对任务.txt"), [
                    "[@KillTasks]", $"{beast}  4 \"去打\"", $"{beast} 三", "没有的怪 2", "",
                    "[@ItemTasks]", $"{ore}\t6", "; 说明行", "没有的物品 1", "",
                    "[@FixedRewards]", $"{ring}  3", ring, $"{ore} 2 ", "没有的奖励 5", "",
                    "[@SelectRewards]", $"{ring} 70000", "" ]);
                var log = MessageQueue.Instance.MessageLog;
                QuestInfo quest = null!;
                string[] told = [];
                Run("读任务文件", () =>
                {
                    quest = new QuestInfo { Name = "核对", FileName = "核对任务" };
                    log.Clear();
                    quest.LoadInfo(true);
                    told = log.Where(line => line.Contains("核对任务")).ToArray();
                });
                Run("打怪数量", () => Check.That(quest.KillTasks.Select(x => x.Count).SequenceEqual([4, 1]) && quest.KillTasks[0].Message == "去打", "打怪数量 " + string.Join(",", quest.KillTasks.Select(x => x.Count))));
                Run("收集数量", () => Check.That(quest.ItemTasks.Select(x => (int)x.Count).SequenceEqual([6]), "收集数量 " + string.Join(",", quest.ItemTasks.Select(x => x.Count))));
                Run("奖励数量", () => Check.That(quest.FixedRewards.Select(x => (int)x.Count).SequenceEqual([3, 1, 2]) && quest.SelectRewards.Select(x => (int)x.Count).SequenceEqual([1]), "奖励数量 " + string.Join(",", quest.FixedRewards.Concat(quest.SelectRewards).Select(x => x.Count))));
                Run("任务报错", () => Check.That(told.Length == 5 && new[] { "第 3 行", "第 4 行", "第 9 行", "第 15 行", "第 18 行" }.All(part => told.Any(line => line.Contains("任务报错｜") && line.Contains(part))), $"报了 {told.Length} 条：" + string.Join(" / ", told).ReplaceLineEndings(" ")));
            }
            else if (step == "gone")
            {
                // 刚才那三只跟着主人下线
                var kept = world.GetCharacterInfo("QaRole002").Pets.Select(pet => pet.TameTime).OrderDescending().ToArray();
                Run("宠物下线记时间", () => Check.That(kept.Length == 3 && kept[0] is > 3_400_000 and <= 3_600_000 && kept[1] is > 20_000 and <= 90_000 && kept[2] == -1,
                    "记下 " + string.Join(",", kept)));
            }
            else if (step == "back")
            {
                var pets = world.GetCharacterInfo("QaRole002").Player.Pets;
                Run("宠物计时", () =>
                {
                    var times = pets.Select(pet => pet.TameTime - world.Time).ToArray();
                    Check.That(times.Length == 3 && times[0] is > 3_500_000 and <= 3_600_000 && times[1] is > 30_000 and <= 90_000 && pets[2].TameTime == 0, "剩余时间 " + string.Join(",", times));
                });
                // 显示名和分身设置相同，普通宠物下线仍应保留原有剩余时间。
                Settings.CloneName = "验收分身";
                foreach (var pet in pets) pet.Info.Name = "验收分身[30]";
            }
            else
            {
                var gone = questLeaver!;
                Run("下线的人不算自己人", () =>
                {
                    Check.That(gone.Node == null, "检查前提不符");
                    var pet = MonsterObject.GetMonster(world.MonsterInfoList.First());
                    pet.Master = a;
                    Check.That(!a.IsFriendlyTarget(gone) && !a.IsAttackTarget(gone), "人的判断不对");
                    Check.That(!pet.IsFriendlyTarget(gone) && !pet.IsAttackTarget(gone), "宠物的判断不对");
                    pet.Master = gone;
                    Check.That(!a.IsFriendlyTarget(pet) && !a.IsAttackTarget(pet), "对方宠物的判断不对");
                });
                Run("留在地图上的法术", () =>
                {
                    var trap = new SpellObject { Spell = Spell.ExplosiveTrap, Caster = gone, CurrentMap = a.CurrentMap, CurrentLocation = a.CurrentLocation,
                        ExpireTime = world.Time + 60_000, TickSpeed = 1000 };
                    a.CurrentMap.AddObject(trap);
                    trap.Spawned();
                    typeof(PlayerObject).GetMethod("GetObjectsPassive", hidden)!.Invoke(a, [null]);
                    trap.BroadcastInfo();
                    a.CurrentMap.RemoveObject(trap);
                    trap.Despawn();
                });
                // 存档里读回来的宠物没有剩余时间，在线期间下线的有
                Settings.PetSave = false;
                var other = world.GetCharacterInfo("QaRole002");
                other.Class = MirClass.Wizard;
                other.Pets.Clear();
                foreach (long left in new[] { 0L, 90_000L, -1L })
                {
                    using var file = new MemoryStream();
                    using var writer = new BinaryWriter(file);
                    writer.Write(world.MonsterInfoList.First().Index); writer.Write(10); writer.Write(0u); writer.Write((byte)0); writer.Write((byte)3);
                    file.Position = 0;
                    other.Pets.Add(new PetInfo(new BinaryReader(file), Envir.Version, 0) { TameTime = left });
                }
            }
        }
        File.AppendAllLines(Path.Combine(report, "任务宠物核对.txt"), rows);
    }
}
