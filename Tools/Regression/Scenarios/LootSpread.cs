using System.Drawing;
using System.Reflection;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;

namespace Regression;

internal static partial class Scenarios
{
    private sealed class LootSource(MonsterInfo info) : MonsterObject(info)
    {
        public void DropNow() => Drop();
    }

    [Scenario(332, "人站满时怪物掉落往外找地方，放不下记日志")]
    public static Task<string> LootSpread(string root, string evidence, CancellationToken token)
    {
        // 新类用反射取，这样没有这个功能的旧引擎也能编译，并且会在第 2 步失败。
        Type? spread = typeof(MonsterObject).Assembly.GetType("Server.MirObjects.LootSpread");
        var range = spread?.GetProperty("Range");
        const int size = 41, amount = 40;
        var centre = new Point(20, 20);
        var spawned = new List<ItemObject>();
        string home = Directory.GetCurrentDirectory();
        try
        {
            // 1. 平时：没人站着，照旧掉在 4 格内，一格一件
            var (map, boss) = Scene(null);
            var items = Kill(map, boss, out var log);
            Check.That(items.Count == amount && items.All(i => Far(i) <= Settings.DropRange) &&
                items.Select(i => i.CurrentLocation).Distinct().Count() == amount && log.Length == 0, "平时的掉落位置变了");

            var (_, reference) = Scene(null);
            foreach (var actual in items.OrderBy(i => i.Item.UniqueID))
            {
                var expected = new ItemObject(reference, new UserItem(actual.Item.Info));
                spawned.Add(expected);
                Check.That(expected.Drop(Settings.DropRange) && actual.CurrentLocation == expected.CurrentLocation,
                    $"开阔地第 {actual.Item.UniqueID} 件应落在 {expected.CurrentLocation}，实际 {actual.CurrentLocation}");
            }

            // 两墙之间只有一条直道。近处 9 格能叠 45 件，只有第 46 件才该落到第 5 格。
            int capacity = (2 * Settings.DropRange + 1) * Settings.DropStackSize;
            foreach (int count in new[] { amount, capacity, capacity + 1 })
            {
                (map, boss) = Scene(null, count: count);
                for (int y = 0; y < size; y++)
                    map.Cells[centre.X - 1, y].Attribute = map.Cells[centre.X + 1, y].Attribute = CellAttribute.HighWall;

                ulong first = Envir.Main.NextUserItemID + 1;
                items = Kill(map, boss, out log);
                var ordered = items.OrderBy(i => i.Item.UniqueID).ToArray();
                Check.That(ordered.Length == count && log.Length == 0, $"过道应落 {count} 件，实际 {items.Count} 件，日志 {log.Length} 条");
                Check.That(ordered.GroupBy(i => i.CurrentLocation).All(g => g.Count() <= Settings.DropStackSize), "一格叠放超过上限");
                for (int i = 0; i < count; i++)
                {
                    var item = ordered[i];
                    Check.That(item.Item.UniqueID == first + (ulong)i && item.Item.Count == 1, $"第 {i + 1} 件的编号或件数不对");
                    Check.That(item.CurrentLocation.X == centre.X &&
                        (i < capacity ? Far(item) <= Settings.DropRange : Far(item) == Settings.DropRange + 1),
                        $"过道共 {count} 件，第 {i + 1} 件落在 {item.CurrentLocation}，距首领 {Far(item)} 格");
                }
            }

            // 2. 4 格内站满人：一件不少，掉在 5 到 10 格，由近到远
            (map, boss) = Scene(null);
            Crowd(map, Settings.DropRange);
            items = Kill(map, boss, out log);
            Check.That(items.Count == amount, $"4 格内站满人时应掉 {amount} 件，实际 {items.Count} 件");
            Check.That(items.All(i => Far(i) == Settings.DropRange + 1) && log.Length == 0, "没有掉在最近的空格上");

            // 3. 金币也一样
            (map, boss) = Scene(null, gold: 1000);
            Crowd(map, Settings.DropRange);
            items = Kill(map, boss, out log);
            Check.That(items.Count == 1 && items[0].Gold > 0 && log.Length == 0, "站满人时金币没有掉出来");

            // 4. 屋子里站满人：不许掉到墙外，记一条日志写清件数
            (map, boss) = Scene(Settings.DropRange + 1);
            Crowd(map, Settings.DropRange);
            items = Kill(map, boss, out log);
            Check.That(items.Count == 0, "掉到墙外去了");
            Check.That(log.Length == 1 && log[0].Contains("掉落放不下") && log[0].Contains($"{amount} 件") && log[0].Contains("20,20"),
                "放不下时应只记一条日志：" + string.Join("｜", log));

            // 5. 门关着算墙，门开着能过去
            foreach (bool open in new[] { false, true })
            {
                (map, boss) = Scene(Settings.DropRange + 1);
                Crowd(map, Settings.DropRange);
                var gate = new Point(centre.X + Settings.DropRange + 1, centre.Y);
                map.Cells[gate.X, gate.Y] = new Cell { Attribute = CellAttribute.Walk };
                map.DoorIndex[gate.X, gate.Y] = new Door { DoorState = open ? DoorState.Open : DoorState.Closed };
                items = Kill(map, boss, out log);
                Check.That(items.Count == (open ? amount : 0), $"门{(open ? "开" : "关")}着时掉了 {items.Count} 件");
            }

            // 近处隔墙的空位不算，人物站满这一侧时继续向外找。关着的门也一样。
            foreach (bool door in new[] { false, true })
            {
                (map, boss) = Scene(null, gold: door ? 1000u : 0);
                int wall = centre.X + 1;
                for (int y = 0; y < size; y++) map.Cells[wall, y].Attribute = CellAttribute.HighWall;
                if (door)
                {
                    map.Cells[wall, centre.Y].Attribute = CellAttribute.Walk;
                    map.DoorIndex[wall, centre.Y] = new Door { DoorState = DoorState.Closed };
                }
                Crowd(map, Settings.DropRange, new Point(wall + 1, centre.Y));
                items = Kill(map, boss, out log);
                Check.That(items.Count == (door ? 1 : amount) && items.All(i => i.CurrentLocation.X < wall &&
                    Far(i) > Settings.DropRange && Far(i) <= 10) && log.Length == 0, "掉落应在首领这一侧能走到的空地");
            }

            // 6. 10 格内只剩两个空格：叠满 5 件一格，剩下的记日志
            (map, boss) = Scene(null);
            Crowd(map, 10, new Point(centre.X + 7, centre.Y), new Point(centre.X, centre.Y - 9));
            items = Kill(map, boss, out log);
            Check.That(items.Count == 2 * Settings.DropStackSize && log.Length == 1 && log[0].Contains($"{amount - items.Count} 件"),
                $"两个空格应放 {2 * Settings.DropStackSize} 件，实际 {items.Count} 件，日志 {log.Length} 条");

            // 7. 填 0 = 老样子，不往外找
            range!.SetValue(null, 0);
            (map, boss) = Scene(null);
            Crowd(map, Settings.DropRange);
            items = Kill(map, boss, out log);
            Check.That(items.Count == 0 && log.Length == 1, "填 0 时仍往外找，或没记日志");

            (map, boss) = Scene(1);
            items = Kill(map, boss, out log);
            Check.That(items.Count == Settings.DropStackSize && items.All(i => i.CurrentLocation == centre) &&
                log.Length == 1, "不往外找时仍要用脚下的空位，不穿墙");

            // 8. 配置文件：没有就写一份；填错用中文说明并按默认；填对就用
            string folder = Path.Combine(evidence, "掉落配置");
            Directory.CreateDirectory(folder);
            Directory.SetCurrentDirectory(folder);
            string ini = Path.Combine(Settings.ConfigPath, "LootSpread.ini");
            Check.That(LoadLimit(null) == 10 && File.ReadAllText(ini).Contains("最远格数=10") && LoadLimit(null) == 10, "默认配置不对");
            Check.That(LoadLimit("最远格数=0") == 0 && LoadLimit("[掉落]\n; 说明\n最远格数 = 15") == 15, "填的格数没有生效");
            foreach (string wrong in new[] { "最远格数=很远", "最远格数=21", "最远格数=-1", "" })
            {
                MessageQueue.Instance.MessageLog.Clear();
                Check.That(LoadLimit(wrong) == 10 && MessageQueue.Instance.MessageLog.Any(line => line.Contains("最远格数")), "填错时没有提示：" + wrong);
            }

            int LoadLimit(string? text)
            {
                if (text != null) File.WriteAllText(ini, text);
                spread!.GetMethod("Load")!.Invoke(null, null);
                return (int)range.GetValue(null)!;
            }
        }
        finally
        {
            Directory.SetCurrentDirectory(home);
            range?.SetValue(null, 10);
            foreach (var item in spawned.Where(item => item.Node != null)) Envir.Main.Objects.Remove(item.Node);
        }
        return Task.FromResult("开阔地逐件落点不变，过道前 45 件留在近处，第 46 件在第 5 格，4 格站满 40 件全落在第 5 格，不穿墙不过关着的门，放不下只记一条日志，配置读写与填错提示均通过");

        int Far(ItemObject item) => Math.Max(Math.Abs(item.CurrentLocation.X - centre.X), Math.Abs(item.CurrentLocation.Y - centre.Y));

        (Map, LootSource) Scene(int? wall, uint gold = 0, int count = amount)
        {
            var map = new Map(new MapInfo { Index = 99, FileName = "qa-loot", Title = "掉落测试" })
                { Width = size, Height = size, Cells = new Cell[size, size], DoorIndex = new Door[size, size] };
            for (int x = 0; x < size; x++)
                for (int y = 0; y < size; y++)
                    map.Cells[x, y] = new Cell
                    {
                        Attribute = Math.Max(Math.Abs(x - centre.X), Math.Abs(y - centre.Y)) == wall ? CellAttribute.HighWall : CellAttribute.Walk
                    };
            var info = new MonsterInfo { Index = 9901, Name = "QaLootBoss", Level = 1, Image = Monster.Hen };
            if (gold > 0) info.Drops.Add(new DropInfo { Chance = 1, Gold = gold });
            else
                for (int i = 0; i < count; i++)
                    info.Drops.Add(new DropInfo { Chance = 1, Item = new ItemInfo { Index = 9901, Name = "QaLoot", Type = ItemType.Nothing, StackSize = 1 } });
            return (map, new LootSource(info) { CurrentMap = map, CurrentLocation = centre, Dead = true });
        }

        void Crowd(Map map, int distance, params Point[] free)
        {
            for (int x = centre.X - distance; x <= centre.X + distance; x++)
                for (int y = centre.Y - distance; y <= centre.Y + distance; y++)
                    if (!free.Contains(new Point(x, y)))
                        map.Cells[x, y].Add(new LootSource(new MonsterInfo { Name = "QaCrowd", Level = 1, Image = Monster.Hen })
                            { CurrentMap = map, CurrentLocation = new Point(x, y) });
        }

        List<ItemObject> Kill(Map map, LootSource boss, out string[] log)
        {
            token.ThrowIfCancellationRequested();
            MessageQueue.Instance.MessageLog.Clear();
            boss.DropNow();
            log = MessageQueue.Instance.MessageLog.ToArray();
            var found = map.Cells.Cast<Cell>().Where(cell => cell.Objects != null)
                .SelectMany(cell => cell.Objects).OfType<ItemObject>().ToList();
            spawned.AddRange(found);
            return found;
        }
    }
}
