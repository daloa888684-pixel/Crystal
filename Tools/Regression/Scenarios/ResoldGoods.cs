using System.Reflection;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1108, "补齐商店回购和二手货的限制核对")]
    public static async Task<string> ResoldGoods(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, evidence);
        await lab.Start(port, token, "smith-rent");
        using var a = await Join(1, port, false, token);
        using var b = await Join(2, port, false, token);
        await a.Select(await OpenGuide(a, token), "@REFINE", token);
        await Task.WhenAll(a.Ping(token), b.Ping(token));
        await lab.RequestConfiguration(port, "goods-live", "QA-GOODS-OK-live", token);
        await Task.WhenAll(a.Ping(token), b.Ping(token));
        a.Dispose(); b.Dispose();
        await lab.Stop();
        Check.That(lab.ExitCode(port) == 0, "停服异常");
        var rows = File.ReadAllLines(Path.Combine(evidence, "二手货核对.txt"));
        int bad = rows.Count(row => !row.StartsWith("通过 "));
        Check.That(bad == 0 && rows.Length >= 7, $"二手货核对 {rows.Length} 项，未通过 {bad} 项，详见本机记录");
        return $"{rows.Length} 项回购和二手货检查";
    }

    internal static void InspectGoods(Envir world, string report)
    {
        const BindingFlags inner = BindingFlags.NonPublic | BindingFlags.Static, hidden = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
        var store = typeof(Envir).Assembly.GetType("Server.MirEnvir.ItemInstanceStore")!;
        void Lock(UserItem item) => store.GetMethod("BindMailReward", inner)!.Invoke(null, [item, EtMailRule.Trade]);
        bool Locked(UserItem item) => (bool)store.GetMethod("Blocks", inner)!.Invoke(null, [item, ServerPackets.InstanceItemRestrictions.Trade])!;

        var rows = new List<string>();
        void Run(string name, Action action) => RecordContinuity(rows, name, action);
        lock (world.Connections)
        {
            var one = world.GetCharacterInfo("QaRole001");
            var a = one.Player;
            int next = world.ItemInfoList.Max(i => i.Index);
            ItemInfo Info(string name, ItemType type, ushort stack = 1)
            {
                var info = new ItemInfo { Index = ++next, Name = name, Type = type, StackSize = stack, Durability = 1000, Price = 50 };
                world.ItemInfoList.Add(info);
                return info;
            }
            UserItem New(ItemInfo info, ushort count = 1)
            {
                var item = world.CreateFreshItem(info);
                item.Count = count;
                return item;
            }
            var ring = Info("QaSoldRing", ItemType.Ring);
            var stone = Info("QaSoldStone", ItemType.Nothing, 20);
            var npc = a.CurrentMap.NPCs.First(n => Functions.InRange(n.CurrentLocation, a.CurrentLocation, Globals.DataRange));
            var script = NPCScript.Get(npc.ScriptID);
            void Bag(params UserItem[] items)
            {
                Array.Clear(one.Inventory);
                items.CopyTo(one.Inventory, 6);
                npc.BuyBack.Clear(); npc.UsedGoods.Clear();
                a.Account.Gold = 100_000;
                a.NPCObjectID = npc.ObjectID; a.NPCScriptID = npc.ScriptID;
            }
            void Page(string key) => a.NPCPage = new NPCPage(key);
            UserItem[] Held(ItemInfo info) => one.Inventory.Where(item => item?.Info == info).ToArray()!;
            void Expire() { foreach (var item in npc.BuyBack.Values.SelectMany(list => list)) item.BuybackExpiryDate = DateTime.MinValue.AddYears(1); npc.ProcessGoods(); }

            Run("拆开卖，再拆开买回", () =>
            {
                var stack = New(stone, 10);
                Lock(stack);
                Bag(stack);
                Page(NPCScript.BuySellKey);
                a.SellItem(stack.UniqueID, 6);
                var sold = npc.BuyBack[a.Name].Single();
                Check.That(stack.Count == 4 && sold.Count == 6 && Locked(sold), "拆开卖的那份限制没了");
                Array.Clear(one.Inventory);
                Page(NPCScript.BuyBackKey);
                script.Buy(a, sold.UniqueID, 2);
                Check.That(sold.Count == 4 && Held(stone).Single() is { Count: 2 } part && Locked(part), "拆开买回的那份限制没了");
                script.Buy(a, sold.UniqueID, 4);
                Check.That(Held(stone).Single() is { Count: 6 } all && Locked(all), "限制一样的叠不到一起");
            });
            Run("背包放不下时买不回", () =>
            {
                var stack = New(stone, 10);
                Lock(stack);
                Bag(stack);
                Page(NPCScript.BuySellKey);
                a.SellItem(stack.UniqueID, 10);
                for (int i = 0; i < one.Inventory.Length; i++) one.Inventory[i] = New(ring);
                uint gold = a.Account.Gold;
                Page(NPCScript.BuyBackKey);
                script.Buy(a, npc.BuyBack[a.Name].Single().UniqueID, 3);
                Check.That(a.Account.Gold == gold && npc.BuyBack[a.Name].Single() is { Count: 10 } left && Locked(left), "没买成还扣了东西");
            });
            Run("绑定、限时、不让交易的不进二手货", () =>
            {
                var locked = New(ring); Lock(locked);
                var bound = New(ring); bound.SoulBoundId = one.Index;
                var timed = New(ring); timed.ExpireInfo = new ExpireInfo { ExpiryDate = world.Now.AddDays(1) };
                var plain = New(ring);
                Bag(locked, bound, timed, plain);
                Page(NPCScript.BuySellKey);
                foreach (var item in new[] { locked, bound, timed, plain }) a.SellItem(item.UniqueID, 1);
                Check.That(npc.BuyBack[a.Name].Count == 4, "卖的人自己应该都能买回");
                Expire();
                Check.That(npc.UsedGoods.SequenceEqual([plain]), "二手货里有不能转手的东西");
            });
            Run("模板上不让交易的不进二手货", () =>
            {
                var item = New(ring);
                Bag(item);
                Page(NPCScript.BuySellKey);
                ring.Bind = BindMode.DontTrade;
                try
                {
                    a.SellItem(item.UniqueID, 1);
                    Expire();
                    Check.That(npc.UsedGoods.Count == 0, "二手货里有不能转手的东西");
                }
                finally { ring.Bind = BindMode.None; }
            });
            Run("到期的不能再买", () =>
            {
                var two = world.GetCharacterInfo("QaRole002");
                var b = two.Player;
                UserItem Timed(int hours) { var item = New(ring); item.ExpireInfo = new ExpireInfo { ExpiryDate = world.Now.AddHours(hours) }; return item; }
                AuctionInfo List(UserItem item, MarketItemType type)
                {
                    var listing = new AuctionInfo(one, item, 1000, type);
                    a.Account.Auctions.AddLast(listing); world.Auctions.AddFirst(listing);
                    return listing;
                }
                var process = typeof(Envir).GetMethod("ProcessAuction", hidden)!;
                var stall = typeof(PlayerObject).GetMethod("BuyPersonalStallItem", hidden)!;
                Bag(); Array.Clear(two.Inventory); two.Mail.Clear();
                b.Account.Gold = 50_000;
                b.NPCObjectID = npc.ObjectID; b.NPCScriptID = npc.ScriptID; b.NPCPage = new NPCPage(NPCScript.MarketKey);
                b.MarketPanelType = MarketPanelType.Consign; b.MatchName = "";
                int Owned() => two.Inventory.Count(item => item?.Info == ring);

                foreach (var type in new[] { MarketItemType.Consign, MarketItemType.PersonalStall })
                    foreach (int hours in new[] { -1, 5 })
                    {
                        var listing = List(Timed(hours), type);
                        uint gold = b.Account.Gold;
                        int owned = Owned();
                        if (type == MarketItemType.Consign) { b.Search = [listing]; b.MarketBuy(listing.AuctionID); }
                        else { typeof(PlayerObject).GetMethod("SetPersonalStallOpen", hidden)!.Invoke(a, [true]); stall.Invoke(b, [listing.AuctionID]); }
                        Check.That(b.Account.Gold == gold - (hours > 0 ? 1000 : 0) && Owned() == owned + (hours > 0 ? 1 : 0), $"{type} {hours} 小时：钱 {gold}→{b.Account.Gold}，东西 {owned}→{Owned()}");
                    }

                // 竞价以后才到期：不成交，出价退回；没到期的照常成交。
                foreach (int hours in new[] { -1, 5 })
                {
                    var listing = List(Timed(hours), MarketItemType.Auction);
                    (listing.CurrentBid, listing.CurrentBuyerInfo, listing.CurrentBuyerIndex) = (3000, two, two.Index);
                    listing.ConsignmentDate = world.Now.AddDays(-Globals.ConsignmentLength - 1);
                    two.Mail.Clear();
                    process.Invoke(world, null); process.Invoke(world, null);
                    var mail = two.Mail.Single();
                    Check.That(hours > 0 ? listing.Sold && mail.Items.Count == 1 && mail.Gold == 0 :
                        listing.Expired && !listing.Sold && mail.Gold == 3000 && mail.Items.Count == 0 && listing.CurrentBuyerInfo == null, $"{hours} 小时的竞拍结算不对");
                }

                var own = Timed(5);
                Bag(own);
                Page(NPCScript.BuySellKey);
                a.SellItem(own.UniqueID, 1);
                own.ExpireInfo.ExpiryDate = world.Now.AddHours(-1);
                uint left = a.Account.Gold;
                Page(NPCScript.BuyBackKey);
                script.Buy(a, own.UniqueID, 1);
                Check.That(a.Account.Gold == left && Held(ring).Length == 0, "到期的还能买回");
                a.Account.Auctions.Clear(); world.Auctions.Clear(); two.Mail.Clear();
            });
            Run("删掉的角色收不了包裹", () =>
            {
                var two = world.GetCharacterInfo("QaRole002");
                var gift = New(ring);
                a.Account.Gold = 50_000;
                foreach (bool gone in new[] { true, false })
                {
                    Bag(gift); two.Mail.Clear();
                    typeof(PlayerObject).GetField("NextMailTime", hidden)!.SetValue(a, 0L);
                    uint gold = a.Account.Gold;
                    two.Deleted = gone;
                    try { a.SendMail(two.Name, "", 100, [gift.UniqueID, 0, 0, 0, 0], false); }
                    finally { two.Deleted = false; }
                    Check.That(gone ? two.Mail.Count == 0 && Held(ring).Length == 1 && a.Account.Gold == gold :
                        two.Mail.Count == 1 && Held(ring).Length == 0 && a.Account.Gold < gold, $"删掉={gone}：信 {two.Mail.Count}，背包 {Held(ring).Length}，钱 {gold}→{a.Account.Gold}");
                }
                two.Mail.Clear();
            });
            Run("普通东西照旧转成二手货", () =>
            {
                Bag(New(stone, 10));
                Page(NPCScript.BuySellKey);
                a.SellItem(one.Inventory[6].UniqueID, 5);
                Expire();
                Page(NPCScript.BuyUsedKey);
                script.Buy(a, npc.UsedGoods.Single().UniqueID, 2);
                Check.That(npc.UsedGoods.Single().Count == 3 && Held(stone).Single().Count == 7, "买二手货数目不对");
            });
        }
        File.WriteAllLines(Path.Combine(report, "二手货核对.txt"), rows);
    }
}
