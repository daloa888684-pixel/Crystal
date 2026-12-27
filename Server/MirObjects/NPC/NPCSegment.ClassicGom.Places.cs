using System.Drawing;
using System.Globalization;
using System.Runtime.CompilerServices;
using Server.MirDatabase;
using Server.MirEnvir;

namespace Server.MirObjects;

/// <summary>
/// 老 GOM 的依次传送、动态地图连接、矿石、沙城金库、绑定装备、自动捡取（claude/gom-cmd3-places）。
/// #IF
///   CHECKMINE 名字 数量 [比较符] 纯度 [类型]     背包里纯度够的有没有这么多；不写比较符 = 大于等于，GOM 的 ? 也是
///   CHECKCASTLEGOLD 比较符 数                  沙城金库
///   CHECKITEMADDVALUE 位置 编号 比较符 数       GOM 的编号：0 防御 1 魔御 2 攻击 3 魔法 4 道术（都是上限）
/// #ACT
///   BATCHDELAY 秒，ADDBATCH 地图，BATCHMOVE    把加进来的地图一张一张走一遍，每张停这么久，落点随机
///   ADDMAPGATE 名字 地图 X Y 范围 到达地图 X Y 秒   开一个传送点，坐标写负数是随机，秒数 0 = 一直在；重启就没了
///   DELMAPGATE 名字 地图
///   GETMAPGATE 名字 地图 变量X 变量Y 变量地图 变量X 变量Y
///   TAKEMINE 名字 数量 [比较符] 纯度 [类型]      不够就一件不收
///   TAKECASTLEGOLD 数                         从沙城金库扣，不够就不扣
///   GIVESTATEITEM 名字 扔 交易 存 修 卖 爆 丢弃消失 数量 [新名字]   七个 0 或 1，1 = 不让
///   GETITEMSTONECOUNT 位置 宝石名|* 变量，GETSTONECOUNT 宝石名|* 变量
///   GETITEMADDVALUE 位置 编号 变量
///   PICKUPITEMS X Y 范围 0|1 0|1              捡一次；STARTPICKUP [分钟]，STOPPICKUP 自动捡取
///   CONFIRMMOVE 1                             写在 [@ConfirmDearRecall] [@ConfirmMasterRecall] 里：不让传
///   DELETEFILE 文件                           只能删 QuestDiary 里的 txt
/// </summary>
public partial class NPCSegment
{
    private sealed class PlaceState
    {
        public readonly List<Map> Batch = [];
        public Queue<Map> Tour;
        public int Delay = 1;
        public long NextMove, PickupUntil;
    }

    private const int ClassicGomTourMaps = 50, ClassicGomGateRange = 3;
    private static readonly ConditionalWeakTable<PlayerObject, PlaceState> ClassicGomPlaceStates = new();
    private static readonly Dictionary<(string Name, Map Map), (List<int> Routes, Point At, DynamicNpcRoutes.MapPoint To, long Until)> ClassicGomGates = [];

    static partial void AddClassicGomPlaces(Dictionary<string, ClassicGomCommand> table)
    {
        #region 依次传送

        table["BATCHDELAY"] = new("BATCHDELAY 秒数", a => ClassicGomFirstError(ClassicGomCount(a, 1, 1), ClassicGomNumberAt(a, 0, 1, 3600, "秒数")),
            Act: call => { if (call.Number(0, 1, 3600, "秒数", out long seconds)) ClassicGomPlaceStates.GetOrCreateValue(call.Player).Delay = (int)seconds; });
        table["ADDBATCH"] = new("ADDBATCH 地图", a => ClassicGomCount(a, 1, 1),
            Act: call =>
            {
                var batch = ClassicGomPlaceStates.GetOrCreateValue(call.Player).Batch;
                if (VFMap(call.Player, call.Text(0)) is not { } map) call.Fail($"找不到地图「{call.Text(0)}」");
                else if (batch.Count >= ClassicGomTourMaps) call.Fail($"最多加 {ClassicGomTourMaps} 张地图");
                else batch.Add(map);
            });
        table["BATCHMOVE"] = new("BATCHMOVE", a => ClassicGomCount(a, 0, 0),
            Act: call =>
            {
                var state = ClassicGomPlaceStates.GetOrCreateValue(call.Player);
                if (state.Batch.Count == 0) { call.Fail("还没有用 ADDBATCH 加地图"); return; }
                state.Tour = new Queue<Map>(state.Batch);
                state.Batch.Clear();
                state.NextMove = Envir.Time;
            });

        #endregion

        #region 动态地图连接

        table["ADDMAPGATE"] = new("ADDMAPGATE 名字 地图 X Y 范围 到达地图 X Y 秒数",
            a => ClassicGomFirstError(ClassicGomCount(a, 8, 9), ClassicGomNumberAt(a, 2, -1, short.MaxValue, "X 坐标"), ClassicGomNumberAt(a, 3, -1, short.MaxValue, "Y 坐标"),
                ClassicGomNumberAt(a, 4, 0, ClassicGomGateRange, "范围"), ClassicGomNumberAt(a, 6, -1, short.MaxValue, "到达的 X 坐标"),
                ClassicGomNumberAt(a, 7, -1, short.MaxValue, "到达的 Y 坐标"), a.Count > 8 ? ClassicGomNumberAt(a, 8, 0, 31_536_000, "秒数") : null),
            World: true, Act: AddClassicGomGate);
        table["DELMAPGATE"] = new("DELMAPGATE 名字 地图", a => ClassicGomCount(a, 2, 2), World: true,
            Act: call => { if (ClassicGomGateMap(call, 1) is { } map) RemoveClassicGomGate((call.Text(0).ToUpperInvariant(), map)); });
        table["GETMAPGATE"] = new("GETMAPGATE 名字 地图 N1 N2 S1 N3 N4",
            a => ClassicGomFirstError([ClassicGomCount(a, 7, 7), .. Enumerable.Range(2, 5).Select(i => ClassicGomTargetAt(a, i))]), World: true,
            Act: call =>
            {
                if (ClassicGomGateMap(call, 1) is not { } map) return;
                bool open = ClassicGomGates.TryGetValue((call.Text(0).ToUpperInvariant(), map), out var gate) && (gate.Until == 0 || gate.Until > Envir.Time);
                call.Set(call.Name(2), open ? gate.At.X : -1);
                call.Set(call.Name(3), open ? gate.At.Y : -1);
                call.Set(call.Name(4), open ? gate.To.Map : string.Empty);
                call.Set(call.Name(5), open ? gate.To.X : -1);
                call.Set(call.Name(6), open ? gate.To.Y : -1);
            });

        #endregion

        #region 矿石

        string Mine(List<string> a)
        {
            if (a.Count < 3) return "少写了参数";
            if (a[2] == "?") a[2] = ">=";
            else if (long.TryParse(a[2], out _) || a[2].Contains("<$")) a.Insert(2, ">=");
            return ClassicGomFirstError(ClassicGomCompareAt(a, 2), ClassicGomCount(a, 4, 5), ClassicGomNumberAt(a, 1, 1, ushort.MaxValue, "数量"),
                ClassicGomNumberAt(a, 3, 0, 65, "纯度"), a.Count > 4 ? ClassicGomNumberAt(a, 4, 0, 255, "类型") : null);
        }
        table["CHECKMINE"] = new("CHECKMINE 名字 数量 >= 纯度", Mine, Check: call => FindClassicGomOre(call, out long wanted) is { } found && found.Count >= wanted);
        table["TAKEMINE"] = new("TAKEMINE 名字 数量 >= 纯度", Mine,
            Act: call =>
            {
                if (FindClassicGomOre(call, out long wanted) is not { } found) return;
                if (found.Count < wanted)
                {
                    call.Player.ReceiveChat($"背包里纯度够的{call.Text(0)}不到 {wanted} 件。", ChatType.System);
                    call.Stop();
                    return;
                }
                foreach (var item in found.OrderBy(item => item.CurrentDura).Take((int)wanted)) // 先收纯度低的
                    call.Player.GomTakeItems(candidate => ReferenceEquals(candidate, item), 1, false);
            });

        #endregion

        #region 沙城金库

        table["CHECKCASTLEGOLD"] = new("CHECKCASTLEGOLD > 100000",
            a =>
            {
                if (a.Count > 0 && a[0] == "?") a[0] = ">=";
                return ClassicGomFirstError(ClassicGomCompareAt(a, 0), ClassicGomNumberAt(a, 1, 0, uint.MaxValue, "金币"), ClassicGomCount(a, 2, 2));
            },
            Check: call => call.Number(1, 0, uint.MaxValue, "金币", out long gold) && ScriptCastle(call.Player, string.Empty) is { } castle && call.Compare(0, castle.GuildInfo.GoldStorage, gold));
        table["TAKECASTLEGOLD"] = new("TAKECASTLEGOLD 100000", a => ClassicGomFirstError(ClassicGomCount(a, 1, 1), ClassicGomNumberAt(a, 0, 1, uint.MaxValue, "金币")),
            Act: call =>
            {
                if (!call.Number(0, 1, uint.MaxValue, "金币", out long gold)) return;
                var info = ScriptCastle(call.Player, string.Empty)?.GuildInfo;
                if (info == null || info.GoldStorage < gold)
                {
                    call.Player.ReceiveChat("沙城金库里的钱不够。", ChatType.System);
                    call.Stop();
                    return;
                }
                info.GoldStorage -= (uint)gold;
                info.NeedSave = true;
            });

        #endregion

        #region 物品

        table["GIVESTATEITEM"] = new("GIVESTATEITEM 名字 0 0 0 0 0 0 0 数量 [新名字]（七个 0 或 1：不能扔、交易、存、修、卖、爆，丢弃消失）",
            a => ClassicGomFirstError([ClassicGomCount(a, 8, 10), .. Enumerable.Range(1, 7).Select(i => ClassicGomNumberAt(a, i, 0, 1, "绑定项目")),
                a.Count > 8 ? ClassicGomNumberAt(a, 8, 1, 100, "数量") : null]),
            Act: GiveClassicGomBoundItem);

        table["GETITEMSTONECOUNT"] = new("GETITEMSTONECOUNT 位置 宝石名|* N1", a => ClassicGomFirstError(ClassicGomCount(a, 3, 3), ClassicGomNumberAt(a, 0, 0, 16, "位置"), ClassicGomTargetAt(a, 2)),
            Act: call => { if (call.Number(0, 0, 16, "位置", out _)) call.Set(call.Name(2), ClassicGomStones(ClassicGomWorn(call.Player, call.Text(0)), call.Text(1))); });
        table["GETSTONECOUNT"] = new("GETSTONECOUNT 宝石名|* N1", a => ClassicGomFirstError(ClassicGomCount(a, 2, 2), ClassicGomTargetAt(a, 1)),
            Act: call => call.Set(call.Name(1), call.Player.Info.Equipment.Where((item, slot) => item != null && !BagSlotTable.IsBagIndex(slot)).Sum(item => ClassicGomStones(item, call.Text(0)))));

        table["CHECKITEMADDVALUE"] = new("CHECKITEMADDVALUE 位置 编号 > 数（编号 0 防御 1 魔御 2 攻击 3 魔法 4 道术）",
            a => a.Count > 1 && ClassicGomAddedStat(a[1]) == null ? ClassicGomPassOn
                : ClassicGomFirstError(ClassicGomNumberAt(a, 0, -1, 16, "位置"), a.Count < 2 ? "少写了编号" : null, ClassicGomCompareAt(a, 2), ClassicGomNumberAt(a, 3, 0, int.MaxValue, "数"), ClassicGomCount(a, 4, 4)),
            Check: call => call.Number(0, -1, 16, "位置", out _) && call.Number(3, 0, int.MaxValue, "数", out long value) &&
                ClassicGomItemAt(call) is { } item && call.Compare(2, item.AddedStats[ClassicGomAddedStat(call.Name(1)).Value], value));
        table["GETITEMADDVALUE"] = new("GETITEMADDVALUE 位置 编号 N1",
            a => a.Count > 1 && ClassicGomAddedStat(a[1]) == null ? ClassicGomPassOn
                : ClassicGomFirstError(ClassicGomCount(a, 3, 3), ClassicGomNumberAt(a, 0, -1, 16, "位置"), ClassicGomTargetAt(a, 2)),
            Act: call =>
            {
                if (call.Number(0, -1, 16, "位置", out _)) call.Set(call.Name(2), ClassicGomItemAt(call)?.AddedStats[ClassicGomAddedStat(call.Name(1)).Value] ?? 0);
            });

        // 后两个参数是 GOM 的捡取列表开关，引擎捡什么由自己的过滤设置管。
        table["PICKUPITEMS"] = new("PICKUPITEMS X Y 范围 [0|1] [0|1]",
            a => a.Count == 3 ? ClassicGomPassOn : ClassicGomFirstError(ClassicGomCount(a, 3, 5), ClassicGomNumberAt(a, 0, 0, short.MaxValue, "X 坐标"),
                ClassicGomNumberAt(a, 1, 0, short.MaxValue, "Y 坐标"), ClassicGomNumberAt(a, 2, 0, Globals.DataRange, "范围")),
            Act: call =>
            {
                if (call.Number(0, 0, short.MaxValue, "X 坐标", out long x) && call.Number(1, 0, short.MaxValue, "Y 坐标", out long y) && call.Number(2, 0, Globals.DataRange, "范围", out long range))
                    call.Player.PickUpFromScript(new Point((int)x, (int)y), (int)range);
            });
        table["STARTPICKUP"] = new("STARTPICKUP [分钟]", a => ClassicGomFirstError(ClassicGomCount(a, 0, 1), a.Count > 0 ? ClassicGomNumberAt(a, 0, 1, 1_000_000, "分钟") : null),
            Act: call =>
            {
                long minutes = 0;
                if (call.Count > 0 && !call.Number(0, 1, 1_000_000, "分钟", out minutes)) return;
                if (!Settings.RangePickupEnabled) { call.Fail("M2 里没有开自动捡取"); return; }
                call.Player.AutoPickupOverride = true;
                ClassicGomPlaceStates.GetOrCreateValue(call.Player).PickupUntil = minutes == 0 ? 0 : Envir.Time + minutes * 60_000;
            });
        table["STOPPICKUP"] = new("STOPPICKUP", a => ClassicGomCount(a, 0, 0),
            Act: call =>
            {
                call.Player.AutoPickupOverride = false;
                ClassicGomPlaceStates.GetOrCreateValue(call.Player).PickupUntil = 0;
            });

        #endregion

        table["CONFIRMMOVE"] = new("CONFIRMMOVE 1（写在传送触发里，1 = 不让传）", a => ClassicGomFirstError(ClassicGomCount(a, 1, 1), ClassicGomNumberAt(a, 0, 0, 1, "参数")),
            Act: call => { if (call.Number(0, 0, 1, "参数", out long forbid) && forbid == 1) call.Segment.RunInterceptAct(call.Player, ["CANCEL"]); });

        table["DELETEFILE"] = new("DELETEFILE ..\\QuestDiary\\数据.txt", a => ClassicGomCount(a, 1, 1), World: true,
            Act: call =>
            {
                if (!GomTextFiles.TryResolve(call.Text(0), out string path, out string error)) { call.Fail(error); return; }
                string diary = Path.GetFullPath(Path.Combine(Settings.EnvirPath, "QuestDiary")) + Path.DirectorySeparatorChar;
                if (!path.StartsWith(diary, StringComparison.OrdinalIgnoreCase) || !path.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
                {
                    call.Fail($"只能删 QuestDiary 里的 txt，不能删 {call.Text(0)}");
                    return;
                }
                try { File.Delete(path); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { call.Fail($"删不掉 {call.Text(0)}：{ex.Message}"); }
            });
    }

    /// <summary>玩家每一拍跑一次：依次传送和限时捡取。</summary>
    internal static void ProcessClassicGomPlaces(PlayerObject player)
    {
        if (!ClassicGomPlaceStates.TryGetValue(player, out var state)) return;
        if (state.PickupUntil != 0 && Envir.Time >= state.PickupUntil)
        {
            state.PickupUntil = 0;
            player.AutoPickupOverride = null; // 到点了回到 M2 的设置，不是关掉
            player.ReceiveChat("自动捡取的时间到了。", ChatType.System);
        }
        if (state.Tour == null || Envir.Time < state.NextMove) return;
        if (player.Dead || !state.Tour.TryDequeue(out var map) || !player.RequestEtTeleport(map, null, "依次传送"))
        {
            state.Tour = null; // 死了、走完了、去不了，都到此为止
            return;
        }
        state.NextMove = Envir.Time + state.Delay * 1000L;
        if (state.Tour.Count == 0) state.Tour = null;
    }

    private static Map ClassicGomGateMap(ClassicGomCall call, int index)
    {
        var map = VFMap(call.Player, call.Text(index));
        if (map == null) call.Fail($"找不到地图「{call.Text(index)}」");
        return map;
    }

    private static void AddClassicGomGate(ClassicGomCall call)
    {
        long seconds = 0;
        if (!call.Number(2, -1, short.MaxValue, "X 坐标", out long x) || !call.Number(3, -1, short.MaxValue, "Y 坐标", out long y) || !call.Number(4, 0, ClassicGomGateRange, "范围", out long range) ||
            !call.Number(6, -1, short.MaxValue, "到达的 X 坐标", out long toX) || !call.Number(7, -1, short.MaxValue, "到达的 Y 坐标", out long toY) ||
            call.Count > 8 && !call.Number(8, 0, 31_536_000, "秒数", out seconds) ||
            ClassicGomGateMap(call, 1) is not { } map || ClassicGomGateMap(call, 5) is not { } target) return;

        static Point? Pick(Map map, long x, long y)
        {
            if (map.WalkableCells == null || map.WalkableCells.Count == 0) return null;
            if (x < 0 || y < 0) return map.WalkableCells[Envir.Random.Next(map.WalkableCells.Count)];
            return map.ValidPoint((int)x, (int)y) ? new Point((int)x, (int)y) : null;
        }
        if (Pick(map, x, y) is not { } from || Pick(target, toX, toY) is not { } to) { call.Fail("传送点或者到达的坐标站不了人"); return; }

        var key = (call.Text(0).ToUpperInvariant(), map);
        RemoveClassicGomGate(key);
        foreach (var old in ClassicGomGates.Where(gate => gate.Value.Until != 0 && gate.Value.Until <= Envir.Time).Select(gate => gate.Key).ToList()) ClassicGomGates.Remove(old);
        var routes = Envir.DynamicNpcRoutes;
        var goal = new DynamicNpcRoutes.MapPoint(target.Info.FileName, to.X, to.Y);
        DateTimeOffset? expires = seconds == 0 ? null : DateTimeOffset.UtcNow.AddSeconds(seconds);
        var opened = new List<int>();
        int id = ushort.MaxValue; // 从大往小找没用过的编号，不和 ADDMAPROUTE 的撞
        for (int cy = from.Y - (int)range; cy <= from.Y + range; cy++)
        {
            for (int cx = from.X - (int)range; cx <= from.X + range; cx++)
            {
                if (!map.ValidPoint(cx, cy)) continue;
                while (id > 0 && routes.GetPoint(id, true) != null) id--;
                if (id > 0 && routes.AddRoute(new DynamicNpcRoutes.RouteEntry(id, new DynamicNpcRoutes.MapPoint(map.Info.FileName, cx, cy), goal, false, expires))) opened.Add(id);
            }
        }
        if (opened.Count == 0) { call.Fail("开不了，那里已经有传送点，或者传送点太多了"); return; }
        ClassicGomGates[key] = (opened, from, goal, seconds == 0 ? 0 : Envir.Time + seconds * 1000);
    }

    private static void RemoveClassicGomGate((string Name, Map Map) key)
    {
        if (!ClassicGomGates.Remove(key, out var gate)) return;
        foreach (int id in gate.Routes)
            if (Envir.DynamicNpcRoutes.GetPoint(id, false) == gate.To && Envir.DynamicNpcRoutes.GetPoint(id, true)?.Map == key.Map.Info.FileName) // 到期后编号可能给了别的
                Envir.DynamicNpcRoutes.DeleteRoute(id);
    }

    private static List<UserItem> FindClassicGomOre(ClassicGomCall call, out long wanted)
    {
        if (!call.Number(1, 1, ushort.MaxValue, "数量", out wanted) || !call.Number(3, 0, 65, "纯度", out long purity)) return null;
        string name = call.Text(0).Trim();
        return call.Player.Info.Inventory.Where(item => item?.Info != null && PlayerObject.CanDeleteEtItem(item) && item.Count == 1 &&
            (item.Info.Name.Equals(name, StringComparison.OrdinalIgnoreCase) || item.Info.FriendlyName.Equals(name, StringComparison.OrdinalIgnoreCase)) &&
            call.Compare(2, item.CurrentDura / 1000, purity)).ToList();
    }

    private static void GiveClassicGomBoundItem(ClassicGomCall call)
    {
        var rules = EtMailRule.None;
        for (int i = 1; i <= 7; i++)
        {
            if (!call.Number(i, 0, 1, "绑定项目", out long on)) return;
            if (on == 1) rules |= (EtMailRule)(1 << (i - 1)); // 顺序正好一样：扔 交易 存 修 卖 爆 丢弃消失
        }
        long count = 1;
        if (call.Count > 8 && !call.Number(8, 1, 100, "数量", out count)) return;
        if (FindGomItemInfo(call.Text(0)) is not { } info || info.StackSize == 0) { call.Stop(); return; }
        string name = call.Count > 9 ? call.Text(9).Trim() : string.Empty;
        if (name.Length > 20) { call.Fail("新名字最多 20 个字"); return; }

        var items = Envir.CreateFreshItemStacks(info, (int)count);
        foreach (var item in items)
        {
            ItemInstanceStore.BindMailReward(item, rules);
            if (name.Length > 0) ItemInstanceStore.Set(item, ItemInstanceStore.Read(item) with { Name = name });
        }
        if (call.Player.ReceiveDelivery(items))
        {
            foreach (var item in items) ScriptTriggers.OnEtItemGiven(call.Player, item);
            return;
        }
        foreach (var item in items) ItemInstanceStore.RemoveLostDrop(item);
        call.Stop(); // 背包满了，一件没给
    }

    private static int ClassicGomStones(UserItem item, string name) => item?.Slots?.Count(stone => stone?.Info != null &&
        (name is "*" || name.Equals("all", StringComparison.OrdinalIgnoreCase) || stone.Info.Name.Equals(name, StringComparison.OrdinalIgnoreCase) || stone.Info.FriendlyName.Equals(name, StringComparison.OrdinalIgnoreCase))) ?? 0;

    private static UserItem ClassicGomItemAt(ClassicGomCall call) =>
        call.Text(0) == "-1" ? ItemBoxSystem.GetItem(call.Player, "-1", out _) : ClassicGomWorn(call.Player, call.Text(0));

    private static Stat? ClassicGomAddedStat(string number) => number switch
    {
        "0" => Stat.MaxAC,
        "1" => Stat.MaxMAC,
        "2" => Stat.MaxDC,
        "3" => Stat.MaxMC,
        "4" => Stat.MaxSC,
        _ => null,
    };
}
