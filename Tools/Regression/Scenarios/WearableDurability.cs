using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(126, "装备零持久规则与重启回读")]
    public static async Task<string> WornItemDurability(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "装备零持久"));
        await lab.Start(Lab.FirstPort, token, "wearable-zero");
        ulong preserved;
        using (var ordinary = await Join(1, Lab.FirstPort, true, token))
        {
            preserved = await WearAndHit(ordinary, token);
            await ordinary.Expect<S.DuraChanged>(token, packet => packet.UniqueID == preserved && packet.CurrentDura == 0);
        }
        await lab.Stop();
        var before = ReadAccounts(lab).Single();
        Check.That(before.Characters.Single().Items.Count(item => item.UniqueID == preserved) == 1,
            "默认关闭时零持久武器被删除");

        string setup = Path.Combine(lab.NodeDirectory(Lab.FirstPort), "Configs", "Setup.ini");
        var config = new InIReader(setup);
        config.Write("Optional", "DeleteItemDuraZero", true);
        Check.That(new InIReader(setup).ReadBoolean("Optional", "DeleteItemDuraZero", false, false), "未保存装备零持久开关");
        await lab.Start(Lab.FirstPort, token, "resume-node");

        ulong destroyed;
        using (var enabled = await Join(2, Lab.FirstPort, true, token))
        {
            destroyed = await WearAndHit(enabled, token);
            await enabled.Expect<S.DeleteItem>(token, packet => packet.UniqueID == destroyed && packet.Count == 1);
        }
        await lab.Stop();
        var after = ReadAccounts(lab);
        var items = after.SelectMany(account => account.Characters).SelectMany(role => role.Items).ToArray();
        Check.That(items.Count(item => item.UniqueID == preserved) == 1 && items.All(item => item.UniqueID != destroyed) &&
            after.All(account => account.Gold == Fixture.StartingGold && account.Credit == 0), "重启后装备持久处理与开关不符");
        return "默认关闭时武器持久归零仍保留；保存开启并重启后，新损坏的武器移除，旧零持久武器仍保留";

        static async Task<ulong> WearAndHit(Bot player, CancellationToken token)
        {
            var weapon = player.Bag.Values.Single(item => item.ItemIndex == Fixture.Sword);
            Check.That(weapon.CurrentDura == 1, "试验武器初始持久不为 1");
            await player.Send(new C.EquipItem { Grid = MirGridType.Inventory, UniqueID = weapon.UniqueID, To = (int)EquipmentSlot.Weapon }, token);
            await player.Expect<S.EquipItem>(token, packet => packet.UniqueID == weapon.UniqueID && packet.Success);
            await Place(player, 22, 15, token);
            await player.Until(() => player.Monsters.Values.Any(monster => monster.Name == "验收鸡" && !monster.Dead), token);
            var chicken = player.Monsters.Values.Single(monster => monster.Name == "验收鸡" && !monster.Dead);
            await Swing(player, Functions.DirectionFromPoint(player.Location, chicken.Location), token);
            await player.Expect<S.ObjectDied>(token, packet => packet.ObjectID == chicken.ObjectID);
            return weapon.UniqueID;
        }
    }
}
