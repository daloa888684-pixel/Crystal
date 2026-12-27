using System.Drawing;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal sealed class ClassicGomCommonProfile() : ClassicGomProfile("Common")
{
    public override void World(Envir world)
    {
        foreach (string name in new[] { "验收杂物", "验收矿", "验收木料", "验收石头" }) Item(world, name, ItemType.Nothing);
        ItemInfo blade = Item(world, "验收重剑", ItemType.Weapon, item => { item.RequiredAmount = 20; item.Stats[Stat.Accuracy] = 200; });
        ItemInfo ring = Item(world, "验收复活戒指", ItemType.Ring, item => item.Unique = SpecialItemMode.Revival);
        foreach (var (name, hp) in new[] { ("验收木桩", 10_000), ("验收首领", 20_000_000), ("验收鸡", 50) })
        {
            var info = new MonsterInfo { Index = ++world.MonsterIndex, Name = name, Image = Monster.Hen, Level = 1, ViewRange = 1, MoveSpeed = ushort.MaxValue, AttackSpeed = ushort.MaxValue };
            info.Stats[Stat.HP] = hp;
            world.MonsterInfoList.Add(info);
        }
        ItemInfo box = Item(world, "验收宝箱", ItemType.Pets, item => item.Shape = 25);
        for (int id = 1; id <= 2; id++)
        {
            CharacterInfo role = Role(world, id, true, 40, blade, box);
            role.CurrentLocation = role.BindLocation = new Point(18 + id, 18);
            role.Direction = id == 1 ? MirDirection.Right : MirDirection.Left;
            role.Equipment[(int)EquipmentSlot.Weapon] = world.CreateFreshItem(blade);
            if (id == 2) role.Equipment[(int)EquipmentSlot.RingL] = world.CreateFreshItem(ring);
        }
        world.SaveAccounts();
    }

    public override void Scripts()
    {
        base.Scripts();
        File.WriteAllText(Path.Combine(Settings.DropPath, "验收鸡.txt"), "1/1 验收杂物|@给掉\n1/1 验收矿|@不给掉\n1/1 验收重剑|@没写这一页\n1/1 验收木料\n1/1 GROUP\n{\n1/1 验收石头|@给掉\n1/1 验收矿|@不给掉\n}\n");
        foreach (string name in new[] { Settings.StrongboxDropFilename, Settings.BlackstoneDropFilename, Settings.AwakeningDropFilename })
            File.WriteAllText(Path.Combine(Settings.DropPath, name + ".txt"), "1/1 验收矿|@不给掉\n1/1000 验收木料\n");
        Directory.CreateDirectory(Settings.ConfigPath);
        File.WriteAllText(Path.Combine(Settings.ConfigPath, "GomSounds.txt"), "; 测试\n100.mp3 19000\n");
    }
}

internal static partial class Scenarios
{
    [Scenario(322, "老 GOM 状态、精准爆率、随机抽字和对着别人跑命令")]
    public static async Task<string> ClassicGomCommon(string root, string evidence, CancellationToken token)
    {
        string report = Path.Combine(evidence, "老GOM常用命令"), errors;
        await using var lab = new Lab(root, report);
        await lab.Start(Lab.FirstPort, token, "classic-gom-Common");
        using (var one = await Join(1, Lab.FirstPort, false, token))
        using (var two = await Join(2, Lab.FirstPort, false, token))
        {
            await ClassicGomPage(one, "@Vars", token, "变量 7:甲乙 丙");
            await ClassicGomPage(one, "@Full", token, "都认");
            await one.Select(await OpenGuide(one, token), "@Eight", token); // 同一刻叫同一个人跑同一页，一次都不能少
            await Said(one, "记了 8 次");
            await one.Select(await OpenGuide(one, token), "@TooMany", token); // 多到不像话才丢，丢了要报
            await Said(one, "一共记了 200 次");

            // 状态：没有、有盾、盾到时间、药来药没、红毒。
            await ClassicGomPage(one, "@NoState", token, "没状态 0");
            await ClassicGomPage(one, "@Shield", token, "盾 3");
            await Said(one, "没了 11");
            await ClassicGomPage(one, "@NoState", token, "没状态 0");
            await ClassicGomPage(one, "@Potion", token, "喝了", "药来 0");
            await Said(one, "药没 0");
            foreach (var bot in new[] { one, two })
            {
                await bot.Chat("@GAMEMASTER", token);
                await bot.Expect<S.Chat>(token, chat => chat.Message is "Normal Mode." or "普通模式。");
                await bot.Send(new C.ChangeAMode { Mode = AttackMode.All }, token);
                await bot.Expect<S.ChangeAMode>(token, packet => packet.Mode == AttackMode.All);
            }
            await ClassicGomPage(one, "@Poison", token, "上了");
            await ClassicGomPage(two, "@Poisoned", token, "红毒");
            await ClassicGomPage(one, "@Revive", token, "不能复活 2147483647");
            await ClassicGomPage(two, "@Revive", token, "能复活 0");

            // 当前对象的行会：同盟、敌对。
            foreach (var (bot, guild) in new[] { (one, "QaGuildA"), (two, "QaGuildB") })
            {
                await bot.Chat("@CREATEGUILD " + guild, token);
                await bot.Expect<S.GuildStatus>(token, packet => packet.GuildName == guild);
            }
            await ClassicGomPage(one, "@Ally", token, "同盟");
            await ClassicGomPage(one, "@War", token, "敌对");

            // 对面的人、写着名字的人。做不成、不在线、对面没人都停。
            await one.Send(new C.Turn { Direction = MirDirection.Right }, token);
            await ClassicGomPage(one, "@Front", token, "叫了");
            await Said(two, "对面叫你 QaRole002");
            await ClassicGomPage(one, "@ByName", token, "点到了");
            await Said(two, "点名 QaRole002");
            await ClassicGomPage(two, "@Written", token, "写了 QaRole001:40");
            await Stops("@FrontStop");
            await Stops("@Offline");
            await Place(two, 10, 24, token);
            await ClassicGomPage(one, "@Front", token, "对面没人");
            await Stops("@FrontStop");

            // 木桩：按比例加血、扣血、看血。
            await ClassicGomPage(one, "@Stake", token, "木桩");
            await one.Until(() => one.Monsters.Values.Any(mob => mob.Name == "验收木桩"), token);
            await one.Send(new C.Attack { Direction = MirDirection.Right, Spell = Spell.None }, token);
            await Said(one, "剩四成");
            await Said(one, "满了");

            // 两千万血的首领也一样扣得动、加得满。
            await ClassicGomPage(two, "@Boss", token, "首领");
            await two.Until(() => two.Monsters.Values.Any(mob => mob.Name == "验收首领"), token);
            await two.Send(new C.Attack { Direction = MirDirection.Right, Spell = Spell.None }, token);
            await Said(two, "首领剩三成");
            await Said(two, "首领满了");

            // 宝箱的爆率不问页面，带页面的那一行不用，不能照给。
            await one.Send(new C.UseItem { UniqueID = one.InitialInventory[1]!.UniqueID, Grid = MirGridType.Inventory }, token);
            var prize = await one.Expect<S.GainedItem>(token);
            Check.That(one.Items[prize.Item.ItemIndex].Name == "验收木料", "宝箱给了带页面的那一行：" + one.Items[prize.Item.ItemIndex].Name);

            // 精准爆率：页面说掉才掉，没写页面的不掉，不带页面的照掉。
            await one.Select(await OpenGuide(one, token), "@Hen", token);
            await Said(one, "杀了鸡");
            await Said(one, "掉 验收杂物:验收鸡:20:18");
            await Said(one, "掉 验收石头:验收鸡:20:18");
            await Said(one, "不掉 验收矿");
            await Said(one, "不掉 验收矿");
            foreach (string name in new[] { "验收杂物", "验收石头", "验收木料" }) await one.Expect<S.ObjectItem>(token, packet => packet.Name == name);
            await one.Ping(token);
            Check.That(!one.HasBuffered<S.ObjectItem>(_ => true), "不该掉的也掉了");

            await ClassicGomPage(one, "@Draw", token, "抽 甲:乙");
            await ClassicGomPage(one, "@Music", token, "放了");
            foreach (var bot in new[] { one, two }) await bot.Expect<S.PlaySound>(token, packet => packet.Sound == 19000);
            await Stops("@NoMusic");
            await ClassicGomPage(one, "@Prices", token, "价钱对");
            ulong worn = one.InitialEquipment[(int)EquipmentSlot.Weapon]!.UniqueID;
            ulong spare = one.InitialInventory.First(item => item != null)!.UniqueID;
            await Wear(spare, "颜色 255");
            await ClassicGomPage(one, "@Paint", token, "染了"); // 染的是刚穿上的
            await Wear(worn, "颜色 255");
            await Wear(spare, "颜色 249");

            // 数字框：只收数字，填的进 N3，能接着算。
            await Fill("-5", null);
            await Fill("12x", null);
            await Fill("99999999999", null);
            await Fill("12", "填了 13");

            // 收回管理权限以后说话太快会被禁言，ENABLESENDSAY 放开。
            await ClassicGomPage(two, "@Plain", token, "不是管理员了");
            for (int i = 0; i < 8; i++) await two.Chat("刷屏" + i, token);
            await Task.Delay(2500, token);
            await two.Chat("被禁言了", token);
            await ClassicGomPage(two, "@Talk", token, "能说话了");
            await two.Chat("又能说了", token);
            await one.Expect<S.ObjectChat>(token, packet => packet.Text.Contains("又能说了"));
            Check.That(!one.HasBuffered<S.ObjectChat>(packet => packet.Text.Contains("被禁言了")), "没被禁言，这一步没测到");
            await ClassicGomPage(one, "@Bad", token, "报完");

            async Task Wear(ulong id, string colour)
            {
                await one.Send(new C.EquipItem { Grid = MirGridType.Inventory, UniqueID = id, To = (int)EquipmentSlot.Weapon }, token);
                await one.Expect<S.EquipItem>(token, packet => packet.UniqueID == id && packet.Success);
                await Said(one, colour);
            }

            async Task Fill(string value, string? answer)
            {
                await one.Select(await OpenGuide(one, token), "@@InputInteger12", token);
                var request = await one.Expect<S.NPCRequestInput>(token);
                await one.Send(new C.NPCConfirmInput { NPCID = request.NPCID, PageName = request.PageName, Value = value }, token);
                if (answer != null) { await Said(one, answer); return; }
                await one.Expect<S.Chat>(token, chat => chat.Message == "只能填数字");
                await one.Ping(token);
                Check.That(!one.HasBuffered<S.Chat>(chat => chat.Message.StartsWith("QA-OLD:填了")), $"「{value}」也收了");
            }

            async Task Stops(string page)
            {
                await one.Select(await OpenGuide(one, token), page, token);
                await Task.Delay(400, token);
                await one.Ping(token);
                await two.Ping(token);
                Check.That(!one.HasBuffered<S.Chat>(chat => chat.Message == "QA-OLD:不该到这里"), page + " 没做成，后面还是跑了");
            }
        }
        await lab.Stop();
        errors = ClassicGomFixture.VerifyErrors(report, "ClassicGomCommon.txt", "@TooMany", "@FrontStop", "@Offline", "@NoMusic");

        string log = string.Join('\n', Directory.GetFiles(report, "*.log", SearchOption.AllDirectories).Select(File.ReadAllText));
        foreach (string name in new[] { Settings.StrongboxDropFilename, Settings.BlackstoneDropFilename, Settings.AwakeningDropFilename })
            Check.That(log.Contains($"爆率文件 {name}.txt：「验收矿|@不给掉」不能带页面"), name + " 带页面没报错");

        // 下线再上线：权限按账号来，盾和毒不会凭空多出来，行会关系还在。
        await lab.Start(Lab.FirstPort, token, "resume-node");
        using var again = await Join(1, Lab.FirstPort, false, token);
        await ClassicGomPage(again, "@NoState", token, "没状态 0");
        using var back = await Join(2, Lab.FirstPort, false, token);
        await ClassicGomPage(back, "@Revive", token, "能复活 0");
        return "临时变量能加减；状态有没有、剩几秒对，消失时跑页；敌对和同盟行会分得清；对着对面的人或变量里的名字跑命令，没人、不在线、没做成都停；按比例看怪物血、加血、扣血对；爆率里带页面的，页面说掉才掉，宝箱这些不收带页面的行；抽字、放声音、数字框、收回权限、放开禁言都对；" + errors;

        async Task Said(Bot bot, string text) => await bot.Expect<S.Chat>(token, chat => chat.Message == "QA-OLD:" + text);
    }
}
