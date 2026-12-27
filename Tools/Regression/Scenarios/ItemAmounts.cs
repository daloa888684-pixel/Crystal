using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(222, "物品命令数量、持久与唯一编号边界")]
    public static async Task<string> ItemAmounts(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "物品数量与持久"));
        const int port = Lab.FirstPort;
        await lab.Start(port, token, "item-amounts");
        UserItem bound, free;
        ulong original, made, other;
        using (var a = await Join(1, port, true, token))
        using (var b = await Join(2, port, true, token))
        {
            var beforeA = a.Bag.Keys.Order().ToArray();
            var beforeB = b.Bag.Keys.Order().ToArray();
            original = b.Bag.Values.Single(i => i.ItemIndex == Fixture.Sword).UniqueID;
            var failures = new List<string>();
            foreach (string amount in new[] { "-1", "65536", "abc", "0" })
            {
                int old = a.Bag.Count;
                await a.Chat("@MAKE 验收木剑 " + amount, token);
                await a.Ping(token);
                if (a.Bag.Count != old) failures.Add($"@MAKE {amount} 多发 {a.Bag.Count - old}");
                else await a.Expect<S.Chat>(token, c => c.Message == "物品数量或堆叠上限无效。");
            }
            await Page(b, "@Invalid", "INVALID");
            foreach (string fail in new[] { "ZERO", "NEG", "BIG", "DURA", "TEXT" })
                if (b.HasBuffered<S.Chat>(c => c.Message == "QA-AMT:" + fail + "-PASS"))
                    failures.Add("CHECKITEM 错误满足 " + fail);
            if (!beforeB.SequenceEqual(b.Bag.Keys.Order())) failures.Add("GIVEITEM 非法参数发出物品");
            await Page(b, "@Take", "TAKE");
            if (!beforeB.SequenceEqual(b.Bag.Keys.Order())) failures.Add($"TAKEITEM 非法参数后剩余 {b.Bag.Count}/{beforeB.Length}");
            Check.That(failures.Count == 0 && beforeA.SequenceEqual(a.Bag.Keys.Order()), string.Join("，", failures));

            await a.Chat("@MAKE 验收木剑", token);
            var one = (await a.Expect<S.GainedItem>(token, p => p.Item.ItemIndex == Fixture.Sword)).Item;
            made = one.UniqueID;
            Check.That(one.GMMade && one.Count == 1 && !beforeA.Contains(made), "省略数量没有只发一个新编号");
            await Page(b, "@Give", "GIVE");
            var received = b.Bag.Values.Where(i => i.ItemIndex == Fixture.Sword && i.UniqueID != original).ToArray();
            bound = received.Single(i => i.SoulBoundId >= 0);
            free = received.Single(i => i.SoulBoundId == -1);
            Check.That(bound.ExpireInfo != null && free.ExpireInfo != null &&
                bound.ExpireInfo.ExpiryDate.Kind == DateTimeKind.Utc && free.ExpireInfo.ExpiryDate.Kind == DateTimeKind.Utc &&
                Math.Abs((free.ExpireInfo.ExpiryDate - bound.ExpireInfo.ExpiryDate).TotalSeconds - 6000) < 2 &&
                Math.Abs((bound.ExpireInfo.ExpiryDate - DateTime.UtcNow).TotalMinutes - 20) < 2,
                "绑定、分钟或秒到期不符");
            await Page(b, "@Count", "COUNT");
            Check.That(!b.HasBuffered<S.Chat>(p => p.Message == "QA-AMT:TOO-HIGH"), "低于持久门槛仍匹配");
            await b.Send(new C.EquipItem { Grid = MirGridType.Inventory, To = (int)EquipmentSlot.Weapon, UniqueID = original }, token);
            await b.Expect<S.EquipItem>(token, p => p.UniqueID == original && p.Success);
            await Page(b, "@Remove", "REMOVE:" + original);
            await b.Expect<S.RemoveItem>(token, p => p.Success && p.UniqueID == original);
            await Page(b, "@Erase", "ERASE");
            await b.Expect<S.DeleteItem>(token, p => p.UniqueID == original && p.Count == 1);
            Check.That(!b.HasBuffered<S.DeleteItem>(p => p.UniqueID == original), "重复编号扣了两次");
            await Page(b, "@Normal", "NORMAL");
            Check.That(b.Bag.Values.Count(i => i.ItemIndex == Fixture.Potion) == 1 && b.Bag.Count == 3,
                "普通扣两件时数量或持久不符");
            await Page(b, "@Prefix", "PREFIX");
            Check.That(b.Bag.Keys.Order().SequenceEqual(new[] { free.UniqueID, bound.UniqueID }.Order()), "前缀扣除越界");
            await b.Chat("@MAKE RegressionSword 2", token);
            var two = (await b.Expect<S.GainedItem>(token, p => p.Item.ItemIndex == Fixture.Sword && p.Item.GMMade)).Item;
            var three = (await b.Expect<S.GainedItem>(token, p => p.Item.ItemIndex == Fixture.Sword && p.Item.GMMade)).Item;
            other = two.UniqueID;
            Check.That(other != three.UniqueID && b.Bag.Count == 4 && a.Bag.Count == beforeA.Length + 1,
                "两件制造数量、唯一编号或账号隔离错误");
        }
        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using var first = await Join(1, port, false, token);
        using var second = await Join(2, port, false, token);
        Check.That(first.Bag.Count == 3 && first.Bag[made].GMMade && second.Bag.Count == 4 &&
            second.Bag[other].GMMade && second.Bag.Values.Count(i => i.GMMade) == 2 &&
            !second.Bag.ContainsKey(original) && second.InitialEquipment[(int)EquipmentSlot.Weapon] == null &&
            !first.Bag.Keys.Intersect(second.Bag.Keys).Any(), "重启后制造标记、编号、装备位或跨账号归属不符");
        foreach (var item in new[] { free, bound })
        {
            var copy = second.Bag[item.UniqueID];
            Check.That(copy.SoulBoundId == item.SoulBoundId && copy.ExpireInfo?.ExpiryDate == item.ExpireInfo?.ExpiryDate,
                "重登后绑定或期限变化");
        }
        return "省略数量发 1，指定 2 个编号各异，非法数量和持久不发不扣不放行，绑定、秒和分钟到期、普通及前缀扣除、按编号卸装收回与重启通过";

        async Task Page(Bot user, string page, string reply)
        {
            await user.Select(await OpenGuide(user, token), page, token);
            await user.Expect<S.Chat>(token, p => p.Message == "QA-AMT:" + reply);
            await user.Ping(token);
            await Task.Delay(180, token);
        }
    }
}
