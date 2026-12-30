using Client.MirScenes;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1508, "客户端零碎小规则")]
    public static Task<string> VerifyClientSmallRules(string root, string evidence, CancellationToken token)
    {
        Check.That(ClientRules.OwnerIn("神兽(张三)") == "张三" && ClientRules.OwnerIn("神兽(") == "" && ClientRules.OwnerIn(")(") == "" &&
                   ClientRules.OwnerIn("()") == "" && ClientRules.OwnerIn(null) == "" && ClientRules.OwnerIn("稻草人") == "", "括号里的名字取得不对");
        Check.That(ClientRules.Speaker("张三: 你好") == "张三" && ClientRules.Speaker("(!)张三:你好") == "张三" && ClientRules.Speaker("李四=>在吗") == "李四" &&
                   ClientRules.Speaker("/王五 在吗") == "王五" && ClientRules.Speaker("Bob: hi") == "Bob" && ClientRules.Speaker("[世界]张三：你好") == "张三" &&
                   ClientRules.Speaker("[模式: 和平]") == "" && ClientRules.Speaker("") == "" && ClientRules.Speaker(null) == "", "聊天里的名字认得不对");
        ClientBuff[] worn = [new() { Type = BuffType.MagicShield, ExpireTime = 9000 }, new() { Type = BuffType.SoulShield, Infinite = true }, new() { Type = BuffType.Haste, Paused = true }];
        Check.That(ClientRules.HasBuff(worn, BuffType.MagicShield, 8999) && !ClientRules.HasBuff(worn, BuffType.MagicShield, 9000) && ClientRules.HasBuff(worn, BuffType.SoulShield, 9000) &&
                   ClientRules.HasBuff(worn, BuffType.Haste, 9000) && !ClientRules.HasBuff(worn, BuffType.LightBody, 0) && !ClientRules.HasBuff([], BuffType.MagicShield, 0), "身上有没有状态认得不对");
        UserItem Charm(short shape, ushort count) => new(new ItemInfo { Type = ItemType.Amulet, Shape = shape, StackSize = 500 }) { Count = count };
        UserItem[] five = [null, Charm(0, 5)], one = [Charm(0, 1)], green = [Charm(1, 9)];
        Check.That(ClientRules.HasCharm(five, Spell.SummonShinsu) && !ClientRules.HasCharm(one, Spell.SummonShinsu) && ClientRules.HasCharm(one, Spell.SoulFireBall) &&
                   !ClientRules.HasCharm(green, Spell.SoulFireBall) && ClientRules.HasCharm(green, Spell.Poisoning) && !ClientRules.HasCharm(five, Spell.Poisoning) &&
                   ClientRules.HasCharm([], Spell.Healing) && !ClientRules.HasCharm([], Spell.SoulShield), "护身符和毒药够不够认得不对");
        for (int total = 46; total <= 86; total += 40)
        {
            var seen = Enumerable.Range(0, total).Select(i => ClientRules.BagThenBelt(i, 6, total)).ToList();
            Check.That(seen.Take(total - 6).All(x => !x.Belt) && seen.Skip(total - 6).Select(x => x.Slot).SequenceEqual(Enumerable.Range(0, 6)) &&
                       seen.Distinct().Count() == total, "背包和快捷栏的格子没有每个看一遍");
        }
        Check.That(ClientRules.ScrollStep(289, 25, 25) == 289 && ClientRules.ScrollStep(289, 3, 25) == 289 &&
                   ClientRules.ScrollStep(289, 1000, 25) == 1 && ClientRules.ScrollStep(289, 35, 25) == 28, "滚动条的步子不对");
        Check.That(ClientRules.Price("99999999999999", out uint big) && big == uint.MaxValue && ClientRules.Price("1,234", out uint some) && some == 1234 &&
                   !ClientRules.Price("", out _) && !ClientRules.Price("元宝", out _), "价格读得不对");
        foreach (var (price, rate, expected) in new[]
        {
            (726u, 1.1f, 798u), (16699u, 1.1f, 18368u), (17938u, 1.1f, 19731u),
            (10u, 1.1f, 11u), (10u, 0.99f, 9u), (2550u, 2000f, 5100000u), (120u, 0f, 0u)
        })
        {
            var quote = ClientRules.ServicePrice(price, rate);
            Check.That(quote.ToString() == expected.ToString(), $"窗口报价应为 {expected} 金币，实际为 {quote}");
            Check.That(expected >= quote && (expected == 0 || expected - 1 < quote), "报价和精炼余额判断不一致");
        }
        Check.That(ClientRules.MailWait(5000, 0) == 0 && ClientRules.MailWait(5000, 5000) == 11 && ClientRules.MailWait(15400, 5000) == 1 &&
                   ClientRules.MailWait(15500, 5000) == 0 && ClientRules.MailWait(100, 5000) == 0, "寄信间隔算得不对");
        Check.That(!ClientRules.TargetStale(5, 5, true) && !ClientRules.TargetStale(0, 0, false) && ClientRules.TargetStale(5, 6, true) && ClientRules.TargetStale(5, 0, true) &&
                   ClientRules.TargetStale(5, 5, false) && ClientRules.TargetStale(0, 0, true), "目标编号和手里的对象对不上时没有重新认");
        string[] list = ["甲", null];
        Check.That(ClientRules.Pick(list, 0) == "甲" && ClientRules.Pick(list, 1) == null && ClientRules.Pick(list, 2) == null &&
                   ClientRules.Pick(list, -1) == null && ClientRules.Pick<string>(null, 0) == null, "按编号取东西越了界");
        VerifyBagPanelAndGoods();
        VerifyNormalRepair();
        return Task.FromResult("聊天、状态、背包和专属栏、回购选中项、交易报价、修后耐久、寄信间隔和选中目标均符合预期");
    }

    private static void VerifyBagPanelAndGoods()
    {
        var panel = new ClientRules.BagPanelState();
        bool Open(bool covered = false) => panel.Update(true, true, covered);
        Check.That(Open() && !Open(true) && !Open(true) && Open(), "大窗口叠开时专属栏提前恢复");
        panel.SetExpanded(false);
        Check.That(!Open() && !Open(true) && !Open(), "玩家主动收起的专属栏被展开");
        panel.SetExpanded(true);
        Check.That(Open() && !Open(true) && !panel.Update(false, true, false), "背包关闭后专属栏未收起");
        Check.That(!Open(true) && !Open(), "大窗口代开背包时不应代开专属栏");
        Check.That(!panel.Update(false, true, false) && Open() && !panel.Update(true, false, false), "重开背包或空栏显示不符");

        var info = new ItemInfo { Index = 19, Type = ItemType.Bracelet };
        var original = new UserItem(info) { UniqueID = 7 };
        var refreshed = new UserItem(info) { UniqueID = 7 };
        var other = new UserItem(info) { UniqueID = 8 };
        Check.That(ClientRules.RefreshedGood([], original) == null &&
            ClientRules.RefreshedGood([other], original) == null &&
            ClientRules.RefreshedGood([other], null) == null, "空货架或同名另一件物品仍保留旧选择");
        Check.That(ReferenceEquals(ClientRules.RefreshedGood([other, refreshed], original), refreshed),
            "仍在货架上的商品没有使用最新数据");
        refreshed.IsShopItem = true;
        Check.That(ClientRules.RefreshedGood([refreshed], original) == null, "更换货架种类沿用旧选择");
    }

    private static void VerifyNormalRepair()
    {
        var item = new UserItem(new ItemInfo { Durability = 5000, Price = 10000 }) { Count = 1, MaxDura = 5000, CurrentDura = 247 };
        foreach (bool? flag in new bool?[] { true, false, null })
        {
            var packet = new ServerPackets.NPCRepair { Rate = 1.25F, LosesDurability = flag };
            byte[] bytes = packet.GetPacketBytes().ToArray();
            Check.That(bytes.Length == Packet.HeaderSize + sizeof(float) + (flag.HasValue ? 1 : 0) &&
                BitConverter.ToSingle(bytes, Packet.HeaderSize) == 1.25F, "旧客户端读到的报价有变化");
            var decoded = (ServerPackets.NPCRepair)Packet.ReadServerFrame(bytes, 0, bytes.Length);
            Check.That(decoded.Rate == packet.Rate && decoded.LosesDurability == flag, "新旧修理报价读回不一致");
            string expected = flag switch { true => "修后 4/4，上限少 1", false => "修后 5/5，上限不变", _ => "" };
            Check.That(ClientRules.RepairPreview(PanelType.Repair, item, decoded.LosesDurability) == expected &&
                ClientRules.RepairPreview(PanelType.SpecialRepair, item, flag) == "", "普修或特修预览不符");
        }
        Check.That(item.CurrentDura == 247 && item.MaxDura == 5000, "预览修改了物品");
        item.CurrentDura = 4971;
        Check.That(ClientRules.RepairPreview(PanelType.Repair, item, true) == "修后 5/5，上限不变", "缺 29 点不应减上限");
        item.CurrentDura = 4970;
        Check.That(ClientRules.RepairPreview(PanelType.Repair, item, true) == "修后 4/4，上限少 1", "耐久跨过显示刻度");
        item.MaxDura = 4999;
        item.CurrentDura = 4969;
        Check.That(ClientRules.RepairPreview(PanelType.Repair, item, true) == "修后 4/4，上限略降", "扣损后显示值相同仍应提示");
        item.MaxDura = 60000;
        item.CurrentDura = 0;
        Check.That(ClientRules.RepairPreview(PanelType.Repair, item, true) == "修后 58/58，上限少 2", "多格耐久损耗");
        item.CurrentDura = item.MaxDura;
        Check.That(ClientRules.RepairPreview(PanelType.Repair, item, true) == "" &&
            ClientRules.RepairPreview(PanelType.Repair, null, true) == "", "满耐久或取回物品后预览应消失");
    }
}
