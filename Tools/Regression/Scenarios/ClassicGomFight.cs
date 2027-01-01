using System.Drawing;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal sealed class ClassicGomFightProfile() : ClassicGomProfile("Fight")
{
    public override void World(Envir world)
    {
        Beast(world, "验收木桩", 10_000, 12);
        Beast(world, "验收杀手", 10_000, 60_000);
        ItemInfo blade = Item(world, "验收重剑", ItemType.Weapon, item =>
        {
            item.Stats[Stat.MinDC] = item.Stats[Stat.MaxDC] = 60;
            item.Stats[Stat.Accuracy] = 200;
        });
        for (int id = 1; id <= 2; id++)
        {
            CharacterInfo role = Role(world, id, true, 40);
            role.CurrentLocation = role.BindLocation = new Point(18 + id, 18);
            role.Equipment[(int)EquipmentSlot.Weapon] = world.CreateFreshItem(blade);
        }
        world.SaveAccounts();
    }

    private static void Beast(Envir world, string name, int hp, int power)
    {
        var info = new MonsterInfo { Index = ++world.MonsterIndex, Name = name, Image = Monster.Hen, Level = 1, ViewRange = 3, MoveSpeed = ushort.MaxValue, AttackSpeed = 600, CanPush = true };
        info.Stats[Stat.HP] = hp;
        info.Stats[Stat.MinDC] = info.Stats[Stat.MaxDC] = power;
        info.Stats[Stat.Accuracy] = 200;
        world.MonsterInfoList.Add(info);
    }
}

internal static partial class Scenarios
{
    [Scenario(319, "老 GOM 倍攻、防秒杀、范围切割和群体跑页面")]
    public static async Task<string> ClassicGomFight(string root, string evidence, CancellationToken token)
    {
        string report = Path.Combine(evidence, "老GOM倍攻和切割"), errors;
        await using var lab = new Lab(root, report);
        await lab.Start(Lab.FirstPort, token, "classic-gom-Fight");
        using (var one = await Join(1, Lab.FirstPort, false, token))
        using (var two = await Join(2, Lab.FirstPort, false, token))
        {
            foreach (var bot in new[] { one, two })
            {
                await bot.Chat("@GAMEMASTER", token);
                await bot.Expect<S.Chat>(token, chat => chat.Message is "Normal Mode." or "普通模式。");
                await bot.Send(new C.ChangeAMode { Mode = AttackMode.All }, token);
                await bot.Expect<S.ChangeAMode>(token, packet => packet.Mode == AttackMode.All);
            }

            // 倍攻：对怪 20 倍，对人不变；到时间恢复并跑页。
            await Place(two, 10, 24, token);
            await ClassicGomPage(one, "@Stake", token, "木桩");
            int plain = await Hit();
            await ClassicGomPage(one, "@Power", token, "倍攻");
            int strong = await Hit();
            Check.That(plain is > 0 and < 400 && strong > plain * 8, $"倍攻前打 {plain}，20 倍打 {strong}");
            await Said(one, "倍攻到时 2");
            int after = await Hit();
            Check.That(after < 400, $"倍攻到时间了还打 {after}");
            await ClassicGomPage(one, "@NoPower", token, "只对人");
            Check.That(await Hit() > 0, "对人的倍数用到怪身上了");
            await ClassicGomPage(one, "@AllZero", token, "全部不掉血");
            await one.Ping(token);
            await Drain<S.DamageIndicator>(Mine);
            await Swing();
            Check.That(!one.HasBuffered<S.DamageIndicator>(packet => Mine(packet) && packet.Damage < 0), "倍数是 0 还打掉血");
            await ClassicGomPage(one, "@Normal", token, "恢复");
            Check.That(await Hit() > 0, "倍数写回 100 还是打不掉血");

            // 吸收：木桩打来的全挡，到时间又掉血。
            await ClassicGomPage(one, "@Absorb", token, "吸收");
            await one.Ping(token);
            await Drain<S.DamageIndicator>(Hurt);
            await Task.Delay(1800, token);
            await one.Ping(token);
            Check.That(!one.HasBuffered<S.DamageIndicator>(Hurt), "吸收 100% 还掉血");
            await one.Expect<S.DamageIndicator>(token, Hurt);
            await ClassicGomPage(one, "@Clear", token, "清了");

            await two.Ping(token);

            // 防秒杀：血够的时候剩一成；血不够就真死。
            await ClassicGomPage(one, "@Heal", token, "满血");
            await ClassicGomPage(one, "@Guard", token, "保护");
            await ClassicGomPage(one, "@Killer", token, "杀手");
            await Said(one, "没被秒");
            await one.Expect<S.Death>(token);
            await one.Ping(token);
            Check.That(!one.HasBuffered<S.Chat>(chat => chat.Message == "QA-OLD:没被秒"), "血不够百分之九十还在保护");
            await one.Chat("@REVIVE", token);
            await one.Expect<S.Revived>(token);
            await ClassicGomPage(one, "@Clear", token, "清了");
            await ClassicGomPage(one, "@Heal", token, "满血");

            // 范围切割：只切怪、只切人、推开、吸血、上毒，没写范围的不动手。
            await Place(one, 19, 18, token);
            await Place(two, 18, 18, token);
            await ClassicGomPage(one, "@Stake", token, "木桩");
            var stake = one.Monsters.Values.Single(mob => mob.Name == "验收木桩" && !mob.Dead);
            await one.Ping(token);
            await two.Ping(token);
            await Drain<S.DamageIndicator>(_ => true);
            await ClassicGomPage(one, "@SweepBeast", token, "切怪");
            var cut = await one.Expect<S.DamageIndicator>(token, packet => packet.ObjectID == stake.ObjectID && packet.Damage == -1000);
            Check.That(cut.Type == DamageType.Hit && cut.Number == CombatNumber.Cut, "切割显示仍为原来一次扣血");
            await one.Expect<S.ObjectPushed>(token, packet => packet.ObjectID == stake.ObjectID && packet.Location.X > 20);
            Check.That(!one.HasBuffered<S.DamageIndicator>(packet => packet.ObjectID == two.ObjectId), "只切怪，人也掉血了");
            await ClassicGomPage(one, "@SweepMan", token, "切人");
            await one.Expect<S.DamageIndicator>(token, packet => packet.ObjectID == two.ObjectId && packet.Damage == -7);
            await two.Expect<S.Poisoned>(token, packet => packet.Poison.HasFlag(PoisonType.Paralysis));
            await ClassicGomPage(one, "@SweepSuck", token, "吸血 51");
            var gain = await one.Expect<S.DamageIndicator>(token, p => p.ObjectID == one.ObjectId && p.Type == DamageType.Drain);
            Check.That(gain.Damage == 50, "实际回了 50 点血");
            await two.Ping(token);
            Check.That(!two.HasBuffered<S.DamageIndicator>(p => p.Type == DamageType.Drain && p.ObjectID == one.ObjectId),
                "吸血数字只发给本人");
            await one.Select(await OpenGuide(one, token), "@NoSweep", token);
            await Task.Delay(400, token);
            await one.Ping(token);
            Check.That(!one.HasBuffered<S.Chat>(chat => chat.Message == "QA-OLD:不该到这里"), "没写 SETATTACKRANGE，STARTATTACK 还往下走");
            await ClassicGomPage(one, "@Clear", token, "清了");

            // 临时元素和脚下有没有人。
            await ClassicGomPage(one, "@Element", token, "有元素");
            await ClassicGomPage(one, "@Alone", token, "没人");
            await Place(two, 24, 24, token);
            await Place(one, 24, 24, token);
            await ClassicGomPage(one, "@Alone", token, "站在一起");

            // 给一群人跑页面：变量带过去，自己算不算、范围、队伍、攻击模式都分得清。
            await ClassicGomPage(one, "@Crowd", token, "叫了");
            await Said(two, "收到 全图:7:QaRole001");
            await one.Ping(token);
            Check.That(!one.HasBuffered<S.Chat>(Got), "写了不包含自己，自己也跑了");
            await ClassicGomPage(one, "@CrowdNear", token, "叫了", "收到 附近:7:QaRole001");
            await Said(two, "收到 附近:7:QaRole001");
            await Quiet("@CrowdFar", "范围外的也叫了");
            await Quiet("@CrowdGroup", "没组队也叫了");
            // 引擎原来的写法，模式写成变量也照旧：没组队谁都不叫，3 后面只跟一个范围。
            await Quiet("@CrowdOld", "没组队也叫了");
            Check.That(!one.HasBuffered<S.Chat>(Got), "没组队，自己也跑了");
            await one.Select(await OpenGuide(one, token), "@CrowdOldNear", token);
            await one.Expect<S.Chat>(token, Got);
            await two.Expect<S.Chat>(token, Got);
            await one.Expect<S.Chat>(token, chat => chat.Message == "QA-OLD:叫了");
            await Quiet("@CrowdMode", "攻击模式一样也叫了");
            await two.Send(new C.ChangeAMode { Mode = AttackMode.Peace }, token);
            await two.Expect<S.ChangeAMode>(token, packet => packet.Mode == AttackMode.Peace);
            await ClassicGomPage(one, "@CrowdMode", token, "叫了");
            await Said(two, "收到 模式:7:QaRole001");
            await one.Send(new C.SwitchGroup { AllowGroup = true }, token);
            await two.Send(new C.SwitchGroup { AllowGroup = true }, token);
            await two.Expect<S.SwitchGroup>(token, reply => reply.AllowGroup);
            await one.Send(new C.AddMember { Name = two.Name }, token);
            await two.Expect<S.GroupInvite>(token, invite => invite.Name == one.Name);
            await two.Send(new C.GroupInvite { AcceptInvite = true }, token);
            await one.Expect<S.AddMember>(token, member => member.Name == two.Name);
            await ClassicGomPage(one, "@CrowdGroup", token, "叫了");
            await Said(two, "收到 队伍:7:QaRole001");
            await one.Select(await OpenGuide(one, token), "@CrowdLost", token);
            await Task.Delay(400, token);
            await one.Ping(token);
            Check.That(!one.HasBuffered<S.Chat>(chat => chat.Message == "QA-OLD:不该到这里"), "没有这一页还往下走");
            // 被叫的页里又叫人：每人只跑一次就停。
            await ClassicGomPage(one, "@CrowdLoop", token, "叫了", "收到 连环");
            await Said(two, "收到 连环");
            await Task.Delay(400, token);
            await one.Ping(token);
            await two.Ping(token);
            Check.That(!one.HasBuffered<S.Chat>(chat => chat.Message is "QA-OLD:收到 连环" or "QA-OLD:不该到这里") && !two.HasBuffered<S.Chat>(Got), "被叫的页里又叫了一圈");
            await ClassicGomPage(one, "@Bad", token, "报完");
            await ClassicGomPage(one, "@Forever", token, "一直");

            async Task Quiet(string page, string wrong)
            {
                await ClassicGomPage(one, page, token, "叫了");
                await Task.Delay(400, token);
                await two.Ping(token);
                Check.That(!two.HasBuffered<S.Chat>(Got), wrong);
            }

            async Task Swing()
            {
                await Task.Delay(1400, token);
                await one.Ping(token);
                await one.Send(new C.Attack { Direction = MirDirection.Right, Spell = Spell.None }, token);
                await Task.Delay(700, token);
                await one.Ping(token);
                await two.Ping(token); // 不说话会被踢下线
            }

            async Task<int> Hit()
            {
                await one.Ping(token);
                await Drain<S.DamageIndicator>(Mine);
                await Swing();
                return -(await one.Expect<S.DamageIndicator>(token, packet => Mine(packet) && packet.Damage < 0)).Damage;
            }

            async Task Drain<T>(Func<T, bool> match) where T : Packet
            {
                while (one.HasBuffered(match)) await one.Expect(token, match);
            }

            bool Mine(S.DamageIndicator packet) => packet.ObjectID != one.ObjectId;
            bool Hurt(S.DamageIndicator packet) => packet.ObjectID == one.ObjectId && packet.Damage < 0;
        }
        await lab.Stop();
        errors = ClassicGomFixture.VerifyErrors(report, "ClassicGomFight.txt", "@NoSweep", "@CrowdLost", "@连环");

        // 下线再上线：没时间限制的倍攻也没了。
        await lab.Start(Lab.FirstPort, token, "resume-node");
        using var again = await Join(1, Lab.FirstPort, false, token);
        await Place(again, 19, 18, token);
        await ClassicGomPage(again, "@Clear", token, "清了");
        await ClassicGomPage(again, "@Stake", token, "木桩");
        await ClassicGomPage(again, "@Element0", token, "没元素");
        await Task.Delay(1400, token);
        await again.Send(new C.Attack { Direction = MirDirection.Right, Spell = Spell.None }, token);
        int left = -(await again.Expect<S.DamageIndicator>(token, packet => packet.ObjectID != again.ObjectId && packet.Damage < 0)).Damage;
        Check.That(left < 400, $"重新上线后倍攻还在，打了 {left}");
        return "倍攻只对写的那一种人或怪有用，到时间恢复并跑页；吸收和防秒杀挡得对，血不够就不保护；范围切割分得清人和怪，能推开、吸血、麻痹；叫一群人跑页面能带变量，队伍、范围、攻击模式都对；重新上线后都清掉；" + errors;

        static bool Got(S.Chat chat) => chat.Message.StartsWith("QA-OLD:收到", StringComparison.Ordinal);
        async Task Said(Bot bot, string text) => await bot.Expect<S.Chat>(token, chat => chat.Message == "QA-OLD:" + text);
    }
}
