using System.Globalization;
using System.Text.RegularExpressions;
using Server.MirEnvir;

namespace Server.MirObjects;

/// <summary>
/// 老 GOM 的一键回收和自定义 OK 框（claude/gom-cmd4-bag）。对话标签 &lt;ITEMBOX:…&gt; 见 ItemBoxSystem.ClassicGom.cs。
/// #IF
///   CHECKBOXITEMCOUNT 格子 [数量]           这一格里有没有东西
///   CHECKBAITEMCOUNTEX 物品名 [数量]        背包里有没有，已经放进格子的不算
/// #ACT
///   TAKEBAGITEM 名字|名字 最多件数 元宝 金币 泡点 经验 N1 [0] [标识号|值|*] [颜色]
///   TAKEBAGITEMEX 编号|编号-编号 …（后面一样）   按物品编号回收
///   TAKEBAGITEMCOLOR 颜色|颜色-颜色 …（后面一样）按名字颜色回收
///   BAGITEMINTOBOX 物品名 格子、RETURNBOXITEM 格子、DELBOXITEM 格子 [数量]、UNALLOWITEMINTOBOX
///   SETUPGRADEITEM 格子                     后面位置 -1 指这一格的物品；UPDATEBOXITEM 格子 刷新并解除，CLEARLINKITEM 只解除
/// 文字里：&lt;$BOXITEM[格子].NAME&gt;，字段和 GETITEMFIELDVALUE 一样
/// </summary>
public partial class NPCSegment
{
    private const int ClassicGomLastBox = ItemBoxSlotLimits.MaxSlots - 1;

    static partial void AddClassicGomBag(Dictionary<string, ClassicGomCommand> table)
    {
        table["CHECKBOXITEMCOUNT"] = new("CHECKBOXITEMCOUNT 0 [数量]", a => ClassicGomFirstError(ClassicGomCount(a, 1, 2), ClassicGomBoxAt(a, 0),
                a.Count > 1 ? ClassicGomNumberAt(a, 1, 1, ushort.MaxValue, "数量") : null),
            Check: call =>
            {
                long count = 1;
                return call.Number(0, 0, ClassicGomLastBox, "格子", out long slot) && (call.Count < 2 || call.Number(1, 1, ushort.MaxValue, "数量", out count)) &&
                    ItemBoxSystem.GetBoxItem(call.Player, (int)slot) is { } item && item.Count >= count;
            });

        table["CHECKBAITEMCOUNTEX"] = new("CHECKBAITEMCOUNTEX 物品名 [数量]", a => ClassicGomFirstError(ClassicGomCount(a, 1, 2), a.Count > 1 ? ClassicGomNumberAt(a, 1, 1, int.MaxValue, "数量") : null),
            Check: call =>
            {
                long count = 1;
                if (call.Count > 1 && !call.Number(1, 1, int.MaxValue, "数量", out count)) return false;
                return ClassicGomLoose(call) is { } items && items.Sum(item => (long)item.Count) >= count;
            });

        table["BAGITEMINTOBOX"] = new("BAGITEMINTOBOX 物品名 0", a => ClassicGomFirstError(ClassicGomCount(a, 2, 2), ClassicGomBoxAt(a, 1)), Act: call =>
        {
            if (!call.Number(1, 0, ClassicGomLastBox, "格子", out long slot) || ClassicGomLoose(call) is not { } items) return;
            var item = items.FirstOrDefault();
            string wrong = item == null ? $"背包里没有没放过的「{call.Text(0)}」" : ItemBoxSystem.PutByScript(call.Player, (int)slot, item);
            if (wrong.Length > 0) call.Fail(wrong);
        });

        table["RETURNBOXITEM"] = new("RETURNBOXITEM 0", a => ClassicGomFirstError(ClassicGomCount(a, 1, 1), ClassicGomBoxAt(a, 0)),
            Act: call => { if (call.Number(0, 0, ClassicGomLastBox, "格子", out long slot)) ItemBoxSystem.ReturnItem(call.Player, (int)slot); });

        table["DELBOXITEM"] = new("DELBOXITEM 0 [数量]", a => ClassicGomFirstError(ClassicGomCount(a, 1, 2), ClassicGomBoxAt(a, 0), a.Count > 1 ? ClassicGomNumberAt(a, 1, 0, ushort.MaxValue, "数量") : null), Act: call =>
        {
            long count = 0;
            if (!call.Number(0, 0, ClassicGomLastBox, "格子", out long slot) || call.Count > 1 && !call.Number(1, 0, ushort.MaxValue, "数量", out count)) return;
            var item = ItemBoxSystem.GetBoxItem(call.Player, (int)slot);
            if (item == null) call.Fail($"{slot} 号格子里没有东西");
            else if (!PlayerObject.CanDeleteEtItem(item) || !call.Player.GomTakeItems(entry => ReferenceEquals(entry, item), count == 0 ? item.Count : (int)count, false))
                call.Fail($"{slot} 号格子里的东西数量不够，或者是租来的、封印的、婚戒，不能删");
            else if (ItemBoxSystem.GetBoxItem(call.Player, (int)slot) == null) ItemBoxSystem.ReturnItem(call.Player, (int)slot);
        });

        table["UNALLOWITEMINTOBOX"] = new("UNALLOWITEMINTOBOX（写在 [@ItemIntoBox编号] 里）", a => ClassicGomCount(a, 0, 0),
            Act: call => { if (!ItemBoxSystem.RefusePut(call.Player)) call.Fail("只能写在 [@ItemIntoBox编号] 里"); });

        table["SETUPGRADEITEM"] = new("SETUPGRADEITEM 0", a => ClassicGomFirstError(ClassicGomCount(a, 1, 1), ClassicGomBoxAt(a, 0)), Act: call =>
        {
            if (!call.Number(0, 0, ClassicGomLastBox, "格子", out long slot)) return;
            if (ItemBoxSystem.GetBoxItem(call.Player, (int)slot) is { } item) ScriptTriggers.LinkItem(call.Player, item.UniqueID);
            else call.Fail($"{slot} 号格子里没有东西");
        });
        table["CLEARLINKITEM"] = new("CLEARLINKITEM", a => ClassicGomCount(a, 0, 0), Act: call => ScriptTriggers.LinkItem(call.Player, 0));

        AddClassicGomRecycle(table, "TAKEBAGITEM", "木剑|布衣(男)");
        AddClassicGomRecycle(table, "TAKEBAGITEMEX", "201|205|300-320");
        AddClassicGomRecycle(table, "TAKEBAGITEMCOLOR", "250|251|253-255");
    }

    private static string ClassicGomBoxAt(List<string> args, int index) => ClassicGomNumberAt(args, index, 0, ClassicGomLastBox, "格子");

    /// <summary>背包里还没放进格子的这种物品。</summary>
    private static List<UserItem> ClassicGomLoose(ClassicGomCall call)
    {
        var info = FindGomItemInfo(call.Text(0));
        if (info == null)
        {
            call.Stop();
            return null;
        }
        return call.Player.Info.Inventory.Where(item => item?.Info == info && ItemBoxSystem.SlotOf(call.Player, item) < 0).ToList();
    }

    #region 一键回收

    private static void AddClassicGomRecycle(Dictionary<string, ClassicGomCommand> table, string name, string what)
    {
        table[name] = new($"{name} {what} 46 0 0 0 10000 N1 [0] [标识号|值，不查写 *] [颜色，前面加 * 不收极品]",
            a =>
            {
                // 引擎原来就有八项以内的 TAKEBAGITEM，和按名字、多几种货币的 TAKEBAGITEMEX，写成那样的照旧。
                // 第九项是变量的，跑的时候看内容：带 | 或 * 才是老 GOM 的标识，见 TryClassicGomRecycle。
                if (name == "TAKEBAGITEM" && (a.Count <= 8 || a.Count == 9 && !a[8].Contains('|') && !a[8].Contains('*'))) return ClassicGomPassOn;
                if (name == "TAKEBAGITEMEX" && !(a.Count > 0 && ClassicGomRanges(a[0], int.MaxValue) != null)) return ClassicGomPassOn;
                return ClassicGomFirstError(ClassicGomCount(a, 7, 10), a.Count > 0 && name == "TAKEBAGITEMCOLOR" && !a[0].Contains("<$") && ClassicGomRanges(a[0], 255) == null ? $"颜色「{a[0]}」不对，要写 250|251 或 200-254" : null,
                    ClassicGomNumberAt(a, 1, 1, int.MaxValue, "数量"), ClassicGomNumberAt(a, 2, 0, uint.MaxValue, "元宝"), ClassicGomNumberAt(a, 3, 0, uint.MaxValue, "金币"),
                    ClassicGomNumberAt(a, 4, 0, uint.MaxValue, "泡点"), ClassicGomNumberAt(a, 5, 0, long.MaxValue, "经验"), ClassicGomTargetAt(a, 6),
                    a.Count > 7 && a[7].Trim('"') is not ("0" or "") ? "引擎没有聚灵珠，第八项写 0" : null,
                    a.Count > 8 && !a[8].Contains("<$") && ClassicGomFlag(a[8]) == null ? $"标识「{a[8]}」不对，要写 3|1、0 或 *" : null,
                    a.Count > 9 && !a[9].Contains("<$") && ClassicGomColours(a[9], out _) == null ? $"颜色「{a[9]}」不对，要写 0、251、250|251、* 或 *251" : null);
            },
            Act: call => RunClassicGomRecycle(call, name));
    }

    /// <summary>TAKEBAGITEM 第九项写成变量，内容是老 GOM 的“标识号|值”或 *。引擎原来的内容只有 0 到 3，返回 false 走原来的。</summary>
    private bool TryClassicGomRecycle(PlayerObject player, IList<string> args)
    {
        if (args.Count != 10 || ReplaceValue(player, EtHumanValue(player, args[9])) is not { } flag || !flag.Contains('|') && !flag.Contains('*')) return false;
        List<string> raw = [.. args.Take(9), flag], target = [.. raw.Skip(1)];
        if (ClassicGomTargetAt(target, 6) is { } wrong) ScriptPoint.Reject(wrong);
        else
        {
            raw[7] = target[6];
            RunClassicGomRecycle(new ClassicGomCall(this, player, [.. raw.Select((text, i) => i == 7 ? text : ReplaceValue(player, text))], raw), "TAKEBAGITEM");
        }
        return true;
    }

    private static void RunClassicGomRecycle(ClassicGomCall call, string name)
    {
        call.Set(call.Name(6), "0");
        if (!call.Number(1, 1, int.MaxValue, "数量", out long limit) || !call.Number(2, 0, uint.MaxValue, "元宝", out long credit) || !call.Number(3, 0, uint.MaxValue, "金币", out long gold) ||
            !call.Number(4, 0, uint.MaxValue, "泡点", out long points) || !call.Number(5, 0, long.MaxValue, "经验", out long experience)) return;

        Func<UserItem, bool> chosen;
        if (name == "TAKEBAGITEM")
        {
            var infos = call.Text(0).Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(FindGomItemInfo).Where(info => info != null).ToHashSet();
            chosen = item => infos.Contains(item.Info);
        }
        else if (name == "TAKEBAGITEMEX")
        {
            var ranges = ClassicGomRanges(call.Text(0), int.MaxValue) ?? [];
            chosen = item => GomServerInfo.ItemIds(item.Info).Any(id => ranges.Any(range => id >= range.From && id <= range.To));
        }
        else
        {
            var colours = ClassicGomArgb(ClassicGomRanges(call.Text(0), 255) ?? []);
            chosen = item => colours.Contains(ClassicGomNameColour(item));
        }

        var flag = call.Count > 8 ? ClassicGomFlag(call.Text(8)) : (0, true);
        bool ordinary = false;
        var also = call.Count > 9 ? ClassicGomColours(call.Text(9), out ordinary) : [];
        if (flag == null || also == null)
        {
            call.Fail("标识或者颜色写得不对");
            return;
        }
        var wanted = ClassicGomArgb(also);
        var bag = call.Player.Info.Inventory.Where(item => item?.Info != null && chosen(item)).ToList();
        int taken = RecycleSystem.TakeFromBag(call.Player, bag.Select(item => item.Info.Index).ToHashSet(), (int)limit, ordinary ? 2 : 0, new(credit, gold, points, 0, 0, 0, experience),
            item => chosen(item) && ItemBoxSystem.SlotOf(call.Player, item) < 0 && (wanted.Count == 0 || wanted.Contains(ClassicGomNameColour(item))) &&
                (flag.Value.Mask == 0 || ((ItemInstanceStore.Read(item)?.Flags ?? 0) & flag.Value.Mask) != 0 == flag.Value.On));
        if (taken < 0) call.Fail("奖励超过上限，或者这会儿不能发，东西没有收");
        else call.Set(call.Name(6), taken.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>250|251|200-254。写得不对返回 null。</summary>
    private static List<(int From, int To)> ClassicGomRanges(string text, int max)
    {
        var ranges = new List<(int, int)>();
        foreach (string part in text.Trim('"').Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var match = Regex.Match(part, @"^(\d{1,9})(?:-(\d{1,9}))?$");
            if (!match.Success) return null;
            int from = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture), to = match.Groups[2].Success ? int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture) : from;
            if (from > to || to > max) return null;
            ranges.Add((from, to));
        }
        return ranges.Count == 0 ? null : ranges;
    }

    /// <summary>最后一项颜色：空和 0 = 不管颜色，* = 不收极品，*251 = 不收极品而且颜色要对。写得不对返回 null。</summary>
    private static List<(int From, int To)> ClassicGomColours(string text, out bool ordinary)
    {
        text = text.Trim('"').Trim();
        ordinary = text.StartsWith('*');
        text = text.TrimStart('*');
        return text is "" or "0" ? [] : ClassicGomRanges(text, 255);
    }

    private static HashSet<int> ClassicGomArgb(List<(int From, int To)> colours) =>
        colours.SelectMany(range => Enumerable.Range(range.From, range.To - range.From + 1)).Select(ClassicGomColour).ToHashSet();

    private static int ClassicGomColour(int index) => NpcLayout.ParseColour(index.ToString(CultureInfo.InvariantCulture))?.ToArgb() ?? 0;

    /// <summary>名字没改过颜色的，算 255 号白色。</summary>
    private static int ClassicGomNameColour(UserItem item) => ItemInstanceStore.Read(item) is { Color: not 0 } details ? details.Color : ClassicGomColour(255);

    /// <summary>3|1 = 3 号标识是 1。0 和 * = 不查。写得不对返回 null。</summary>
    private static (int Mask, bool On)? ClassicGomFlag(string text)
    {
        text = text.Trim('"').Trim();
        if (text is "" or "0" or "*") return (0, true);
        string[] parts = text.Split('|');
        return parts.Length == 2 && parts[1] is "0" or "1" && FlagMask(parts[0]) is > 0 and int mask ? (mask, parts[1] == "1") : null;
    }

    #endregion

    #region 格子里的物品

    private static readonly Regex ClassicGomBoxToken = new(@"<\$BOXITEM\[(\d{1,4})\]\.([A-Za-z_0-9]+)>", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static string ReplaceClassicGomBox(PlayerObject player, string text) => ClassicGomBoxToken.Replace(text, match =>
    {
        string field = match.Groups[2].Value;
        if (ClassicGomItemFields.TryGetValue(field, out var read))
        {
            var entry = player == null ? null : ItemBoxSystem.GetBoxItem(player, int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture));
            return entry != null ? read(entry) : ClassicGomTextFields.Contains(field) ? string.Empty : "0";
        }

        // VALUE 从 1 开始，和 SETNEWITEMVALUE 的 0 起算编号不同。
        if (!field.StartsWith("VALUE", StringComparison.OrdinalIgnoreCase) ||
            !int.TryParse(field.AsSpan(5), NumberStyles.None, CultureInfo.InvariantCulture, out int index) ||
            index is < 1 or > 36)
            return match.Value;

        Stat stat = EtElementCatalog.Resolve(index - 1);
        if (stat == Stat.Unknown) return match.Value;
        var boxItem = player == null ? null : ItemBoxSystem.GetBoxItem(player, int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture));
        return ClassicGomDigits(boxItem?.GetTotal(stat) ?? 0);
    });

    #endregion
}
