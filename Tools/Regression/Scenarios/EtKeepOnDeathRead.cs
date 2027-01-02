using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1592, "ET 读取穿戴实例的死亡防掉落")]
    public static async Task<string> EtKeepOnDeathRead(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        const byte protocol = C.ClientVersion.EtMailVersion;
        await using var lab = new Lab(root, Path.Combine(evidence, "死亡防掉落标记"));
        await StartWithScripts(lab, "main", token, node => WriteNpc(node, "RegressionGuide", """
            [@Main]
            #SAY
            <读标记/@Read> <领样品/@Mail>

            [@Read]
            #IF
            CHECKITEMSTATE 武器 KEEPONDEATH
            #ACT
            LOCALMESSAGE "QA-STATE:SET" System
            #ELSEACT
            LOCALMESSAGE "QA-STATE:CLEAR" System

            [@Mail]
            #ACT
            MAILGIVE RegressionSword 1 5
            SENDMAIL 910 样品 死亡防掉落
            """));

        ulong marked;
        uint gold, credit;
        using (var bot = await Join(1, port, true, token, protocol))
        {
            await Read(bot, false);
            gold = bot.Gold;
            credit = bot.Credit;
            ulong unmarked = bot.Bag.Values.Single(item => item.ItemIndex == Fixture.Sword).UniqueID;
            await Equip(bot, unmarked);
            await Read(bot, false);

            await bot.Select(await OpenGuide(bot, token), "@Mail", token);
            var list = await bot.Expect<S.ReceiveMail>(token, p => p.Mail.Any(mail => mail.Items.Count == 1));
            var sample = list.Mail.Single();
            marked = sample.Items.Single().UniqueID;
            await bot.Send(new C.CollectParcel { MailID = sample.MailID }, token);
            await bot.Expect<S.ParcelCollected>(token, p => p.Result == 1);
            await bot.Expect<S.ItemInstanceDetails>(token, p => p.ItemId == marked && p.MailRules == EtMailRule.KeepOnDeath);
            await Read(bot, false);
            await Equip(bot, marked);
            await Read(bot, true);
            Check.That(bot.Bag.ContainsKey(unmarked) && bot.Gold == gold && bot.Credit == credit,
                "读取标记改变了另一件同型号物品、金币或元宝");
        }

        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using (var bot = await Join(1, port, false, token, protocol))
        {
            await Read(bot, true);
            Check.That(bot.InitialEquipment[(int)EquipmentSlot.Weapon]?.UniqueID == marked && bot.Gold == gold && bot.Credit == credit,
                "重登后装备实例或钱包不符");
        }
        return "空位及同型号无标记装备不成立，穿上带标记的实例才成立，重登保持，读取前后钱包一致";

        async Task Read(Bot bot, bool isSet)
        {
            string expected = isSet ? "QA-STATE:SET" : "QA-STATE:CLEAR";
            await ScriptMessage(bot, await OpenGuide(bot, token), "@Read", expected, token);
        }

        async Task Equip(Bot bot, ulong id)
        {
            await bot.Send(new C.EquipItem { Grid = MirGridType.Inventory, UniqueID = id, To = (int)EquipmentSlot.Weapon }, token);
            await bot.Expect<S.EquipItem>(token, p => p.Success && p.UniqueID == id);
        }
    }
}
