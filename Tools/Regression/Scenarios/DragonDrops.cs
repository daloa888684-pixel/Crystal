using System.Drawing;
using System.Reflection;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;

namespace Regression;

internal static partial class Scenarios
{
    private sealed class DragonRecipient(MonsterInfo info) : MonsterObject(info)
    {
        public uint Received;
        public override bool CanGainGold(uint gold) => true;
        public override void WinGold(uint gold) => Received += gold;
    }

    [Scenario(334, "破天魔龙按顺序安放每一笔掉落")]
    public static Task<string> DragonDrops(string root, string evidence, CancellationToken token)
    {
        const int centre = 14, size = 29;
        var origin = new Point(centre, centre);
        var monster = new MonsterInfo { Index = 9902, Name = "QaDragon", Level = 1, Image = Monster.Hen };
        var info = new DragonInfo();
        var first = new DragonInfo.DropInfo { Chance = 1, Item = new ItemInfo { Index = 9903, Name = "QaFirst", StackSize = 1 } };
        var last = new DragonInfo.DropInfo { Chance = 1, Item = new ItemInfo { Index = 9904, Name = "QaLast", StackSize = 1 } };
        var coins = new DragonInfo.DropInfo { Chance = 1, Gold = 1000 };
        var spawned = new List<ItemObject>();
        try
        {
            info.Drops[0] = [first, coins, last];
            var items = Drop(false, null);
            Check.That(items.Count == 3 && items.All(i => Math.Abs(i.CurrentLocation.X - centre) == 2 &&
                i.CurrentLocation.Y - centre is 3 or 4), "原有的龙区落点改变了");

            var receiver = new DragonRecipient(monster);
            items = Drop(true, false, receiver);
            Check.That(items.Count == 0 && receiver.Received is >= 500 and < 1500, "门关着时仍应照常发放后面的金币");

            items = Drop(true, null);
            Check.That(items.Count == 3 && items.Count(i => i.Gold is >= 500 and < 1500) == 1 &&
                items.All(i => Distance(i.CurrentLocation) == 5) && items.Select(i => i.CurrentLocation).Distinct().Count() == 3,
                $"物品和金币应落到最近的三格，实际掉了 {items.Count} 件");

            var owner = new DragonRecipient(monster);
            items = Drop(true, null, owner);
            Check.That(owner.Received is >= 500 and < 1500 && items.Count == 2 &&
                items.All(item => item.Owner == owner && item.OwnerTime > Envir.Main.Time && item.Gold == 0),
                "外圈物品应保留归属和保护时间，金币应只给归属人一次");

            info.Drops[0] = [coins, first, last];
            items = Drop(true, false);
            var log = MessageQueue.Instance.MessageLog.Where(line => line.Contains("掉落放不下")).ToList();
            Check.That(items.Count == 0 && log.Count == 1 && log[0].Contains("3 件") && log[0].Contains("金币") &&
                log[0].Contains("QaFirst") && log[0].Contains("QaLast"), "每笔放不下的掉落应合记一行");
            items = Drop(true, true);
            Check.That(items.Count == 3, "开门以后应能落到外圈");
        }
        finally
        {
            foreach (var item in spawned.Where(item => item.Node != null)) Envir.Main.Objects.Remove(item.Node);
        }
        return Task.FromResult("原落点优先，物品和金币按可达空位放置，后面的奖励继续处理，放不下的合记一行");

        int Distance(Point p) => Math.Max(Math.Abs(p.X - centre), Math.Abs(p.Y - centre));

        List<ItemObject> Drop(bool crowd, bool? door, DragonRecipient? owner = null)
        {
            token.ThrowIfCancellationRequested();
            var map = new Map(new MapInfo { Index = 98, FileName = "qa-dragon", Title = "龙区" })
                { Width = size, Height = size, Cells = new Cell[size, size], DoorIndex = new Door[size, size] };
            for (int x = 0; x < size; x++)
                for (int y = 0; y < size; y++)
                {
                    var p = new Point(x, y);
                    var cell = map.Cells[x, y] = new Cell
                    {
                        Attribute = door.HasValue && Distance(p) == 5 ? CellAttribute.HighWall : CellAttribute.Walk
                    };
                    if (crowd && Distance(p) <= 4) cell.Add(new LootSource(monster) { CurrentMap = map, CurrentLocation = p });
                }
            if (door.HasValue)
            {
                map.Cells[centre + 5, centre] = new Cell { Attribute = CellAttribute.Walk };
                map.DoorIndex[centre + 5, centre] = new Door { DoorState = door.Value ? DoorState.Open : DoorState.Closed };
            }
            var dragon = new Dragon(info) { LinkedMonster = new LootSource(monster) { CurrentMap = map, CurrentLocation = origin, EXPOwner = owner } };
            typeof(Dragon).GetField("DropArea", BindingFlags.Instance | BindingFlags.NonPublic)!
                .SetValue(dragon, new Rectangle(centre - 2, centre, 4, 4));
            MessageQueue.Instance.MessageLog.Clear();
            dragon.Drop(1);
            var found = map.Cells.Cast<Cell>().Where(cell => cell.Objects != null)
                .SelectMany(cell => cell.Objects).OfType<ItemObject>().ToList();
            spawned.AddRange(found);
            return found;
        }
    }
}
