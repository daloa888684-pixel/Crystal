using Server;
using Server.MirEnvir;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal sealed class CustomSetsProfile : FixtureProfile
{
    public override string Name => "custom-sets";

    //第 2 行起依次是：3 件档、6 件档、只有触发没有属性、五种坏行、数据库里没有的物品、凑不齐的一档
    public static readonly string[] Lines =
    [
        "; 验收套装",
        "0\t圣战套装\t3\t验收圣战头盔|验收圣战项链|验收圣战手镯|验收圣战戒指\t攻击:0-2",
        "0\t圣战套装\t6\t验收圣战头盔|验收圣战项链|验收圣战手镯|验收圣战戒指\t攻击:1-5|生命:100",
        "300 双戒 2 验收圣战戒指 无",
        "壹\t坏编号\t2\t验收圣战头盔\t生命:1",
        "5\t坏件数\t0\t验收圣战头盔\t生命:1",
        "6\t少一列\t2",
        "7\t坏属性\t2\t验收圣战头盔|验收圣战项链\t没这属性:5",
        "0\t重复档\t3\t验收圣战头盔|验收圣战项链|验收圣战手镯\t生命:9",
        "8\t缺物品\t2\t验收圣战头盔|不存在的头盔|验收圣战项链\t魔力:30",
        "9\t凑不齐\t5\t验收圣战头盔|验收圣战手镯\t生命:1",
        "10\t太大\t1\t验收圣战头盔\t生命:2100000000",
        "11\t太大范围\t1\t验收圣战头盔\t攻击:2100000000-2147483647",
    ];

    public override void Config() => File.WriteAllLines("Configs/CustomSets.txt", Lines);

    public override void World(Envir world)
    {
        ItemInfo helmet = Item(world, "验收圣战头盔", ItemType.Helmet), necklace = Item(world, "验收圣战项链", ItemType.Necklace),
            bracelet = Item(world, "验收圣战手镯", ItemType.Bracelet), ring = Item(world, "验收圣战戒指", ItemType.Ring);
        Role(world, 1, false, 30, helmet, necklace, bracelet, bracelet, ring, ring);
        Role(world, 2, true, 30);
        world.SaveAccounts();
    }

    public override void Scripts() => DefaultScript(string.Concat(new[] { 0, 8, 300 }.Select(id =>
        $"[@GroupItemOn{id}]\n#ACT\nLOCALMESSAGE \"QA-ON-<$SETID>-<$SETNAME>-<$SETCOUNT>\" System\n\n" +
        $"[@GroupItemOff{id}]\n#ACT\nLOCALMESSAGE \"QA-OFF-<$SETID>-<$SETNAME>-<$SETCOUNT>\" System\n\n")));
}

internal static partial class Scenarios
{
    [Scenario(300, "自定义套装：分档、双戒双镯、触发、提示框、坏行、重登和重载")]
    public static async Task<string> CustomSets(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        string folder = Path.Combine(evidence, "自定义套装");
        await using var lab = new Lab(root, folder);
        await lab.Start(port, token, "custom-sets");
        string config = Path.Combine(lab.NodeDirectory(port), "Configs", "CustomSets.txt");
        ulong[] ids;
        EquipmentSlot[] slots = [EquipmentSlot.Helmet, EquipmentSlot.Necklace, EquipmentSlot.BraceletL, EquipmentSlot.BraceletR, EquipmentSlot.RingL, EquipmentSlot.RingR];
        using (var player = await Join(1, port, false, token, customTooltip: true))
        {
            ids = player.InitialInventory.Where(i => i != null).Select(i => i!.UniqueID).ToArray();
            Check.That(ids.Length == 6, "角色背包物品数不对");

            await PutOn(player, 0);
            await PutOn(player, 1);
            await Says(player, "QA-ON-8-缺物品-2");
            await Stats(player, mp: 30, minDc: 0, maxDc: 0, hp: 0);
            await PutOn(player, 2);
            await Says(player, "QA-ON-0-圣战套装-3");
            await Stats(player, mp: 30, minDc: 0, maxDc: 2, hp: 0);
            await PutOn(player, 3);
            await PutOn(player, 4);
            await PutOn(player, 5);
            await Says(player, "QA-ON-300-双戒-2");
            await Stats(player, mp: 30, minDc: 1, maxDc: 5, hp: 100);
            Check.That(!player.HasBuffered<S.Chat>(c => c.Message.StartsWith("QA-ON-0", StringComparison.Ordinal)), "升到 6 件档又触发了一次");

            string tip = await Tip(player, ids[0]);
            Check.That(tip.Contains("◆圣战套装（6/6）\n●验收圣战头盔\n●验收圣战项链\n●验收圣战手镯\n●验收圣战戒指\n○3件：攻击 0-2\n●6件：攻击 1-5，生命 +100"), "提示框不对：" + tip);
            Check.That(tip.Contains("◆缺物品（2/2）\n●验收圣战头盔\n○不存在的头盔"), "提示框没列出第二套：" + tip);

            await TakeOff(player, 5);
            await Says(player, "QA-OFF-300-双戒-0");
            await Stats(player, mp: 30, minDc: 0, maxDc: 2, hp: 0);
            tip = await Tip(player, ids[0]);
            Check.That(tip.Contains("◆圣战套装（5/6）") && tip.Contains("●3件") && tip.Contains("○6件"), "脱一件后提示框没变：" + tip);
        }

        await lab.Stop();
        var log = File.ReadAllText(Path.Combine(folder, $"server-{port}.log"));
        foreach (string expected in new[] { "第 5 行没用上，编号要写", "第 6 行没用上，需要几件要写", "第 7 行没用上，要写 4 或 5 列",
            "第 8 行没用上，属性“没这属性:5”", "第 9 行没用上，编号 0 的 3 件档在第 2 行写过了", "第 10 行的物品“不存在的头盔”数据库里没有",
            "第 11 行要凑 5 件，列出的物品最多只能戴 3 件",
            "第 12 行没用上，属性“生命:2100000000”太大", "第 13 行没用上，属性“攻击:2100000000-2147483647”太大", "自定义套装已加载：4 套" })
            Check.That(log.Contains(expected), "日志里没有：" + expected);

        await lab.Start(port, token, "resume-node");
        using var again = await Join(1, port, false, token, customTooltip: true);
        await Stats(again, mp: 30, minDc: 0, maxDc: 2, hp: 0);
        await again.Ping(token);
        Check.That(!again.HasBuffered<S.Chat>(IsSet), "重新登录把已经凑齐的套装又触发了一遍");

        using var admin = await Join(2, port, false, token);
        File.WriteAllLines(config, ["0\t新套装\t5\t验收圣战头盔|验收圣战项链|验收圣战手镯|验收圣战戒指\t道术:3-7"]);
        await again.Chat("@重载套装", token);
        await again.Ping(token);
        Check.That(!again.HasBuffered<S.CustomItemTooltipInfo>(p => p.EquipmentSetStats?[Stat.MaxSC] == 7), "普通角色也能重载");
        await admin.Chat("@重载套装", token);
        await admin.Expect<S.Chat>(token, c => c.Message.StartsWith("自定义套装已重载，共 1 套", StringComparison.Ordinal));
        await Says(again, "QA-OFF-8-缺物品-0");
        await again.Expect<S.CustomItemTooltipInfo>(token, p => p.EquipmentSetStats is { } s && s[Stat.MinSC] == 3 && s[Stat.MaxSC] == 7 &&
            s[Stat.MaxDC] == 0 && s[Stat.MP] == 0);
        Check.That((await Tip(again, ids[0])).StartsWith("◆新套装（5/5）", StringComparison.Ordinal), "重载后提示框还是旧的");
        File.WriteAllText(config, new string(';', 20 << 20)); //大到不肯读，和文件被占用走的是同一条路
        await admin.Chat("@重载套装", token);
        await admin.Expect<S.Chat>(token, c => c.Message.StartsWith("CustomSets.txt 没读成，还在用原来的套装", StringComparison.Ordinal));
        return "3 件和 6 件两档只算最高档；两只手镯、两枚戒指各算两件；凑齐拆散各触发一次；五种坏行只跳过自己并写明行号原因；重登不重复触发；GM 重载马上生效";

        async Task PutOn(Bot bot, int i)
        {
            await bot.Send(new C.EquipItem { Grid = MirGridType.Inventory, To = (int)slots[i], UniqueID = ids[i] }, token);
            await bot.Expect<S.EquipItem>(token, p => p.UniqueID == ids[i] && p.Success);
        }
        async Task TakeOff(Bot bot, int i)
        {
            await bot.Send(new C.RemoveItem { Grid = MirGridType.Inventory, To = i, UniqueID = ids[i] }, token);
            await bot.Expect<S.RemoveItem>(token, p => p.UniqueID == ids[i] && p.Success);
        }
        async Task Says(Bot bot, string text) => await bot.Expect<S.Chat>(token, c => c.Message == text);
        async Task Stats(Bot bot, int mp, int minDc, int maxDc, int hp) =>
            await bot.Expect<S.CustomItemTooltipInfo>(token, p => p.ItemId == 0 && p.EquipmentSetStats is { } s &&
                s[Stat.MP] == mp && s[Stat.MinDC] == minDc && s[Stat.MaxDC] == maxDc && s[Stat.HP] == hp);
        async Task<string> Tip(Bot bot, ulong id)
        {
            await Task.Delay(60, token);
            await bot.Send(new C.RequestCustomItemTooltip { ItemId = id }, token);
            return (await bot.Expect<S.CustomItemTooltipInfo>(token, p => p.ItemId == id)).Tooltip.Notes;
        }
        static bool IsSet(S.Chat packet) => packet.Message.StartsWith("QA-O", StringComparison.Ordinal);
    }
}

internal sealed class CustomSetsExtremeProfile : FixtureProfile
{
    public override string Name => "custom-sets-extreme";

    public override void Config() => File.WriteAllLines("Configs/CustomSets.txt",
    [
        "1\t扣光\t1\t验收圣战头盔\t生命:-100000000|魔力:-100000000|敏捷:-100000000|准确:-100000000|魔法躲避:-100000000|毒物躲避:-100000000|防御:0-100000000",
        "2\t加满\t1\t验收圣战项链\t生命:100000000|攻击:100000000-100000000|防御:100000000-100000000|魔御:100000000-100000000|敏捷:-100000000",
        .. Enumerable.Range(20, 30).Select(id => $"{id}\t叠加{id}\t1\t验收圣战手镯\t生命:100000000|攻击:100000000-100000000|防御:100000000-100000000"),
        "3\t散套\t1\t验收圣战戒指\t无",
    ]);

    public override void World(Envir world)
    {
        ItemInfo helmet = Item(world, "验收圣战头盔", ItemType.Helmet), necklace = Item(world, "验收圣战项链", ItemType.Necklace),
            bracelet = Item(world, "验收圣战手镯", ItemType.Bracelet), ring = Item(world, "验收圣战戒指", ItemType.Ring);
        Role(world, 1, false, 30, helmet, necklace, bracelet, ring);
        Role(world, 2, true, 30, necklace);
        world.SaveAccounts();
    }

    public override void Scripts()
    {
        DefaultScript("[@GroupItemOn3]\n#ACT\nMOV U1 1\nINC U2 1\n\n[@GroupItemOff3]\n#ACT\nMOV U1 7\nDEC U2 1\nGOTO @拆奖\n\n[@拆奖]\n#ACT\nINC U3 1\n\n");
        GuideScript("[@Main]\n#SAY\n<看/@Look> <数/@Count> <清/@Zero>\n\n[@Look]\n#ACT\nLOCALMESSAGE \"QA-U1-<$STR(U1)>\" System\n\n[@Count]\n#ACT\nLOCALMESSAGE \"QA-数-<$STR(U2)>-<$STR(U3)>\" System\n\n[@Zero]\n#ACT\nMOV U2 0\nMOV U3 0\nLOCALMESSAGE \"QA-数-清\" System\n\n");
    }
}

internal static partial class Scenarios
{
    [Scenario(308, "自定义套装：写到极大极小不停服，下线前先跑完触发")]
    public static async Task<string> CustomSetsExtreme(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "自定义套装极端数值"));
        await lab.Start(port, token, "custom-sets-extreme");
        EquipmentSlot[] slots = [EquipmentSlot.Helmet, EquipmentSlot.Necklace, EquipmentSlot.BraceletL, EquipmentSlot.RingL];
        ulong[] ids;
        using var other = await Join(2, port, false, token);
        ulong charm = other.InitialInventory.Where(i => i != null).Select(i => i!.UniqueID).First();
        using (var player = await Join(1, port, false, token))
        {
            ids = player.InitialInventory.Where(i => i != null).Select(i => i!.UniqueID).Take(4).ToArray();
            await Wear(player, ids[0], slots[0]);
            await player.Ping(token);
        }

        //穿着“扣光”的套装上线，再挨打：生命上限压到 1，敏捷不出负数
        using (var player = await Join(1, port, false, token))
        {
            await player.Ping(token);
            await player.Chat("@GAMEMASTER", token);
            await player.Ping(token);
            await Place(other, 19, 18, token);
            await Place(player, 20, 18, token);
            await other.Send(new C.ChangeAMode { Mode = AttackMode.All }, token);
            for (int i = 0; i < 4; i++)
            {
                await Swing(other, MirDirection.Right, token);
                await Task.Delay(1400, token);
            }
            await other.Ping(token);
        }

        //三十套一起加到顶，也穿得上、打得动、上得了线
        using (var player = await Join(1, port, false, token))
        {
            if (player.InitialEquipment?[(int)EquipmentSlot.Helmet] != null)
            {
                await player.Send(new C.RemoveItem { Grid = MirGridType.Inventory, To = 0, UniqueID = ids[0] }, token);
                await player.Expect<S.RemoveItem>(token, p => p.UniqueID == ids[0]);
            }
            await player.Send(new C.TownRevive(), token);
            for (int i = 1; i < 4; i++) await Wear(player, ids[i], slots[i]);
            await player.Ping(token);
            await Wear(other, charm, EquipmentSlot.Necklace);
            await Swing(player, MirDirection.Right, token);
            await player.Ping(token);
        }

        using (var player = await Join(1, port, false, token))
        {
            await Look(player, 1);
            //脱下和断线挤在一起，拆散页也要跑
            await player.Send(new C.RemoveItem { Grid = MirGridType.Inventory, To = 3, UniqueID = ids[3] }, token);
            await player.Send(new C.Disconnect(), token);
            await Task.Delay(500, token);
        }
        using var again = await Join(1, port, false, token);
        await Look(again, 7);

        //一口气脱穿五十次再断线：排了一百多条触发，一条都不能少，跳去的页也要跑
        const int times = 50;
        await Tell(again, "@Zero", "清");
        await again.Send(new C.EquipItem { Grid = MirGridType.Inventory, To = (int)slots[3], UniqueID = ids[3] }, token);
        for (int i = 0; i < times; i++)
        {
            await again.Send(new C.RemoveItem { Grid = MirGridType.Inventory, To = 3, UniqueID = ids[3] }, token);
            await again.Send(new C.EquipItem { Grid = MirGridType.Inventory, To = (int)slots[3], UniqueID = ids[3] }, token);
        }
        await again.Send(new C.RemoveItem { Grid = MirGridType.Inventory, To = 3, UniqueID = ids[3] }, token);
        await again.Send(new C.Disconnect(), token);
        await Task.Delay(1000, token);
        using var last = await Join(1, port, false, token);
        await Tell(last, "@Count", $"0-{times + 1}");
        await last.Ping(token);
        await other.Ping(token);
        return "扣到底时生命上限留 1，穿着重登和挨打都不停服；三十多套叠到顶也不溢出；脱装备和断线同时发，拆散页照样执行；连着脱穿五十次再断线，一百多条触发和跳去的页一条不少";

        async Task Tell(Bot bot, string page, string expected)
        {
            await bot.Select(await OpenGuide(bot, token), page, token);
            var reply = await bot.Expect<S.Chat>(token, c => c.Message.StartsWith("QA-数-", StringComparison.Ordinal));
            Check.That(reply.Message == "QA-数-" + expected, $"应为 {expected}，实际 {reply.Message}");
        }

        async Task Look(Bot bot, int expected)
        {
            await bot.Select(await OpenGuide(bot, token), "@Look", token);
            var reply = await bot.Expect<S.Chat>(token, c => c.Message.StartsWith("QA-U1-", StringComparison.Ordinal));
            Check.That(reply.Message == "QA-U1-" + expected, $"变量应为 {expected}，实际 {reply.Message}");
        }

        async Task Wear(Bot bot, ulong id, EquipmentSlot slot)
        {
            await bot.Send(new C.EquipItem { Grid = MirGridType.Inventory, To = (int)slot, UniqueID = id }, token);
            await bot.Expect<S.EquipItem>(token, p => p.UniqueID == id && p.Success);
        }
    }
}
