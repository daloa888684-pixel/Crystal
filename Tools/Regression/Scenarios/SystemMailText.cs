using System.Text.Json;
using Server.MirEnvir;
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
        world.MailCharacter(role, item: world.CreateFreshItem(sword), reason: 1);
        world.MailCharacter(role, item: world.CreateFreshItem(sword), reason: 99);
        world.MailCharacter(role);
    }
}

internal static partial class Scenarios
{
    [Scenario(1574, "系统信显示中文和旧信领取")]
    public static async Task<string> SystemMailText(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "系统信"));
        await lab.Start(Lab.FirstPort, token, "system-mail");
        using var recipient = await Join(1, Lab.FirstPort, false, token);
        var received = await recipient.Expect<S.ReceiveMail>(token, p => p.Mail.Count == 5);
        var old = received.Mail.Single(m => m.Gold == 31);
        Check.That(old.SenderName == "Bichon Administrator" && old.Message == "Previous refund", "旧信内容变了");
        await recipient.Send(new C.CollectParcel { MailID = old.MailID }, token);
        await recipient.Expect<S.ParcelCollected>(token, result => result.Result == 1);
        await recipient.Ping(token);
        Check.That(recipient.Gold == Fixture.StartingGold + 31, "旧信金币没有按原额到账");

        var current = received.Mail.Where(m => m.MailID != old.MailID).ToArray();
        Check.That(current.All(m => m.SenderName == "比奇城管理员" && m.Message.StartsWith("来信原因：\r\n\r\n")),
            "新系统信的发信人或开头不是中文");
        Check.That(current.Single(m => m.Gold == 700).Message.Contains("你在 验收剑 上的出价被超越，退回 700 金币。"),
            "退款说明中的物品或金币不符");
        var returns = current.Where(m => m.Items.Count == 1 && m.Items[0].ItemIndex == Fixture.Sword).ToArray();
        Check.That(returns.Length == 2 && returns.Any(m => m.Message.Contains("交易结束")) &&
            returns.Any(m => m.Message.Contains("检查背包空间")) && current.Any(m => m.Message.EndsWith("未注明原因。")),
            "退物信和默认说明不符");
        return "系统信发信人、开头和各项说明显示中文，旧信读档后仍按原额领取";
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
