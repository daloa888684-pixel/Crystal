using C = ClientPackets;
using S = ServerPackets;
using Server.MirEnvir;
using System.Text.Json.Nodes;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(251, "武器升级三系、实投材料、满点和过期取回")]
    public static async Task<string> UpgradeDirections(string root, string evidence, CancellationToken token)
    {
        var distribution = new WeaponUpgradeRules.Rate(true, 99, 20, 5);
        var results = Enumerable.Range(0, 100).Select(distribution.Points).ToArray();
        Check.That(results.Count(n => n == 1) == 75 && results.Count(n => n == 2) == 20 &&
            results.Count(n => n == 3) == 5, "点数机率区间");
        const int port = Lab.FirstPort;
        foreach (string profile in new[] { "smith-directions", "smith-limits", "smith-zero", "smith-expiry" })
        {
            bool late = profile == "smith-expiry", zero = profile == "smith-zero", limits = profile == "smith-limits";
            await using var lab = new Lab(root, Path.Combine(evidence, profile));
            await lab.Start(port, token, profile);
            ulong[] ids = new ulong[2];
            using (var a = await Join(1, port, false, token))
            using (var b = await Join(2, port, false, token))
            {
                for (int i = 0; i < 2; ++i)
                {
                    Bot player = i == 0 ? a : b;
                    ids[i] = player.InitialInventory[0]!.UniqueID;
                    await Refine(player);
                    int materials = zero && i == 1 ? 1 : 2;
                    for (int from = 1; from <= materials; ++from)
                    {
                        await player.Send(new C.DepositRefineItem { From = from, To = from - 1 }, token);
                        await player.Expect<S.DepositRefineItem>(token, p => p.Success && p.From == from && p.To == from - 1);
                    }
                    await player.Send(new C.RefineItem { UniqueID = ids[i] }, token);
                    await player.Expect<S.LoseGold>(token, p => p.Gold == 200);
                    await player.Expect<S.RefineItem>(token, p => p.UniqueID == ids[i]);
                    if (late)
                    {
                        await Collect(player, false);
                        await player.Ping(token);
                        Check.That(!player.HasBuffered<S.GainedItem>(p => p.Item.UniqueID == ids[i]), "提前取出");
                    }
                    else
                    {
                        await player.Expect<S.NPCCollectRefine>(token, p => p.Success);
                        await player.Expect<S.GainedItem>(token, p => p.Item.UniqueID == ids[i]);
                    }
                    Check.That(player.Gold == 800 && player.Credit == 0, profile + " 投料金币");
                }
            }
            await lab.Stop();
            string directory = lab.NodeDirectory(port);
            string details = Path.Combine(directory, "Server.MirItemDetails.json");
            var json = JsonNode.Parse(await File.ReadAllTextAsync(details, token))!;
            for (int i = 0; i < 2; i++)
            {
                var order = json[ids[i].ToString()]?["Upgrade"];
                Check.That(order != null && (int)order["MaxPoints"]! == 3, profile + " 未持久化升级规则");
                // 只移动隔离副本里的过期时间，不调整主机时钟或角色等级。
                if (late) order!["DeadlineUtc"] = DateTime.UtcNow.AddDays(-1);
            }
            if (late) await File.WriteAllTextAsync(details, json.ToJsonString(), token);
            if (profile == "smith-directions")
            {
                var ini = new InIReader(Path.Combine(directory, "Configs", "RefineSystem.ini"));
                ini.Write("UpgradeDC", "Success", 0);
                ini.Write("UpgradeSC", "Success", 0);
            }
            if (zero)
            {
                // 保留已提交的两件武器，单独改坏检查用的配置。重开后仍按原单结算。
                string cfg = Path.Combine(directory, "Configs", "RefineSystem.ini");
                File.WriteAllLines(cfg, ["; 留出首行", "[Config]", "ProtectionItem=NoSuchProtection", "Time=-1",
                    "BaseChance=101", "CritChance=200", "WepStatReducedChance=111", "ItemStatReducedChance=101",
                    "RefineCost=2001", "[Weapon]", "MaxPoints=65536", "ExpireDays=3651", "[UpgradeDC]", "Enabled=maybe", "Success=101",
                    "[UpgradeSC]", "Two=65", "Three=36", "[UpgradeMC]", "Success=abc", "[Ore]", "OreName=QaOre"]);
            }
            await lab.Start(port, token, "resume-node");
            using (var a = await Join(1, port, false, token))
            using (var b = await Join(2, port, false, token))
            {
                for (int i = 0; i < 2; ++i)
                {
                    Bot player = i == 0 ? a : b;
                    ulong id = ids[i];
                    Check.That(player.Gold == 800 && player.Credit == 0 && player.Bag.Count == (late ? 0 : 1),
                        profile + " 重启后材料、金币或在炼物品不符");
                    if (late)
                    {
                        await Collect(player, true);
                        var returned = (await player.Expect<S.GainedItem>(token, p => p.Item.UniqueID == id)).Item;
                        Check.That(returned.RefineAdded == 0 && returned.RefinedValue == RefinedValue.None &&
                            returned.AddedStats.Values.Count == 0, "到期未退回原武器");
                        await Collect(player, false);
                    }
                    else
                    {
                        Check.That(player.Bag.ContainsKey(id), profile + " 原武器丢失");
                        await player.Select(await OpenGuide(player, token), "@REFINECHECK", token);
                        await player.Expect<S.NPCCheckRefine>(token);
                        await player.Send(new C.CheckRefine { UniqueID = id }, token);
                        var item = (await player.Expect<S.ItemUpgraded>(token, p => p.Item.UniqueID == id)).Item;
                        int dc = zero ? 0 : (limits ? (i == 0 ? 0 : 3) : i == 0 ? 3 : 0);
                        int mc = limits && i == 0 ? 1 : 0;
                        int sc = !limits && !zero && i == 1 ? 2 : 0;
                        Check.That(item.RefineAdded == 0 && item.AddedStats[Stat.MaxDC] == dc &&
                            item.AddedStats[Stat.MaxSC] == sc && item.AddedStats[Stat.MaxMC] == mc,
                            $"{profile} 攻魔道 {item.AddedStats[Stat.MaxDC]}/{item.AddedStats[Stat.MaxMC]}/{item.AddedStats[Stat.MaxSC]}");
                        await player.Send(new C.CheckRefine { UniqueID = id }, token);
                        if (dc == 3)
                        {
                            await Refine(player);
                            await player.Send(new C.RefineItem { UniqueID = id }, token);
                            await player.Expect<S.Chat>(token, p => p.Message.StartsWith("该武器已达升级点数上限", StringComparison.Ordinal));
                        }
                    }
                    await player.Ping(token);
                    Check.That(!player.HasBuffered<S.ItemUpgraded>(_ => true) && !player.HasBuffered<S.RefineItem>(_ => true) &&
                        !player.HasBuffered<S.GainedItem>(p => p.Item.UniqueID == id) && player.Gold == 800,
                        profile + " 重复操作改变物品或金币");
                }
            }
            await lab.Stop();
            if (zero)
            {
                var errors = File.ReadAllLines(Path.Combine(evidence, profile, $"server-{port}-reopen.log"))
                    .Where(row => row.Contains("配置报错｜") && row.Contains("RefineSystem.ini｜")).ToArray();
                foreach(var (number, reason) in new (int,string)[] { (3,"找不到物品"), (4,"非负整数"), (5,"百分比"), (6,"百分比"),
                    (7,"百分比"), (8,"百分比"), (9,"非负整数"), (11,"越界"), (12,"越界"), (14,"开关"),
                    (15,"越界"), (18,"合计"), (20,"整数") })
                    Check.That(errors.Count(s=>s.Contains($"第 {number} 行｜") && s.Contains(reason)) == 1,
                        $"精炼配置原行 {number} 缺 {reason}");
                Check.That(errors.Length == 13, $"精炼设置应报 13 行，实报 {errors.Length}");
            }
            var records = ReadAccounts(lab).OrderBy(x => x.AccountID).ToArray();
            Check.That(records.Length == 2 && records.Select((x, i) => x.Gold == 800 && x.Credit == 0 &&
                x.Characters.Single().Items.Single().UniqueID == ids[i]).All(v => v), profile + " 原物、材料或币额落盘不符");
            if (File.Exists(details))
            {
                var saved = JsonNode.Parse(await File.ReadAllTextAsync(details, token))!;
                Check.That(ids.All(id => saved[id.ToString()]?["Upgrade"] == null), "已结算的记录未清理");
            }
        }
        foreach (string test in new[] { "smith-protection", "smith-count" })
        {
            bool badCount = test == "smith-count";
            string data = Path.Combine(evidence, test);
            await using var lab = new Lab(root, data);
            await lab.Start(port, token, test);
            ulong id, other;
            using (var a = await Join(1, port, false, token))
            using (var b = await Join(2, port, false, token))
            {
                id = a.InitialInventory[0]!.UniqueID;
                other = b.InitialInventory[0]!.UniqueID;
                await a.Select(await OpenGuide(a, token), "@REFINECHECK", token);
                await a.Expect<S.NPCCheckRefine>(token);
                await a.Send(new C.CheckRefine { UniqueID = id }, token);
                await a.Expect<S.Chat>(token, p => p.Message.StartsWith("精炼保护物设置有误", StringComparison.Ordinal));
                await Refine(b);
                await b.Send(new C.RefineItem { UniqueID = other }, token);
                await b.Expect<S.Chat>(token, p => p.Message.StartsWith("精炼材料设置有误", StringComparison.Ordinal));
                await a.Ping(token);
                await b.Ping(token);
                Check.That(a.Gold == 1000 && b.Gold == 1000 && a.Bag.Count == 3 && b.Bag.Count == 3 &&
                    !a.HasBuffered<S.ItemUpgraded>(_ => true) && !a.HasBuffered<S.RefineItem>(_ => true) &&
                    !b.HasBuffered<S.RefineItem>(_ => true), "保护物配置错误时不应结算、扣费或销毁武器");
            }
            await lab.Stop();
            var errors = File.ReadAllLines(Path.Combine(data, $"server-{port}.log"))
                .Where(row => row.Contains("配置报错｜") && row.Contains("RefineSystem.ini｜")).ToArray();
            Check.That(errors.Length == 1 && errors[0].Contains(badCount ? "第 7 行｜[Config] ProtectionCount" : "第 6 行｜[Config] ProtectionItem") &&
                errors[0].Contains(badCount ? "越界" : "重名"), "无法在保护物原行定位到唯一一条错误提示");
            var ini = new InIReader(Path.Combine(lab.NodeDirectory(port), "Configs", "RefineSystem.ini"));
            ini.Write("Config", "ProtectionItem", "验收药水");
            ini.Write("Config", "ProtectionCount", 1);
            ini.Write("Config", "FailureBreakWeapon", false);
            await lab.Start(port, token, "resume-node");
            using var owner = await Join(1, port, false, token);
            using var witness = await Join(2, port, false, token);
            Check.That(owner.Bag[id].RefineAdded == 1 && witness.Bag[other].RefineAdded == 0 &&
                owner.Bag.Count == 3 && witness.Bag.Count == 3, "错误配置影响了试炼资格");
            await owner.Select(await OpenGuide(owner, token), "@REFINECHECK", token);
            await owner.Expect<S.NPCCheckRefine>(token);
            await owner.Send(new C.CheckRefine { UniqueID = id }, token);
            var tested = await owner.Expect<S.ItemUpgraded>(token, p => p.Item.UniqueID == id);
            Check.That(tested.Item.RefineAdded == 0 && owner.Gold == 1000 && witness.Gold == 1000,
                "改正配置后试炼、原物或余额错误");
        }
        return "双开 8 把武器实付每把 200，攻三道二魔一、满点拒收、二加三封顶三、零机率、缺矿、重启沿用付费规则、提前拒绝和隔离存档模拟过期返还，另四把保护物重名或消耗数错误拦截至配置修正";

        async Task Refine(Bot bot)
        {
            await Task.Delay(180, token);
            await bot.Select(await OpenGuide(bot, token), "@REFINE", token);
            await bot.Expect<S.NPCRefine>(token, p => p.Rate == 2 && !p.Refining);
        }
        async Task Collect(Bot bot, bool success)
        {
            await Task.Delay(180, token);
            await bot.Select(await OpenGuide(bot, token), "@REFINECOLLECT", token);
            await bot.Expect<S.NPCCollectRefine>(token, p => p.Success == success);
        }
    }
}