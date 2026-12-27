// SPDX-License-Identifier: GPL-3.0-only
using System.Runtime.CompilerServices;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;

namespace DropTool.Tests;

/// <summary>
/// 真的引擎怪物：死的时候走引擎自己的 MonsterObject.Drop，只把“放到地上”换成记数。
/// 用来核对工具算的、模拟的和引擎实际掉的对不对得上。
/// </summary>
public sealed class Victim : MonsterObject
{
    public static readonly Dictionary<string, long> Items = [];
    public static long GoldTotal;

    private Victim(MonsterInfo info) : base(info) { }

    protected override bool DropItem(UserItem item) { Items[item.Info.Name] = Items.GetValueOrDefault(item.Info.Name) + item.Count; return true; }
    protected override bool DropGold(uint gold) { GoldTotal += gold; return true; }

    public static void Kill(MonsterInfo info, DropTable table, int count, MapInfo place, Rates rates)
    {
        info.Drops = EngineHost.ReadFile(table.File).Drops;
        Server.Settings.DropRate = rates.Global;
        Items.Clear();
        GoldTotal = 0;
        var map = new Map(place);
        var player = new PlayerObject { Info = new CharacterInfo { Index = 77, Name = "测试人", Level = 60 } };
        player.CurrentMap = map;
        player.Stats = new Stats { [Stat.ItemDropRatePercent] = rates.Item, [Stat.GoldDropRatePercent] = rates.Gold };
        GomAdminRates.SetRate(player, GomAdminRates.RateKind.Burst, rates.Burst, rates.Burst == 100 ? 0 : -1, false);
        var victim = new Victim(info) { CurrentMap = map, EXPOwner = player };
        for (int i = 0; i < count; i++)
        {
            victim.SetMonsterType(rates.Rarity ? MonsterRarityData.Roll(RandomProvider.GetThreadRandom()) : MonsterType.Normal);
            victim.Drop();
        }
    }
}
