using System.Net;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(198, "ET GM 装备账号、角色、IP 绑定与重登")]
    public static async Task<string> GmEquippedBinding(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        const string account = "QaAccount001";
        const string alternate = "QaAltBinding";
        const int weapon = (int)EquipmentSlot.Weapon;
        await using var lab = new Lab(root, Path.Combine(evidence, "GM装备绑定"));
        await lab.Start(port, token, "gm-equipped-binding");
        using var first = await Join(1, port, true, token);
        using var gm = await Join(2, port, false, token);
        ulong sword = first.Bag.Values.Single(item => item.ItemIndex == Fixture.Sword).UniqueID;
        uint startingGold = first.Gold, operatorGold = gm.Gold;

        await Equip(first);
        await first.Chat($"@BindUseItem {first.Name} 武器 账号", token);
        await first.Expect<S.Chat>(token, packet => packet.Message.Contains("权限不足"));
        await Bind(first, "帐号", "账号绑定");
        await gm.Chat($"@ShowUseItemInfo {first.Name}", token);
        await gm.Expect<S.Chat>(token, packet => packet.Message.Contains("账号绑定"));
        int emptySlot = Array.FindIndex(first.InitialInventory, item => item == null);
        Check.That(emptySlot >= 0, "没有可用的背包格");
        await first.Send(new C.RemoveItem { Grid = MirGridType.Inventory, To = emptySlot, UniqueID = sword }, token);
        await first.Expect<S.RemoveItem>(token, packet => packet.Success && packet.UniqueID == sword);
        await first.Chat("@CREATEGUILD QaBindingGuild", token);
        await first.Expect<S.GuildStatus>(token, packet => packet.GuildName == "QaBindingGuild");
        await first.Send(new C.GuildStorageItemChange { Type = 0, From = emptySlot, To = 0 }, token);
        var shared = await first.Expect<S.GuildStorageItemChange>(token, packet => packet.From == emptySlot && packet.To == 0);
        Check.That(shared.Type == 3, "账号绑定装备不应进入行会仓库");
        await OpenStorage(first, token);
        await first.Send(new C.StoreItem { From = emptySlot, To = 0 }, token);
        await first.Expect<S.StoreItem>(token, packet => packet.Success && packet.To == 0);
        Check.That(first.Gold == startingGold, "设置账号绑定和存仓改变了金币");

        await Disconnect(first);
        using var role = await SignIn(false, createCharacter: true);
        uint alternateGold = role.Gold;
        Check.That(alternateGold == startingGold + Fixture.StartingGold, "新建备用角色的测试服初始金币不符");
        var stored = await OpenStorage(role, token);
        Check.That(stored[0]?.UniqueID == sword, "同账号其他角色未读到原装备");
        int target = Array.FindIndex(role.InitialInventory, item => item == null);
        Check.That(target >= 0, "同账号其他角色没有空背包格");
        await role.Send(new C.TakeBackItem { From = 0, To = target }, token);
        await role.Expect<S.TakeBackItem>(token, packet => packet.Success && packet.To == target);
        await Equip(role);

        await Bind(role, "IP", "IP 绑定");
        await Disconnect(role);
        using var changed = await SignIn(true);
        Check.That(changed.InitialEquipment[weapon] == null, "换地址后绑定装备仍在穿戴");
        var mail = await Parcel(changed);
        await changed.Send(new C.CollectParcel { MailID = mail.MailID }, token);
        await changed.Expect<S.Chat>(token, packet => packet.Message == "邮件附件的账号或连接地址绑定不符。");
        Check.That(!changed.Bag.ContainsKey(sword), "换地址后领取了绑定附件");
        await changed.Send(new C.DeleteMail { MailID = mail.MailID }, token);
        await changed.Expect<S.Chat>(token, packet => packet.Message == "请先领回绑定装备，再删除邮件。");
        var protectedMail = await Parcel(changed);
        Check.That(protectedMail.MailID == mail.MailID && protectedMail.Items.Count == 1, "保全邮件被提前移除");
        await Disconnect(changed);
        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using var originalAddress = await SignIn(false);
        using var operatorAfter = await Join(2, port, false, token);
        var saved = await Parcel(originalAddress);
        Check.That(saved.MailID == mail.MailID && saved.Items.Count == 1, "重启后同一份原装备附件未保留");
        await originalAddress.Send(new C.CollectParcel { MailID = saved.MailID }, token);
        await originalAddress.Expect<S.ParcelCollected>(token, packet => packet.Result == 1);
        await originalAddress.Send(new C.CollectParcel { MailID = saved.MailID }, token);
        await originalAddress.Ping(token);
        Check.That(originalAddress.Bag.Keys.Count(id => id == sword) == 1, "重复领取改变了原装备数量");
        await Equip(originalAddress);

        await operatorAfter.Chat($"@BindUseItem {originalAddress.Name} 武器 角色名", token);
        await operatorAfter.Expect<S.Chat>(token, packet => packet.Message.StartsWith("已绑定", StringComparison.Ordinal));
        var final = await originalAddress.Expect<S.ItemInstanceDetails>(token, packet =>
            packet.ItemId == sword && packet.BoundTo == originalAddress.Name);
        Check.That(final.ItemId == sword && operatorAfter.Gold == operatorGold &&
            originalAddress.Gold == alternateGold, "角色绑定或金币不符");
        return "双账号实测账号绑定同号异角穿戴、IP 变更卸下保全、原地址取回、重启原编号和角色绑定。";

        async Task<Bot> SignIn(bool changeAddress, bool createCharacter = false)
        {
            var bot = new Bot();
            try
            {
                await bot.Open(port, token, localAddress: changeAddress ? IPAddress.Parse("127.0.0.2") : null);
                await bot.Enter(account, Lab.Password, alternate, create: false, token, createCharacter: createCharacter);
                return bot;
            }
            catch { bot.Dispose(); throw; }
        }

        async Task Equip(Bot bot)
        {
            await bot.Send(new C.EquipItem { Grid = MirGridType.Inventory, To = weapon, UniqueID = sword }, token);
            var answer = await bot.Expect<S.EquipItem>(token, packet => packet.UniqueID == sword);
            Check.That(answer.Success, $"绑定装备在 {bot.Name} 身上穿戴失败");
        }

        async Task Bind(Bot target, string mode, string label)
        {
            await gm.Chat($"@BindUseItem {target.Name} 武器 {mode}", token);
            await gm.Expect<S.Chat>(token, packet => packet.Message.StartsWith("已绑定", StringComparison.Ordinal));
            await target.Expect<S.ItemInstanceDetails>(token, packet => packet.ItemId == sword && packet.BoundTo == label);
        }

        async Task Disconnect(Bot bot)
        {
            await gm.Expect<S.ObjectPlayer>(token, packet => packet.ObjectID == bot.ObjectId);
            bot.Dispose();
            await gm.Expect<S.ObjectRemove>(token, packet => packet.ObjectID == bot.ObjectId);
        }

        async Task<ClientMail> Parcel(Bot bot)
        {
            var packet = await bot.Expect<S.ReceiveMail>(token,
                value => value.Mail.Any(entry => entry.Items.Any(item => item.UniqueID == sword)));
            return packet.Mail.Single(entry => entry.Items.Any(item => item.UniqueID == sword));
        }
    }
}
