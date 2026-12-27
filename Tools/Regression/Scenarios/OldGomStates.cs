using System.Drawing;
using Server.MirDatabase;
using Server.MirEnvir;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal sealed class OldGomStatesProfile : FixtureProfile
{
    public override string Name => "old-gom-states";

    public override void World(Envir world)
    {
        ItemInfo stone = Item(world, "验收石头", ItemType.Ore);
        CharacterInfo one = Role(world, 1, false, 40, stone, world.ItemInfoList[0]), two = Role(world, 2, false, 40);
        one.CurrentLocation = one.BindLocation = new Point(20, 18);
        two.CurrentLocation = two.BindLocation = new Point(21, 18);
        ItemInfo bow = Item(world, "验收弓", ItemType.Weapon, i => i.Shape = 200);
        CharacterInfo three = Role(world, 3, false, 40);
        three.Class = MirClass.Archer;
        three.CurrentLocation = three.BindLocation = new Point(20, 21);
        three.Equipment[(int)EquipmentSlot.Weapon] = world.CreateFreshItem(bow);
        world.SaveAccounts();
    }

    public override void Scripts()
    {
        DefaultScript("[@ChangeSPTimeOut22]\n#ACT\nLOCALMESSAGE \"响-能说话了\" System\n");
        (string, string, string, string) Act(string name, string act, string say = "OK") => (name, "", act, say);
        GuideScript(OldGomPages.Script(
            Act("攻", "CHANGEMODEEX 5 600 20", "<$MAXDC>"), Act("猛攻", "CHANGEMODEEX 5 600 1000000000"), Act("攻停", "CHANGEMODEEX 5 0", "<$MAXDC>"), Act("看攻", "", "<$MAXDC>"), Act("血", "CHANGEMODEEX 3 600 100"),
            Act("定", "CHANGEMODEEX 25 3"), Act("禁攻", "CHANGEMODEEX 9 600"), Act("许攻", "CHANGEMODEEX 9 0"),
            Act("冻", "CHANGEMODEEX 12 600 1 2"), Act("停冻", "CHANGEMODEEX 12 0"), Act("防冻", "CHANGEMODEEX 16 600"), Act("麻", "CHANGEMODEEX 18 600 1 2"), Act("停麻", "CHANGEMODEEX 18 0"),
            Act("防麻", "CHANGESP 3 1"), Act("吸血", "CHANGEMODEEX 20 600 100 1000"), Act("停吸", "CHANGEMODEEX 20 0"),
            Act("无敌", "CHANGEMODEEX 1 600"), Act("停无敌", "CHANGEMODEEX 1 0"), Act("一成血", "ADDHPPER -90", "<$HP>/<$MAXHP>"), Act("看血", "", "<$HP>/<$MAXHP>"), Act("活", "CHANGEMODEEX 23 600 1"),
            Act("哑", "CHANGESP 22 1 3"), Act("禁扔", "CHANGESP 24 1"), Act("许扔", "CHANGESP 24 0"), Act("禁用", "CHANGESP 25 1"), Act("禁交", "CHANGESP 23 1"),
            Act("重", "ADDMAXWEIGHT = 0\nADDMAXWEIGHT + 100", "<$ADDMAXBW>"), Act("减重", "ADDMAXWEIGHT - 30", "<$ADDMAXBW>"), Act("看重", "", "<$ADDMAXBW>"),
            Act("错一", "CHANGEMODEEX 11 10 3"), Act("错二", "CHANGEMODEEX 40 10"), Act("错三", "CHANGEMODEEX 1"), Act("错四", "CHANGESP 0 1"), Act("错五", "CHANGESP 2 5"), Act("错六", "ADDMAXWEIGHT * 5"), Act("错七", "CHANGESP 12 300")));
    }
}

internal static partial class Scenarios
{
    [Scenario(306, "老命令：人物模式、特殊属性、加负重")]
    public static async Task<string> OldGomStates(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        string folder = Path.Combine(evidence, "人物模式和特殊属性");
        await using var lab = new Lab(root, folder);
        await lab.Start(port, token, "old-gom-states");
        using (var one = await Join(1, port, false, token))
        using (var two = await Join(2, port, false, token))
        {
            Task Say(Bot bot, string page, string expected = "OK") => OldGomPages.Page(bot, page, expected, token);

            //数值
            await Say(one, "看攻", "8");
            await Say(one, "攻", "28");
            await one.Expect<S.PlayerAttrState>(token, p => p.AttrStats[Stat.MinDC] == 20 && p.AttrStats[Stat.MaxDC] == 20);
            await Say(one, "攻停", "8");
            await Say(one, "血");
            await one.Expect<S.PlayerAttrState>(token, p => p.AttrStats[Stat.HP] == 100 && p.AttrStats[Stat.MaxDC] == 0);
            await Say(one, "重", "100");
            await one.Expect<S.PlayerAttrState>(token, p => p.AttrStats[Stat.BagWeight] == 100);
            await Say(one, "减重", "70");

            //定身三秒，到时间能走
            await Say(two, "定");
            await two.Send(new C.Walk { Direction = MirDirection.Right }, token);
            await two.Ping(token);
            Check.That(!one.HasBuffered<S.ObjectWalk>(p => p.ObjectID == two.ObjectId), "定身了还能走");
            await Task.Delay(3500, token);
            await one.Ping(token);
            await two.Send(new C.Walk { Direction = MirDirection.Right }, token);
            await one.Expect<S.ObjectWalk>(token, p => p.ObjectID == two.ObjectId);
            await Task.Delay(700, token);
            await two.Send(new C.Walk { Direction = MirDirection.Left }, token);
            await one.Expect<S.ObjectWalk>(token, p => p.ObjectID == two.ObjectId && p.Location == new Point(21, 18));

            //测试服里人人是管理模式，关掉才打得着
            await two.Chat("@GAMEMASTER", token);
            await two.Ping(token);

            //禁止攻击，再放开；打中让对方冰冻、麻痹，对方开了防护就没事
            await one.Send(new C.ChangeAMode { Mode = AttackMode.All }, token);
            await Say(one, "禁攻");
            await Hit();
            Check.That(!two.HasBuffered<S.ObjectAttack>(p => p.ObjectID == one.ObjectId), "禁止攻击了还能砍");
            await Say(one, "许攻");
            await Say(one, "冻");
            await Until(() => Sick(PoisonType.Frozen), "打中没有冰冻");
            await Healthy();
            await Say(two, "防冻");
            await Hit(4);
            Check.That(!Sick(PoisonType.Frozen), "开了防冰冻还是被冻住");
            await Say(one, "停冻");
            await Say(one, "麻");
            await Until(() => Sick(PoisonType.Paralysis), "打中没有麻痹");
            await Healthy();
            await Say(two, "防麻");
            await Hit(4);
            Check.That(!Sick(PoisonType.Paralysis), "开了防麻痹还是被麻痹");
            await Say(one, "停麻");

            //无敌时血扣不下去；吸血能回血
            await Say(one, "无敌");
            await Say(one, "一成血", "774/774");
            await Say(one, "看血", "774/774");
            await Say(one, "停无敌");
            await Say(one, "一成血", "78/774");
            await Say(one, "攻", "28");
            await Say(one, "吸血");
            await Full("吸血没有回到满");
            await Say(one, "看血", "774/774");
            //攻击高得离谱，吸血也只回到满，不会把自己吸死
            await Say(two, "无敌");
            await Say(one, "猛攻");
            await Say(one, "一成血", "78/774");
            await Full("攻击特别高时，吸血没有回到满");
            await Say(one, "看血", "774/774");
            await Say(one, "停吸");
            await Say(one, "攻停", "8");

            //禁止攻击连弓手射箭也拦住
            await Say(two, "停无敌");
            using (var three = await Join(3, port, false, token))
            {
                await Say(three, "禁攻");
                await Shoot();
                Check.That(!one.HasBuffered<S.ObjectRangeAttack>(p => p.ObjectID == three.ObjectId), "禁止攻击了还能射箭");
                await Say(three, "许攻");
                await Shoot();
                await one.Expect<S.ObjectRangeAttack>(token, p => p.ObjectID == three.ObjectId);

                async Task Shoot()
                {
                    await three.Send(new C.RangeAttack { Direction = MirDirection.Up, Location = three.Location, TargetID = 0, TargetLocation = new Point(20, 18) }, token);
                    await Task.Delay(1500, token);
                    await three.Ping(token);
                    await one.Ping(token);
                }
            }

            //不能说话、扔、用、交易
            await Say(one, "哑");
            await one.Chat("验收说话一", token);
            await one.Expect<S.Chat>(token, c => c.Message == "你现在不能说话。");
            await one.Expect<S.Chat>(token, c => c.Message == "响-能说话了");
            await one.Chat("验收说话二", token);
            await two.Expect<S.ObjectChat>(token, c => c.Text.Contains("验收说话二"));
            Check.That(!two.HasBuffered<S.ObjectChat>(c => c.Text.Contains("验收说话一")), "禁言时说的话还是出去了");
            ulong stone = one.Bag.Values.Single(i => one.Items[i.ItemIndex].Name == "验收石头").UniqueID;
            await Say(one, "禁扔");
            await one.Send(new C.DropItem { UniqueID = stone, Count = 1 }, token);
            await one.Expect<S.DropItem>(token, p => p.UniqueID == stone && !p.Success);
            await one.Send(new C.DropGold { Amount = 1 }, token);
            await one.Expect<S.Chat>(token, c => c.Message == "你现在不能扔东西。");
            await one.Expect<S.Chat>(token, c => c.Message == "你现在不能扔东西。");
            await Say(one, "许扔");
            await one.Send(new C.DropItem { UniqueID = stone, Count = 1 }, token);
            await one.Expect<S.DropItem>(token, p => p.UniqueID == stone && p.Success);
            await Say(one, "禁用");
            ulong other = one.Bag.Values.First(i => i.UniqueID != stone).UniqueID;
            await one.Use(other, token);
            await one.Expect<S.UseItem>(token, p => p.UniqueID == other && !p.Success);
            await one.Expect<S.Chat>(token, c => c.Message == "你现在不能使用物品。");
            await Say(one, "禁交");
            await one.Send(new C.TradeRequest(), token);
            await one.Expect<S.Chat>(token, c => c.Message == "你现在不能交易。");
            //别人来找他交易，点同意也不行
            await two.Send(new C.Turn { Direction = MirDirection.Left }, token);
            await two.Ping(token);
            await one.Send(new C.Turn { Direction = MirDirection.Right }, token);
            await one.Ping(token);
            await Task.Delay(500, token);
            await one.Send(new C.ChangeTrade { AllowTrade = true }, token);
            await one.Ping(token);
            await two.Send(new C.TradeRequest(), token);
            await one.Expect<S.TradeRequest>(token);
            await one.Send(new C.TradeReply { AcceptInvite = true }, token);
            await one.Expect<S.Chat>(token, c => c.Message == "你现在不能交易。");
            await two.Ping(token);
            Check.That(!two.HasBuffered<S.TradeAccept>(_ => true), "禁止交易的人点同意，交易还是开了");

            foreach (string wrong in new[] { "错一", "错二", "错三", "错四", "错五", "错六", "错七" }) await Say(one, wrong);

            //复活一次，第二次就死
            await Say(two, "活");
            await two.Chat("@DIE", token);
            await two.Ping(token);
            Check.That(!two.HasBuffered<S.Death>(_ => true), "脚本给的复活没起作用");
            await two.Chat("@DIE", token);
            await two.Expect<S.Death>(token);

            async Task Hit(int times = 1)
            {
                for (int i = 0; i < times; i++)
                {
                    await one.Send(new C.Attack { Direction = MirDirection.Right }, token);
                    await Task.Delay(1500, token);
                    await one.Ping(token);
                    await two.Ping(token);
                }
            }
            bool Sick(PoisonType type) => two.HasBuffered<S.Poisoned>(p => p.Poison.HasFlag(type));
            async Task Until(Func<bool> done, string problem)
            {
                for (int i = 0; i < 20 && !done(); i++) await Hit();
                Check.That(done(), problem + $" 出手 {two.HasBuffered<S.ObjectAttack>(p => p.ObjectID == one.ObjectId)} 挨打 {two.HasBuffered<S.Struck>(_ => true)} 闪 {one.HasBuffered<S.DamageIndicator>(p => p.Type == DamageType.Miss)} 模式 {one.HasBuffered<S.ChangeAMode>(p => p.Mode == AttackMode.All)}");
            }
            //新手常常砍不中，不数刀，砍到血满为止
            async Task Full(string problem)
            {
                for (int i = 0; i < 20 && one.Health < 774; i++) await Hit();
                Check.That(one.Health == 774, $"{problem}，血 {one.Health}");
            }
            async Task Healthy()
            {
                await two.Expect<S.Poisoned>(token, p => p.Poison != PoisonType.None);
                await Task.Delay(3000, token);
                await one.Ping(token);
                await two.Ping(token);
                while (two.HasBuffered<S.Poisoned>(_ => true)) await two.Expect<S.Poisoned>(token);
            }
        }
        await lab.Stop();
        OldGomPages.Logs(Path.Combine(folder, $"server-{port}.log"), "引擎没有禁锢", "模式要写 1 到 29", "参数不对，应写 CHANGEMODEEX", "引擎没有 0 号特殊属性", "第二个参数要写 1 开启或 0 关闭", "操作符要写 + - =", "第二个参数要写 0 到 100");

        await lab.Start(port, token, "resume-node");
        using var again = await Join(1, port, false, token);
        await OldGomPages.Page(again, "看攻", "8", token);
        await OldGomPages.Page(again, "看重", "0", token);
        await again.Chat("验收说话三", token);
        await again.Expect<S.ObjectChat>(token, c => c.Text.Contains("验收说话三"));
        return "加攻击、加血、加负重能加能取消；定身到时间能走；禁止攻击、说话、扔、用、交易；打中冰冻和麻痹，对方开防护就无效；无敌扣不下血，吸血回满；复活一次后照样会死；到时间触发页面；重登全部清掉；写错的有中文日志";
    }
}
