using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(174, "ET 死亡免掉次数和脚本主动掉装备")]
    public static async Task<string> EtDeathEquipment(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "ET死亡装备"));
        const int port = Lab.FirstPort;
        await lab.Start(port, token, "et-death-equipment");
        ulong witnessWeapon;
        using (var player = await Join(1, port, false, token))
        using (var witness = await Join(2, port, false, token))
        {
            await Reply(player, "@ReadZero", "QA-DEATH-ZERO");
            await Reply(player, "@Prepare", "QA-DEATH-PREPARED");
            await Reply(witness, "@ReadZero", "QA-DEATH-ZERO");

            await KillAndRevive(player, "@TestNoDrop");
            await Reply(player, "@ReadOne", "QA-DEATH-ONE");
            await KillAndRevive(player, "@TestDeath");
            await witness.Ping(token);
            Check.That(!witness.HasBuffered<S.ObjectItem>(p => p.Name is "验收木剑" or "验收项链" or "验收绑定手镯"),
                "免掉保护未保留同一次死亡的装备");
            await Reply(player, "@ReadZero", "QA-DEATH-ZERO");

            await Select(player, "@TestDeath");
            await player.Expect<S.Death>(token);
            await witness.Expect<S.ObjectItem>(token, p => p.Name == "验收木剑");
            await witness.Expect<S.ObjectItem>(token, p => p.Name == "验收项链");
            await witness.Ping(token);
            Check.That(!witness.HasBuffered<S.ObjectItem>(p => p.Name == "验收绑定手镯"),
                "绑定装备落到地面");

            witnessWeapon = witness.InitialEquipment[(int)EquipmentSlot.Weapon]!.UniqueID;
            await Select(witness, "@DropWeapon");
            await witness.Expect<S.DeleteItem>(token, p => p.UniqueID == witnessWeapon && p.Count == 1);
            var ground = await witness.Expect<S.ObjectItem>(token, p => p.Name == "验收木剑");
            await ExpectReply(witness, "QA-DEATH-DROP:[验收木剑]");
            await Place(witness, ground.Location.X, ground.Location.Y, token);
            await witness.PickUp(token);
            await witness.Expect<S.GainedItem>(token, p => p.Item.UniqueID == witnessWeapon);
            await Reply(witness, "@DropBound", "QA-DEATH-DROP:[]");
            await Reply(witness, "@DropRandom", "QA-DEATH-DROP:[验收项链]");
            await witness.Expect<S.ObjectItem>(token, p => p.Name == "验收项链");
            await witness.Ping(token);
            Check.That(!witness.HasBuffered<S.Chat>(p => p.Message.StartsWith("QA-ET-OFF", StringComparison.Ordinal) ||
                p.Message.StartsWith("QA-OLD-UNEQUIP", StringComparison.Ordinal)), "主动掉落触发了卸装脚本");

            await Reply(witness, "@Prepare", "QA-DEATH-PREPARED");
            await witness.Send(new C.LogOut(), token);
            await witness.Expect<S.LogOutSuccess>(token);
        }
        using (var relogged = await Join(2, port, false, token))
            await Reply(relogged, "@ReadZero", "QA-DEATH-ZERO");

        await lab.Stop();
        var roles = ReadAccounts(lab);
        var actor = roles.Single(p => p.AccountID == "QaAccount001").Characters.Single().Items;
        var observer = roles.Single(p => p.AccountID == "QaAccount002").Characters.Single().Items;
        Check.That(actor.Count(p => p.ItemIndex is Fixture.Sword or 31) == 0 && actor.Count(p => p.ItemIndex == 32) == 1 &&
            observer.Count(p => p.UniqueID == witnessWeapon) == 1 && observer.Count(p => p.ItemIndex == 31) == 0 &&
            observer.Count(p => p.ItemIndex == 32) == 1, "隔离库装备归属、绑定装备或拾回数量不一致");

        return "双角色验证设置、加减、检测、免掉死亡不扣、一次保全本可落地装备、退出清零，主动指定和随机实物落地、绑定限制、拾回原编号、卸装回调不执行";

        async Task Select(Bot client, string page)
        {
            uint npc = await OpenGuide(client, token);
            await client.Select(npc, page, token);
        }

        async Task Reply(Bot client, string page, string expected)
        {
            await Select(client, page);
            await ExpectReply(client, expected);
        }

        async Task ExpectReply(Bot client, string expected)
        {
            var packet = await client.Expect<S.Chat>(token, p => p.Message.StartsWith("QA-DEATH-", StringComparison.Ordinal));
            Check.That(packet.Message == expected, $"脚本回读应为 {expected}，实际 {packet.Message}");
        }

        async Task KillAndRevive(Bot client, string page)
        {
            await Select(client, page);
            await client.Expect<S.Death>(token);
            await client.Send(new C.TownRevive(), token);
            await client.Expect<S.Revived>(token);
        }
    }
}
