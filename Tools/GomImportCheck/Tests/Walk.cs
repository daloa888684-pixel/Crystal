using System.Diagnostics;
using System.Drawing;
using System.Net;
using GomImportCheck.Import;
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
}

namespace GomImportCheck.Tests
{
    /// <summary>机器人用真实的客户端协议走一遍：建号、出生、找店、买药、走过去打怪、捡掉落。</summary>
    internal static class Walk
    {
        public const string HostArgument = "--开服";

        /// <summary>子进程：在测试服文件夹里开服，等标准输入来一行就退出。</summary>
        public static int Host(string server, int port)
        {
            Environment.CurrentDirectory = server;
            var start = TrialStart.Load(port, out _);
            // 一台机器上同时进很多个机器人
            Server.Settings.MaxIP = 200;
            Server.Settings.MaxPacket = 60000;
            Server.Settings.IPBlockSeconds = 0;
            // 引擎不让一个地址一小时内建很多账号和角色，测试里把记录随时清掉
            using var forget = new System.Threading.Timer(_ => Server.MirEnvir.Envir.ConnectionLogs.Clear(), null, 0, 5);
            Console.WriteLine(start.Started ? "开好了" : "没开起来 " + string.Join("；", start.Problems));
            Console.ReadLine();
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
                // 上线触发也走 NPC 那一套，等它做完再点店主，不然会被它打断
                for (int i = 0; i < 4; i++) { await Task.Delay(500, token); await bot.Ping(token); }
                var npc = bot.Npcs.Values.First(n => n.Name == shop);
                await bot.Call(npc.ObjectID, token);
                await bot.Expect<S.NPCResponse>(token, r => r.Page.Count > 0, 6);
                // #CALL 引进来的菜单，里面的按钮要点得动
                await bot.Select(npc.ObjectID, "@办事", token);
                await bot.Expect<S.NPCResponse>(token, r => r.Page.Any(l => l.Contains("<帮我一下/@帮忙>")), 6);
                await bot.Select(npc.ObjectID, "@帮忙", token);
                await bot.Expect<S.NPCResponse>(token, r => r.Page.Any(l => l.Contains("帮你办好了")), 6);
                done.Add("点了公用文件里的菜单按钮");
                await bot.Call(npc.ObjectID, token);
                await bot.Select(npc.ObjectID, "@BUY", token);
                var list = await bot.Expect<S.NPCGoods>(token, null, 6);
                await bot.Until(() => list.List.All(i => bot.Items.ContainsKey(i.ItemIndex)), token);
                var wanted = list.List.First(i => bot.Items[i.ItemIndex].Name == goods);
                uint gold = bot.Gold;
                await bot.Send(new C.BuyItem { ItemIndex = wanted.UniqueID, Count = 1, Type = PanelType.Buy }, token);
                var bought = await bot.Expect<S.GainedItem>(token, i => i.Item.ItemIndex == wanted.ItemIndex);
                await bot.Until(() => bot.Gold < gold, token);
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

                await bot.Until(() => bot.Monsters.Values.Any(m => m.Name == prey && !m.Dead), token, 40);
                // 怪会走动，所以每一步都重新看它在哪：不挨着就走一步，挨着就砍一刀
                var hit = new HashSet<uint>();
                S.ObjectDied? died = null;
                for (int step = 0; step < 90 && died == null; step++)
                {
                    var near = bot.Monsters.Values.Where(m => m.Name == prey && !m.Dead).OrderBy(m => Functions.MaxDistance(m.Location, bot.Location)).FirstOrDefault();
                    if (near == null) { await Task.Delay(1000, token); await bot.Ping(token); continue; }
                    var way = Functions.DirectionFromPoint(bot.Location, near.Location);
                    if (Functions.MaxDistance(near.Location, bot.Location) <= 1)
                    {
                        if (hit.Count == 0) done.Add($"走到怪物旁边 {bot.Location.X},{bot.Location.Y}");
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
                done.Add($"打死“{prey}”");

                await bot.Until(() => bot.Drops.Values.Any(d => d.Name == loot), token);
                var drop = bot.Drops.Values.First(d => d.Name == loot);
                for (int step = 0; step < 20 && bot.Location != drop.Location; step++)
                {
                    await Task.Delay(550, token);
                    await bot.Walk(Functions.DirectionFromPoint(bot.Location, drop.Location), token);
                    await bot.Ping(token);
                }
                await bot.PickUp(token);
                await bot.Until(() => bot.Bag.Values.Any(i => i.UniqueID != bought.Item.UniqueID && bot.Items.TryGetValue(i.ItemIndex, out var x) && x.Name == loot) || bot.Bag.Values.Any(i => i.ItemIndex == bought.Item.ItemIndex && i.Count > 1), token);
                done.Add($"捡到“{loot}”");
                await bot.Use(bought.Item.UniqueID, token);
                await bot.Expect<S.UseItem>(token, u => u.UniqueID == bought.Item.UniqueID && u.Success);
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
