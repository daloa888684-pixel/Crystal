using System.Reflection;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1104, "补齐道具使用、觉醒、钓鱼和任务物品核对")]
    public static async Task<string> ItemUse(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, evidence);
        await lab.Start(port, token, "smith-use");
        using var a = await Join(1, port, false, token);
        using var b = await Join(2, port, false, token);
        await a.Select(await OpenGuide(a, token), "@REFINE", token);
        await Task.WhenAll(a.Ping(token), b.Ping(token));
        await lab.RequestConfiguration(port, "use-live", "QA-USE-OK-live", token);
        await Task.WhenAll(a.Ping(token), b.Ping(token));
        a.Dispose(); b.Dispose();
        await lab.Stop();
        Check.That(lab.ExitCode(port) == 0, "停服异常");
        var rows = File.ReadAllLines(Path.Combine(evidence, "道具核对.txt"));
        int bad = rows.Count(row => !row.StartsWith("通过 "));
        Check.That(bad == 0 && rows.Length >= 12, $"道具核对 {rows.Length} 项，未通过 {bad} 项，详见本机记录");
        return $"{rows.Length} 项道具、觉醒、钓鱼和任务物品检查";
    }

    internal static void InspectItemUse(Envir world, string report, string step)
    {
        const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
        var rows = new List<string>();
        void Run(string name, Action action) => RecordContinuity(rows, name, action);
        lock (world.Connections)
        {
            var one = world.GetCharacterInfo("QaRole001");
            var two = world.GetCharacterInfo("QaRole002");
            var a = one.Player;
            var b = two.Player;
            int next = world.ItemInfoList.Max(i => i.Index);
            ItemInfo Info(string name, ItemType type, short shape = 0, ushort stack = 1, ItemGrade grade = ItemGrade.None)
            {
                var info = new ItemInfo { Index = ++next, Name = name, Type = type, Shape = shape, StackSize = stack, Grade = grade, Durability = 1000, Price = 50 };
                world.ItemInfoList.Add(info);
                return info;
            }
            UserItem New(ItemInfo info, ushort count = 1)
            {
                var item = world.CreateFreshItem(info);
                item.Count = count;
                item.CurrentDura = item.MaxDura;
                return item;
            }
            var filler = Info("QaFill", ItemType.Ring);
            void Bag(bool full, params UserItem[] items)
            {
                Array.Clear(one.Inventory);
                for (int i = 0; i < one.Inventory.Length; i++)
                    if (i < items.Length) one.Inventory[i] = items[i];
                    else if (full) one.Inventory[i] = New(filler);
            }

            Run("喂坐骑", () =>
            {
                var mount = one.Equipment[(int)EquipmentSlot.Mount] = New(Info("QaMount", ItemType.Mount));
                mount.MaxDura = 5000; mount.CurrentDura = 2000;
                var feed = New(Info("QaFeed", ItemType.Food));
                Bag(false, feed);
                a.UseItem(feed.UniqueID);
                Check.That(mount.MaxDura is >= 4895 and <= 4905 && mount.CurrentDura is >= 2995 and <= 3005 && one.Inventory[0] == null, $"喂完 {mount.CurrentDura}/{mount.MaxDura}");
                one.Equipment[(int)EquipmentSlot.Mount] = null;
            });

            foreach (short shape in new short[] { 21, 25 })
                Run("成叠礼盒 " + shape, () =>
                {
                    var box = New(Info("QaBox" + shape, ItemType.Pets, shape, 10), 3);
                    var drop = new DropInfo { Chance = 1, Item = filler };
                    world.StrongboxDrops.Add(drop); world.BlackstoneDrops.Add(drop);
                    Bag(true, box);
                    a.UseItem(box.UniqueID);
                    Check.That(box.Count == 3, "没有空位也用掉了");
                    one.Inventory[^1] = null;
                    a.UseItem(box.UniqueID);
                    Check.That(box.Count == 2 && one.Inventory[^1] != null, "有空位却没有打开");
                    box.Count = 1;
                    a.UseItem(box.UniqueID);
                    Check.That(one.Inventory[0] != box && one.Inventory[0] != null, "最后一个没有打开");
                    world.StrongboxDrops.Remove(drop); world.BlackstoneDrops.Remove(drop);
                });
            Run("脚本礼包", () =>
            {
                var script = NPCScript.Get(world.DefaultNPC.ScriptID);
                NPCPage Page(int shape, ActionType type)
                {
                    var page = new NPCPage($"[@_USEITEM({shape})]");
                    var segment = new NPCSegment(page, [], [], [], [], []);
                    segment.ActList.Add(new NPCActions(type, "QaFill", "1"));
                    page.SegmentList.Add(segment);
                    script.NPCPages.Add(page);
                    return page;
                }
                var alternative = Page(9003, ActionType.LocalMessage);
                var branch = alternative.SegmentList.Single();
                branch.CheckList.Add(new NPCChecks(CheckType.Level, ">", "65535"));
                branch.ElseActList.Add(new NPCActions(ActionType.GiveItem, "QaFill", "1"));
                var pages = new[] { Page(9001, ActionType.GiveItem), Page(9002, ActionType.LocalMessage), alternative };
                try
                {
                    var gift = New(Info("QaGift", ItemType.Script, 9001, 10), 3);
                    var plain = New(Info("QaPlain", ItemType.Script, 9002, 10), 3);
                    Bag(true, gift, plain);
                    a.UseItem(gift.UniqueID);
                    Check.That(gift.Count == 3, "没有空位也用掉了礼包");
                    a.UseItem(plain.UniqueID);
                    Check.That(plain.Count == 2, "不给东西的道具被拦住了");

                    var other = New(Info("QaOtherGift", ItemType.Script, 9003, 10), 3);
                    bool Reward(DelayedAction action) => action.Type == DelayedType.NPC &&
                        string.Equals(action.Params[2] as string, alternative.Key, StringComparison.OrdinalIgnoreCase);
                    void Open()
                    {
                        a.UseItem(other.UniqueID);
                        var action = a.ActionList.Single(Reward);
                        a.ActionList.Remove(action);
                        a.Process(action);
                    }
                    Bag(true, other);
                    a.UseItem(other.UniqueID);
                    Check.That(other.Count == 3 && !a.ActionList.Any(Reward), "另一分支会发物品，背包满时礼包应保留");
                    Array.Clear(one.Inventory, one.Inventory.Length - 1, 1);
                    Open();
                    Check.That(other.Count == 2 && one.Inventory[^1]?.Info == filler, "有空位时没有收到礼包物品");
                    other.Count = 1;
                    Open();
                    Check.That(one.Inventory[0]?.Info == filler, "最后一个礼包没有腾出本格发放物品");
                }
                finally { foreach (var page in pages) script.NPCPages.Remove(page); }
            });
            Run("元宝券", () =>
            {
                var scroll = New(Info("QaCredit", ItemType.Scroll, 7, 10), 3);
                Bag(false, scroll);
                a.Account.Credit = uint.MaxValue - 20;
                a.UseItem(scroll.UniqueID);
                Check.That(scroll.Count == 3 && a.Account.Credit == uint.MaxValue - 20, "加不下也用掉了");
                a.Account.Credit = 10;
                a.UseItem(scroll.UniqueID);
                Check.That(scroll.Count == 2 && a.Account.Credit == 60, "加得下却没有到账");
            });
            Run("怪物蛋", () =>
            {
                var info = Info("QaEgg", ItemType.MonsterSpawn);
                info.Stats[Stat.HP] = 65000;
                var egg = New(info);
                Bag(false, egg);
                a.UseItem(egg.UniqueID);
                Check.That(one.Inventory[0] == egg, "没有这个怪也用掉了");
            });

            var blade = Info("QaAwake", ItemType.Weapon, 0, 1, ItemGrade.Common);
            blade.CanAwakening = true;
            var part = Info("QaPart", ItemType.Awakening, 0, 50, ItemGrade.Common);
            var guard = Info("QaGuard", ItemType.Awakening, (short)((int)AwakeType.AC - 1), 50, ItemGrade.Common);
            var any = Info("QaAny", ItemType.Awakening, 100, 50, ItemGrade.Common);
            var npc = a.CurrentMap.NPCs.First(n => Functions.InRange(n.CurrentLocation, a.CurrentLocation, Globals.DataRange));
            void At(string key)
            {
                a.NPCObjectID = npc.ObjectID;
                typeof(PlayerObject).GetProperty("NPCPage", hidden)?.SetValue(a, new NPCPage(key));
                typeof(PlayerObject).GetField("NPCPage", hidden)?.SetValue(a, new NPCPage(key));
            }
            Awake.AwakeMaterials.Clear();
            for (int i = 0; i < 7; i++) Awake.AwakeMaterials.Add([[5, 5, 5, 5, 5], [3, 3, 3, 3, 3]]);
            int needPart = Awake.AwakeMaterials[(int)AwakeType.DC - 1][0][(int)ItemGrade.Common - 1], needAny = Awake.AwakeMaterials[(int)AwakeType.DC - 1][1][(int)ItemGrade.Common - 1];
            Run("觉醒材料分叠", () =>
            {
                Check.That(needPart > 1, "检查前提不符");
                var weapon = New(blade);
                Bag(false, weapon, New(part, (ushort)(needPart - 1)), New(part, 10), New(any, 1), New(any, 20));
                Check.That(a.HasAwakeningNeedMaterials(weapon, AwakeType.DC), "材料够也不能用");
                int left = one.Inventory.Where(i => i?.Info == part).Sum(i => i.Count), rest = one.Inventory.Where(i => i?.Info == any).Sum(i => i.Count);
                Check.That(left == 9 && rest == 21 - needAny, $"扣完剩 {left} 和 {rest}");
                Bag(false, weapon, New(part, (ushort)(needPart - 1)), New(any, 20));
                Check.That(!a.HasAwakeningNeedMaterials(weapon, AwakeType.DC) && one.Inventory[1].Count == needPart - 1, "材料不够也收了");
            });
            Run("觉醒种类", () =>
            {
                var weapon = New(blade);
                a.Account.Gold = 100_000;
                Bag(false, weapon, New(guard, 50), New(any, 50));
                At(NPCScript.AwakeningKey);
                a.Awakening(weapon.UniqueID, AwakeType.AC);
                Check.That(a.Account.Gold == 100_000 && one.Inventory[1]?.Count == 50 && one.Inventory[2]?.Count == 50 && weapon.Awake.Type == AwakeType.None, "种类不合适也收了");
                a.Awakening(weapon.UniqueID, AwakeType.DC);
                Check.That(weapon.Awake.Type == AwakeType.None && a.Account.Gold == 100_000, "材料不够却改了物品");
                one.Inventory[1] = New(part, 50);
                a.Awakening(weapon.UniqueID, AwakeType.DC);
                Check.That(a.Account.Gold < 100_000 && one.Inventory[1].Count == 50 - needPart, "种类合适却没有开始");
            });
            Run("降觉醒", () =>
            {
                var weapon = New(blade);
                a.Account.Gold = 100_000;
                Bag(false, weapon);
                At(NPCScript.DowngradeKey);
                a.DowngradeAwakening(weapon.UniqueID);
                Check.That(a.Account.Gold == 100_000, "没有等级也收了钱");
            });
            Run("抛竿", () =>
            {
                var pole = Info("QaRod", ItemType.Weapon, (short)Globals.FishingRodShapes[0]);
                pole.Slots = 5;
                Check.That(pole.IsFishingRod, "检查前提不符");
                var rod = New(pole);
                rod.SetSlotSize();
                rod.MaxDura = rod.CurrentDura = 1000;
                var hook = rod.Slots[(int)FishingSlot.Hook] = New(Info("QaHook", ItemType.Hook));
                var bait = Info("QaBait", ItemType.Bait, 0, 10);
                var worn = one.Equipment[(int)EquipmentSlot.Weapon];
                one.Equipment[(int)EquipmentSlot.Weapon] = rod;
                var spot = Functions.PointMove(a.CurrentLocation, a.Direction, 3);
                a.CurrentMap.Cells[spot.X, spot.Y].FishingAttribute = 0;
                (int, int) Wear() => (rod.CurrentDura, hook.CurrentDura);
                var before = Wear();
                a.FishingCast(true);
                Check.That(Wear() == before && !a.Fishing, "没有鱼饵也磨损");
                rod.Slots[(int)FishingSlot.Bait] = New(bait, 5);
                a.FishingCast(true);
                var after = Wear();
                Check.That(a.Fishing && after != before && rod.Slots[(int)FishingSlot.Bait].Count == 4, "有鱼饵却没有抛出去");
                a.FishingCast(true);
                Check.That(Wear() == after && rod.Slots[(int)FishingSlot.Bait].Count == 4, "已经在钓还磨损");
                a.FishingCast(false);
                one.Equipment[(int)EquipmentSlot.Weapon] = worn;
            });

            var bone = Info("QaBone", ItemType.Quest, 0, 100);
            QuestProgressInfo Take(PlayerObject player, int index, int need)
            {
                var quest = world.QuestInfoList.FirstOrDefault(q => q.Index == index);
                if (quest == null)
                {
                    quest = new QuestInfo { Index = index, Name = "核对" + index, NpcIndex = npc.ObjectID, GoldReward = 100 };
                    quest.ItemTasks.Add(new QuestItemTask { Item = bone, Count = (ushort)need, Message = "" });
                    world.QuestInfoList.Add(quest);
                }
                var progress = new QuestProgressInfo(index) { Owner = player };
                player.CurrentQuests.Add(progress);
                return progress;
            }
            Run("组队任务物品", () =>
            {
                Bag(false);
                var first = Take(a, 9101, 5);
                var second = Take(b, 9101, 5);
                b.CurrentLocation = a.CurrentLocation;
                a.GroupMembers = b.GroupMembers = [a, b];
                for (int i = 0; i < 3; i++) Check.That(a.CheckGroupQuestItem(New(bone)), "没有收下");
                int Count(CharacterInfo role) => role.QuestInventory.Where(i => i != null).Sum(i => i.Count);
                Check.That(Count(one) == 3 && Count(two) == 3 && !first.Completed && !second.Completed, $"打到 3 个，两人各有 {Count(one)}、{Count(two)}");
                Check.That(!one.QuestInventory.Where(i => i != null).Select(i => i.UniqueID).Intersect(two.QuestInventory.Where(i => i != null).Select(i => i.UniqueID)).Any(), "两人拿的是同一件");
                a.GroupMembers = b.GroupMembers = null;
                a.CurrentQuests.Clear(); b.CurrentQuests.Clear(); Array.Clear(one.QuestInventory); Array.Clear(two.QuestInventory);
            });
            Run("两个任务同一样东西", () =>
            {
                a.Account.Gold = 0;
                Take(a, 9101, 5);
                var second = Take(a, 9102, 5);
                for (int i = 0; i < 5; i++) Check.That(a.CheckNeedQuestItem(New(bone)), "没有收下");
                Check.That(a.CurrentQuests.All(q => q.Completed) && !a.CheckNeedQuestItem(New(bone)), "两个任务没有同时记满或多收了一件");
                npc.VisibleLog[one.Index] = true;
                a.FinishQuest(9101, -1);
                a.FinishQuest(9102, -1);
                Check.That(a.CurrentQuests.Single() == second && a.Account.Gold == 100 && !second.Completed && second.ItemTaskCount[0].Count == 0, $"交了一份以后还剩 {a.CurrentQuests.Count} 个任务，金币 {a.Account.Gold}");
                for (int i = 0; i < 5; i++) Check.That(a.CheckNeedQuestItem(New(bone)), "补打的没有收下");
                a.FinishQuest(9102, -1);
                Check.That(a.CurrentQuests.Count == 0 && a.Account.Gold == 200 && one.QuestInventory.All(i => i == null), "补齐以后不能交");
            });
            world.QuestInfoList.RemoveAll(q => q.Index is 9101 or 9102);
            Bag(false);
        }
        File.AppendAllLines(Path.Combine(report, "道具核对.txt"), rows);
    }
}
