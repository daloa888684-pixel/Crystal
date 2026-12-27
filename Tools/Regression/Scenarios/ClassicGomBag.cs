using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal sealed class ClassicGomBagProfile() : ClassicGomProfile("Bag")
{
    public override void World(Envir world)
    {
        ItemInfo blade = Item(world, "QaRecA", ItemType.Weapon), coat = Item(world, "QaRecB", ItemType.Armour), stuff = Item(world, "QaMat", ItemType.Potion, item => item.StackSize = 10);
        File.AppendAllText("Configs/GomIds.txt", "物品 901 QaRecB\n");
        CharacterInfo role = Role(world, 1, true, 40, blade, blade, blade, coat, coat, stuff);
        role.Inventory[5].Count = 5;
        world.SaveAccounts();
    }

    public override void Scripts()
    {
        base.Scripts();
        File.WriteAllText("Configs/RecycleSystem.ini", "[General]\nTypes=Weapon,Armour,Potion\n");
        RecycleSystem.LoadConfig();
    }
}

internal static partial class Scenarios
{
    [Scenario(318, "老 GOM 自定义 OK 框和一键回收")]
    public static async Task<string> ClassicGomBag(string root, string evidence, CancellationToken token)
    {
        string report = Path.Combine(evidence, "老GOM物品框和回收"), errors;
        await using var lab = new Lab(root, report);
        await lab.Start(Lab.FirstPort, token, "classic-gom-Bag");
        using (var bot = await Join(1, Lab.FirstPort, false, token, multiItemBox: true))
        {
            var items = bot.Bag.Values.OrderBy(item => item.UniqueID).ToArray();
            ulong blade = items[0].UniqueID, coat = items[3].UniqueID, stuff = items[5].UniqueID;

            await ClassicGomPage(bot, "@Compare", token, "比得对");
            await bot.Ping(token);
            Check.That(!bot.HasBuffered<S.Chat>(chat => chat.Message == "QA-OLD:比错了"), "不一样的也算一样");

            // 什么都收的一页放了药水，换到只收武器的一页，药水要退回来；第二格还能放，留着。
            uint npc = await OpenGuide(bot, token);
            await bot.Select(npc, "@Loose", token);
            await bot.Expect<S.ItemBoxSlots>(token, packet => packet.Mode == 1 && packet.Items.Length == 2);
            await Put(0, stuff);
            await Said("放入 QaMat:0");
            await bot.Expect<S.ItemBoxSlots>(token, packet => packet.Mode == 2 && packet.Items[0] == stuff);
            await Put(1, coat);
            await Said("收 [QaRecB]");
            await bot.Expect<S.ItemBoxSlots>(token, packet => packet.Mode == 2 && packet.Items[1] == coat);
            await bot.Select(npc, "@Box", token);
            await bot.Expect<S.ItemBoxSlots>(token, packet => packet.Mode == 2 && packet.Items[0] == 0 && packet.Items[1] == coat);
            await Put(1, 0);

            // 标签变成两格的框，能放什么由标签说了算。
            npc = await OpenBox();
            await Put(0, coat);
            await bot.Expect<S.ItemBoxSlots>(token, packet => packet.Mode == 2 && packet.Message == "这一格不能放这种东西。" && packet.Items[0] == 0);
            await Put(0, blade);
            await Said("放入 QaRecA:5");
            await bot.Expect<S.ItemBoxSlots>(token, packet => packet.Mode == 2 && packet.Items[0] == blade);
            await Click("@Stop", "不收了");
            await Put(1, stuff);
            await Said("不收 []");
            await bot.Expect<S.ItemBoxSlots>(token, packet => packet.Mode == 2 && packet.Items[1] == stuff);
            await bot.Expect<S.ItemBoxSlots>(token, packet => packet.Mode == 2 && packet.Items[1] == 0);
            await Click("@Go", "又收了");
            await Put(1, stuff);
            await Said("收 [QaMat]");
            await Click("@Look", "都对");

            // 关联格子里的物品、删几个、取回、自动放、退回。
            await Click("@Up", "升了");
            await bot.Expect<S.RefreshItem>(token, packet => packet.Item.UniqueID == blade && packet.Item.AddedStats[Stat.MaxDC] == 5);
            await Click("@Del", "删了");
            await bot.Expect<S.DeleteItem>(token, packet => packet.UniqueID == stuff && packet.Count == 2);
            await Refused("@DelMany");
            await Put(0, 0);
            await Said("取回 [][0]");
            await Click("@Auto", "自动放了");
            await Refused("@Auto");
            await Click("@Back", "退了");

            // 换到没有格子的一页就关掉；一格的用原来的框；编号太大的报错。
            await bot.Ping(token);
            await bot.Select(await OpenGuide(bot, token), "@Plain", token);
            await bot.Expect<S.ItemBoxSlots>(token, packet => packet.Mode == 0);
            await bot.Select(await OpenGuide(bot, token), "@One", token);
            await bot.Expect<S.NPCResponse>(token, packet => packet.Page.Any(line => line.Contains("只有一格，九号开不了。")));
            await bot.Expect<S.ItemBox>(token, packet => packet.Mode == 1);

            // 回收：奖励超上限一件不收；标识、颜色、极品、编号都能挑。
            uint gold = bot.Gold;
            await bot.Select(await OpenGuide(bot, token), "@Rich", token);
            await Task.Delay(500, token);
            await bot.Ping(token);
            Check.That(!bot.HasBuffered<S.Chat>(chat => chat.Message == "QA-OLD:不该到这里") && bot.Bag.Values.Count(item => item.Info?.Name == "QaRecA" || items[..3].Any(old => old.UniqueID == item.UniqueID)) == 3, "奖励超上限还收了东西");
            await ClassicGomPage(bot, "@Pick", token, "收了 1");
            Check.That(!bot.Bag.ContainsKey(blade), "收的不是有标识、有颜色的那一把");
            await ClassicGomPage(bot, "@FlagVar", token, "收了 1"); // 标识写在变量里
            await ClassicGomPage(bot, "@Plenty", token, "收了 1");
            await ClassicGomPage(bot, "@Index", token, "收了 1");
            await ClassicGomPage(bot, "@Index2", token, "收了 1");
            await ClassicGomPage(bot, "@Colour", token, "收了 0");
            await ClassicGomPage(bot, "@White", token, "收了 2");
            await ClassicGomPage(bot, "@Old", token, "收了 1");
            await bot.Ping(token);
            Check.That(bot.Bag.Count == 0 && bot.Gold == gold + 100 + 20 + 14 + 2 + 1, $"回收后包里剩 {bot.Bag.Count} 件，金币 {bot.Gold}，原来 {gold}");
            await ClassicGomPage(bot, "@Bad", token, "报完");

            async Task<uint> OpenBox()
            {
                uint id = await OpenGuide(bot, token);
                await bot.Select(id, "@Box", token);
                var page = await bot.Expect<S.NPCResponse>(token, packet => packet.Page.Any(line => line.Contains("武器")));
                Check.That(!page.Page.Any(line => line.Contains("ITEMBOX")), "标签露给玩家了");
                await bot.Expect<S.ItemBoxSlots>(token, packet => packet.Mode == 1 && packet.Items.Length == 2 && packet.Hint == "只放武器");
                return id;
            }
            async Task Put(byte slot, ulong id)
            {
                await Task.Delay(200, token);
                await bot.Send(new C.ItemBoxSlotPut { Slot = slot, UniqueID = id }, token);
            }
            async Task Said(string text) => await bot.Expect<S.Chat>(token, chat => chat.Message == "QA-OLD:" + text);
            // 直接点这一页上的按钮，框不关。
            async Task Click(string page, string text)
            {
                await Reopen(page);
                await Said(text);
            }
            async Task Refused(string page)
            {
                await Reopen(page);
                await Task.Delay(500, token);
                await bot.Ping(token);
                Check.That(!bot.HasBuffered<S.Chat>(chat => chat.Message is "QA-OLD:不该到这里" or "QA-OLD:自动放了"), page + " 没做成，后面的动作还是跑了");
            }
            async Task Reopen(string page)
            {
                await Task.Delay(300, token);
                await bot.Ping(token);
                await bot.Select(npc, page, token);
                await bot.Expect<S.NPCResponse>(token, packet => packet.Page.Any(line => line.Contains("武器"))); // 每一页最后都回到这一页
            }
        }
        await lab.Stop();
        errors = ClassicGomFixture.VerifyErrors(report, "ClassicGomBag.txt", "@DelMany", "@Auto", "@Rich", "@Plenty");
        await lab.Start(Lab.FirstPort, token, "resume-node");
        using var again = await Join(1, Lab.FirstPort, false, token);
        Check.That(again.Bag.Count == 0, "重新上线后收走的东西回来了");
        await again.Select(await OpenGuide(again, token), "@Box", token);
        await again.Expect<S.Chat>(token, chat => chat.Message == "此物品框需要支持多格的客户端。");
        return "对话标签开出两格的框，放错类型不收，放入、取回跑各自的页，能拒收、能关联改属性、能删几个、能自动放；换页就关；回收按标识、颜色、编号、极品挑得准，奖励超上限一件不收，重新上线后数对；" + errors;
    }
}
