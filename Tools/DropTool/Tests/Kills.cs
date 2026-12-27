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
        player.Node = new LinkedListNode<MapObject>(player); // 在线的人，脚本才肯跑
        var victim = new Victim(info) { CurrentMap = map, EXPOwner = player };
        for (int i = 0; i < count; i++)
        {
            victim.SetMonsterType(rates.Rarity ? MonsterRarityData.Roll(RandomProvider.GetThreadRandom()) : MonsterType.Normal);
            victim.Drop();
        }
    }

    private static PlayerObject Someone() { var player = new PlayerObject { Info = new CharacterInfo { Index = 77, Name = "测试人", Level = 60 }, Stats = new Stats() }; player.Node = new LinkedListNode<MapObject>(player); return player; }

    /// <summary>让引擎把一页真的跑几次，看放行几次。跑之前把用过的变量清掉。</summary>
    public static int Ask(string page, ItemInfo item, int times)
    {
        Forget();
        var player = Someone();
        var ask = typeof(Envir).Assembly.GetType("Server.MirEnvir.ScriptTriggers")!.GetMethod("AllowDrop", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        return Enumerable.Range(0, times).Count(_ => (bool)ask.Invoke(null, [player, new DropInfo { Item = item, Page = page }, player])!);
    }

    /// <summary>限量用的变量从头数起。</summary>
    public static void Forget()
    {
        var player = Someone();
        foreach (string name in new[] { "G61", "G62", "G63", "G64", "G65", "U7" })
            if (ScriptVars.TryParseVar(name, out var var)) ScriptVars.SetInt(player, var, 0);
    }
}
