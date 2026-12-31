using System.Diagnostics;
using System.Drawing;
using GomImportCheck.Import;
using Regression;
using C = ClientPackets;
using S = ServerPackets;

namespace GomImportCheck.Tests
{
    /// <summary>机器人用真实的客户端协议走一遍：建号、出生、找店、买药、走过去打怪、捡掉落。</summary>
    internal static class Walk
    {
        public const string HostArgument = "--开服";

        // 先直走。正前方不通时只试相邻的斜向和侧向，不穿过障碍，不改服务器坐标。
        internal static Point NextStep(Point from, Point target, Func<Point, bool> blocked)
        {
            if (from == target) return from;
            var straight = Functions.DirectionFromPoint(from, target);
            foreach (int turn in new[] { 0, 1, -1, 2, -2 })
            {
                var cell = Functions.PointMove(from, Functions.ShiftDirection(straight, turn), 1);
                if (!blocked(cell)) return cell;
            }
            return from;
        }

        // 角色和地图信息到达时，上线脚本可能还没执行。试走样例共用这句登录提示。
        internal static async Task WaitForLogin(Bot bot, CancellationToken token)
        {
            await bot.Expect<S.Chat>(token, p => p.Message.Contains("欢迎来到样例区"), 12);
            await bot.Ping(token);
        }

        /// <summary>子进程：在测试服文件夹里开服，等标准输入来一行就退出。</summary>
        public static int Host(string server, int port, Action? prepare = null)
        {
            Environment.CurrentDirectory = server;
            var start = TrialStart.Load(port, out _);
            if (start.Started && prepare != null)
                Server.MirEnvir.Envir.Main.RunOnMainLoop(prepare).GetAwaiter().GetResult();
            Console.WriteLine(start.Started ? "开好了" : "没开起来 " + string.Join("；", start.Problems));
            // 自检时从主循环读取刚成交的余额和背包数，对照客户端实收。空行仍然结束。
            while (int.TryParse(Console.ReadLine(), out int index))
            {
                var world = Server.MirEnvir.Envir.Main;
                world.RunOnMainLoop(() =>
                {
                    var player = world.Players.Single();
                    long count = player.Info.Inventory.Where(i => i?.ItemIndex == index).Sum(i => (long)i.Count);
                    Console.WriteLine($"{player.Account.Gold} {count}");
                }).GetAwaiter().GetResult();
            }
            // 走不下去时，服务端说过的话最有用
            while (Server.MessageQueue.Instance.MessageLog.TryDequeue(out string? text)) Console.Write(text);
            return 0;
        }

        /// <param name="shop">店主名字。</param>
        /// <param name="goods">要买的东西。</param>
        /// <param name="prey">要打的怪。</param>
        /// <param name="loot">应该掉的东西。</param>
        public static async Task<List<string>> Run(string server, (string File, string[] Arguments) self, string shop, string goods, string prey, string loot, string? pack = null, string? craft = null, Dictionary<string, int>? parts = null)
        {
            const int port = Lab.FirstPort;
            var done = new List<string>();
            var info = new ProcessStartInfo(self.File) { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, StandardOutputEncoding = System.Text.Encoding.UTF8 };
            foreach (string argument in self.Arguments.Concat([HostArgument, server, port.ToString()])) info.ArgumentList.Add(argument);
            using var host = Process.Start(info)!;
            using var bot = new Bot();
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(120));
            var token = limit.Token;
            try
            {
                string? line = await host.StandardOutput.ReadLineAsync(token);
                if (line != "开好了") throw new InvalidOperationException("测试服没开起来：" + line);
                await bot.Open(port, token);
                await bot.Enter("WalkAccount", "WalkPass123", "搬家测试", true, token);
                done.Add($"出生在“{bot.MapTitle}”{bot.Location.X},{bot.Location.Y}");

                await bot.Until(() => bot.Npcs.Values.Any(n => n.Name == shop), token);
                if (parts != null) await WaitForLogin(bot, token);
                else
                {
                    // 外部样例不一定有欢迎语，保留原来的等候上限。
                    for (int i = 0; i < 4; i++) { await Task.Delay(500, token); await bot.Ping(token); }
                }
                var npc = bot.Npcs.Values.First(n => n.Name == shop);
                await bot.Call(npc.ObjectID, token);
                await bot.Expect<S.NPCResponse>(token, r => r.Page.Any(l => l.Contains("/@办事")), 6);
                // #CALL 引进来的菜单，里面的按钮要点得动
                await bot.Select(npc.ObjectID, "@办事", token);
                await bot.Expect<S.NPCResponse>(token, r => r.Page.Any(l => l.Contains("<帮我一下/@帮忙>")), 6);
                await bot.Select(npc.ObjectID, "@帮忙", token);
                await bot.Expect<S.NPCResponse>(token, r => r.Page.Any(l => l.Contains("帮你办好了")), 6);
                done.Add("点了公用文件里的菜单按钮");
                await bot.Call(npc.ObjectID, token);
                await bot.Expect<S.NPCResponse>(token, r => r.Page.Any(l => l.Contains("/@buy", StringComparison.OrdinalIgnoreCase)), 6);
                await bot.Select(npc.ObjectID, "@BUY", token);
                var list = await bot.Expect<S.NPCGoods>(token, null, 6);
                await bot.Until(() => list.List.All(i => bot.Items.ContainsKey(i.ItemIndex)), token);
                async Task<long> Quantity(int index)
                {
                    await host.StandardInput.WriteLineAsync(index.ToString());
                    var response = (await host.StandardOutput.ReadLineAsync(token))?.Split(' ');
                    if (response is not [var balance, var count] || !uint.TryParse(balance, out var serverGold) ||
                        serverGold != bot.Gold || !long.TryParse(count, out long amount))
                        throw new InvalidOperationException("账面和实际金币不一致");
                    return amount;
                }
                var wanted = list.List.First(i => bot.Items[i.ItemIndex].Name == goods);
                long beforeBuy = parts == null ? 0 : await Quantity(wanted.ItemIndex);
                uint gold = bot.Gold;
                await bot.Send(new C.BuyItem { ItemIndex = wanted.UniqueID, Count = 1, Type = PanelType.Buy }, token);
                var bought = await bot.Expect<S.GainedItem>(token, i => i.Item.ItemIndex == wanted.ItemIndex);
                await bot.Until(() => bot.Gold < gold, token);
                if (parts != null)
                {
                    wanted.Info = bot.Items[wanted.ItemIndex];
                    if (gold - bot.Gold != (uint)(wanted.Price() * list.Rate) || await Quantity(wanted.ItemIndex) != beforeBuy + 1)
                        throw new InvalidOperationException("买药的单价或入包数量不符");
                }
                done.Add($"在“{shop}”买到“{goods}”，花了 {gold - bot.Gold} 金币");

                async Task<UserItem> Buy(string what)
                {
                    var one = list.List.First(i => bot.Items[i.ItemIndex].Name == what);
                    await bot.Send(new C.BuyItem { ItemIndex = one.UniqueID, Count = 1, Type = PanelType.Buy }, token);
                    var gained = await bot.Expect<S.GainedItem>(token, i => i.Item.ItemIndex == one.ItemIndex);
                    await Task.Delay(300, token);
                    return gained.Item;
                }
                int Has(string what) => bot.Bag.Values.Where(i => bot.Items.TryGetValue(i.ItemIndex, out var x) && x.Name == what).Sum(i => (int)i.Count);
                if (parts != null)
                {
                    // 用样例里的武器单独买卖，药和打造材料保持原样。
                    var weapon = list.List.Single(i => bot.Items[i.ItemIndex].Name == "木剑");
                    done.Add(await TrialRobot.Trade(bot, npc.ObjectID, list, weapon, Quantity, token));

                    await bot.Call(npc.ObjectID, token);
                    await bot.Expect<S.NPCResponse>(token, r => r.Page.Count > 0);
                    await bot.Select(npc.ObjectID, "@BUY", token);
                    list = await bot.Expect<S.NPCGoods>(token);
                }
                if (pack != null)
                {
                    var bundle = await Buy(pack);
                    int before = Has(goods);
                    await bot.Use(bundle.UniqueID, token);
                    await bot.Until(() => Has(goods) > before, token);
                    await Task.Delay(500, token);
                    await bot.Ping(token);
                    done.Add($"拆开“{pack}”，多了 {Has(goods) - before} 个“{goods}”");
                }
                if (craft != null)
                {
                    // 拆捆装走的是全局脚本，和店主的对话断了，重新点一次
                    await bot.Call(npc.ObjectID, token);
                    await bot.Expect<S.NPCResponse>(token, r => r.Page.Count > 0, 6);
                    await bot.Select(npc.ObjectID, "@BUY", token);
                    await bot.Expect<S.NPCGoods>(token, null, 6);
                    foreach (var (part, count) in parts!) for (int i = 0; i < count; i++) await Buy(part);
                    await bot.Call(npc.ObjectID, token);
                    await bot.Expect<S.NPCResponse>(token, r => r.Page.Count > 0, 6);
                    await bot.Select(npc.ObjectID, "@CRAFT", token);
                    var recipes = await bot.Expect<S.NPCGoods>(token, g => g.Type == PanelType.Craft, 6);
                    var recipe = recipes.List.First(i => bot.Items[i.ItemIndex].Name == craft);
                    await bot.Send(new C.CraftItem { UniqueID = recipe.UniqueID, Count = 1, Slots = [.. Enumerable.Range(0, 46)] }, token);
                    await bot.Expect<S.GainedItem>(token, i => i.Item.ItemIndex == recipe.ItemIndex);
                    done.Add($"打造出“{craft}”");
                }

                await TrialRobot.Fight(bot, prey, done.Add, token);

                await bot.Until(() => bot.Drops.Values.Any(d => d.Name == loot), token);
                var drop = bot.Drops.Values.First(d => d.Name == loot);
                async Task PickAt(Point at, Point? otherDrop = null)
                {
                    var rejected = new HashSet<Point>();
                    for (int step = 0; step < 20 && bot.Location != at; step++)
                    {
                        await Task.Delay(550, token);
                        await bot.Ping(token);
                        if (bot.Health <= 0) throw new InvalidOperationException("到掉落格之前角色已倒下");
                        Point from = bot.Location;
                        if (from == at) break;
                        var next = NextStep(from, at, cell => rejected.Contains(cell) || cell != at &&
                            (cell == otherDrop || bot.Drops.Values.Any(d => d.Location == cell) ||
                             bot.Npcs.Values.Any(n => n.Location == cell) ||
                             bot.Monsters.Values.Any(m => !m.Dead && m.Location == cell)));
                        if (next == from) { rejected.Clear(); continue; }

                        await bot.Walk(Functions.DirectionFromPoint(from, next), token);
                        await bot.Ping(token);
                        if (bot.Location == from)
                        {
                            // 移动可能排在下一帧，收到实际位置再决定是否绕路。
                            await Task.Delay(100, token);
                            await bot.Ping(token);
                        }
                        if (bot.Location == from) rejected.Add(next);
                        else rejected.Clear();
                    }
                    if (bot.Location != at) throw new InvalidOperationException($"没有走到掉落格，当前 {bot.Location}，目标 {at}");
                    await bot.PickUp(token);
                    await bot.Ping(token);
                }
                if (parts != null)
                {
                    var pile = await bot.Expect<S.ObjectGold>(token);
                    long count = await Quantity(wanted.ItemIndex);
                    uint start = bot.Gold;
                    await PickAt(drop.Location, pile.Location);
                    await PickAt(pile.Location);
                    var pickup = await bot.Expect<S.GainedGold>(token);
                    if (pile.Gold == 0 || pickup.Gold != pile.Gold || bot.Gold - start != pile.Gold ||
                        await Quantity(wanted.ItemIndex) != count + 1)
                        throw new InvalidOperationException("地面金币、实际到账或拾取入包数量不符");
                    done.Add($"拾取金币 {pickup.Gold}，余额 {start}→{bot.Gold}，药 {count}→{count + 1}");
                }
                else await PickAt(drop.Location);
                await bot.Until(() => bot.Bag.Values.Any(i => i.UniqueID != bought.Item.UniqueID && bot.Items.TryGetValue(i.ItemIndex, out var x) && x.Name == loot) || bot.Bag.Values.Any(i => i.ItemIndex == bought.Item.ItemIndex && i.Count > 1), token);
                done.Add($"捡到“{loot}”");
                long beforeUse = parts == null ? 0 : await Quantity(wanted.ItemIndex);
                await bot.Use(bought.Item.UniqueID, token);
                await bot.Expect<S.UseItem>(token, u => u.UniqueID == bought.Item.UniqueID && u.Success);
                if (parts != null && await Quantity(wanted.ItemIndex) != beforeUse - 1)
                    throw new InvalidOperationException("用药后库存不符");
                done.Add($"用掉“{goods}”");
            }
            catch (Exception error) when (error is TimeoutException or OperationCanceledException or InvalidOperationException or IOException) { done.Add($"走不下去：{error.Message}　看得见的 NPC：{string.Join("、", bot.Npcs.Values.Select(n => n.Name))}；怪物：{string.Join("、", bot.Monsters.Values.Select(m => $"{m.Name}{m.Location.X},{m.Location.Y}"))}"); }
            finally
            {
                try { host.StandardInput.WriteLine(); if (done[^1].StartsWith("走不下去")) done.Add(await host.StandardOutput.ReadToEndAsync()); if (!host.WaitForExit(5000)) host.Kill(true); } catch (Exception error) when (error is IOException or InvalidOperationException) { }
            }
            return done;
        }
    }
}
