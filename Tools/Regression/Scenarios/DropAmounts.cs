using System.Drawing;
using System.Reflection;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirNetwork;
using Server.MirObjects;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1312, "死亡掉落的数量和销毁物品的回话")]
    public static async Task<string> DropAmounts(string root, string evidence, CancellationToken token)
    {
        string path = Path.Combine(evidence, "掉落数量规则");
        await using (var lab = new Lab(root, path)) await lab.Start(Lab.FirstPort, token, "storage-DropAmount");
        string[] rows = File.ReadAllLines(Path.Combine(path, "核对.txt"));
        int bad = rows.Count(x => !x.StartsWith("通过 "));
        Check.That(rows.Length == 5 && bad == 0, $"{rows.Length} 项中 {bad} 项失败：{rows.FirstOrDefault(x => !x.StartsWith("通过 "))}");
        return $"{rows.Length} 项通过，核对成叠物品掉落前后数量一致，和没删成时不回已删除";
    }

    internal static void RulesDropAmount(Envir world, string report) => WithRuntimeConnection(line => DropAmountChecks(world, report, line));

    private static void DropAmountChecks(Envir world, string report, MirConnection line)
    {
        var rows = new List<string>();
        void Run(string label, Action check) => RecordContinuity(rows, label, check);
        const BindingFlags inner = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        const int slot = (int)EquipmentSlot.Amulet;
        var here = new Map(new MapInfo { Index = 9, FileName = "验收甲" }) { Width = 40, Height = 40, Cells = new Cell[40, 40], DoorIndex = new Door[40, 40] };
        void Clean() { for (int x = 0; x < 40; x++) for (int y = 0; y < 40; y++) here.Cells[x, y] = new Cell { Attribute = CellAttribute.Walk }; }
        Clean();
        world.BuffInfoList.Clear();
        world.BuffInfoList.AddRange(BuffInfo.Load());
        var info = new CharacterInfo { Name = "验收道士", Index = 991, Level = 40, AccountInfo = new AccountInfo(), Heroes = new HeroInfo[1], GuildIndex = -1 };
        world.CharacterList.Add(info);
        var player = new PlayerObject { Account = info.AccountInfo, Connection = line, Info = info, Stats = new Stats { [Stat.HP] = 100 }, HP = 100, CurrentMap = here, CurrentLocation = new Point(20, 20) };
        info.Player = player;
        info.Mount = new MountInfo(player);
        player.Node = new LinkedListNode<MapObject>(player);
        player.Report = new Reporting(player);
        world.Players.Add(player);
        var kind = new ItemInfo { Index = 9903, Name = "QaAmulet", Type = ItemType.Amulet, StackSize = 100, Durability = 1 };
        void Drops(string name)
        {
            int nothing = 0;
            for (int turn = 0; turn < 300; turn++)
            {
                Clean();
                var pile = info.Equipment[slot] = new UserItem(kind) { UniqueID = (ulong)(80000 + turn), Count = 10 };
                typeof(PlayerObject).GetMethods(inner).First(x => x.Name == name).Invoke(player, [null]);
                var fallen = here.Cells.Cast<Cell>().SelectMany(x => x.Objects ?? []).OfType<ItemObject>().Where(x => x.Item != null).ToList();
                Check.That(fallen.All(x => x.Item.Count > 0), "地上有数量是零的东西");
                int left = info.Equipment[slot]?.Count ?? 0;
                Check.That(left + fallen.Sum(x => x.Item.Count) == 10, $"原来 10 张，剩 {left}，地上 {fallen.Sum(x => x.Item.Count)}");
                if (fallen.Count == 0) nothing++;
            }
            Check.That(nothing is > 0 and < 300, $"300 次里有 {nothing} 次没掉");
        }
        Run("普通死亡", () => Drops("DeathDrop"));
        Run("红名死亡", () => Drops("RedDeathDrop"));

        info.Equipment[slot] = null;
        var queue = (IEnumerable<Packet>)typeof(MirConnection).GetField("_sendList", inner)!.GetValue(line)!;
        int Replies() => queue.OfType<S.DeleteItem>().Count();
        UserItem Put(bool rented)
        {
            var item = info.Inventory[10] = new UserItem(kind) { UniqueID = 90001, Count = 5 };
            if (rented) item.RentalInformation = new RentalInformation { OwnerName = "验收物主", BindingFlags = BindMode.DontDrop };
            return item;
        }
        Run("死着不能销毁", () =>
        {
            Put(false);
            player.Dead = true;
            int before = Replies();
            player.DeleteItem(90001, 1);
            player.Dead = false;
            Check.That(Replies() == before && info.Inventory[10]?.Count == 5, "回了已删除");
        });
        Run("租来的和没有的不能销毁", () =>
        {
            Put(true);
            int before = Replies();
            player.DeleteItem(90001, 5);
            player.DeleteItem(12345, 1);
            Check.That(Replies() == before && info.Inventory[10]?.Count == 5, "回了已删除");
        });
        Run("正常销毁回实际数量", () =>
        {
            Put(false);
            player.DeleteItem(90001, 2);
            Check.That(info.Inventory[10]?.Count == 3 && queue.OfType<S.DeleteItem>().Last().Count == 2, "数量不对");
            player.DeleteItem(90001, 0);
            Check.That(info.Inventory[10] == null && queue.OfType<S.DeleteItem>().Last().Count == 3, "全部销毁时数量不对");
        });
        File.WriteAllLines(Path.Combine(report, "核对.txt"), rows);
    }
}
