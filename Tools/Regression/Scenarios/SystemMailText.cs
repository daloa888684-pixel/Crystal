using System.Reflection;
using System.Text.Json;
using Server;
using Server.MirEnvir;
using Server.MirObjects;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal sealed class SystemMailProfile : FixtureProfile
{
    public override string Name => "system-mail";

    public override void Config()
    {
        Directory.CreateDirectory("Localization");
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ServerChinese.json"), "Localization/Chinese.json");
        LinuxPaths.ShareLocalization();
    }

    public override void Scripts()
    {
        GuideScript("[@Main]\n#SAY\n<改名/@Rename>\n\n[@Rename]\n#ACT\nCHANGEHUMNAME 系统\n");
        DefaultScript("[@NameLengthFail]\n#ACT\nLOCALMESSAGE \"QA-MAIL:名字长度不符\" System\n");
    }

    public override void World(Envir world)
    {
        var role = Role(world, 1, false, 10);
        world.CharacterList.Add(role);
        role.Mail.Add(new MailInfo(role.Index)
        {
            Sender = "Bichon Administrator", Message = "Previous refund", Gold = 31, DateSent = world.Now.AddDays(-1)
        });
        var refund = GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.OutbidRefundGold, "验收剑", 700);
        world.MailCharacter(role, gold: 700, customMessage: refund);
        var sword = world.ItemInfoList.Single(i => i.Index == Fixture.Sword);
        foreach (string sender in new[] { "比奇城管理员", "Refiner", "BlackStone" })
            role.Mail.Add(new MailInfo(role.Index)
            {
                Sender = sender, Message = "旧信 " + sender, Items = [world.CreateFreshItem(sword)], DateSent = world.Now.AddDays(-1)
            });
        world.MailCharacter(role, item: world.CreateFreshItem(sword), reason: 1);
        world.MailCharacter(role, item: world.CreateFreshItem(sword), reason: 99);
        world.MailCharacter(role);

        Item(world, Settings.CreatureBlackStoneName, ItemType.Ore);
        var player = new PlayerObject { Info = role, Account = role.AccountInfo };
        for (int i = 0; i < role.Inventory.Length; i++) role.Inventory[i] = world.CreateFreshItem(sword);
        role.Refine[0] = world.CreateFreshItem(sword);
        player.RefineCancel();
        player.IntelligentCreatureProduceBlackStone();
        var deliver = typeof(PlayerObject).GetMethod("GainOrMail", BindingFlags.Instance | BindingFlags.NonPublic)!;
        deliver.Invoke(player, [new[] { world.CreateFreshItem(sword), world.CreateFreshItem(sword) }]);
        Array.Clear(role.Inventory);
    }
}

internal static partial class Scenarios
{
    [Scenario(1574, "系统信寄件人统一成系统")]
    public static async Task<string> SystemMailText(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "系统信"));
        await lab.Start(Lab.FirstPort, token, "system-mail");
        using var recipient = new Bot();
        await recipient.Open(Lab.FirstPort, token);
        await recipient.Send(new C.Login { AccountID = "QaAccount001", Password = Lab.Password }, token);
        var login = await recipient.Expect<S.LoginSuccess>(token);
        await recipient.Send(new C.NewCharacter { Name = "系统", Class = MirClass.Warrior }, token);
        await recipient.Expect<S.NewCharacter>(token, result => result.Result == 1);
        await recipient.Send(new C.StartGame { CharacterIndex = login.Characters.Single().Index }, token);
        await recipient.Expect<S.UserInformation>(token);
        var received = await recipient.Expect<S.ReceiveMail>(token);
        await ScriptMessage(recipient, await OpenGuide(recipient, token), "@Rename", "QA-MAIL:名字长度不符", token);
        Check.That(recipient.Name == "QaRole001", "在线改名后原名不符");

        var old = received.Mail.Single(m => m.Gold == 31);
        Check.That(old.SenderName == "Bichon Administrator" && old.Message == "Previous refund", "旧信内容变了");
        await Collect(old);
        foreach (string sender in new[] { "比奇城管理员", "Refiner", "BlackStone" })
        {
            var letter = received.Mail.Single(m => m.Message == "旧信 " + sender);
            Check.That(letter.SenderName == sender && letter.Items.Single().ItemIndex == Fixture.Sword, "旧信的寄件人或附件变了");
            await Collect(letter);
            await recipient.Expect<S.GainedItem>(token, packet => packet.Item.UniqueID == letter.Items[0].UniqueID);
        }
        await recipient.Ping(token);
        Check.That(recipient.Gold == Fixture.StartingGold + 31, "旧信金币没有按原额到账");

        var fresh = received.Mail.Where(m => m.MailID != old.MailID && !m.Message.StartsWith("旧信 ")).ToArray();
        var current = fresh.Where(m => m.Message.StartsWith("来信原因：\r\n\r\n")).ToArray();
        Check.That(fresh.Length == 7 && current.Length == 4, "新信封数或开头不符");
        Check.That(fresh.Single(m => m.Message.StartsWith("精炼已取消")).Items.Single().ItemIndex == Fixture.Sword &&
            fresh.Single(m => m.Message.StartsWith("你的宠物产出")).Items.Count == 1 &&
            fresh.Single(m => m.Message.StartsWith("背包放不下")).Items.Count == 2, "退回物品、黑石和满包信的附件不符");
        Check.That(fresh.All(m => m.SenderName == "系统"), "寄件人不一致：" + string.Join("、", fresh.Select(m => m.SenderName)));
        Check.That(current.Single(m => m.Gold == 700).Message.Contains("你在 验收剑 上的出价被超越，退回 700 金币。"),
            "退款说明中的物品或金币不符");
        var returns = current.Where(m => m.Items.Count == 1 && m.Items[0].ItemIndex == Fixture.Sword).ToArray();
        Check.That(returns.Length == 2 && returns.Any(m => m.Message.Contains("交易结束")) &&
            returns.Any(m => m.Message.Contains("检查背包空间")) && current.Any(m => m.Message.EndsWith("未注明原因。")),
            "退物信和默认说明不符");
        return "7 封新信寄件人一致，4 封旧信可读可领，核对建角、改名和满包信附件";

        async Task Collect(ClientMail letter)
        {
            await recipient.Send(new C.CollectParcel { MailID = letter.MailID }, token);
            await recipient.Expect<S.ParcelCollected>(token, result => result.Result == 1);
        }
    }

    [Scenario(1575, "武器精炼报价和寄售强化用词")]
    public static Task<string> RefiningLabel(string root, string evidence, CancellationToken token)
    {
        var file = Path.Combine(AppContext.BaseDirectory, "Fixtures", "ClientChinese.json");
        var map = JsonSerializer.Deserialize<TextMap>(File.ReadAllText(file))!;
        Check.That(map.GetLocalization(ClientTextKeys.Refine) == "精炼：" &&
            map.GetLocalization(ClientTextKeys.Enhancement) == "强化", "武器精炼报价与寄售强化用词不符");
        return Task.FromResult("精炼报价与菜单一致，寄售筛选仍叫强化");
    }
}
