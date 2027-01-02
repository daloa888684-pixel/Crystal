using Server.MirEnvir;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal sealed class EightBoxProfile : FixtureProfile
{
    public override string Name => "eight-boxes";

    public override void World(Envir world)
    {
        var bar = Item(world, "QaEightBar", ItemType.Weapon);
        for (int who = 1; who <= 3; who++)
        {
            var p = Role(world, who, false, 40);
            if (who == 2) p.Equipment[(int)EquipmentSlot.Weapon] = world.CreateFreshItem(bar);
            for (int slot = 0; slot < p.Inventory.Length; slot++)
                p.Inventory[slot] = world.CreateFreshItem(bar);
        }
        var powder = Item(world, "QaEightDust", ItemType.Potion, item => item.StackSize = 10);
        Role(world, 4, false, 40, powder).Inventory[0].Count = 3;
        world.SaveAccounts();
    }

    public override void Scripts()
    {
        string tags = string.Concat(Enumerable.Range(0, 8).Select(i => $"<ITEMBOX:{i}:12:40>"));
        string take = string.Join('\n', Enumerable.Range(1, 8).Select(i => $"TAKEOKITEM BOX{i}"));
        string del = string.Join('\n', Enumerable.Range(0, 8).Select(i => $"DELBOXITEM {i} 1"));
        GuideScript($$"""
            [@Main]
            #SAY
            <六格/@Six> <七格/@Seven> <八格/@Eight> <老写法/@Tags> <门槛/@Gate> <标签门槛/@TagGate>
            <确认/@Take> <奖励错/@Broken> <重复扣/@Twice> <拒绝/@Fail> <错数量/@Short> <老扣法/@Del>
            <按名/@Named> <关联/@Linked> <费用/@Fee>
            <洗炼/@Roll> <核对/@HighRoll> <读数/@Stored> <穿戴位/@Worn>
            [@Worn]
            #ACT
            TAKEGOLD 3
            SETNEWITEMVALUE <$STR(T34)> 7 = 4
            LOCALMESSAGE "QA-WORN" System
            [@HighRoll]
            #ACT
            SETUPGRADEITEM 0
            TAKEGOLD 7
            DELBOXITEM 1 1
            MOVR U705 101 110
            SETNEWITEMVALUE -1 7 = <$STR(U705)>
            UPDATEBOXITEM 0
            [@Stored]
            #ACT
            LOCALMESSAGE "QA-STORED-<$STR(U705)>" System
            [@Roll]
            #ACT
            SETUPGRADEITEM 0
            TAKEGOLD 7
            DELBOXITEM 1 1
            MOVR N25 2 89
            INC N25 2
            SETNEWITEMVALUE <$STR(T33)> 7 = <$STR(N25)>
            UPDATEBOXITEM 0
            LOCALMESSAGE "QA-ITEM-<$STR(N25)>" System
            [@Six]
            #ACT
            OPENMULTIITEMBOX 6
            [@Seven]
            #ACT
            OPENMULTIITEMBOX 7
            [@Eight]
            #ACT
            MOV T33 -1
            MOV T34 武器
            OPENMULTIITEMBOX 8
            [@Gate]
            #ACT
            TAKEGOLD 7
            OPENMULTIITEMBOX 8
            TAKEOKITEM BOX1
            LOCALMESSAGE "QA-EIGHT:误收" System
            [@TagGate]
            #SAY
            {{tags}}
            #ACT
            TAKEGOLD 7
            LOCALMESSAGE "QA-EIGHT:误收" System
            [@Tags]
            #SAY
            放材料{{tags}}<老扣法/@Del> <错数量/@Short> <拒绝/@Fail> <临时数量/@Changed> <部分/@Partial>
            [@Changed]
            #ACT
            TAKEGOLD 7
            MOV U86 4
            DELBOXITEM 7 <$STR(U86)>
            [@Partial]
            #ACT
            MOV U85 1
            TAKEGOLD 7
            DELBOXITEM 7 1
            DELBOXITEM 7 1
            LOCALMESSAGE "QA-EIGHT:部分" System
            [@ItemIntoBox7]
            #ACT
            LOCALMESSAGE "QA-EIGHT:放八" System
            [@ItemOutBox7]
            #ACT
            LOCALMESSAGE "QA-EIGHT:取八" System
            [@Take]
            #ACT
            TAKEGOLD 7
            {{take}}
            GIVEITEM RegressionPotion 1
            LOCALMESSAGE "QA-EIGHT:完成" System
            [@Del]
            #ACT
            TAKEGOLD 7
            {{del}}
            GIVEITEM RegressionPotion 1
            LOCALMESSAGE "QA-EIGHT:完成" System
            [@Broken]
            #ACT
            TAKEGOLD 7
            {{take}}
            GIVEITEM QaMissingReward 1
            [@Twice]
            #ACT
            TAKEOKITEM BOX1
            TAKEOKITEM BOX8
            DELBOXITEM 7 1
            LOCALMESSAGE "QA-EIGHT:误收" System
            [@Short]
            #ACT
            TAKEGOLD 7
            DELBOXITEM 0
            DELBOXITEM 7 2
            LOCALMESSAGE "QA-EIGHT:误收" System
            [@Named]
            #ACT
            TAKE QaEightBar 1
            TAKEOKITEM BOX1
            [@Linked]
            #ACT
            SETUPGRADEITEM 7
            DELLINKITEM
            TAKEOKITEM BOX8
            [@Fee]
            #ACT
            TAKEOKITEM BOX8
            TAKEGOLD 4000000000
            [@Fail]
            #ACT
            CLOSEITEMBOX
            LOCALMESSAGE "QA-EIGHT:退回" System
            """);
    }
}

internal static partial class Scenarios
{
    [Scenario(1618, "付费洗炼共用抽值、材料原件与重新登录")]
    public static async Task<string> PaidElementRoll(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "洗炼核对"));
        const int port = Lab.FirstPort;
        await lab.Start(port, token, "eight-boxes");
        ulong[] ids;
        uint before;
        int rolled;
        using (var bot = await Join(1, port, false, token, uiVersion: C.ClientVersion.EightItemBoxVersion, multiItemBox: true))
        {
            ids = bot.Bag.Keys.Order().ToArray();
            before = bot.Gold;
            async Task Select(string page)
            {
                await OpenBoxTest(bot, "@Eight", 8, token);
                await PutBoxTest(bot, 0, ids[0], token);
                await PutBoxTest(bot, 1, ids[1], token);
                await ClickBoxTest(bot, page, token);
            }
            await Select("@HighRoll");
            await bot.Expect<S.Chat>(token, c => c.Message.Contains("未收取"));
            await ClickBoxTest(bot, "@Stored", token);
            await bot.Expect<S.Chat>(token, c => c.Message == "QA-STORED-0");
            Check.That(bot.Gold == before && bot.Bag.Keys.Order().SequenceEqual(ids) &&
                bot.Bag[ids[0]].AddedStats[Stat.HPRatePercent] == 0, "越界时不应写变量、收费或改动物品");
            await Select("@Roll");
            var msg = await bot.Expect<S.Chat>(token, c => c.Message.StartsWith("QA-ITEM-"));
            await bot.Ping(token);
            rolled = bot.Bag[ids[0]].AddedStats[Stat.HPRatePercent];
            Check.That(rolled is >= 4 and <= 91 && msg.Message == $"QA-ITEM-{rolled}", $"洗炼读数不符，收到 {msg.Message}，装备 {ids[0]} 生命百分比 {rolled}，金币 {before} 到 {bot.Gold}");
            Verify(bot);
        }
        using (var wearer = await Join(2, port, false, token, uiVersion: C.ClientVersion.EightItemBoxVersion, multiItemBox: true))
        {
            var original = wearer.InitialEquipment[(int)EquipmentSlot.Weapon]!.UniqueID;
            var bag = wearer.Bag.Keys.Order().ToArray();
            uint gold = wearer.Gold;
            await OpenBoxTest(wearer, "@Eight", 8, token);
            await ClickBoxTest(wearer, "@Worn", token);
            await wearer.Expect<S.Chat>(token, c => c.Message == "QA-WORN");
            await wearer.Expect<S.RefreshItem>(token, p => p.Item.UniqueID == original && p.Item.AddedStats[Stat.HPRatePercent] == 4);
            Check.That(wearer.Gold == gold - 3 && wearer.Bag.Keys.Order().SequenceEqual(bag), "变量选中身上装备时应正常结算");
        }
        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using var back = await Join(1, port, false, token);
        Verify(back);
        return "越界保留余额、材料和原变量，成功时只收一份，原装备属性与脚本读数和重启后相同";

        void Verify(Bot actor) => Check.That(actor.Gold == before - 7 &&
            actor.Bag.Keys.Order().SequenceEqual(ids.Where(id => id != ids[1])) &&
            actor.Bag[ids[0]].AddedStats[Stat.HPRatePercent] == rolled, "洗炼费用、材料或原装备写回结果有误");
    }

    [Scenario(1568, "旧端六格可用，八格强化先提示更新且不收费")]
    public static async Task<string> BoxLegacyGate(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "强化兼容"));
        await lab.Start(Lab.FirstPort, token, "eight-boxes");
        using var bot = await Join(1, Lab.FirstPort, false, token, uiVersion: C.ClientVersion.EtMailVersion, multiItemBox: true);
        var bag = bot.Bag.Keys.Order().ToArray();
        uint gold = bot.Gold;
        await OpenBoxTest(bot, "@Six", 6, token);
        await PutBoxTest(bot, 0, bag[0], token);
        foreach (string page in new[] { "@Gate", "@TagGate", "@Seven" })
        {
            await ClickBoxTest(bot, page, token);
            await Task.Delay(250, token);
            await bot.Ping(token);
            Check.That(bot.Gold == gold && bot.Bag.Keys.Order().SequenceEqual(bag) &&
                !bot.HasBuffered<S.Chat>(p => p.Message == "QA-EIGHT:误收"), page + " 旧端收费或执行了后续脚本");
            Check.That(!bot.HasBuffered<S.ItemBoxSlots>(p => p.Items.Length > 6), "给旧端发了超长物品框");
            await bot.Expect<S.Chat>(token, p => p.Message.Contains("更新客户端"), 3);
        }
        await OpenBoxTest(bot, "@Six", 6, token);
        return "旧端六格照常开和放，七格、八格和标签页不扣费不扣料，提示更新并清空旧引用";
    }

    [Scenario(1569, "强化框八格逐件核对、满包退回和重开")]
    public static async Task<string> BoxEightCosts(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "八格扣料"));
        const int port = Lab.FirstPort;
        await lab.Start(port, token, "eight-boxes");
        ulong[] items;
        uint gold;
        using (var bot = await Join(1, port, false, token, uiVersion: C.ClientVersion.EightItemBoxVersion, multiItemBox: true))
        {
            items = bot.Bag.Keys.Order().ToArray();
            gold = bot.Gold;
            Check.That(items.Length == bot.InitialInventory.Length, "没有填满背包");
            await OpenBoxTest(bot, "@Seven", 7, token);
            await PutBoxTest(bot, 6, items[6], token);
            await PutBoxTest(bot, 6, 0, token);
            await OpenBoxTest(bot, "@Eight", 8, token);
            for (byte i = 0; i < 7; i++) await PutBoxTest(bot, i, items[i], token);
            await bot.Send(new C.ItemBoxSlotPut { Slot = 7, UniqueID = items[0] }, token);
            await bot.Expect<S.ItemBoxSlots>(token, p => p.Mode == 2 && p.Items[7] == 0 && p.Message.Contains("其他格"));
            await Reject("@Take");
            foreach (string page in new[] { "@Broken", "@Twice", "@Short", "@Named", "@Linked", "@Fee" })
            {
                await OpenBoxTest(bot, "@Eight", 8, token);
                await FillBoxTest(bot, items, token);
                await Reject(page);
            }
            await OpenBoxTest(bot, "@Eight", 8, token);
            await FillBoxTest(bot, items, token);
            await ClickBoxTest(bot, "@Fail", token);
            await bot.Expect<S.Chat>(token, p => p.Message == "QA-EIGHT:退回");
            await bot.Expect<S.ItemBoxSlots>(token, p => p.Mode == 0);
            Whole("主动退回");
            await OpenBoxTest(bot, "@Eight", 8, token);
            await FillBoxTest(bot, items, token);
            await bot.Send(new C.ItemBoxSlotPut { Close = true }, token);
            await OpenBoxTest(bot, "@Eight", 8, token);
            Whole("关框");
            await FillBoxTest(bot, items, token);
            await ClickBoxTest(bot, "@Take", token);
            await CheckEightPaid(bot, items, gold, token);

            void Whole(string step) => Check.That(bot.Gold == gold && bot.Bag.Keys.Order().SequenceEqual(items) &&
                !bot.HasBuffered<S.DeleteItem>(_ => true) && !bot.HasBuffered<S.GainedItem>(_ => true) &&
                !bot.HasBuffered<S.Chat>(p => p.Message is "QA-EIGHT:完成" or "QA-EIGHT:误收"), step + " 钱物不符");

            async Task Reject(string page)
            {
                await ClickBoxTest(bot, page, token);
                await bot.Expect<S.ItemBoxSlots>(token, p => p.Mode == 0 || p.Items.All(id => id == 0), 4);
                await bot.Ping(token);
                Whole(page);
            }
        }
        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using var again = await Join(1, port, false, token);
        SavedEight(again, items, gold);
        return "七格取回、重复编号、缺末格、无效奖励、混扣同件、叠数不足、满包退回和关窗均无损，八件各扣一次，重开只得一份奖励";
    }

    [Scenario(1570, "老式八格放取回调、掉线和断电重开")]
    public static async Task<string> BoxEightRecovery(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "八格断电"));
        const int port = Lab.FirstPort;
        await lab.Start(port, token, "eight-boxes");
        var before = new Dictionary<int, (uint Gold, ulong[] Ids)>();
        async Task<Bot> Enter(int who)
        {
            var bot = await Join(who, port, false, token, uiVersion: C.ClientVersion.EightItemBoxVersion, multiItemBox: true);
            before[who] = (bot.Gold, bot.Bag.Keys.Order().ToArray());
            return bot;
        }

        using (var gone = await Enter(1))
        {
            await OpenBoxTest(gone, "@Tags", 8, token);
            await FillBoxTest(gone, before[1].Ids, token);
            await gone.Expect<S.Chat>(token, p => p.Message == "QA-EIGHT:放八");
            await PutBoxTest(gone, 7, 0, token);
            await gone.Expect<S.Chat>(token, p => p.Message == "QA-EIGHT:取八");
            await PutBoxTest(gone, 7, before[1].Ids[7], token);
        } // 关连接，不发关窗包

        using (var paid = await Enter(2))
        using (var pending = await Enter(3))
        {
            uint npc = await OpenBoxTest(paid, "@Tags", 8, token);
            await FillBoxTest(paid, before[2].Ids, token);
            await paid.Expect<S.Chat>(token, p => p.Message == "QA-EIGHT:放八");
            await paid.Select(npc, "@Del", token);
            await CheckEightPaid(paid, before[2].Ids, before[2].Gold, token);
            await OpenBoxTest(pending, "@Eight", 8, token);
            await FillBoxTest(pending, before[3].Ids, token);
            await lab.RequestConfiguration(port, "eight-save", "QA-EIGHT-SAVED", token);
            await lab.PowerOff(port, token);
        }
        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        var seen = new HashSet<ulong>();
        foreach (int who in before.Keys)
        {
            using var back = await Join(who, port, false, token, uiVersion: C.ClientVersion.EightItemBoxVersion, multiItemBox: true);
            var (gold, ids) = before[who];
            if (who == 2) SavedEight(back, ids, gold);
            else Check.That(back.Gold == gold && back.Bag.Keys.Order().SequenceEqual(ids), $"第 {who} 人重开后材料或金币变了");
            foreach (var item in back.InitialInventory.OfType<UserItem>())
                Check.That(seen.Add(item.UniqueID) && item.Count == 1, "重开后编号重复或堆叠数量有误");
            await OpenBoxTest(back, "@Eight", 8, token);
        }
        return "第八格放取触发均到达，三人逐件查编号和余额，掉线和未确认的原样保留，已确认的扣八得一，断电后框内无旧引用";
    }

    [Scenario(1571, "强化结算存盘失败后整笔回退并重试")]
    public static async Task<string> BoxEightInterrupted(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "八格回退"));
        const int port = Lab.FirstPort;
        await lab.Start(port, token, "eight-boxes");
        ulong[] items;
        uint gold;
        using (var bot = await Join(1, port, false, token, uiVersion: C.ClientVersion.EightItemBoxVersion, multiItemBox: true))
        {
            items = bot.Bag.Keys.Order().ToArray();
            gold = bot.Gold;
            await OpenBoxTest(bot, "@Eight", 8, token);
            await FillBoxTest(bot, items, token);
            using var hold = HoldVariableBatchFile(Path.Combine(lab.NodeDirectory(port), Envir.AccountPath));
            await ClickBoxTest(bot, "@Take", token);
            await CheckEightPaid(bot, items, gold, token);
            await lab.RequestConfiguration(port, "eight-save", "QA-EIGHT-BLOCKED", token);
            await lab.PowerOff(port, token);
        }
        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using (var back = await Join(1, port, false, token, uiVersion: C.ClientVersion.EightItemBoxVersion, multiItemBox: true))
        {
            Check.That(back.Gold == gold && back.Bag.Keys.Order().SequenceEqual(items), "存盘受阻后只保存了半笔强化");
            await OpenBoxTest(back, "@Eight", 8, token);
            await FillBoxTest(back, items, token);
            await ClickBoxTest(back, "@Take", token);
            await CheckEightPaid(back, items, gold, token);
        }
        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using var last = await Join(1, port, false, token);
        SavedEight(last, items, gold);
        return "阻止写入本轮账号后断电，原编号和金币全回，成品没有多出。再办一次后重开只扣八件和一笔费用，只有一份成品";
    }

    [Scenario(1578, "强化叠放材料按原编号和实际数量结算")]
    public static async Task<string> BoxStackCounts(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "强化叠数"));
        const int port = Lab.FirstPort;
        await lab.Start(port, token, "eight-boxes");
        ulong stack;
        uint gold;
        using (var bot = await Join(4, port, false, token, uiVersion: C.ClientVersion.EightItemBoxVersion, multiItemBox: true))
        {
            stack = bot.Bag.Values.Single(i => i.Count == 3).UniqueID;
            gold = bot.Gold;
            uint npc = await OpenBoxTest(bot, "@Tags", 8, token);
            await PutBoxTest(bot, 7, stack, token);
            await bot.Expect<S.Chat>(token, p => p.Message == "QA-EIGHT:放八");
            await bot.Select(npc, "@Changed", token);
            await Task.Delay(250, token);
            await bot.Ping(token);
            Check.That(bot.Gold == gold && bot.Bag[stack].Count == 3 && !bot.HasBuffered<S.DeleteItem>(_ => true),
                "扣料数量在同一段里被改大，前面的费用没有保留");
            await bot.Expect<S.ItemBoxSlots>(token, p => p.Mode == 0, 4);

            npc = await OpenBoxTest(bot, "@Tags", 8, token);
            await PutBoxTest(bot, 7, stack, token);
            await bot.Expect<S.Chat>(token, p => p.Message == "QA-EIGHT:放八");
            await bot.Select(npc, "@Partial", token);
            await bot.Expect<S.Chat>(token, p => p.Message == "QA-EIGHT:部分");
            for (int i = 0; i < 2; i++) await bot.Expect<S.DeleteItem>(token, p => p.UniqueID == stack && p.Count == 1);
            Check.That(bot.Bag[stack].Count == 1 && bot.Gold == gold - 7, "两次分扣后余额或剩余件数不符");
        }
        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using var back = await Join(4, port, false, token);
        Check.That(back.Bag.Count == 1 && back.Bag[stack].Count == 1 && back.Gold == gold - 7, "重登后剩余堆叠不对");
        return "第八格分两次各收一件，余一件原号保留。数量变化时不先收费，重登余额与数量相符";
    }

    private static async Task<uint> ClickBoxTest(Bot bot, string page, CancellationToken token)
    {
        await Task.Delay(220, token);
        uint npc = await OpenGuide(bot, token);
        await bot.Select(npc, page, token);
        return npc;
    }

    private static async Task<uint> OpenBoxTest(Bot bot, string page, int count, CancellationToken token)
    {
        uint npc = await ClickBoxTest(bot, page, token);
        var state = await bot.Expect<S.ItemBoxSlots>(token, p => p.Mode == 1, 4);
        Check.That(state.Items.SequenceEqual(new ulong[count]), $"{page} 应开 {count} 个空格，实际 {state.Items.Length} 格");
        return npc;
    }

    private static async Task PutBoxTest(Bot bot, byte slot, ulong id, CancellationToken token)
    {
        await bot.Send(new C.ItemBoxSlotPut { Slot = slot, UniqueID = id }, token);
        var state = await bot.Expect<S.ItemBoxSlots>(token, p => p.Mode == 2);
        Check.That(state.Items.Length > slot && state.Items[slot] == id && state.Message.Length == 0,
            $"第 {slot + 1} 格没有收到预期编号 {id}，{state.Message}");
    }

    private static async Task FillBoxTest(Bot bot, ulong[] items, CancellationToken token)
    {
        for (byte i = 0; i < 8; i++) await PutBoxTest(bot, i, items[i], token);
    }

    private static async Task CheckEightPaid(Bot bot, ulong[] items, uint gold, CancellationToken token)
    {
        await bot.Expect<S.Chat>(token, p => p.Message == "QA-EIGHT:完成");
        foreach (ulong id in items[..8]) await bot.Expect<S.DeleteItem>(token, p => p.UniqueID == id && p.Count == 1);
        await bot.Expect<S.GainedItem>(token, p => p.Item.ItemIndex == Fixture.Potion && p.Item.Count == 1);
        await bot.Ping(token);
        SavedEight(bot, items, gold);
        Check.That(!bot.HasBuffered<S.DeleteItem>(_ => true) && !bot.HasBuffered<S.GainedItem>(_ => true), "重复发放或收取");
    }

    private static void SavedEight(Bot bot, ulong[] items, uint gold)
    {
        Check.That(bot.Gold == gold - 7 && bot.Bag.Count == items.Length - 7 &&
            bot.Bag.Values.Count(item => item.ItemIndex == Fixture.Potion && item.Count == 1) == 1 &&
            bot.Bag.Values.Where(item => item.ItemIndex != Fixture.Potion).Select(item => item.UniqueID).Order().SequenceEqual(items[8..]),
            "重读余额、奖励或剩余材料编号不符");
    }
}