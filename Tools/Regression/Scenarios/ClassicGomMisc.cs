using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal sealed class ClassicGomMiscProfile() : ClassicGomProfile("Misc")
{
    public override void Scripts()
    {
        base.Scripts();
        // 第三仓已是有效输入。越界样例仍在原来的那一行，核对实际报错位置。
        var guide = File.ReadAllText(Path.Combine(Settings.NPCPath, "RegressionGuide.txt"));
        GuideScript(guide.Replace("SETSTORAGEOPEN 3 1", "SETSTORAGEOPEN 4 1"));
    }

    public override void World(Envir world)
    {
        ItemInfo blade = Item(world, "验收重剑", ItemType.Weapon), stuff = Item(world, "验收杂物", ItemType.Nothing), ore = Item(world, "验收矿", ItemType.Ore, item => item.Durability = 20_000);
        world.MagicInfoList.RemoveAll(magic => magic.Spell is Spell.FireBall or Spell.ThunderBolt);
        world.MagicInfoList.Add(new MagicInfo { Name = "FireBall", Spell = Spell.FireBall, Level1 = 1, Range = 9 });
        for (int id = 1; id <= 2; id++)
        {
            CharacterInfo role = Role(world, id, true, 40, id == 1 ? [ore, ore] : [.. Enumerable.Repeat(stuff, 40)]);
            role.Equipment[(int)EquipmentSlot.Weapon] = world.CreateFreshItem(blade);
            if (id == 1) (role.Inventory[0].CurrentDura, role.Inventory[1].CurrentDura) = (8000, 12_000);
            else for (int i = 40; i < role.Inventory.Length; i++) role.Inventory[i] = world.CreateFreshItem(stuff);
            role.AccountInfo.StoragePassword = "Qa12345";
        }
        world.SaveAccounts();
    }
}

internal static partial class Scenarios
{
    [Scenario(320, "老 GOM 脱装备、拦穿戴、背包格子和零碎判断")]
    public static async Task<string> ClassicGomMisc(string root, string evidence, CancellationToken token)
    {
        string report = Path.Combine(evidence, "老GOM零碎命令"), errors;
        await using var lab = new Lab(root, report);
        await lab.Start(Lab.FirstPort, token, "classic-gom-Misc");
        using (var one = await Join(1, Lab.FirstPort, false, token))
        using (var two = await Join(2, Lab.FirstPort, false, token))
        {
            // 判断和变量。
            await ClassicGomPage(one, "@Check", token, "都对");
            await ClassicGomPage(one, "@Clear", token, "空了 []:[0]");
            await ClassicGomPage(one, "@Skill", token, "会了");
            await one.Ping(token);
            Check.That(one.HasBuffered<S.NewMagic>(packet => packet.Magic.Spell == Spell.FireBall && packet.Magic.Level == 2), "学的技能没发给客户端");

            // 脱：先被 [@BeginTakeOff] 拦住，再放开；穿也一样。
            ulong blade = one.InitialEquipment[(int)EquipmentSlot.Weapon]!.UniqueID;
            await ClassicGomPage(one, "@Lock", token, "锁了");
            await Refuses(one, "@Off");
            await Said(one, "要脱 验收重剑:1:" + blade);
            await ClassicGomPage(one, "@Free", token, "放了");
            await ClassicGomPage(one, "@Off", token, "要脱 验收重剑:1:" + blade, "脱了", "脱后 1");
            await one.Expect<S.RemoveItem>(token, packet => packet.UniqueID == blade && packet.Success);
            await ClassicGomPage(one, "@Off", token, "脱了"); // 本来就空着，不算错
            await ClassicGomPage(one, "@Lock", token, "锁了");
            await one.Send(new C.EquipItem { Grid = MirGridType.Inventory, UniqueID = blade, To = (int)EquipmentSlot.Weapon }, token);
            await Said(one, "要穿 验收重剑:1:" + blade);
            await one.Expect<S.EquipItem>(token, packet => packet.UniqueID == blade && !packet.Success);
            await ClassicGomPage(one, "@Free", token, "放了");
            await one.Send(new C.EquipItem { Grid = MirGridType.Inventory, UniqueID = blade, To = (int)EquipmentSlot.Weapon }, token);
            await Said(one, "要穿 验收重剑:1:" + blade);
            await one.Expect<S.EquipItem>(token, packet => packet.UniqueID == blade && packet.Success);
            await Said(one, "穿后 1");

            // 穿脱之前的页里加格子：不给加，装备不丢也不多。
            await ClassicGomPage(one, "@Grow", token, "要加 46");
            await one.Send(new C.RemoveItem { Grid = MirGridType.Inventory, UniqueID = blade, To = 40 }, token);
            await Said(one, "要脱 验收重剑:1:" + blade);
            await one.Expect<S.RemoveItem>(token, packet => packet.UniqueID == blade && packet.Success);
            await one.Send(new C.EquipItem { Grid = MirGridType.Inventory, UniqueID = blade, To = (int)EquipmentSlot.Weapon }, token);
            await one.Expect<S.EquipItem>(token, packet => packet.UniqueID == blade && packet.Success);
            await Said(one, "要穿 验收重剑:1:" + blade);
            await Said(one, "脱后 1");
            await Said(one, "穿后 1");
            await one.Ping(token);
            Check.That(!one.HasBuffered<S.ResizeInventory>(_ => true) && !one.HasBuffered<S.ResizeStorage>(_ => true) && !one.HasBuffered<S.Chat>(chat => chat.Message.StartsWith("QA-OLD:脱的时候") || chat.Message is "QA-OLD:穿的时候加了格子" or "QA-OLD:位置比错了"),
                "穿脱之前的页里把格子加上了");
            await ClassicGomPage(one, "@Grown", token, "还是 46");
            await ClassicGomPage(one, "@Stars", token, "星 0:3:3");

            // 背包满了脱不下来，武器还在手上；加了格子就能脱。
            await Refuses(two, "@Off");
            await ClassicGomPage(two, "@Bag", token, "格子 54");
            await two.Expect<S.ResizeInventory>(token, packet => packet.Size == 54);
            await ClassicGomPage(two, "@Off", token, "要脱 验收重剑:1:" + two.InitialEquipment[(int)EquipmentSlot.Weapon]!.UniqueID, "脱了", "脱后 1");
            await ClassicGomPage(two, "@BagMost", token, "最多 86");
            await Refuses(two, "@Bag");

            // 仓库：清密码、开第二页。
            await ClassicGomPage(one, "@Storage", token, "仓库好了");
            await one.Expect<S.StoragePasswordResult>(token, packet => packet.Result == 4 && !packet.HasPassword);
            await one.Expect<S.ResizeStorage>(token, packet => packet.Size == 160 && packet.HasExpandedStorage && packet.ExpiryTime.Year == 2999);

            // 行会：把在线的人拉进来，拉不进来就停。
            await Refuses(one, "@Guild");
            await one.Chat("@GAMEMASTER", token);
            await one.Chat("@CREATEGUILD QaMisc", token);
            await one.Expect<S.GuildStatus>(token, packet => packet.GuildName == "QaMisc");
            await ClassicGomPage(one, "@Guild", token, "进了");
            await two.Expect<S.GuildStatus>(token, packet => packet.GuildName == "QaMisc");
            await Refuses(one, "@Guild");
            await ClassicGomPage(one, "@Exp", token, "不减");

            // 人杀的和怪杀的。
            await ClassicGomPage(two, "@Who", token, "不是人杀的");
            foreach (var bot in new[] { one, two })
            {
                if (bot == two) await bot.Chat("@GAMEMASTER", token);
                await bot.Send(new C.ChangeAMode { Mode = AttackMode.All }, token);
                await bot.Expect<S.ChangeAMode>(token, packet => packet.Mode == AttackMode.All);
            }
            await Place(one, 19, 18, token);
            await Place(two, 20, 18, token);
            await ClassicGomPage(two, "@Weak", token, "残血");
            for (int swing = 0; swing < 25 && !two.HasBuffered<S.Death>(_ => true); swing++) // 新手常砍空，砍到死为止
            {
                await one.Send(new C.Attack { Direction = MirDirection.Right, Spell = Spell.None }, token);
                await Task.Delay(1500, token);
                await one.Ping(token);
                await two.Ping(token);
            }
            await two.Expect<S.Death>(token);
            await two.Send(new C.TownRevive(), token);
            await two.Expect<S.Revived>(token);
            await ClassicGomPage(two, "@Who", token, "人杀的");
            await ClassicGomPage(one, "@Bad", token, "报完");
        }
        await lab.Stop();
        errors = ClassicGomFixture.VerifyErrors(report, "ClassicGomMisc.txt", "@Off", "@Bag", "@Guild");
        await lab.Start(Lab.FirstPort, token, "resume-node");
        using var again = await Join(2, Lab.FirstPort, false, token);
        await ClassicGomPage(again, "@BagMost", token, "最多 86");
        using var back = await Join(1, Lab.FirstPort, false, token);
        await ClassicGomPage(back, "@Known", token, "还会");
        return "性别、地图人数、矿石品质、会不会技能都判断对；学技能、清仓库密码、开第二页仓库、加背包格子都发给客户端，重新上线后还在；脱装备和穿戴能拦、能放，背包满了不脱；拉人进行会拉不进就停；" + errors;

        async Task Said(Bot bot, string text) => await bot.Expect<S.Chat>(token, chat => chat.Message == "QA-OLD:" + text);
        async Task Refuses(Bot bot, string page)
        {
            await bot.Select(await OpenGuide(bot, token), page, token);
            await Task.Delay(400, token);
            await bot.Ping(token);
            Check.That(!bot.HasBuffered<S.Chat>(chat => chat.Message is "QA-OLD:脱了" or "QA-OLD:进了" || chat.Message.StartsWith("QA-OLD:格子")), page + " 没做成，后面的动作还是跑了");
        }
    }
}
