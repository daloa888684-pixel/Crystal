using System.Globalization;
using Server.MirEnvir;
using S = ServerPackets;

namespace Server.MirObjects;

/// <summary>
/// 老 GOM 触发页面里配套的命令和“关联物品”（claude/gom-cmd3-triggers）。触发页面见 ScriptTriggers.ClassicGomEvents.cs。
/// #IF
///   CHECKMAKEINDEXBYBODY 唯一编号     这个编号的装备正穿在身上；身上装备的编号写 &lt;$USEITEM位置&gt;
/// #ACT
///   STOPWEAPONUNLOCK 1               写在 [@BeginWeaponUnlock] 里：这次不诅咒
///   LINKGIVEITEM                     关联刚用 GIVE 给的那件；写在取回武器、捡东西的触发里就是那一件
///   LINKBAGITEM 唯一编号，LINKITEMBYMAKEINDEX 唯一编号   关联背包里的一件
///   DELLINKITEM [数量]                删掉关联的那件；不写或写 0 = 整件
///   SENDUPGRADEITEM，UPDATEBOXITEM [-1]  把关联的（没关联就是物品框里的）那件改过的样子发给客户端
/// 关联之后，这次运行里位置 -1 都指这一件。
/// </summary>
public partial class NPCSegment
{
    static partial void AddClassicGomTriggers(Dictionary<string, ClassicGomCommand> table)
    {
        table["CHECKMAKEINDEXBYBODY"] = new("CHECKMAKEINDEXBYBODY 唯一编号", a => ClassicGomCount(a, 1, 1),
            Check: call => ClassicGomItemId(call) is var id && id != 0 && call.Player.Info.Equipment.Any(item => item?.UniqueID == id));

        table["STOPWEAPONUNLOCK"] = new("STOPWEAPONUNLOCK 1", a => ClassicGomFirstError(ClassicGomCount(a, 1, 1), a.Count > 0 ? ClassicGomNumberAt(a, 0, 0, 1, "参数") : null),
            Act: call => { if (call.Number(0, 0, 1, "参数", out long stop) && stop == 1) call.Segment.RunInterceptAct(call.Player, ["CANCEL"]); });

        table["LINKGIVEITEM"] = new("LINKGIVEITEM", a => ClassicGomCount(a, 0, 0), Act: call =>
        {
            if (ScriptTriggers.GivenItem(call.Player) is { } item) ScriptTriggers.LinkItem(call.Player, item.UniqueID);
            else call.Fail("前面没有给过东西，或者那件已经不在身上");
        });
        table["LINKBAGITEM"] = table["LINKITEMBYMAKEINDEX"] = new("LINKBAGITEM 唯一编号", a => ClassicGomCount(a, 1, 1), Act: call =>
        {
            ulong id = ClassicGomItemId(call);
            if (id != 0 && call.Player.Info.Inventory.Any(item => item?.UniqueID == id)) ScriptTriggers.LinkItem(call.Player, id);
            else call.Fail("背包里没有编号是 " + call.Text(0) + " 的物品");
        });
        table["DELLINKITEM"] = new("DELLINKITEM [数量]", a => ClassicGomFirstError(ClassicGomCount(a, 0, 1), a.Count > 0 ? ClassicGomNumberAt(a, 0, 0, ushort.MaxValue, "数量") : null), Act: call =>
        {
            long count = 0;
            if (call.Count > 0 && !call.Number(0, 0, ushort.MaxValue, "数量", out count)) return;
            var item = ScriptTriggers.LinkedByScript(call.Player, out _);
            if (item == null) call.Fail("还没有关联物品");
            else if (!PlayerObject.CanDeleteEtItem(item) || !call.Player.GomTakeItems(entry => ReferenceEquals(entry, item), count == 0 ? item.Count : (int)count, false))
                call.Fail("关联的物品不在背包里、数量不够，或者是租来的、封印的、婚戒，不能删");
        });
        table["SENDUPGRADEITEM"] = table["UPDATEBOXITEM"] = new("SENDUPGRADEITEM [-1]，UPDATEBOXITEM 0 是刷新自定义 OK 框的 0 号格子",
            a => ClassicGomFirstError(ClassicGomCount(a, 0, 1), a.Count > 0 ? ClassicGomNumberAt(a, 0, -1, ClassicGomLastBox, "格子") : null), Act: call =>
        {
            long slot = -1;
            if (call.Count > 0 && !call.Number(0, -1, ClassicGomLastBox, "格子", out slot)) return;
            var item = slot < 0 ? ItemBoxSystem.GetItem(call.Player, "-1", out _) : ItemBoxSystem.GetBoxItem(call.Player, (int)slot);
            if (slot >= 0) ScriptTriggers.LinkItem(call.Player, 0); // 和 GOM 一样，刷新格子以后不再关联
            if (item == null) return;
            call.Player.Enqueue(new S.RefreshItem { Item = item });
            call.Player.Connection?.SendItemInstanceDetails(item, force: true);
            if (call.Player.Info.Equipment.Contains(item)) call.Player.RefreshStats();
        });
    }

    private static ulong ClassicGomItemId(ClassicGomCall call) =>
        ulong.TryParse(call.Text(0), NumberStyles.None, CultureInfo.InvariantCulture, out ulong id) ? id : 0;

    static partial void AddClassicGomTriggerTokens(Dictionary<string, Func<PlayerObject, int, string>> table)
    {
        // 装备位按 GOM 的编号：0 衣服、1 武器……
        table["USEITEM"] = (player, position) => 
            ClassicGomWorn(player, position.ToString(CultureInfo.InvariantCulture))?.UniqueID.ToString(CultureInfo.InvariantCulture) ?? "0";
    }
}
