using System.Drawing;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using S = ServerPackets;
using C = ClientPackets;

namespace Regression;

internal sealed class OldGomCastleProfile : FixtureProfile
{
    public override string Name => "old-gom-castle";

    public override void World(Envir world)
    {
        ItemInfo ring = Item(world, "验收信物戒指", ItemType.Ring), armour = Item(world, "验收布衣", ItemType.Armour, i => i.Stats[Stat.MaxAC] = 7),
            amulet = Item(world, "验收护符", ItemType.Amulet, i => i.StackSize = 100), bulk = Item(world, "验收杂物", ItemType.Ore);
        CharacterInfo chief = Role(world, 1, true, 40, ring, ring, armour), member = Role(world, 2, false, 40);
        chief.Inventory[3] = world.CreateFreshItem(amulet);
        chief.Inventory[3].Count = 5;
        for (int i = 0; i < member.Inventory.Length; i++) member.Inventory[i] = world.CreateFreshItem(bulk);
        member.Equipment[(int)EquipmentSlot.RingL] = world.CreateFreshItem(ring);
        member.Equipment[(int)EquipmentSlot.RingR] = world.CreateFreshItem(ring); //结婚用过的，收不走
        member.Equipment[(int)EquipmentSlot.RingR].WeddingRing = 1;
        world.ConquestInfoList.Add(new ConquestInfo { Index = 1, Name = "验收城堡", MapIndex = 1, PalaceIndex = 1, FullMap = true, Type = ConquestType.Request });
        Directory.CreateDirectory(Settings.ConquestsPath);
        Castle(Settings.ConquestsPath, -1);
        world.SaveAccounts();
    }

    public static void Castle(string folder, int owner)
    {
        using var writer = new BinaryWriter(File.Create(Path.Combine(folder, "1.mcd")));
        new ConquestGuildInfo { Owner = owner, NPCRate = 50, AttackerID = -1 }.Save(writer);
    }

    public override void Scripts() => GuideScript(OldGomPages.Script(
        ("城", "ISCASTLEGUILD", "", ""), ("城主", "ISCASTLEMASTER", "", ""), ("会长", "ISGUILDMASTER", "", ""), ("会长错", "ISGUILDMASTER 1", "", ""), ("会长错反", "NOT ISGUILDMASTER 1", "", ""), ("会长反", "NOT ISGUILDMASTER", "", ""),
        ("建会", "", "ADDGUILD 验收行会", "OK"), ("入会", "", "ADDGUILDMEMBER 验收行会", "OK"), ("入错会", "", "ADDGUILDMEMBER 没有这个会", "OK"),
        ("踢人", "", "DELGUILDMEMBER 验收行会 QaRole002", "OK"), ("踢会长", "", "DELGUILDMEMBER 验收行会 QaRole001", "OK"), ("踢错", "", "DELGUILDMEMBER 验收行会 查无此人", "OK"),
        ("收一", "", "TAKEW 验收信物戒指 1", "OK"), ("收三", "", "TAKEW 验收信物戒指 3", "OK"), ("收符", "", "TAKEW 验收护符 2", "OK"), ("收零", "", "TAKEW 验收信物戒指 0", "OK"),
        ("收无", "", "TAKEW 没有这东西", "OK"), ("收缺", "", "TAKEW", "OK"),
        ("穿衣", "", "TAKEON 验收布衣 0", "OK"), ("穿戒七", "", "AUTOTAKEONITEM 验收信物戒指 7", "OK"), ("穿戒八", "", "TAKEON 验收信物戒指 8", "OK"), ("穿符", "", "TAKEON 验收护符 9", "OK"),
        ("穿错位", "", "TAKEON 验收信物戒指 1", "OK"), ("穿没位", "", "TAKEON 验收信物戒指 99", "OK"),
        ("换金", "CHECKITEMW 验收信物戒指", "TAKEW 验收信物戒指\nGIVEGOLD 777", ""), ("硬换", "", "TAKEW 验收信物戒指\nGIVEGOLD 777", "OK"), ("写错换", "", "TAKEW\nGIVEGOLD 777", "OK"),
        ("戴着", "CHECKITEMW 验收信物戒指", "", ""), ("敏负", "", "CHANGEHUMABILITY 19 - 2000000000\nCHANGEHUMABILITY 18 - 2000000000", "OK"),
        ("攻满", "", "CHANGEHUMABILITY 6 + 2147483647\nCHANGEHUMABILITY 6 + 2147483647\nCHANGEHUMABILITY 5 + 2147483647\nCHANGEHUMABILITY 2 + 2147483647", "<$MAXDC>"),
        ("血负", "", "CHANGEHUMABILITY 11 - 2147483647", "<$MAXHP>"), ("血回", "", "CHANGEHUMABILITY 11 = 0", "OK"),
        ("加攻", "", "CHANGEHUMABILITY 6 + 10", "<$MAXDC>"), ("再加攻", "", "CHANGEHUMABILITY 6 + 5 3", "<$MAXDC>"), ("减攻", "", "CHANGEHUMABILITY 6 - 4", "<$MAXDC>"),
        ("设攻", "", "CHANGEHUMABILITY 6 = 3", "<$MAXDC>"), ("看攻", "", "", "<$MAXDC>"), ("加血", "", "CHANGEHUMABILITY 11 + 1000 0", "OK"),
        ("错号", "", "CHANGEHUMABILITY 21 + 1", "OK"), ("错符", "", "CHANGEHUMABILITY 6 * 1", "OK"), ("错数", "", "CHANGEHUMABILITY 6 + -3", "OK"), ("错秒", "", "CHANGEHUMABILITY 6 + 3 半天", "OK")));
}

internal static partial class Scenarios
{
    [Scenario(301, "老命令：沙城行会身份、收和穿身上装备、临时属性")]
    public static async Task<string> OldGomCastle(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        string folder = Path.Combine(evidence, "老命令沙城装备");
        await using var lab = new Lab(root, folder);
        await lab.Start(port, token, "old-gom-castle");
        using (var chief = await Join(1, port, false, token, customTooltip: true))
        using (var member = await Join(2, port, false, token, customTooltip: true))
        {
            Task Say(Bot bot, string page, string expected = "OK") => OldGomPages.Page(bot, page, expected, token);
            Task Stop(Bot bot, string page) => OldGomPages.Stops(bot, page, token);

            //没有行会：全部不成立
            await Say(chief, "城", "N");
            await Say(chief, "城主", "N");
            await Say(chief, "会长", "N");
            await Say(chief, "建会");
            await Say(chief, "会长", "Y");
            await Say(chief, "会长错", "N");
            await Say(chief, "会长错反", "N");
            await Say(chief, "会长反", "N");
            await Say(member, "会长反", "Y");
            await Say(chief, "城", "N");
            await Say(member, "入错会");
            await Say(member, "入会");
            await Say(member, "会长", "N");
            await Say(member, "入会");
            await Say(chief, "踢错");
            await Say(chief, "踢会长");
            await Say(chief, "会长", "Y");
            await Say(chief, "踢人");
            await Say(member, "入会");

            //穿到指定位置
            await Say(chief, "穿错位");
            await Say(chief, "穿戒七");
            await Say(chief, "穿戒八");
            await chief.Expect<S.EquipItem>(token, p => p.Success && p.To == (int)EquipmentSlot.RingR);
            await chief.Expect<S.EquipItem>(token, p => p.Success && p.To == (int)EquipmentSlot.RingL);
            await Say(chief, "穿没位");
            await Say(chief, "穿衣");
            await chief.Expect<S.EquipItem>(token, p => p.Success && p.To == (int)EquipmentSlot.Armour);
            await Say(chief, "穿符");

            //收身上的：不够数一件都不收，够数刷新；叠着的按数量减；背包满不影响
            await Stop(chief, "收三");
            await chief.Ping(token);
            Check.That(!chief.HasBuffered<S.DeleteItem>(_ => true), "数量不够却收了东西");
            await Say(chief, "收一");
            await chief.Expect<S.DeleteItem>(token, p => p.Count == 1);
            await Say(chief, "收符");
            await chief.Expect<S.DeleteItem>(token, p => p.Count == 2);
            await Stop(chief, "收零");
            await Stop(chief, "收无");
            await Stop(chief, "收缺");
            await Say(member, "收一");
            await member.Expect<S.DeleteItem>(token, p => p.Count == 1);
            await Stop(member, "收一");
            await member.Ping(token);
            Check.That(!member.HasBuffered<S.DeleteItem>(_ => true), "身上没有却收了背包里的");

            //收不到就不给：婚戒收不走，写错也一样；别人看得到自己戴着婚戒
            await Say(member, "戴着", "Y");
            await Say(member, "换金", "N");
            await Stop(member, "硬换");
            await Stop(member, "写错换");
            await member.Ping(token);
            Check.That(!member.HasBuffered<S.GainedGold>(_ => true) && !member.HasBuffered<S.DeleteItem>(_ => true), "没收到东西却给了金币");

            //属性扣到底、加到顶，挨打和打人都不停服
            await Say(member, "敏负");
            await Say(member, "血负", "1");
            await Say(member, "血回");
            await Say(member, "攻满", "1000000000");
            await member.Chat("@GAMEMASTER", token);
            await chief.Chat("@GAMEMASTER", token);
            await Place(chief, 19, 18, token);
            await Place(member, 20, 18, token);
            foreach (var bot in new[] { chief, member }) await bot.Send(new C.ChangeAMode { Mode = AttackMode.All }, token);
            for (int i = 0; i < 4; i++)
            {
                await Swing(chief, MirDirection.Right, token);
                await Task.Delay(1400, token);
            }
            await Swing(member, MirDirection.Left, token);
            await member.Ping(token);
            await chief.Ping(token);
        }
        using (var chief = await Join(1, port, false, token, customTooltip: true))
        {
            Task Say(Bot bot, string page, string expected = "OK") => OldGomPages.Page(bot, page, expected, token);
            await chief.Send(new C.TownRevive(), token);

            //临时属性
            await Say(chief, "看攻", "8"); //战士 40 级本来就有 8 点
            await Say(chief, "加攻", "18");
            await chief.Expect<S.PlayerAttrState>(token, p => p.AttrStats[Stat.MaxDC] == 10);
            await Say(chief, "再加攻", "23");
            await Say(chief, "减攻", "19");
            await chief.Expect<S.PlayerAttrState>(token, p => p.AttrStats[Stat.MaxDC] == 6);
            await Say(chief, "看攻", "14");
            await Say(chief, "加血");
            await chief.Expect<S.PlayerAttrState>(token, p => p.AttrStats[Stat.HP] == 1000 && p.AttrStats[Stat.MaxDC] == 6);
            foreach (string wrong in new[] { "错号", "错符", "错数", "错秒" }) await Say(chief, wrong);
            await Say(chief, "看攻", "14");
            await Say(chief, "设攻", "11");
        }

        await lab.Stop();
        OldGomPages.Logs(Path.Combine(folder, $"server-{port}.log"), "参数不对，应写 ISGUILDMASTER", "参数不对，应写 TAKEW 物品 [数量]", "找不到行会“没有这个会”", "这个人已经有行会了",
            "“验收行会”里没有“查无此人”这个人", "是“验收行会”唯一的会长", "身上穿的“验收信物戒指”不够 3 件，一件都没收", "数量要写大于 0 的整数", "找不到物品「没有这东西」",
            "“验收信物戒指”穿不到“1”这个位置", "没有“99”这个装备位置", "属性要写 1 到 20", "操作符要写 + - =", "数值要写 0 到", "时间要写秒数");

        //下线再上线：临时属性没了，收走的没回来，占城的行会认得出来
        OldGomCastleProfile.Castle(Path.Combine(lab.NodeDirectory(port), "Conquests"), 1);
        await lab.Start(port, token, "resume-node");
        using var again = await Join(1, port, false, token);
        using var other = await Join(2, port, false, token);
        Check.That(again.InitialEquipment.Count(i => i?.Info?.Type == ItemType.Ring || again.Items.GetValueOrDefault(i?.ItemIndex ?? 0)?.Type == ItemType.Ring) == 1, "收走的戒指又回来了");
        await OldGomPages.Page(again, "看攻", "8", token);
        await OldGomPages.Page(again, "城", "Y", token);
        await OldGomPages.Page(again, "城主", "Y", token);
        await OldGomPages.Page(other, "城", "Y", token);
        await OldGomPages.Page(other, "城主", "N", token);
        return "占城行会、城主、会长三个判断分清会长和普通成员；进会踢人含找不到人和唯一会长；按 GOM 位置号穿戴；收身上装备数量不够一件不收、背包满照收；临时属性加减设、到期、下线清掉；写错的都有中文日志";
    }
}
