using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(223, "新增属性整页、三种来源与暴击反弹")]
    public static async Task<string> EquipmentRolls(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "新增属性"));
        await lab.Start(port, token, "element-rolls");
        ulong old, equipped, reward;
        using (var a = await Join(1, port, true, token))
        using (var b = await Join(2, port, true, token))
        {
            await Page(a, "@Old", "OLD:0:0:0:0:0:0");
            await Page(a, "@Sword", "SWORD");
            var initial = await Received(a, Fixture.Sword);
            old = initial.UniqueID;
            Check.That(initial.AddedStats[Stat.EtCriticalChance] == 0, "初始旧服生成了新元素");
            await lab.RequestConfiguration(port, "elements-save", "QA-ELEMENTS-SAVED", token);
            await Page(b, "@Sword", "SWORD");
            Check.That((await Received(b, Fixture.Sword)).AddedStats[Stat.EtCriticalChance] == 0,
                "未重启就开始生成");
        }
        await lab.Stop();
        // 只在此场景的隔离区选择必然触发的配置。默认权重 5 时原生实际为 90%，有时会走 ET 暴击 45。
        var setup = new InIReader(Path.Combine(lab.NodeDirectory(port), "Configs", "Setup.ini"));
        setup.Write("Items", "CriticalRateWeight", 6);
        await lab.Start(port, token, "resume-node");
        using (var a = await Join(1, port, false, token))
        using (var b = await Join(2, port, false, token))
        {
            Check.That(a.Bag[old].AddedStats[Stat.EtCriticalChance] == 0, "重登时给旧物品重新抽取");
            await b.Chat("@MAKE 验收木剑", token);
            var gm = await Received(b, Fixture.Sword);
            Check.That(gm.GMMade && gm.AddedStats[Stat.EtCriticalChance] == 0, "命令概率 0 仍抽到元素");
            await Page(a, "@Give", "ITEMS");
            var sword = await Received(a, Fixture.Sword);
            var fixedSword = await Received(a, Fixture.Sword);
            equipped = sword.UniqueID;
            var necklace = await Received(a, 47);
            var helmet = await Received(a, 48);
            var ring = await Received(a, 49);
            var potion = await Received(a, Fixture.Potion);
            Check.That(sword.AddedStats[Stat.EtCriticalChance] == 100 && sword.AddedStats[Stat.HPRatePercent] == 0 &&
                fixedSword.AddedStats[Stat.EtCriticalChance] == 41, "武器单设或脚本显式值被覆盖");
            Check.That(necklace.AddedStats[Stat.EtDamageBoost] + necklace.AddedStats[Stat.EtPhysicalAbsorb] == 1 &&
                helmet.AddedStats[Stat.EtReflectChance] == 0, "随机取一项、点数或属性机率未生效");
            Check.That(ring.AddedStats[Stat.HPRatePercent] == 8 && ring.AddedStats[Stat.MPRatePercent] == 8 &&
                potion.AddedStats[Stat.HPRatePercent] == 0 && potion.AddedStats[Stat.MPRatePercent] == 0,
                "继承全部或非装备排除规则有误");

            await DefeatFixtureChicken(b, token);
            await b.Until(() => b.Drops.Values.Any(i => i.Name == "验收木剑"), token);
            var drop = b.Drops.Values.Single(i => i.Name == "验收木剑");
            if (Functions.MaxDistance(b.Location, drop.Location) > 1) await Place(b, drop.Location.X - 1, drop.Location.Y, token);
            if (b.Location != drop.Location) await Step(b, () => drop.Location, token);
            await b.PickUp(token);
            var loot = await Received(b, Fixture.Sword);
            reward = loot.UniqueID;
            Check.That(loot.AddedStats[Stat.EtCriticalChance] == 100 && reward != equipped && reward != gm.UniqueID,
                "掉落未应用武器配置或编号重复");
            await a.Send(new C.EquipItem { Grid = MirGridType.Inventory, To = (int)EquipmentSlot.Weapon, UniqueID = equipped }, token);
            await a.Expect<S.EquipItem>(token, p => p.UniqueID == equipped && p.Success);
            foreach (var bot in new[] { a, b })
            {
                await bot.Chat("@GAMEMASTER", token);
                await bot.Expect<S.Chat>(token, p => p.Message is "Normal Mode." or "普通模式。");
            }
            await Place(a, 19, 18, token);
            await Place(b, 20, 18, token);
            await a.Send(new C.ChangeAMode { Mode = AttackMode.All }, token);
            await a.Expect<S.ChangeAMode>(token, p => p.Mode == AttackMode.All);
            await Page(a, "@Actor", "ATK:40:40:100");
            await Page(b, "@Defender", "DEF:10:10:100");
            await Hit(a, b, 45, 13, true);
            await Page(b, "@Resist", "RESIST:100");
            await Hit(a, b, 30, 9, false);
            await Page(a, "@Fatal", "FATAL:100");
            await Hit(a, b, 42, 12, false);
            await Page(b, "@Unresist", "OFF:0:0");
            await Hit(a, b, 63, 0, true);
            await Page(a, "@Boost", "BOOST:50");
            await Hit(a, b, 72, 0, true);
            await Page(b, "@Half", "HALF:50");
            await Hit(a, b, 58, 0, true);
            await Page(b, "@Full", "FULL:100");
            await Hit(a, b, 45, 0, true);
            await Page(a, "@Off", "FATAL:0");
            await Page(a, "@Old", "OLD:50:75:60:100:255:0");
            await Page(a, "@ClearOld", "CLEAR:100:0:0:0:0:0:0");
            await Page(a, "@OldCrit", "OLDCRIT:200");
            await Page(b, "@Resist", "RESIST:100");
            await Page(b, "@OldReflect", "OLDREFLECT:100");
            await Hit(a, b, 60, 24, true);
            await Page(a, "@ClearOld", "CLEAR:100:0:0:0:0:0:0");
            await Page(b, "@ClearOld", "CLEAR:0:0:0:0:0:0:0");
            await Page(b, "@Unresist", "OFF:0:0");
            await Hit(a, b, 45, 0, true);
            // 角色上限 18 而非脚本写入的 100，先确认实际暴击与暴伤，再断言双端 70 点。
            await Page(a, "@Native", "NATIVE:18:5");
            await Hit(a, b, 70, 0, true);
            await lab.RequestConfiguration(port, "elements-switch", "QA-ELEMENTS-SWITCHED", token);
        }
        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using var first = await Join(1, port, false, token);
        using var second = await Join(2, port, false, token);
        Check.That(first.InitialEquipment[(int)EquipmentSlot.Weapon] is { } kept && kept.UniqueID == equipped &&
            kept.AddedStats[Stat.EtCriticalChance] == 100 && second.Bag[reward].AddedStats[Stat.EtCriticalChance] == 100 &&
            first.Bag[old].AddedStats[Stat.EtCriticalChance] == 0, "装备、背包或编号重登有误");
        await first.Chat("@MAKE RegressionSword", token);
        var made = await Received(first, Fixture.Sword);
        await Page(second, "@Sword", "SWORD");
        var plain = await Received(second, Fixture.Sword);
        Check.That(made.GMMade && made.AddedStats[Stat.EtCriticalChance] == 100 &&
            plain.AddedStats[Stat.EtCriticalChance] == 0, "重启后未按独立来源切换");
        return "旧装备不重抽，怪物实掉、GM 与脚本两次反向配置，分类、单选、多选、点数、显式属性与未启用类别，双端扣血 45/30/42/63/72/58/45/60/45/70，前三次反弹 13/9/12，旧式威力反弹 24，其他不反弹，两次重启原编号通过";

        async Task<UserItem> Received(Bot bot, int id) =>
            (await bot.Expect<S.GainedItem>(token, p => p.Item.ItemIndex == id)).Item;
        async Task Page(Bot bot, string name, string expected)
        {
            await bot.Select(await OpenGuide(bot, token), name, token);
            var msg = await bot.Expect<S.Chat>(token, p => p.Message.StartsWith("QA-ROLL:", StringComparison.Ordinal));
            Check.That(msg.Message == "QA-ROLL:" + expected, $"{name} 预期 {expected}，回包 {msg.Message}");
            await Task.Delay(180, token);
        }
        async Task Hit(Bot from, Bot to, int expected, int reflect, bool critical)
        {
            await Task.Delay(1400, token);
            await Swing(from, MirDirection.Right, token);
            await to.Expect<S.ObjectAttack>(token, p => p.ObjectID == from.ObjectId);
            await to.Expect<S.Struck>(token, p => p.AttackerID == from.ObjectId);
            foreach (var bot in new[] { from, to })
            {
                var value = await bot.Expect<S.DamageIndicator>(token, p => p.ObjectID == to.ObjectId && p.Type == DamageType.Hit && p.Damage <= 0);
                Check.That(value.Damage == -expected, $"{bot.Name} 应扣 {expected}，实扣 {-value.Damage}");
                if (critical) await bot.Expect<S.DamageIndicator>(token, p => p.ObjectID == to.ObjectId && p.Type == DamageType.Critical);
                if (reflect != 0) await bot.Expect<S.DamageIndicator>(token,
                    p => p.ObjectID == from.ObjectId && p.Type == DamageType.Hit && p.Damage == -reflect);
                await bot.Ping(token);
                Check.That(!bot.HasBuffered<S.DamageIndicator>(p =>
                    (p.ObjectID == to.ObjectId && p.Type == DamageType.Critical) ||
                    (p.ObjectID == from.ObjectId && p.Type == DamageType.Hit && p.Damage <= 0)), "多余的暴击或反弹");
            }
        }
    }
}
