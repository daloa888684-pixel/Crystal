using System.Drawing;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal sealed class ClassicGomCombatProfile() : ClassicGomProfile("Combat")
{
    public override void World(Envir world)
    {
        // 木桩不动、会还手；打手是宝宝；小怪一下就死。
        Beast(world, "验收木桩", 10_000, 12, still: true);
        Beast(world, "验收打手", 5_000, 5, still: false);
        Beast(world, "验收小怪", 1, 0, still: true);
        foreach (Spell spell in new[] { Spell.FireBall, Spell.HalfMoon })
            world.MagicInfoList.RemoveAll(magic => magic.Spell == spell);
        world.MagicInfoList.Add(new MagicInfo { Name = "FireBall", Spell = Spell.FireBall, Level1 = 1, BaseCost = 0, Range = 9 });
        world.MagicInfoList.Add(new MagicInfo { Name = "HalfMoon", Spell = Spell.HalfMoon, Level1 = 1, BaseCost = 0, Range = 9 });
        ItemInfo blade = Item(world, "验收重剑", ItemType.Weapon, item =>
        {
            item.Stats[Stat.MinDC] = item.Stats[Stat.MaxDC] = item.Stats[Stat.MinMC] = item.Stats[Stat.MaxMC] = 60;
            item.Stats[Stat.Accuracy] = 200;
        });
        for (int id = 1; id <= 2; id++)
        {
            CharacterInfo role = Role(world, id, true, 40);
            role.CurrentLocation = role.BindLocation = new Point(18 + id, 18);
            if (id == 2) continue;
            role.Equipment[(int)EquipmentSlot.Weapon] = world.CreateFreshItem(blade);
            role.Magics.Add(new UserMagic(Spell.FireBall) { Level = 1 });
            role.Magics.Add(new UserMagic(Spell.HalfMoon) { Level = 1 });
        }
        // 沙城的一段城墙：没攻城切不动。
        var wall = new MonsterInfo { Index = ++world.MonsterIndex, Name = "验收城墙", Image = Monster.Hen, AI = 82, Level = 1, MoveSpeed = ushort.MaxValue, AttackSpeed = ushort.MaxValue };
        wall.Stats[Stat.HP] = 10_000;
        world.MonsterInfoList.Add(wall);
        // 城门两边还占着几格，那几格自己也有血。
        var gate = new MonsterInfo { Index = ++world.MonsterIndex, Name = "验收城门", Image = Monster.Hen, AI = 81, Effect = 1, Level = 1, MoveSpeed = ushort.MaxValue, AttackSpeed = ushort.MaxValue };
        gate.Stats[Stat.HP] = 10_000;
        world.MonsterInfoList.Add(gate);
        world.ConquestIndex = 3;
        world.ConquestInfoList.Add(new ConquestInfo { Index = 3, Name = "验收沙城", MapIndex = 1, PalaceIndex = 1, Location = new Point(70, 70), Size = 3, WarLength = 5,
            ConquestWalls = [new ConquestWallInfo { Index = 1, Name = "验收城墙", MobIndex = wall.Index, Location = new Point(32, 28) }],
            ConquestGates = [new ConquestGateInfo { Index = 1, Name = "验收城门", MobIndex = gate.Index, Location = new Point(26, 30) }] });
        world.SaveAccounts();
    }

    private static void Beast(Envir world, string name, int hp, int power, bool still)
    {
        var info = new MonsterInfo { Index = ++world.MonsterIndex, Name = name, Image = Monster.Hen, Level = 1, ViewRange = (byte)(still ? 3 : 7),
            MoveSpeed = still ? ushort.MaxValue : (ushort)400, AttackSpeed = 600 };
        info.Stats[Stat.HP] = hp;
        info.Stats[Stat.MinDC] = info.Stats[Stat.MaxDC] = power;
        info.Stats[Stat.Accuracy] = 200;
        world.MonsterInfoList.Add(info);
    }
}

internal static partial class Scenarios
{
    [Scenario(313, "老 GOM 攻击、挨打触发和当前对象")]
    public static async Task<string> ClassicGomCombat(string root, string evidence, CancellationToken token)
    {
        string report = Path.Combine(evidence, "老GOM攻击触发"), errors;
        await using var lab = new Lab(root, report);
        await lab.Start(Lab.FirstPort, token, "classic-gom-Combat");
        using (var one = await Join(1, Lab.FirstPort, false, token))
        using (var two = await Join(2, Lab.FirstPort, false, token))
        {
            await Ready(one, two);

            // 城墙：没攻城切不动，攻城时才掉血。
            await Place(one, 30, 28, token);
            await one.Until(() => one.Monsters.Values.Any(mob => mob.Name == "验收城墙"), token);
            uint wall = one.Monsters.Values.First(mob => mob.Name == "验收城墙").ObjectID;
            await ClassicGomPage(one, "@Wall", token, "切了墙");
            await Task.Delay(500, token);
            await one.Ping(token);
            Check.That(!one.HasBuffered<S.DamageIndicator>(packet => packet.ObjectID == wall), "没攻城，城墙被切掉血了");
            await Place(one, 23, 27, token);
            await one.Until(() => one.Monsters.Values.Any(mob => mob.Name == "验收城门"), token);
            uint gate = one.Monsters.Values.First(mob => mob.Name == "验收城门").ObjectID;
            await ClassicGomPage(one, "@Fort", token, "切了门");
            await Task.Delay(500, token);
            await one.Ping(token);
            Check.That(!one.HasBuffered<S.DamageIndicator>(packet => packet.Damage < 0), "没攻城，城门或者门边那几格被切掉血了");
            await one.Chat("@CREATEGUILD QaFort", token);
            await one.Expect<S.GuildStatus>(token, packet => packet.GuildName == "QaFort");
            await one.Chat("@STARTCONQUEST 3", token);
            await ClassicGomPage(one, "@Fort", token, "切了门");
            await one.Expect<S.DamageIndicator>(token, packet => packet.ObjectID == gate && packet.Damage == -1000);
            await one.Ping(token);
            Check.That(!one.HasBuffered<S.DamageIndicator>(packet => packet.Damage < 0), "攻城时只该切到城门本身");
            // 带推开的范围切割：城门、城墙只掉血，不动地方。
            await ClassicGomPage(one, "@Shove", token, "推了门");
            foreach (uint part in new[] { gate, wall }) await one.Expect<S.DamageIndicator>(token, packet => packet.ObjectID == part && packet.Damage == -1000);
            await Task.Delay(300, token);
            await one.Ping(token);
            Check.That(!one.HasBuffered<S.ObjectPushed>(packet => packet.ObjectID == gate || packet.ObjectID == wall), "城门、城墙被推走了");
            await Place(one, 30, 28, token);
            await ClassicGomPage(one, "@Wall", token, "切了墙");
            await one.Expect<S.DamageIndicator>(token, packet => packet.ObjectID == wall && packet.Damage == -1000);
            await one.Chat("@STARTCONQUEST 3", token);
            await Place(one, 19, 18, token);
            await ClassicGomPage(one, "@Clear", token, "清了");

            // 不在触发里：SETCURRTARGET 定对象，找不到就清空，不写到自己身上。
            await ClassicGomPage(one, "@Nobody", token, "没人 [][][0]");
            await ClassicGomPage(one, "@Look", token, $"找到 QaRole002:40:0:{Fixture.StartingGold}:{Fixture.StartingGold}", "改成 100");
            await ClassicGomPage(one, "@Nobody", token, "没人 [][][0]");
            await ClassicGomPage(one, "@Self", token, "不在触发里");
            await ClassicGomPage(one, "@Bad", token, "都没放行");
            await one.Select(await OpenGuide(one, token), "@TakeOther", token);
            await Task.Delay(400, token);
            await one.Ping(token);
            Check.That(!one.HasBuffered<S.Chat>(chat => chat.Message == "QA-OLD:没扣到还照给"), "当前对象不在，DEC 没扣到后面还照给");

            // 人打人：两边各跑各的页，对方的变量能读能改。
            await Hit(one, Spell.None);
            await Said(one, "砍人 QaRole002:QaRole002:40:0:甲丙:44");
            await Said(two, "被人砍 QaRole001:0");
            await Cast(one, two.ObjectId, two.Location);
            await Said(one, "烧人 QaRole002:1");
            await Said(two, "被魔法打 QaRole001:1");
            await ClassicGomPage(one, "@Ban", token, "禁了");
            await Cast(one, two.ObjectId, two.Location, refused: true);
            await Said(one, "不让放 1:QaRole002");
            await ClassicGomPage(one, "@Allow", token, "放开");
            await ClassicGomPage(two, "@Weak", token, "残血");
            await Hit(one, Spell.None);
            await Said(two, "死在 QaRole001");
            await two.Ping(token);
            Check.That(!two.HasBuffered<S.Chat>(chat => chat.Message.StartsWith("QA-OLD:被人砍")), "死的那一下还跑挨打页，加血会变成死人有血");
            await Said(one, "杀了 QaRole002:44");
            await Said(one, "砍人 QaRole002:QaRole002:40:0:甲丙:44");

            // 人打怪：剑法编号、标识、切割。
            await Place(one, 19, 18, token);
            await ClassicGomPage(one, "@Stake", token, "木桩");
            await one.Expect<S.Chat>(token, chat => chat.Message == "QA-OLD:被怪打 验收木桩:0");
            await Hit(one, Spell.HalfMoon);
            await Said(one, "砍怪 验收木桩:25:验收木桩:1:0");
            await Task.Delay(1200, token); // 4 号标识一秒过期
            await one.Ping(token);
            await Cast(one, Stakes(one).Single().ObjectID, Stakes(one).Single().Location);
            await Said(one, "烧怪 1:标识 77");
            await Said(one, "切 1000:1000:65");
            await Said(one, "不切 0 再切 32");
            await ClassicGomPage(one, "@Mark", token, "标了");

            // 半月一刀砍两个，触发两次。
            await ClassicGomPage(one, "@Two", token, "两个");
            await Hit(one, Spell.HalfMoon);
            await Said(one, "砍怪 验收木桩:25:验收木桩:1:66"); // 范围标识只标到先来的
            await Said(one, "砍怪 验收木桩:25:验收木桩:1:0");

            // 自己杀和宝宝杀。
            await ClassicGomPage(one, "@Clear", token, "清了");
            await ClassicGomPage(one, "@Small", token, "小怪");
            await Hit(one, Spell.None);
            await Said(one, "人杀 验收小怪:20:18");
            await Place(one, 20, 18, token);
            await ClassicGomPage(one, "@Pet", token, "宝宝");
            await Hit(one, Spell.None); // 人先打一下，宝宝才跟着打
            await Said(one, "砍怪 验收木桩:0:验收木桩:1:0");
            await Place(one, 16, 18, token); // 走远了，木桩只跟宝宝打
            await Said(one, "宝宝打 验收打手:验收木桩");
            await ClassicGomPage(one, "@Ring", token, "一圈"); // 新来的只看得到宝宝
            await Said(one, "宝宝挨打 验收打手:验收木桩");
            await ClassicGomPage(one, "@Clear", token, "清了");
            await Place(one, 24, 22, token); // 宝宝跟过来，小怪放它旁边
            await ClassicGomPage(one, "@Small", token, "小怪");
            await Place(one, 18, 18, token);
            await one.Expect<S.Chat>(token, chat => chat.Message.StartsWith("QA-OLD:宝宝杀 验收小怪:")); // 宝宝可能正站在那格，小怪会挪一格
        }
        await lab.Stop();
        errors = ClassicGomFixture.VerifyErrors(report, "ClassicGomCombat.txt");

        // 限速：一秒一次时，半月砍两个只触发一次。
        string config = Path.Combine(lab.NodeDirectory(Lab.FirstPort), "Configs", "CombatTrigger.ini");
        File.WriteAllText(config, File.ReadAllText(config).Replace("每人每秒最多=20", "每人每秒最多=1"));
        await lab.Start(Lab.FirstPort, token, "resume-node");
        using var slow = await Join(1, Lab.FirstPort, false, token);
        await ClassicGomPage(slow, "@Clear", token, "清了");
        await Place(slow, 19, 18, token);
        await ClassicGomPage(slow, "@Stake", token, "木桩");
        await ClassicGomPage(slow, "@Two", token, "两个");
        int heard = 2;
        for (int swing = 0; swing < 4 && heard > 1; swing++) // 正好卡在换秒的时候会响两次，多砍几刀
        {
            await Hit(slow, Spell.HalfMoon);
            await Task.Delay(700, token);
            await slow.Ping(token);
            for (heard = 0; slow.HasBuffered<S.Chat>(Cut); heard++) await slow.Expect<S.Chat>(token, Cut);
        }
        Check.That(heard <= 1, $"限成一秒一次，四刀每刀都响了 {heard} 次");
        return "人打人、人打怪、宝宝打怪、怪还手各跑各的页，技能号对，对方的名字、等级和变量能读能改；切割八种写法和怪物标识；没攻城切不动城墙；死的那一下不跑挨打页；对方不在时 DEC 停下；[@Magic1] 能拦住火球；分得清人杀和宝宝杀；" + errors + "；限速生效";

        static bool Cut(S.Chat chat) => chat.Message.StartsWith("QA-OLD:砍怪", StringComparison.Ordinal);
        static List<S.ObjectMonster> Stakes(Bot bot) => bot.Monsters.Values.Where(mob => mob.Name == "验收木桩" && !mob.Dead).ToList();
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

        async Task Ready(params Bot[] bots)
        {
            foreach (var bot in bots)
            {
                await bot.Chat("@GAMEMASTER", token);
                await bot.Expect<S.Chat>(token, chat => chat.Message is "Normal Mode." or "普通模式。");
                await bot.Send(new C.ChangeAMode { Mode = AttackMode.All }, token);
                await bot.Expect<S.ChangeAMode>(token, packet => packet.Mode == AttackMode.All);
            }
        }

        async Task Hit(Bot bot, Spell spell)
        {
            if (spell == Spell.HalfMoon) await bot.Send(new C.SpellToggle { Spell = spell, CanUse = true }, token);
            await Task.Delay(1400, token);
            await bot.Ping(token);
            await bot.Send(new C.Attack { Direction = MirDirection.Right, Spell = spell }, token);
            await bot.Ping(token);
        }

        async Task Cast(Bot bot, uint target, Point location, bool refused = false)
        {
            await Task.Delay(1800, token);
            await bot.Ping(token);
            await bot.Send(new C.Magic { ObjectID = bot.ObjectId, Spell = Spell.FireBall, TargetID = target, Location = location, Direction = MirDirection.Right }, token);
            if (!refused)
            {
                Check.That((await bot.Expect<S.Magic>(token, packet => packet.Spell == Spell.FireBall)).Cast, "火球没放出去");
                return;
            }
            await Task.Delay(700, token);
            await bot.Ping(token);
            Check.That(!bot.HasBuffered<S.Magic>(_ => true), "MAGICDISABLED 没拦住火球");
        }
    }
}
