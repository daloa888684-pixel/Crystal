using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(221, "ET 人物爆率、单件防护与红名掉落开关")]
    public static async Task<string> EtPlayerDrop(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        foreach (var (profile, sword, potion) in new[]
        {
            ("white", true, true), ("red", true, true), ("bag", false, true), ("blocked", false, false)
        })
        {
            await using var lab = new Lab(root, Path.Combine(evidence, "人物爆率-" + profile));
            await lab.Start(port, token, "player-drop-" + profile);
            var before = new Dictionary<string, HashSet<ulong>>();
            using (var a = await Join(1, port, false, token))
            using (var b = await Join(2, port, false, token))
            {
                foreach (var owner in new[] { a, b })
                {
                    await owner.Chat("@GAMEMASTER", token);
                    await owner.Expect<S.Chat>(token, p => p.Message is "Normal Mode." or "普通模式。");
                    var equipped = owner.InitialEquipment.OfType<UserItem>().Select(i => i.UniqueID);
                    var ids = equipped.Concat(owner.Bag.Keys).ToHashSet();
                    Check.That(ids.Count == 5, profile + " 装备和背包应有 5 件不同编号");
                    before.Add(owner == a ? "QaAccount001" : "QaAccount002", ids);
                }
                const string account = "QaAccount002";
                ulong weapon = b.InitialEquipment[(int)EquipmentSlot.Weapon]!.UniqueID;
                ulong medicine = b.Bag.Values.Single(i => i.ItemIndex == Fixture.Potion &&
                    i.AddedStats[Stat.EtItemProtection] == 0).UniqueID;
                var lost = new Dictionary<ulong, string>();
                if (sword) lost.Add(weapon, "验收木剑");
                if (potion) lost.Add(medicine, "验收药水");
                before[account].ExceptWith(lost.Keys);
                await Page(a, "@Attack", "ATTACK:100:0");
                bool white = profile == "white";
                await Page(b, white ? "@White" : "@Red", white ? "WEAK:0:100" : "WEAK:300:100");
                await b.Expect<S.HealthChanged>(token, p => p.HP == 1);
                await Place(a, 24, 19, token);
                await Place(b, 25, 19, token);
                await a.Send(new C.ChangeAMode { Mode = AttackMode.All }, token);
                await a.Expect<S.ChangeAMode>(token, p => p.Mode == AttackMode.All);
                var death = b.Expect<S.Death>(token, seconds: 18);
                for (int attempt = 0; attempt < 8 && !death.IsCompleted; ++attempt)
                {
                    await Swing(a, MirDirection.Right, token);
                    await Task.WhenAny(death, Task.Delay(1450, token));
                }
                await death;
                var seen = new HashSet<uint>();
                foreach (var (uid, name) in lost)
                {
                    await b.Expect<S.DeleteItem>(token, p => p.UniqueID == uid && p.Count == 1);
                    var onGround = await a.Expect<S.ObjectItem>(token, p => p.Name == name);
                    Check.That(seen.Add(onGround.ObjectID), profile + " 重复地面编号");
                }
                await b.Ping(token);
                await a.Ping(token);
                Check.That(!b.HasBuffered<S.DeleteItem>(p => before[account].Contains(p.UniqueID) || lost.ContainsKey(p.UniqueID)) &&
                    !a.HasBuffered<S.ObjectItem>(p => p.Name is "验收药水" or "验收木剑" or "验收项链" or "验收绑定手镯"),
                    profile + " 额外扣除或不应落地的物品");
            }
            await lab.Stop();
            var accounts = ReadAccounts(lab);
            foreach (var (name, ids) in before)
            {
                var actual = accounts.Single(ac => ac.AccountID == name).Characters.Single().Items.Select(i => i.UniqueID);
                Check.That(actual.Order().SequenceEqual(ids.Order()), profile + " 存档物品和编号错位 " + name);
            }
        }
        return "人物 100、怪物 0，实际击杀白名、红名、红名禁装备、红名全关分别掉落 2、2、1、0，逐件防爆、绑定和双方存档编号一致";

        async Task Page(Bot user, string page, string expected)
        {
            await user.Select(await OpenGuide(user, token), page, token);
            var message = await user.Expect<S.Chat>(token, p => p.Message.StartsWith("QA-EXTRA:", StringComparison.Ordinal));
            Check.That(message.Message == "QA-EXTRA:" + expected, $"{page} 实际 {message.Message}，目标 {expected}");
        }
    }
}
