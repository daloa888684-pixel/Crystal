using System.Diagnostics;
using System.Text;
using System.Text.Json;
using GomImportCheck.Import;
using Regression;
using Server.MirEnvir;
using C = ClientPackets;
using S = ServerPackets;

namespace GomImportCheck.Tests;

internal static class ImportedWearTests
{
    private sealed record State(int HP, int MP, int HealthRate, int MagicRate, int Dress, int Weapon,
        uint Gold, uint Credit, string Sets, string Worn, string Owned);

    public static async Task Play(ImportResult moved, (string File, string[] Args) self, Action<string, bool, string> check)
    {
        if (moved.TestServer.Length == 0) { check("穿戴试走需要能开服", false, moved.Checks.Advice); return; }
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var token = stop.Token;
        string key = Guid.NewGuid().ToString("N")[..12];
        State? expected = null;
        ulong dress = 0;
        void Test(string name, bool value, string why = "") => check("穿戴试走 " + name, value, why);
        foreach (bool restore in new[] { false, true })
        {
            var info = new ProcessStartInfo(self.File)
            {
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = moved.TestServer,
                RedirectStandardInput = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8
            };
            foreach (string arg in self.Args.Append("--试搬穿戴试开")) info.ArgumentList.Add(arg);
            using var host = Process.Start(info)!;
            try
            {
                string? ready = await host.StandardOutput.ReadLineAsync(token);
                if (!int.TryParse(ready, out int port)) throw new InvalidOperationException("装备试开失败 " + ready);
                using var bot = new Bot();
                await LabPorts.Connect(bot, port, token);
                await bot.Enter("WearTrial", key, "试穿装备", !restore, token);
                async Task<State> Read()
                {
                    await bot.Ping(token);
                    await host.StandardInput.WriteLineAsync("state");
                    return JsonSerializer.Deserialize<State>((await host.StandardOutput.ReadLineAsync(token))!)!;
                }
                var table = (await bot.Expect<S.ExtraEquipInfo>(token)).Table;
                int clothes = table.FirstSlotFor(ItemType.FashionArmour), weapon = table.FirstSlotFor(ItemType.FashionWeapon);
                Test("两个独立时装位已发给客户端", clothes >= ExtraEquipTable.BaseSlots && weapon >= ExtraEquipTable.BaseSlots && clothes != weapon);
                if (restore)
                {
                    var after = await Read();
                    Test("重启重登后属性、物品编号、穿戴和余额一致", expected == after, $"{expected} / {after}");
                    Test("重登后模板色仍在", (await bot.Expect<S.ItemInstanceDetails>(token, p => p.ItemId == dress)).NameColor ==
                        NpcLayout.ParseColour("251")!.Value.ToArgb());
                    continue;
                }
                var before = await Read();
                await bot.Until(() => bot.Npcs.Values.Any(n => n.Name.Contains("试穿掌柜")), token);
                uint npc = bot.Npcs.Values.First(n => n.Name.Contains("试穿掌柜")).ObjectID;
                await bot.Call(npc, token);
                await bot.Expect<S.NPCResponse>(token, p => p.Page.Any(t => t.Contains("@Wear", StringComparison.OrdinalIgnoreCase)));
                await bot.Select(npc, "@Wear", token);
                async Task<ulong> Receive(string name)
                {
                    int index = moved.Items.Single(i => i.Name == name).Index;
                    return (await bot.Expect<S.GainedItem>(token, p => p.Item.ItemIndex == index)).Item.UniqueID;
                }
                async Task Equip(ulong id, int slot, bool ok = true)
                {
                    await bot.Send(new C.EquipItem { Grid = MirGridType.Inventory, To = slot, UniqueID = id }, token);
                    var answer = await bot.Expect<S.EquipItem>(token, p => p.UniqueID == id);
                    Test($"穿戴 {id} 到 {slot}", answer.Success == ok);
                }
                async Task Remove(ulong id)
                {
                    int free = Array.FindLastIndex(bot.InitialInventory, item => item == null);
                    await bot.Send(new C.RemoveItem { Grid = MirGridType.Inventory, To = free, UniqueID = id }, token);
                    await bot.Expect<S.RemoveItem>(token, p => p.UniqueID == id && p.Success);
                }
                Task Chat(string text) => bot.Expect<S.Chat>(token, p => p.Message.Contains(text), 5);
                dress = await Receive("霞衣");
                ulong blade = await Receive("影刃"), sword = await Receive("练习剑"), armour = await Receive("练习甲");
                ulong first = await Receive("玉指环"), second = await Receive("玉指环");
                int color = (await bot.Expect<S.ItemInstanceDetails>(token, p => p.ItemId == dress)).NameColor;
                Test("客户端收到原调色板色", color == NpcLayout.ParseColour("251")!.Value.ToArgb());
                var paid = await Read();
                Test("只扣一次金币，未动元宝", paid.Gold + 13 == before.Gold && paid.Credit == before.Credit);
                await Equip(dress, (int)EquipmentSlot.Armour, false);
                await Equip(sword, weapon, false);
                await Equip(dress, clothes);
                await Chat("QA-DRESS-ON");
                await Equip(blade, weapon);
                await Chat("QA-BLADE-ON");
                var pair = await Read();
                Test("穿戴触发并覆盖外观", pair.Dress == 2 && pair.Weapon == 4 && pair.Sets == "705" && pair.HealthRate == before.HealthRate + 3, pair.ToString());
                await Remove(blade);
                await Chat("QA-BLADE-OFF");
                var single = await Read();
                Test("卸下一件时取消整档", single.Sets == "" && single.Weapon == before.Weapon && single.HealthRate == before.HealthRate);
                await Equip(blade, weapon);
                await Chat("QA-BLADE-ON");
                await Equip(sword, (int)EquipmentSlot.Weapon);
                await Equip(armour, (int)EquipmentSlot.Armour);
                await Equip(first, (int)EquipmentSlot.RingL);
                var shortOne = await Read();
                Test("单件生效，缺一枚戒指时三件档不生效", shortOne.Sets == "701,705" && shortOne.HealthRate == before.HealthRate + 8 && shortOne.MagicRate == before.MagicRate + 2, shortOne.ToString());
                await Equip(second, (int)EquipmentSlot.RingR);
                var all = await Read();
                Test("第二枚戒指凑齐，固定值后算百分比", all.Sets == "701,702,705" &&
                    all.HP == (before.HP + 27 + 43 + 11 + 9 + 24) * 108 / 100 && all.MP == (before.MP + 15 + 3 + 6) * 102 / 100,
                    $"{before} / {all}");
                Test("普通装备和时装同时穿，换装不丢件、不重扣", all.Owned == paid.Owned && all.Gold == paid.Gold && all.Credit == paid.Credit);
                Test("穿脱页每次只执行一遍", !bot.HasBuffered<S.Chat>(p => p.Message.Contains("QA-DRESS-") || p.Message.Contains("QA-BLADE-")));
                await Equip(await Receive("银链"), (int)EquipmentSlot.Necklace);
                await Equip(await Receive("银盔"), (int)EquipmentSlot.Helmet);
                var six = await Read();
                Test("六件档实穿", six.Sets.EndsWith(",706") && six.HealthRate == all.HealthRate + 1, six.ToString());
                await Equip(await Receive("银镯"), (int)EquipmentSlot.BraceletL);
                await Equip(await Receive("银镯"), (int)EquipmentSlot.BraceletR);
                await Equip(await Receive("银带"), (int)EquipmentSlot.Belt);
                await Equip(await Receive("银靴"), (int)EquipmentSlot.Boots);
                var twelve = await Read();
                Test("十二件只用最高档，双戒双镯各计两件", twelve.HealthRate == all.HealthRate + 2 &&
                    twelve.Owned == paid.Owned && twelve.Gold == paid.Gold && twelve.Credit == paid.Credit, twelve.ToString());
                expected = twelve;
            }
            finally
            {
                host.StandardInput.Close();
                if (!host.WaitForExit(10000)) { host.Kill(); await host.WaitForExitAsync(); }
                Test("子进程正常退出", host.ExitCode == 0, host.ExitCode.ToString());
            }
        }
    }

    public static async Task<int> Host()
    {
        string[] pieces = Path.GetRelativePath(Path.GetTempPath(), Environment.CurrentDirectory).Split(Path.DirectorySeparatorChar);
        if (pieces is not [var folder, "装备搬入", "测试服"] ||
            !folder.StartsWith("GomImportCheckTests_", StringComparison.Ordinal) || !File.Exists("Server.MirDB")) return 2;
        Console.OutputEncoding = new UTF8Encoding(false);
        var world = Envir.Main;
        try
        {
            var start = TrialStart.Load(0, out var endpoint, true);
            if (!start.Playable) throw new InvalidOperationException(string.Join("、", start.Problems.Take(3)));
            Console.WriteLine(endpoint.Port);
            while (await Console.In.ReadLineAsync() == "state")
                await world.RunOnMainLoop(() =>
                {
                    var player = world.Players.Single();
                    var gear = player.Info.Equipment;
                    var sets = CustomEquipmentSets.Count(player).Where(s => s.Active != null).Select(s => s.Suit.Id);
                    var owned = player.Info.Inventory.Concat(gear).OfType<UserItem>().OrderBy(i => i.UniqueID)
                        .Select(i => $"{i.UniqueID}/{i.ItemIndex}/{i.Count}");
                    Console.WriteLine(JsonSerializer.Serialize(new State(player.Stats[Stat.HP], player.Stats[Stat.MP],
                        player.Stats[Stat.HPRatePercent], player.Stats[Stat.MPRatePercent], player.Looks_Armour, player.Looks_Weapon,
                        player.Account.Gold, player.Account.Credit, string.Join(',', sets), string.Join(',', gear.Select(i => i?.UniqueID ?? 0)),
                        string.Join(',', owned))));
                });
            return 0;
        }
        finally { world.Stop(); }
    }
}
