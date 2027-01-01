using System.Net;
using Regression;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression
{
    /// <summary>自动测试里的机器人只认隔离服的端口和地址，这里给它搬入测试用的那一个。</summary>
    internal static class Lab
    {
        public const int FirstPort = 17761, LastPort = 17769;
        public static IPAddress Address(int port) => IPAddress.Parse("127.0.0.47");
    }

    internal static partial class LabPorts
    {
        // 仅在单次试走进程里把逻辑节点指向本次子进程实际监听的端口。
        internal static async Task Connect(Bot bot, int listener, CancellationToken token)
        {
            int previous = ports[0];
            try
            {
                ports[0] = listener;
                await bot.Open(Lab.FirstPort, token);
            }
            finally { ports[0] = previous; }
        }
    }
}

namespace GomImportCheck.Import
{
    internal static class TrialRobot
    {
        internal static async Task Play(int port, Func<string, CancellationToken, Task<QuickHost.Reply>> ask,
            Action<string> report, CancellationToken token, QuickHost.WalkCheck? verify)
        {
            Packet.IsServer = false;
            using var bot = new Bot();
            string action = "建号进图";
            try
            {
                await LabPorts.Connect(bot, port, token);
                string suffix = Guid.NewGuid().ToString("N")[..8];
                await bot.Enter("Run" + suffix, Guid.NewGuid().ToString("N")[..12], "R" + suffix, true, token);
                report($"进入“{bot.MapTitle}” {bot.Location.X},{bot.Location.Y}。");
                action = "走动";
                var from = bot.Location;
                for (int d = 0; d < 8 && bot.Location == from; d++)
                {
                    await Task.Delay(600, token);
                    await bot.Walk((MirDirection)d, token);
                    await bot.Ping(token);
                }
                if (bot.Location == from) throw new UserException("出生位置周围走不动，请核对可站的格子。");
                report($"已走到 {bot.Location.X},{bot.Location.Y}。");

                action = "点商店 NPC";
                var shop = await ask("店", token);
                await bot.Until(() => bot.Npcs.ContainsKey(shop.Target), token);
                await Task.Delay(600, token);
                await bot.Call(shop.Target, token);
                await bot.Expect<S.NPCResponse>(token, r => r.Page.Count > 0);
                report($"已点开“{bot.Npcs[shop.Target].Name}”的对话。");
                action = "核对商店买卖";
                await bot.Select(shop.Target, "@BUY", token);
                var list = await bot.Expect<S.NPCGoods>(token, g => g.Type == PanelType.Buy);
                await bot.Until(() => list.List.All(i => bot.Items.ContainsKey(i.ItemIndex)), token);
                var sale = list.List.Where(i => shop.Goods!.Contains(i.ItemIndex)).ToList();
                foreach (var item in sale) item.Info = bot.Items[item.ItemIndex];
                var wanted = sale.Where(i => i.Price() * list.Rate >= 1 && i.Price() * list.Rate <= bot.Gold)
                    .OrderBy(i => i.Info.StackSize > 1).ThenBy(i => i.Price()).FirstOrDefault()
                    ?? throw new UserException("请补一件买得起、能原店卖回、有正常价格的商品。");
                async Task<long> Balance(int index)
                {
                    var stock = await ask(index.ToString(), token);
                    if (stock.Gold != bot.Gold) throw new UserException("买卖后金币与服务器账面不一致。");
                    return stock.Count;
                }
                report($"“{wanted.Info.Name}”" + await Trade(bot, shop.Target, list, wanted, Balance, token));

                action = "击杀一只怪物";
                var prey = await ask("怪", token);
                await bot.Until(() => bot.Monsters.ContainsKey(prey.Target), token);
                await Fight(bot, bot.Monsters[prey.Target].Name, report, token, prey.Target);
                if (verify != null)
                {
                    action = "核对样例称号、换物和任务";
                    await verify(bot, ask, report, token);
                }
            }
            catch (Exception e) when (e is not UserException)
            {
                throw new UserException($"{action}没走通。{(e is OperationCanceledException or TimeoutException ? "等待游戏回应超时。" : e.Message)}");
            }
        }

        internal static async Task<string> Trade(Bot bot, uint npc, S.NPCGoods list, UserItem product,
            Func<int, Task<long>> quantity, CancellationToken token)
        {
            product.Info = bot.Items[product.ItemIndex];
            uint cost = (uint)(product.Price() * list.Rate);
            uint start = bot.Gold;
            long count = await quantity(product.ItemIndex);
            await bot.Send(new C.BuyItem { ItemIndex = product.UniqueID, Count = 1, Type = PanelType.Buy }, token);
            var held = (await bot.Expect<S.GainedItem>(token, i => i.Item.ItemIndex == product.ItemIndex)).Item;
            held.Info = product.Info;
            await bot.Ping(token);
            if (cost == 0 || start - bot.Gold != cost || await quantity(product.ItemIndex) != count + 1)
                throw new InvalidOperationException("买入金额或背包增加量不符");

            await bot.Call(npc, token);
            await bot.Expect<S.NPCResponse>(token, r => r.Page.Count > 0);
            await bot.Select(npc, "@SELL", token);
            var quote = await bot.Expect<S.NPCSell>(token);
            uint refund = held.ShopSellPrice(quote.PricePercent);
            await bot.Send(new C.SellItem { UniqueID = held.UniqueID, Count = 1 }, token);
            await bot.Expect<S.SellItem>(token, s => s.Success && s.UniqueID == held.UniqueID && s.Count == 1);
            var paid = await bot.Expect<S.GainedGold>(token);
            if (paid.Gold != refund || bot.Gold != start - cost + refund || await quantity(product.ItemIndex) != count)
                throw new InvalidOperationException("卖回金额、差价或背包减少量不符");
            return $"买入 {cost}，卖回 {refund}，差价 {(long)cost - refund}，背包 {count}→{count + 1}→{count}";
        }

        internal static async Task Fight(Bot bot, string prey, Action<string> report, CancellationToken token, uint id = 0)
        {
            await bot.Until(() => bot.Monsters.Values.Any(m => (id == 0 ? m.Name == prey : m.ObjectID == id) && !m.Dead), token, 40);
            // 怪会走动，所以每一步都重新看它在哪：不挨着就走一步，挨着就砍一刀
            var hit = new HashSet<uint>();
            S.ObjectDied? died = null;
            for (int step = 0; step < 90 && died == null; step++)
            {
                var near = bot.Monsters.Values.Where(m => (id == 0 ? m.Name == prey : m.ObjectID == id) && !m.Dead).OrderBy(m => Functions.MaxDistance(m.Location, bot.Location)).FirstOrDefault();
                if (near == null) { await Task.Delay(1000, token); await bot.Ping(token); continue; }
                var way = Functions.DirectionFromPoint(bot.Location, near.Location);
                if (Functions.MaxDistance(near.Location, bot.Location) <= 1)
                {
                    if (hit.Count == 0) report($"走到怪物旁边 {bot.Location.X},{bot.Location.Y}");
                    hit.Add(near.ObjectID);
                    await bot.Attack(way, token);
                    await Task.Delay(1500, token);
                    await bot.Ping(token);
                    if (bot.HasBuffered<S.ObjectDied>(d => hit.Contains(d.ObjectID))) died = await bot.Expect<S.ObjectDied>(token, d => hit.Contains(d.ObjectID));
                    continue;
                }
                var from = bot.Location;
                await bot.Walk(way, token);
                await bot.Ping(token);
                // 被别的怪挡住就换个方向绕一步
                if (bot.Location == from) { await Task.Delay(300, token); await bot.Walk((MirDirection)(((int)way + 1 + step % 2 * 6) % 8), token); await bot.Ping(token); }
                await Task.Delay(550, token);
            }
            if (died == null) throw new InvalidOperationException($"砍了很久没打死，人在 {bot.Location.X},{bot.Location.Y}");
            report($"打死“{prey}”");
        }
    }
}