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
        return Task.FromResult("括号名字、聊天点名、脱装备找空格、滚动条、价格、寄信间隔、选中的目标和按编号取图都对");
    }
}
