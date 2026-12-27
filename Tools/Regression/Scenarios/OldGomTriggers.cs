using System.Drawing;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal sealed class OldGomTriggersProfile : FixtureProfile
{
    public override string Name => "old-gom-triggers";
    private int stoneIndex;

    public override void Config()
    {
        File.WriteAllText("Configs/PKRules.ini", "[RedDeathDrop]\nEquipDropRate=1\nBagDropRate=1\n");
        File.WriteAllText("Configs/GomServerInfo.ini", "[Info]\nGameGoldName=金元宝\nQQ=12345\nWebSite=\n");
        File.WriteAllText("Configs/GomIds.txt", "; 验收\n技能 58 MeteorStrike\n物品 77 验收羽毛\n物品 88 没有这东西\n技能 99 没有这技能\n宝石 1 错\n技能 一 火球术\n");
    }

    public override void World(Envir world)
    {
        ItemInfo feather = Item(world, "验收羽毛", ItemType.Ore), stone = Item(world, "验收石头", ItemType.Ore), sword = Item(world, "验收脆剑", ItemType.Weapon, i => i.Durability = 1),
            coat = Item(world, "验收外衣", ItemType.Armour), charm = Item(world, "验收符", ItemType.Amulet), gem = Item(world, "验收宝石", ItemType.Stone), wrist = Item(world, "验收镯", ItemType.Bracelet), torch = Item(world, "验收火把", ItemType.Torch);
        stoneIndex = stone.Index;
        File.AppendAllText("Configs/GomIds.txt", $"物品 {stoneIndex} 验收羽毛\n"); //石头自己的编号被别的物品占了
        foreach (var (spell, name) in new[] { (Spell.Healing, "Healing"), (Spell.FireBall, "FireBall"), (Spell.MeteorStrike, "MeteorStrike"), (Spell.HalfMoon, "HalfMoon") })
            world.MagicInfoList.Add(new MagicInfo { Name = name, Spell = spell, Level1 = 1, BaseCost = 0, Range = 9 });
        CharacterInfo one = Role(world, 1, false, 40, feather, stone), two = Role(world, 2, false, 40);
        one.PKPoints = 500; //红名按上面的比率掉
        one.CurrentLocation = one.BindLocation = new Point(20, 18);
        two.CurrentLocation = two.BindLocation = new Point(21, 18);
        foreach (Spell spell in new[] { Spell.Healing, Spell.FireBall, Spell.MeteorStrike, Spell.HalfMoon }) one.Magics.Add(new UserMagic(spell) { Level = 1 });
        foreach (var (slot, item) in new[] { (EquipmentSlot.Weapon, sword), (EquipmentSlot.Armour, coat), (EquipmentSlot.Amulet, charm), (EquipmentSlot.Stone, gem), (EquipmentSlot.BraceletR, wrist), (EquipmentSlot.Torch, torch) })
            one.Equipment[(int)slot] = world.CreateFreshItem(item);
        world.ConquestInfoList.Add(new ConquestInfo { Index = 1, Name = "验收城堡", MapIndex = 1, PalaceIndex = 1, FullMap = true, Type = ConquestType.Request });
        world.SaveAccounts();
    }

    public override void Scripts()
    {
        DefaultScript(string.Concat(new[] { ("MagSelfFunc2", "<$TARGETNAME>"), ("MagTagFunc2", "<$TARGETNAME>"), ("MagTagFuncEx2", "<$TARGETNAME>"), ("MagMonFunc2", "<$TARGETNAME>"),
                ("MagSelfFunc1", "<$TARGETNAME>"), ("MagSelfFunc58", "<$MAGICID>"), ("MagTagFunc25", "<$MAGICLEVEL>"), ("MagSelfFunc59", ""),
                ("DropItem77", "<$CURRTEMNAME>"), ("DropItem0", "<$CURRTEMNAME>"), ($"DropItem{stoneIndex}", "占号"), ("HumDropItem", "<$CURRTEMNAME>"), ("ItemDamage1", "<$CURRTEMNAME>") }
            .Select(p => $"[@{p.Item1}]\n#ACT\nLOCALMESSAGE \"响-{p.Item1}-{p.Item2}\" System\n\n")));
        GuideScript(OldGomPages.Script(
            ("装备", "", "", "<$DRESS>/<$RIGHTHAND>/<$BUJUK>/<$CHARM>/<$ARMRING_L>/<$ARMRING_R>"),
            ("负重", "", "", "<$BW>/<$HW>/<$WW>"),
            ("上限", "CHECKGOLD > 0", "", ":<$MAXBW>:<$MAXHW>:<$MAXWW>"),
            ("沙城", "", "", "[<$OWNERGUILD>][<$LORD>][<$TODAYINCOME>][<$CASTLEDOORSTATE>]"),
            ("最高", "", "", "<$HIGHDCINFO>/<$HIGHMCINFO>/<$HIGHSCINFO>"),
            ("资料", "", "", "<$GAMEGOLDNAME>/<$QQ>/[<$WEBSITE>][<$PHONE>][<$BBSSITE>][<$CLIENTDOWNLOAD>]"),
            ("脚本放", "", "CASTSKILL FireBall 22 18 1", "OK"),
            ("账号", "", "", "<$USERID>"),
            ("喊账号", "", "GLOBALMESSAGE \"喊-<$USERID>\" System", "OK")));
    }
}

internal static partial class Scenarios
{
    [Scenario(305, "老触发：技能号、扔物品、死亡掉落、装备坏掉和对话变量")]
    public static async Task<string> OldGomTriggers(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        string folder = Path.Combine(evidence, "老触发和变量");
        await using var lab = new Lab(root, folder);
        await lab.Start(port, token, "old-gom-triggers");
        using (var one = await Join(1, port, false, token))
        using (var two = await Join(2, port, false, token))
        {
            await one.Until(() => one.Npcs.Count > 0, token);

            //对话变量
            await OldGomPages.Page(one, "装备", "验收外衣/验收火把/验收符/验收宝石//验收镯", token);
            await OldGomPages.Page(one, "负重", "0/0/0", token);
            await OldGomPages.Page(one, "沙城", "[][][0][]", token);
            await OldGomPages.Page(one, "资料", "金元宝/12345/[][][][]", token);
            await OldGomPages.Page(one, "账号", "QaAccount001", token);
            await two.Ping(token);
            await OldGomPages.Page(one, "喊账号", "OK", token);
            await two.Expect<S.Chat>(token, c => c.Message.Contains("喊-Q***", StringComparison.Ordinal));
            await one.Select(await OldGomGuide(one, token), "@最高", token);
            var top = await one.Expect<S.Chat>(token, c => c.Message.StartsWith("QA-最高-", StringComparison.Ordinal));
            Check.That(System.Text.RegularExpressions.Regex.IsMatch(top.Message, @"^QA-最高-(QaRole00[12]:\d+/?){3}$"), "最高攻击变量不对：" + top.Message);
            await Task.Delay(300, token);
            await one.Select(await OldGomGuide(one, token), "@上限", token);
            var caps = await one.Expect<S.Chat>(token, c => c.Message.StartsWith("QA-上限-", StringComparison.Ordinal));
            Check.That(System.Text.RegularExpressions.Regex.IsMatch(caps.Message, @"^QA-上限-Y:[1-9]\d*:[1-9]\d*:[1-9]\d*$"), "负重上限变量不对：" + caps.Message);

            //技能：自己、别人、怪
            await one.Until(() => one.Monsters.Count > 0, token);
            S.ObjectMonster hen = one.Monsters.Values.First();
            await Cast(one, Spell.Healing, one.ObjectId, one.Location);
            await Rings(one, "MagSelfFunc2-QaRole001");
            await Cast(one, Spell.Healing, two.ObjectId, two.Location);
            await Rings(one, "MagTagFunc2-QaRole002");
            await Rings(two, "MagTagFuncEx2-QaRole001");
            await Cast(one, Spell.Healing, hen.ObjectID, hen.Location);
            await Rings(one, "MagMonFunc2-");
            await Cast(one, Spell.FireBall, hen.ObjectID, hen.Location);
            await Rings(one, "MagSelfFunc1-"); //没写 [@MagMonFunc1]，走“放技能”那一页
            await Cast(one, Spell.MeteorStrike, 0, hen.Location);
            await Rings(one, "MagSelfFunc58-58");
            await two.Ping(token);
            await one.Ping(token);
            Check.That(!one.HasBuffered<S.Chat>(c => c.Message.StartsWith("响-", StringComparison.Ordinal)) && !two.HasBuffered<S.Chat>(c => c.Message.StartsWith("响-", StringComparison.Ordinal)), "多响了一次");

            //打不到的人不算：对方是管理模式，和平模式也一样
            await Cast(one, Spell.FireBall, two.ObjectId, two.Location);
            await Rings(one, "MagSelfFunc1-QaRole001");
            await one.Send(new C.SpellToggle { Spell = Spell.HalfMoon, CanUse = true }, token);
            await Task.Delay(1500, token);
            await one.Send(new C.Attack { Direction = MirDirection.Right, Spell = Spell.HalfMoon }, token);
            //隔得太远也不算，治愈术一样
            await Place(two, 40, 18, token);
            await Cast(one, Spell.Healing, two.ObjectId, one.Location);
            await Rings(one, "MagSelfFunc2-QaRole001");
            await Place(two, 21, 18, token);
            //脚本自己放的技能不触发，不然会停不下来
            await Task.Delay(2000, token);
            await OldGomPages.Page(one, "脚本放", "OK", token);
            await one.Ping(token);
            await two.Ping(token);
            Check.That(!one.HasBuffered<S.Chat>(c => c.Message.StartsWith("响-", StringComparison.Ordinal)) && !two.HasBuffered<S.Chat>(c => c.Message.StartsWith("响-", StringComparison.Ordinal)), "打不到、够不着或者脚本放的技能也响了");

            //剑法对着人砍
            await two.Chat("@GAMEMASTER", token);
            await one.Send(new C.ChangeAMode { Mode = AttackMode.All }, token);
            await Place(one, 20, 18, token);
            await one.Send(new C.SpellToggle { Spell = Spell.HalfMoon, CanUse = true }, token);
            await Task.Delay(1500, token);
            await one.Send(new C.Attack { Direction = MirDirection.Right, Spell = Spell.HalfMoon }, token);
            await Rings(one, "MagTagFunc25-1");

            //只有一点持久的剑，砍一下鸡就坏
            for (int i = 0; i < 12 && !one.HasBuffered<S.Chat>(c => c.Message.StartsWith("响-ItemDamage1", StringComparison.Ordinal)); i++)
            {
                await one.Until(() => one.Monsters.Values.Any(m => !m.Dead), token);
                S.ObjectMonster near = one.Monsters.Values.First(m => !m.Dead);
                await Place(one, near.Location.X - 1, near.Location.Y, token); //死了重生会换位置，每次都站到它旁边
                await Swing(one, Functions.DirectionFromPoint(one.Location, near.Location), token);
                await Task.Delay(1500, token);
                await one.Ping(token);
                await two.Ping(token);
            }
            await Rings(one, "ItemDamage1-验收脆剑");

            //扔东西：对照表里的 77 号，和没写对照的（走 0 号页）
            foreach (var (name, page) in new[] { ("验收羽毛", "DropItem77"), ("验收石头", "DropItem0") })
            {
                ulong id = one.Bag.Values.Single(i => one.Items[i.ItemIndex].Name == name).UniqueID;
                await one.Send(new C.DropItem { UniqueID = id, Count = 1 }, token);
                await one.Expect<S.DropItem>(token, p => p.UniqueID == id && p.Success);
                await Rings(one, page + "-" + name);
                await Rings(one, "DropItem0-" + name, optional: page == "DropItem0");
            }

            await one.Ping(token);
            Check.That(one.HasBuffered<S.Chat>(c => c.Message.EndsWith("-占号", StringComparison.Ordinal)), "对照表里的编号没响");
            await one.Expect<S.Chat>(token, c => c.Message.EndsWith("-占号", StringComparison.Ordinal));
            Check.That(!one.HasBuffered<S.Chat>(c => c.Message.EndsWith("-占号", StringComparison.Ordinal)), "扔石头响了羽毛的页");

            //对照表一时读不了：旧的接着用
            string ids = Path.Combine(lab.NodeDirectory(port), "Configs", "GomIds.txt"), saved = File.ReadAllText(ids);
            File.WriteAllText(ids, new string(';', 11 << 20));
            await Task.Delay(6000, token);
            await Cast(one, Spell.MeteorStrike, 0, one.Location);
            await Rings(one, "MagSelfFunc58-58");
            await Task.Delay(6000, token);
            await Cast(one, Spell.MeteorStrike, 0, one.Location);
            await Rings(one, "MagSelfFunc58-58");
            File.WriteAllText(ids, saved);

            //死亡掉落走另一页，不算“扔”
            await one.Chat("@DIE", token);
            await Rings(one, "HumDropItem-验收外衣");
            await one.Ping(token);
            Check.That(!one.HasBuffered<S.Chat>(c => c.Message.StartsWith("响-DropItem", StringComparison.Ordinal)), "死亡掉落被当成了扔东西");
        }
        await lab.Stop();
        OldGomPages.Logs(Path.Combine(folder, $"server-{port}.log"), "GomIds.txt 第 4 行没用上，找不到物品“没有这东西”", "GomIds.txt 第 5 行没用上，找不到技能“没有这技能”",
            "GomIds.txt 第 6 行没用上，第一列要写", "GomIds.txt 第 7 行没用上，要写成", "不知道 GOM 的 59 号是哪个技能");

        await lab.Start(port, token, "resume-node");
        using var again = await Join(1, port, false, token);
        await OldGomPages.Page(again, "资料", "金元宝/12345/[][][][]", token);
        await Cast(again, Spell.Healing, again.ObjectId, again.Location);
        await Rings(again, "MagSelfFunc2-QaRole001");
        return "治愈术对自己、别人、怪各响各的页，被放的人也响；没写具体页走放技能页；58 号从对照表认出来；半月弯刀和武器坏掉；扔东西按对照表编号，死亡掉落另算；26 个变量；账号在公告里只露第一个字；写错的对照行和不认识的技能号有日志";

        async Task Cast(Bot bot, Spell spell, uint target, Point location)
        {
            await Task.Delay(2000, token);
            await bot.Send(new C.Magic { ObjectID = bot.ObjectId, Spell = spell, TargetID = target, Location = location, Direction = MirDirection.Right }, token);
        }
        async Task Rings(Bot bot, string text, bool optional = false)
        {
            if (optional) return;
            try { await bot.Expect<S.Chat>(token, c => c.Message.StartsWith("响-" + text, StringComparison.Ordinal)); }
            catch (TimeoutException) { throw new TimeoutException($"{bot.Name} 没等到 {text}"); }
        }
    }
}
