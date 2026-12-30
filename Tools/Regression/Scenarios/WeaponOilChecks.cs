using System.Drawing;
using Server;
using Server.MirEnvir;
using S = ServerPackets;

namespace Regression;

internal sealed class WeaponOilFixture : FixtureProfile
{
    public override string Name => "weapon-oils";
    internal const string Tip = "Repairs equipped weapons durability to maximum.";

    public override void World(Envir world)
    {
        world.ItemIndex = 706;
        ItemInfo Oil(string name, string tip, short shape = 0) => Item(world, name, ItemType.Scroll, i =>
        {
            i.Shape = shape;
            i.StackSize = 5;
            i.ToolTip = tip;
        });
        var first = Oil("战神油[707]", Tip);
        var second = Oil("战神油[708]", Tip);
        var custom = Oil("自制卷", "将装备中的武器耐久修满。");
        var other = Oil("外来卷", "特殊用途", 27);
        var invite = Oil("待核邀请", "邀请", 26);
        var normal = Oil("普通修理油", "修复武器，损失部分耐久上限", 4);
        var town = Oil("试用回城卷", "回城", 1);
        var shortBlade = Item(world, "验收短刀", ItemType.Weapon, i => i.Durability = 14000);
        var longBlade = Item(world, "验收长刀", ItemType.Weapon, i => i.Durability = 35000);
        var blocked = Item(world, "验收禁修", ItemType.Weapon, i =>
        {
            i.Durability = 14000;
            i.Bind = BindMode.NoSRepair;
        });

        for (int id = 1; id <= 10; id++)
        {
            var role = Role(world, id, false, 40, id switch
            {
                2 or 4 => second, 6 => custom, 7 => other, 8 => normal, 9 => town, 10 => invite, _ => first
            });
            role.BindLocation = new Point(15, 15);
            if (id == 2) role.Inventory[0].Count = 2;
            if (id == 3) continue;
            var weapon = world.CreateFreshItem(id == 2 ? longBlade : id == 5 ? blocked : shortBlade);
            if (id != 4) weapon.CurrentDura = (ushort)(id == 2 ? 14511 : 3289);
            role.Equipment[(int)EquipmentSlot.Weapon] = weapon;
        }
    }
}

internal static partial class Scenarios
{
    private static UserItem? OilWeapon(Bot bot) => bot.InitialEquipment[(int)EquipmentSlot.Weapon];

    private static async Task<(ulong Oil, ulong Weapon)> VerifyOilUse(Bot bot, int id, CancellationToken token)
    {
        var oil = bot.Bag.Values.Single();
        var blade = OilWeapon(bot);
        int count = oil.Count;
        uint coins = bot.Gold;
        bool use = id is 1 or 2 or 8 or 9;
        var before = (bot.MapFile, bot.Location);
        await bot.Use(oil.UniqueID, token);
        var result = await bot.Expect<S.UseItem>(token, p => p.UniqueID == oil.UniqueID);
        await bot.Ping(token);
        Check.That(result.Success == use && (bot.Bag.GetValueOrDefault(oil.UniqueID)?.Count ?? 0) == count - (use ? 1 : 0)
            && coins == bot.Gold, $"角色 {id} 的用油结果、原物数量或余额不符");
        if (id == 9) Check.That(bot.Location == new Point(15, 15), "正常回城卷没有按绑定点回城");
        else Check.That((bot.MapFile, bot.Location) == before, $"角色 {id} 用油时位置不应改变");
        if (id is 1 or 2 or 8)
        {
            ushort cap = (ushort)(id == 8 ? 13834 : id == 1 ? 14000 : 35000);
            Check.That(bot.Items[oil.ItemIndex].Shape == (id == 8 ? 4 : 5) && blade != null &&
                bot.HasBuffered<S.ItemRepaired>(p => p.UniqueID == blade.UniqueID && p.MaxDura == cap && p.CurrentDura == (id == 8 ? 8289 : cap)),
                $"角色 {id} 的客户端用途、武器原编号、修后耐久或上限不符");
        }
        else Check.That(!bot.HasBuffered<S.ItemRepaired>(_ => true), "不应修武器");
        return (oil.UniqueID, blade?.UniqueID ?? 0);
    }

    private static void CheckSavedOil(Bot bot, int id, (ulong Oil, ulong Weapon) prior)
    {
        var blade = OilWeapon(bot);
        int remaining = id is 1 or 8 or 9 ? 0 : 1;
        ushort cap = (ushort)(id == 2 ? 35000 : id == 8 ? 13834 : 14000);
        ushort current = (ushort)(id == 8 ? 8289 : id is 1 or 2 or 4 ? cap : 3289);
        Check.That(bot.Gold == Fixture.StartingGold && bot.Bag.Count == remaining &&
            (remaining == 0 || bot.Bag.GetValueOrDefault(prior.Oil)?.Count == remaining), $"角色 {id} 重登后用油数量或原编号不符");
        Check.That(id == 3 ? blade == null : blade?.UniqueID == prior.Weapon && blade.MaxDura == cap &&
            blade.CurrentDura == current, $"角色 {id} 重登后武器或耐久不符");
    }

    [Scenario(1581, "战神油按原武器修满，普通修理和回城各走原用途")]
    public static async Task<string> VerifyWeaponOils(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, evidence);
        await lab.Start(port, token, "weapon-oils");
        var prior = new Dictionary<int, (ulong Oil, ulong Weapon)>();
        for (int id = 1; id <= 9; id++)
        {
            using var bot = await Join(id, port, false, token);
            prior[id] = await VerifyOilUse(bot, id, token);
        }
        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        foreach (var (id, items) in prior)
        {
            using var back = await Join(id, port, false, token);
            CheckSavedOil(back, id, items);
        }
        return "两种耐久上限、单瓶及叠放、无武器、已满、禁修、说明冲突、未支持用途、普通修理和回城均核对原件、位置及重登结果";
    }

    [Scenario(1582, "武器修满与用油同批保存，写入受阻后可重试")]
    public static async Task<string> SaveWeaponOil(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, evidence);
        await lab.Start(port, token, "weapon-oils");
        (ulong Oil, ulong Weapon) before;
        using (var bot = await Join(2, port, false, token))
        {
            using var hold = HoldVariableBatchFile(Path.Combine(lab.NodeDirectory(port), Envir.AccountPath));
            before = await VerifyOilUse(bot, 2, token);
            await lab.RequestConfiguration(port, "oil-save", "QA-OIL-BLOCKED", token);
            await lab.PowerOff(port, token);
        }
        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using (var again = await Join(2, port, false, token))
        {
            Check.That(again.Bag.GetValueOrDefault(before.Oil)?.Count == 2 && OilWeapon(again)?.UniqueID == before.Weapon &&
                OilWeapon(again)?.CurrentDura == 14511, "报警后应读回上次完整的武器和油");
            Check.That(await VerifyOilUse(again, 2, token) == before, "重试时原物编号不符");
        }
        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using var back = await Join(2, port, false, token);
        CheckSavedOil(back, 2, before);
        return "写入受阻后断电，旧耐久和两瓶油一起恢复，重试后再读只有一瓶，原武器耐久已满";
    }


    [Scenario(1583, "卷轴修理用途核对、热加载与原库读回")]
    public static async Task<string> RepairOils(string root, string evidence, CancellationToken token)
    {
        string report = Path.Combine(evidence, "武器修满");
        await using var lab = new Lab(root, report);
        await lab.Start(Lab.FirstPort, token, "storage-RepairOils");
        return File.ReadAllText(Path.Combine(report, "检查.txt"));
    }

    internal static void RulesRepairOils(Envir world, string report)
    {
        const string tip = WeaponOilFixture.Tip;
        void Add(int index, string name, string text, short shape = 0, ItemType type = ItemType.Scroll) =>
            world.ItemInfoList.Add(new ItemInfo { Index = index, Name = name, Type = type, Shape = shape, ToolTip = text });
        Add(707, "战神油[707]", tip);
        Add(708, "战神油[708]", tip);
        Add(709, "外来油", "将装备中的武器耐久修满。");
        Add(710, "同文异类", tip, type: ItemType.Potion);
        Add(711, "修理油", "修复武器，损失部分耐久上限", 4);
        Add(712, "本就正确", tip, 5);
        Add(713, "错位", tip, 4);
        Add(714, "回城", "回城卷", 1);
        Add(715, "别的东西", "无法将武器耐久修满。");
        Add(716, "自制", "修复武器耐久。", 2);
        world.ItemIndex = 716;
        var log = MessageQueue.Instance.MessageLog;
        world.SaveDB();
        var raw = File.ReadAllBytes(Envir.DatabasePath);
        log.Clear();
        Check.That(world.LoadDB() && File.ReadAllBytes(Envir.DatabasePath).SequenceEqual(raw), "加载改动了磁盘原库");
        ItemInfo Find(int id) => world.ItemInfoList.Single(i => i.Index == id);
        void Verify(int id, int oldShape, int shape, int warnings)
        {
            Check.That(Find(id).Shape == shape, $"物品 {id} 用途错误");
            var lines = log.Where(line => line.Contains("Server.MirDB") && line.Contains($"物品编号 {id} ") && line.Contains("用途")).ToList();
            Check.That(lines.Count == warnings && lines.All(line => line.Contains($"用途 {oldShape}")), $"物品 {id} 的用途提示不符");
        }
        Verify(707, 0, 5, 1);
        Verify(708, 0, 5, 1);
        Verify(709, 0, 0, 1);
        Verify(710, 0, 0, 0);
        Verify(711, 4, 4, 0);
        Verify(712, 5, 5, 0);
        Verify(713, 4, 4, 1);
        Verify(714, 1, 1, 0);
        Verify(715, 0, 0, 0);
        Verify(716, 2, 2, 1);
        world.SaveDB();
        log.Clear();
        Check.That(world.LoadDB(), "修正后读取失败");
        Verify(707, 0, 5, 0);
        Verify(708, 0, 5, 0);
        Verify(709, 0, 0, 1);

        var snapshot = world.ItemInfoList.ToArray();
        var oil = Find(707);
        snapshot[Array.IndexOf(snapshot, oil)] = new ItemInfo
        {
            Index = oil.Index, Name = oil.Name, StackSize = oil.StackSize, Type = oil.Type, ToolTip = tip, Shape = 0, Price = 47
        };
        log.Clear();
        typeof(Envir).GetMethod("ReloadItems", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(world, [snapshot]);
        Verify(707, 0, 5, 1);
        Check.That(ReferenceEquals(oil, Find(707)) && oil.Price == 47, "热加载未按原对象更新");
        oil.Name = "特别卷";
        oil.Shape = 0;
        Find(708).ToolTip = "将装备中的武器耐久修满。";
        Find(708).Shape = 0;
        world.SaveDB();
        log.Clear();
        Check.That(world.LoadDB(), "读取同编号不同来源失败");
        Verify(707, 0, 0, 1);
        Verify(708, 0, 0, 1);

        Find(707).Name = "WarGodOil";
        Find(708).Name = "[H]WarGodOil";
        Find(708).ToolTip = tip;
        world.SaveDB();
        raw = File.ReadAllBytes(Envir.DatabasePath);
        log.Clear();
        Check.That(world.LoadDB() && File.ReadAllBytes(Envir.DatabasePath).SequenceEqual(raw), "英文底板加载改动了原库");
        Verify(707, 0, 5, 1);
        Verify(708, 0, 5, 1);

        // 同编号或重名的底板由维护者选择，不能猜哪一条是原物。
        foreach (var other in new[] { new ItemInfo { Index = 707, Name = "他物" }, new ItemInfo { Index = 717, Name = "战 神油[707]" } })
        {
            var candidate = new ItemInfo { Index = 707, Name = "战神油[707]", Type = ItemType.Scroll, ToolTip = tip };
            var messages = new List<string>();
            RepairScrollChecks.Check([candidate, other], (_, reason) => messages.Add(reason));
            Check.That(candidate.Shape == 0 && messages.Count == 1 && messages[0].Contains("保留原值"), "重名或同编号时不应自动改用途");
        }
        File.WriteAllText(Path.Combine(report, "检查.txt"), "核对加载、热加载、保存重开、非卷轴、正常修理、同编号不同名或不同说明及逐条告警");
    }

    [Scenario(1584, "未支持的卷轴用途不扣物品")]
    public static async Task<string> UnsupportedScrollUse(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, evidence);
        await lab.Start(Lab.FirstPort, token, "weapon-oils");
        foreach (int id in new[] { 7, 10 })
        {
            using var bot = await Join(id, Lab.FirstPort, false, token);
            await VerifyOilUse(bot, id, token);
        }
        return "两种未支持用途都保留了原物";
    }
}
