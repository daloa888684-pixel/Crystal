using System.Globalization;
using Server.MirEnvir;

namespace Server.MirObjects;

public partial class NPCSegment
{
    // 只接导入器的固定拆包段。其余脚本（包括带条件、跳转、随机奖励的礼盒）仍走原触发。
    // null 表示不是这种拆包，false 表示没有拆成，true 表示物品已到账，可以收这一包。
    internal static bool? TryFixedPack(PlayerObject player, UserItem box)
    {
        if (box.Info.Effect != 1 || box.Info.Shape < 20000) return null;
        string key = $"[@_USEITEM({box.Info.Shape})]";
        NPCPage page = null;
        if (Envir.DefaultNPC != null && Envir.Scripts.TryGetValue(Envir.DefaultNPC.ScriptID, out var script))
            page = script.NPCPages.FirstOrDefault(p => p.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
        if (page == null || page.SegmentList.Count == 0)
        {
            MessageQueue.Enqueue($"脚本报错｜00Default.txt｜{key}｜双击页不存在或为空，未使用「{box.Info.Name}」");
            player.ReceiveChat("这件物品的使用页还没准备好，原物已保留。", ChatType.System);
            return false;
        }
        if (page.SegmentList is not [var segment] ||
            segment.CheckList is not [{ Type: CheckType.HasBagSpace, Not: false, Malformed: false, Params: [">=", var slots] }] ||
            segment.ActList is not [{ Type: ActionType.GiveItem } give] ||
            segment.ElseActList is not [{ Type: ActionType.GiveItem, Params: [var refund, "1"] }, { Type: ActionType.LocalMessage } message] ||
            segment.Say is { Count: > 0 } || segment.ElseSay is { Count: > 0 } || !refund.Equals(box.Info.Name, StringComparison.OrdinalIgnoreCase))
            return null;

        // 老页等到下一次循环才给东西，失败再造一件补回会丢掉原件编号和绑定。
        // 现在在同一次主循环先核对空位，再用引擎原有的查名、分叠和发放逻辑。
        using var source = (give.Source with { Role = player.Name, Page = page.Key }).Enter();
        if (!int.TryParse(slots, NumberStyles.None, CultureInfo.InvariantCulture, out int need) || need <= 0 ||
            give.Params is not [var name, var count] || !ushort.TryParse(count, out ushort amount) || amount == 0)
            return Refuse("拆包所需空格或物品数量有误");
        var info = FindGomItemInfo(name);
        if (info == null || info.Index == box.Info.Index) return Refuse("拆包内容无效");
        if (ItemAmountError(info, count, out _) is { } why) return Refuse(why);
        int minimum = (amount + info.StackSize - 1) / info.StackSize;
        if (player.Info.Inventory.Count(item => item == null) < Math.Max(need, minimum))
        {
            player.ReceiveChat(message.Params[0], ChatType.System);
            return false;
        }
        return segment.GiveScriptItems(player, give.Params, null, resolvedInfo: info);

        bool Refuse(string reason)
        {
            ScriptPoint.Reject(reason);
            player.ReceiveChat("这包物品暂时拆不开，原物已保留。", ChatType.System);
            return false;
        }
    }
}
