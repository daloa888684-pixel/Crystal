using System.Drawing;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal sealed class ClassicGomTriggersProfile() : ClassicGomProfile("Triggers")
{
    public override void World(Envir world)
    {
        world.MapInfoList[0].Fight = false; // 战斗地图里杀人不算红名，也就没有诅咒
        ItemInfo Blade(string name) => Item(world, name, ItemType.Weapon, item =>
        {
            item.Stats[Stat.MinDC] = item.Stats[Stat.MaxDC] = 60;
            item.Stats[Stat.Accuracy] = 200;
        });
        ItemInfo sure = Blade("验收成刀"), fail = Blade("验收败刀"), back = Blade("验收回刀"), held = Blade("验收手刀");
        ItemInfo potion = world.ItemInfoList.First(item => item.Index == Fixture.Potion);
        for (int id = 1; id <= 2; id++)
        {
            CharacterInfo role = Role(world, id, true, 40, sure, fail, fail, potion);
            role.CurrentLocation = role.BindLocation = new Point(18 + id, 18);
            for (int slot = 0; slot < 3; slot++)
            {
                role.Inventory[slot].RefinedValue = RefinedValue.DC;
                role.Inventory[slot].RefineAdded = 1;
                role.Inventory[slot].RefineSuccessChance = slot == 0 ? 100 : 0;
            }
            role.CurrentRefine = world.CreateFreshItem(back);
            role.Equipment[(int)EquipmentSlot.Weapon] = world.CreateFreshItem(held);
        }
        world.SaveAccounts();
    }

    public override void Scripts()
    {
        base.Scripts();
        (Settings.RefineFailureBreakWeapon, Settings.RefineProtectionItem, Settings.RefineProtectionCount) = (true, "RegressionPotion", 1);
        File.WriteAllText("Configs/RefineSystem.ini", "[Config]\nFailureBreakWeapon=True\nProtectionItem=RegressionPotion\nProtectionCount=1\n");
        PKRules.WeaponCurseRate = 1;
        File.WriteAllText("Configs/PKRules.ini", "[PK]\nWeaponCurseRate=1\n");
    }
}

internal static partial class Scenarios
{
    [Scenario(317, "老 GOM 走路跑步、武器升级和诅咒触发、关联物品")]
    public static async Task<string> ClassicGomTriggers(string root, string evidence, CancellationToken token)
    {
        string report = Path.Combine(evidence, "老GOM走路和武器触发"), errors;
        await using var lab = new Lab(root, report);
        await lab.Start(Lab.FirstPort, token, "classic-gom-Triggers");
        ulong back = 0;
        using (var one = await Join(1, Lab.FirstPort, false, token))
        using (var two = await Join(2, Lab.FirstPort, false, token))
        {
            // 走一步、跑一步各响各的；原地被挡住的那一下不响。
            await Place(one, 24, 24, token);
            await Task.Delay(700, token);
            await one.Walk(MirDirection.Right, token);
            await Said(one, "走 25:24");
            await Task.Delay(700, token);
            await one.Send(new C.Run { Direction = MirDirection.Right }, token);
            await Said(one, "跑 27:24");

            // 验货：成功、保护物挡住的失败、碎掉；取回的武器当场加属性。
            uint guide = await OpenGuide(one, token);
            await one.Select(guide, "@REFINECHECK", token);
            await one.Expect<S.NPCCheckRefine>(token);
            var blades = one.Bag.Values.Where(item => item.RefineAdded == 1).OrderBy(item => item.UniqueID).ToArray();
            Check.That(blades.Length == 3, "验货的刀没准备好");
            foreach (var blade in blades) await one.Send(new C.CheckRefine { UniqueID = blade.UniqueID }, token);
            await Said(one, "成功 验收成刀:" + blades[0].UniqueID);
            await one.Expect<S.RefreshItem>(token, packet => packet.Item.UniqueID == blades[0].UniqueID && packet.Item.AddedStats[Stat.MaxSC] == 4);
            await Said(one, "失败 验收败刀");
            await Said(one, "碎了 验收败刀:5");
            await one.Select(await OpenGuide(one, token), "@REFINECOLLECT", token);
            back = (await one.Expect<S.GainedItem>(token, packet => packet.Item.AddedStats[Stat.MaxDC] == 0)).Item.UniqueID;
            await Said(one, "取回 验收回刀");
            await one.Expect<S.RefreshItem>(token, packet => packet.Item.UniqueID == back && packet.Item.AddedStats[Stat.MaxDC] == 2);

            // 关联：刚给的、按编号找的；换一次点击就不算数，也不会改到别的东西。
            await ClassicGomPage(one, "@Give", token, "给了");
            var given = (await one.Expect<S.RefreshItem>(token, packet => packet.Item.AddedStats[Stat.MaxMC] == 3)).Item;
            Check.That(given.ItemIndex == Fixture.Sword, "关联的不是刚给的那件");
            await Refuses(one, "@Cold");
            await ClassicGomPage(one, "@Link", token, "关联了");
            await one.Expect<S.RefreshItem>(token, packet => packet.Item.UniqueID == back && packet.Item.AddedStats[Stat.MaxSC] == 5 && packet.Item.AddedStats[Stat.MaxDC] == 2);
            await Refuses(one, "@Wrong"); // 穿在身上的不算背包里的
            await ClassicGomPage(one, "@Worn", token, "武器穿着", "没穿衣服 0");
            await ClassicGomPage(one, "@Drop", token, "删了");
            await one.Expect<S.DeleteItem>(token, packet => packet.UniqueID == back);
            await Refuses(one, "@Again");
            Check.That(one.Bag.Values.Any(item => item.UniqueID == given.UniqueID) && !one.Bag.ContainsKey(back), "删错了东西");
            await ClassicGomPage(one, "@Bad", token, "报完");

            // 杀人：第一次拦住诅咒，第二次不拦。
            foreach (var bot in new[] { one, two })
            {
                await bot.Chat("@GAMEMASTER", token);
                await bot.Expect<S.Chat>(token, chat => chat.Message is "Normal Mode." or "普通模式。");
                await bot.Send(new C.ChangeAMode { Mode = AttackMode.All }, token);
                await bot.Expect<S.ChangeAMode>(token, packet => packet.Mode == AttackMode.All);
            }
            await ClassicGomPage(one, "@Keep", token, "保住");
            await Kill(one, two);
            await Said(one, "要诅咒 验收手刀");
            await one.Ping(token);
            Check.That(!one.HasBuffered<S.RefreshItem>(packet => packet.Item.AddedStats[Stat.Luck] < 0), "拦住了还是被诅咒");
            await two.Send(new C.TownRevive(), token);
            await two.Expect<S.Revived>(token);
            await ClassicGomPage(one, "@Free", token, "放开");
            await Kill(one, two);
            await Said(one, "要诅咒 验收手刀");
            await one.Expect<S.RefreshItem>(token, packet => packet.Item.AddedStats[Stat.Luck] == -1);
        }
        await lab.Stop();
        errors = ClassicGomFixture.VerifyErrors(report, "ClassicGomTriggers.txt", "@Cold", "@Again", "@Wrong");
        await lab.Start(Lab.FirstPort, token, "resume-node");
        using var again = await Join(1, Lab.FirstPort, false, token);
        Check.That(!again.Bag.ContainsKey(back) && again.Bag.Values.Count(item => item.AddedStats[Stat.MaxMC] == 3) == 1, "重新上线后关联改的属性或删掉的物品不对");
        await Refuses(again, "@Cold");
        return "走、跑、验货三种结果、取回武器和诅咒前各跑各的页，诅咒能拦；关联刚给的和按编号找的都能改、能删，换一次点击就失效，重新上线后还在；" + errors;

        async Task Said(Bot bot, string text)
        {
            try { await bot.Expect<S.Chat>(token, chat => chat.Message == "QA-OLD:" + text); }
            catch (TimeoutException)
            {
                var heard = new List<string>();
                bot.HasBuffered<S.Chat>(chat => { heard.Add(chat.Message); return false; });
                throw new TimeoutException($"{bot.Name} 没等到：{text}。收到的是：{string.Join(" / ", heard.TakeLast(12))}");
            }
        }

        async Task Refuses(Bot bot, string page)
        {
            await Task.Delay(400, token);
            await bot.Ping(token);
            int held = bot.Bag.Count;
            await bot.Select(await OpenGuide(bot, token), page, token);
            await Task.Delay(500, token);
            await bot.Ping(token);
            Check.That(!bot.HasBuffered<S.Chat>(chat => chat.Message == "QA-OLD:不该到这里"), page + " 没做成，后面的动作还是跑了");
            Check.That(bot.Bag.Count == held, page + " 删了东西");
        }

        async Task Kill(Bot killer, Bot victim)
        {
            await Place(killer, 19, 18, token);
            await Place(victim, 20, 18, token);
            await ClassicGomPage(victim, "@Weak", token, "残血");
            for (int swing = 0; swing < 4 && !victim.HasBuffered<S.Death>(_ => true); swing++)
            {
                await Task.Delay(1400, token);
                await killer.Send(new C.Attack { Direction = MirDirection.Right, Spell = Spell.None }, token);
                await killer.Ping(token);
                await victim.Ping(token);
            }
            await victim.Expect<S.Death>(token);
        }
    }
}
