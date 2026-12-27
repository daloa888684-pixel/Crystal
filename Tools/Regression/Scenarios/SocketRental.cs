using System.Drawing;
using System.Reflection;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1105, "补齐租借、镶嵌件和死亡掉落的限制核对")]
    public static async Task<string> SocketRental(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, evidence);
        await lab.Start(port, token, "smith-rent");
        using var a = await Join(1, port, false, token);
        using var b = await Join(2, port, false, token);
        await a.Select(await OpenGuide(a, token), "@REFINE", token);
        await Task.WhenAll(a.Ping(token), b.Ping(token));
        await lab.RequestConfiguration(port, "rent-live", "QA-RENT-OK-live", token);
        await Task.WhenAll(a.Ping(token), b.Ping(token));
        int told = 0;
        while (a.HasBuffered<S.Chat>(chat => chat.Message.Contains("不能放进行会仓库"))) { await a.Expect<S.Chat>(token, chat => chat.Message.Contains("不能放进行会仓库")); told++; }
        a.Dispose(); b.Dispose();
        await lab.Stop();
        Check.That(lab.ExitCode(port) == 0, "停服异常");
        var rows = File.ReadAllLines(Path.Combine(evidence, "租借镶嵌核对.txt"));
        int bad = rows.Count(row => !row.StartsWith("通过 "));
        Check.That(bad == 0 && rows.Length >= 12, $"租借镶嵌核对 {rows.Length} 项，未通过 {bad} 项，详见本机记录");
        Check.That(told == 5, $"放不进行会仓库 5 次，提示了 {told} 次");
        return $"{rows.Length} 项租借、镶嵌件和掉落检查";
    }

    internal static void InspectSockets(Envir world, string report, string step)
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
            ItemInfo Info(string name, ItemType type, short shape = 0, ushort stack = 1, BindMode bind = BindMode.None)
            {
                var info = new ItemInfo { Index = ++next, Name = name, Type = type, Shape = shape, StackSize = stack, Durability = 1000, Price = 50, Bind = bind };
                world.ItemInfoList.Add(info);
                return info;
            }
            UserItem New(ItemInfo info, ushort count = 1)
            {
                var item = world.CreateFreshItem(info);
                item.Count = count;
                return item;
            }
            var ring = Info("QaBand", ItemType.Ring);
            var free = Info("QaGem", ItemType.Socket);
            var held = Info("QaHeldGem", ItemType.Socket, 0, 1, BindMode.DontTrade | BindMode.DontSell | BindMode.DontDrop | BindMode.DontStore | BindMode.NoMail);
            UserItem Set(ItemInfo gem) { var item = New(ring); item.Slots = [New(gem)]; return item; }
            void Bag(params UserItem[] items) { Array.Clear(one.Inventory); Array.Clear(two.Inventory); items.CopyTo(one.Inventory, 0); }
            void Pair(bool on) { a.TradePartner = on ? b : null; b.TradePartner = on ? a : null; }

            Run("交易", () =>
            {
                Bag(Set(held), Set(free));
                Pair(true);
                a.DepositTradeItem(0, 0); a.DepositTradeItem(1, 1);
                Check.That(one.Trade[0] == null && one.Inventory[0] != null && one.Trade[1] != null, "镶嵌件的限制没有算上");
                Array.Clear(one.Trade);
                Pair(false);
            });
            Run("寄信", () =>
            {
                Bag(Set(held), Set(free));
                a.Account.Gold = 100_000;
                two.Mail.Clear();
                void Send(int slot) { a.NextMailTime = 0; a.SendMail(two.Name, "核对", 0, [one.Inventory[slot]?.UniqueID ?? 0, 0, 0, 0, 0], false); }
                Send(0);
                Check.That(one.Inventory[0] != null && two.Mail.Count == 0, "镶嵌件的限制没有算上");
                Send(1);
                Check.That(one.Inventory[1] == null && two.Mail.Count == 1, "没有限制的寄不出去");
                two.Mail.Clear();
            });
            Run("寄售", () =>
            {
                var can = typeof(PlayerObject).GetMethod("CanListMarketItem", BindingFlags.NonPublic | BindingFlags.Static)!;
                Check.That(!(bool)can.Invoke(null, [Set(held)])! && (bool)can.Invoke(null, [Set(free)])!, "镶嵌件的限制没有算上");
            });
            Run("丢地上", () =>
            {
                Bag(Set(held), Set(free));
                a.DropItem(one.Inventory[0].UniqueID, 1, false);
                a.DropItem(one.Inventory[1].UniqueID, 1, false);
                Check.That(one.Inventory[0] != null && one.Inventory[1] == null, "镶嵌件的限制没有算上");
            });

            Run("租来的装备", () =>
            {
                var item = Set(free);
                Bag(item);
                item.RentalInformation = new RentalInformation { OwnerName = two.Name, ExpiryDate = world.Now.AddDays(1), BindingFlags = BindMode.DontUpgrade | BindMode.DontTrade };
                ulong gem = item.Slots[0].UniqueID;
                a.RemoveSlotItem(MirGridType.Socket, gem, 5, MirGridType.Inventory, item.UniqueID);
                Check.That(item.Slots[0] != null && one.Inventory[5] == null, "租来的装备被拆了");
                item.RentalInformation = null;
                a.RemoveSlotItem(MirGridType.Socket, gem, 5, MirGridType.Inventory, item.UniqueID);
                Check.That(item.Slots[0] == null && one.Inventory[5]?.UniqueID == gem, "自己的装备拆不下来");
            });
            Run("往租来的装备里装东西", () =>
            {
                Array.Clear(one.Equipment);
                var lent = new RentalInformation { OwnerName = two.Name, ExpiryDate = world.Now.AddDays(1), BindingFlags = BindMode.DontUpgrade | BindMode.DontTrade };
                var item = New(ring); item.Slots = [null];
                var mount = New(Info("QaMount", ItemType.Mount)); mount.Slots = new UserItem[5];
                var rod = New(Info("QaRod", ItemType.Weapon, 49)); rod.Slots = new UserItem[5];
                var gem = New(free); var saddle = New(Info("QaSaddle", ItemType.Saddle)); var hook = New(Info("QaHook", ItemType.Hook));
                Check.That(rod.Info.IsFishingRod, "测试用的鱼竿不对");
                Bag(item, gem, saddle, hook);
                one.Equipment[(int)EquipmentSlot.Mount] = mount; one.Equipment[(int)EquipmentSlot.Weapon] = rod;
                item.RentalInformation = mount.RentalInformation = rod.RentalInformation = lent;
                void Put()
                {
                    a.EquipSlotItem(MirGridType.Inventory, gem.UniqueID, 0, MirGridType.Socket, item.UniqueID);
                    a.EquipSlotItem(MirGridType.Inventory, saddle.UniqueID, (int)MountSlot.Saddle, MirGridType.Mount, mount.UniqueID);
                    a.EquipSlotItem(MirGridType.Inventory, hook.UniqueID, (int)FishingSlot.Hook, MirGridType.Fishing, rod.UniqueID);
                }
                Put();
                Check.That(item.Slots[0] == null && one.Inventory[1] == gem && mount.Slots.All(slot => slot == null) && one.Inventory[2] == saddle, "装进去就拿不回来了");
                Check.That(rod.Slots[(int)FishingSlot.Hook] == hook && one.Inventory[3] == null, "租来的鱼竿装不了鱼钩");
                item.RentalInformation = mount.RentalInformation = rod.RentalInformation = null;
                Put();
                Check.That(item.Slots[0] == gem && mount.Slots[(int)MountSlot.Saddle] == saddle, "自己的装备装不上");
                Array.Clear(one.Equipment);
            });
            Run("锁定以后不能换", () =>
            {
                var item = New(ring);
                Bag(item, New(ring));
                b.Account.Gold = 10_000;
                a.ItemRentalPartner = b; b.ItemRentalPartner = a;
                b.SetItemRentalFee(500);
                b.ItemRentalLockFee();
                Check.That(!b.ItemRentalFeeLocked, "没有物品也锁了租金");
                a.DepositRentalItem(0, 0);
                a.SetItemRentalPeriodLength(3);
                b.ItemRentalLockFee();
                Check.That(b.ItemRentalFeeLocked && a.ItemRentalDepositedItem == item, "有物品却没有锁上");
                a.RetrieveRentalItem(0, 4);
                a.SetItemRentalPeriodLength(1);
                Check.That(a.ItemRentalDepositedItem == item && a.ItemRentalPeriodLength == 3, "锁定以后还能换");
                a.CancelItemRental();
                Check.That(one.Inventory.Contains(item) && b.Account.Gold == 10_000, "取消以后没有退回");
            });

            Run("成叠物品掉落", () =>
            {
                var info = Info("QaTimed", ItemType.Potion, 0, 100);
                var stack = New(info, 50);
                stack.ExpireInfo = new ExpireInfo { ExpiryDate = world.Now.AddDays(2) };
                stack.SoulBoundId = one.Index;
                Bag(stack);
                Array.Clear(one.Equipment);
                var drop = typeof(HumanObject).GetMethod("DeathDrop", hidden)!;
                for (int i = 0; i < 200 && stack.Count == 50 && one.Inventory[0] == stack; i++) drop.Invoke(a, [null]);
                var fell = Fallen(info);
                Check.That(fell.Length > 0 && fell.All(item => item.ExpireInfo?.ExpiryDate == stack.ExpireInfo.ExpiryDate && item.SoulBoundId == one.Index) &&
                    fell.Sum(item => item.Count) + (one.Inventory[0]?.Count ?? 0) == 50 && fell.All(item => item != stack || one.Inventory[0] == null), "分出去的那份丢了限时或绑定");
            });
            Run("租来的成叠物品", () =>
            {
                var info = Info("QaLent", ItemType.Potion, 0, 100);
                var stack = New(info, 50);
                stack.RentalInformation = new RentalInformation { OwnerName = "没有这个人", ExpiryDate = world.Now.AddDays(1), BindingFlags = BindMode.DontDrop };
                Bag(stack);
                var drop = typeof(HumanObject).GetMethod("DeathDrop", hidden)!;
                for (int i = 0; i < 100; i++) drop.Invoke(a, [null]);
                Check.That(one.Inventory[0] == stack && stack.Count == 50 && Fallen(info).Length == 0, "租来的掉了一部分");
            });

            Run("租来的符用完了", () =>
            {
                var info = Info("QaLentAmulet", ItemType.Amulet, 0, 100);
                UserItem used = New(info), kept = New(ring);
                Bag(null, kept);
                Array.Clear(one.Equipment);
                one.Equipment[(int)EquipmentSlot.Amulet] = used;
                two.Mail.Clear(); two.RentedItems.Clear();
                foreach (var item in new[] { used, kept })
                {
                    item.RentalInformation = new RentalInformation { OwnerName = two.Name, ExpiryDate = world.Now.AddDays(1), BindingFlags = BindMode.DontDrop | BindMode.DontTrade };
                    two.RentedItems.Add(new ItemRentalInformation { ItemId = item.UniqueID, ItemName = item.Info.Name, RentingPlayerName = one.Name, ItemReturnDate = item.RentalInformation.ExpiryDate });
                }
                one.HasRentedItem = true;
                typeof(HumanObject).GetMethod("ConsumeItem", hidden)!.Invoke(a, [used, (byte)1]);
                Check.That(one.Equipment[(int)EquipmentSlot.Amulet] == null, "租来的符没有用掉，测不到");
                var due = typeof(Envir).GetMethod("ProcessRentedItems", hidden)!;
                due.Invoke(world, null);
                Check.That(two.RentedItems.Count == 2 && one.HasRentedItem, "还没到期就结束了");
                two.RentedItems[0].ItemReturnDate = world.Now.AddMinutes(-1);
                due.Invoke(world, null);
                Check.That(two.RentedItems.Count == 1 && two.RentedItems[0].ItemId == kept.UniqueID && one.HasRentedItem && two.Mail.Count == 0,
                    "东西用完以后，物主的名额没有还回来");
                kept.RentalInformation.ExpiryDate = two.RentedItems[0].ItemReturnDate = world.Now.AddMinutes(-1);
                due.Invoke(world, null);
                Check.That(two.RentedItems.Count == 0 && !one.HasRentedItem && one.Inventory[1] == null && two.Mail.Single().Items.Single() == kept, "还在的那件没有照常归还");
                two.RentedItems.Add(new ItemRentalInformation { ItemId = used.UniqueID, ItemName = info.Name, RentingPlayerName = one.Name, ItemReturnDate = world.Now.AddMinutes(-1) });
                one.HasRentedItem = true;
                due.Invoke(world, null);
                Check.That(two.RentedItems.Count == 0 && !one.HasRentedItem, "东西用完以后，租客还算租着东西");
                two.Mail.Clear();
            });

            Run("行会仓库", () =>
            {
                Bag(Set(held), Set(free), New(ring));
                var record = new GuildInfo(a, "镶嵌行会") { GuildIndex = ++world.NextGuildID };
                world.GuildList.Add(record);
                var guild = new GuildObject(record);
                a.MyGuild = guild; a.MyGuildRank = guild.Ranks[0]; one.GuildIndex = guild.Guildindex;
                a.NPCObjectID = a.CurrentMap.NPCs.First(n => Functions.InRange(n.CurrentLocation, a.CurrentLocation, Globals.DataRange)).ObjectID;
                a.GuildStorageItemChange(0, 0, 0); a.GuildStorageItemChange(0, 1, 1); a.GuildStorageItemChange(0, 2, 2);
                Check.That(guild.StoredItems[0] == null && guild.StoredItems[1] != null && guild.StoredItems[2] != null, "镶嵌件的限制没有算上");
                ring.Bind = BindMode.DontStore;
                try
                {
                    a.GuildStorageItemChange(1, 2, 2);
                    Check.That(guild.StoredItems[2] == null && one.Inventory[2] != null, "存进去以后改了限制就取不出");
                    a.GuildStorageItemChange(0, 2, 2);
                    Check.That(guild.StoredItems[2] == null && one.Inventory[2] != null, "有限制的又存进去了");
                }
                finally { ring.Bind = BindMode.None; }
                a.MyGuild = null; a.MyGuildRank = null; one.GuildIndex = -1;
                world.Guilds.Remove(guild); world.GuildList.Remove(record);
            });
            Run("行会仓库不收不让交易的", () =>
            {
                var store = typeof(Envir).Assembly.GetType("Server.MirEnvir.ItemInstanceStore")!;
                const BindingFlags inner = BindingFlags.NonPublic | BindingFlags.Static;
                void Lock(UserItem item) => store.GetMethod("BindMailReward", inner)!.Invoke(null, [item, EtMailRule.Trade]);
                bool Locked(UserItem item) => (bool)store.GetMethod("Blocks", inner)!.Invoke(null, [item, ServerPackets.InstanceItemRestrictions.Trade])!;
                var record = new GuildInfo(a, "交易行会") { GuildIndex = ++world.NextGuildID };
                world.GuildList.Add(record);
                var guild = new GuildObject(record);
                a.MyGuild = guild; a.MyGuildRank = guild.Ranks[0]; one.GuildIndex = guild.Guildindex;
                a.NPCObjectID = a.CurrentMap.NPCs.First(n => Functions.InRange(n.CurrentLocation, a.CurrentLocation, Globals.DataRange)).ObjectID;
                try
                {
                    UserItem single = New(ring), kind = New(Info("QaKeepRing", ItemType.Ring, bind: BindMode.DontTrade)), lent = New(ring),
                        plain = New(ring), other = New(Info("QaNoSellRing", ItemType.Ring, bind: BindMode.DontSell | BindMode.DontDrop | BindMode.NoMail)), old = New(ring);
                    Lock(single);
                    lent.RentalInformation = new RentalInformation { OwnerName = two.Name, ExpiryDate = world.Now.AddDays(1), BindingFlags = BindMode.DontTrade };
                    UserItem[] blocked = [single, kind, lent, Set(Info("QaKeepGem", ItemType.Socket, bind: BindMode.DontTrade))];
                    Bag([.. blocked, plain, other, old]);
                    for (int i = 0; i < 7; i++) a.GuildStorageItemChange(0, i, i);
                    string got = string.Join(",", blocked.Select((item, i) => guild.StoredItems[i] == null && one.Inventory[i] == item ? "" : new[] { "单件", "整种", "租来的", "镶嵌的" }[i]).Where(x => x != ""));
                    Check.That(got == "", got + " 不让交易的还是放进去了");
                    Check.That(guild.StoredItems[4]?.Item == plain && guild.StoredItems[5]?.Item == other && guild.StoredItems[6]?.Item == old, "让交易的也放不进去了");

                    Lock(old); // 当成以前就在里面的
                    a.GuildStorageItemChange(2, 6, 9);
                    Check.That(guild.StoredItems[9]?.Item == old && guild.StoredItems[6] == null, "在里面的挪不动");
                    a.GuildStorageItemChange(1, 9, 8);
                    Check.That(one.Inventory[8] == old && guild.StoredItems[9] == null && Locked(old), "以前放进去的取不出，或者限制没了");
                    a.GuildStorageItemChange(0, 8, 9);
                    Check.That(one.Inventory[8] == old && guild.StoredItems[9] == null, "取出来又放回去了");
                }
                finally
                {
                    Bag();
                    a.MyGuild = null; a.MyGuildRank = null; one.GuildIndex = -1;
                    world.Guilds.Remove(guild); world.GuildList.Remove(record);
                }
            });
            Run("背包到头", () =>
            {
                Array.Resize(ref one.Inventory, 86);
                a.Account.Gold = 50_000_000;
                a.Chat("@ADDINVENTORY");
                Check.That(a.Account.Gold == 50_000_000 && one.Inventory.Length == 86, "开不了还收了钱");
            });
            Run("脚本掉落", () =>
            {
                string path = Path.Combine(Settings.EnvirPath, "QaDrop.txt");
                File.WriteAllText(path, "1/1 QaBand\n");
                Bag();
                for (int i = 0; i < one.Inventory.Length; i++) one.Inventory[i] = New(ring);
                one.Mail.Clear();
                var segment = new NPCSegment(new NPCPage("[@QA]"), [], [], [], [], []);
                segment.ActList.Add(new NPCActions(ActionType.Drop, path));
                segment.Check(a);
                Check.That(one.Mail.Sum(mail => mail.Items.Count) == 1, "背包满时东西没了");
                one.Mail.Clear();
                Bag();
            });
            Run("转卖保留 0 件", () =>
            {
                var npc = a.CurrentMap.NPCs.First();
                (bool on, uint kept) = (Settings.GoodsOn, Settings.GoodsMaxStored);
                Settings.GoodsOn = true; Settings.GoodsMaxStored = 0;
                try
                {
                    npc.UsedGoods.Clear();
                    npc.BuyBack["核对"] = [New(free), New(free)];
                    npc.ProcessGoods(true);
                    Check.That(npc.UsedGoods.Count == 1, $"留下 {npc.UsedGoods.Count} 件");
                    var other = New(ring);
                    var last = New(free);
                    npc.UsedGoods.Insert(0, other);
                    npc.BuyBack["核对"] = [last];
                    npc.ProcessGoods(true);
                    Check.That(npc.UsedGoods.Count == 2 && npc.UsedGoods.Contains(other) && npc.UsedGoods.Contains(last), "挤掉了别的东西");
                }
                finally { (Settings.GoodsOn, Settings.GoodsMaxStored) = (on, kept); npc.UsedGoods.Clear(); npc.BuyBack.Remove("核对"); }
            });
            Bag();

            UserItem[] Fallen(ItemInfo info) => Enumerable.Range(0, a.CurrentMap.Width).SelectMany(x => Enumerable.Range(0, a.CurrentMap.Height).Select(y => new Point(x, y)))
                .Where(a.CurrentMap.ValidPoint).SelectMany(at => a.CurrentMap.GetCell(at).Objects ?? []).OfType<ItemObject>().Where(o => o.Item?.Info == info).Select(o => o.Item).ToArray();
        }
        File.AppendAllLines(Path.Combine(report, "租借镶嵌核对.txt"), rows);
    }
}
