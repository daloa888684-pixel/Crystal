using System.Globalization;
using Server.MirEnvir;

namespace Server.MirObjects;

public partial class NPCSegment
{
    private static bool ParseNation(string value, out int id) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out id) && id is >= 0 and <= 100;

    private bool CheckNation(PlayerObject player, List<string> args)
    {
        if (args[0].Equals("CHECKNATIONAL", StringComparison.OrdinalIgnoreCase))
            return args.Count == 2 && ParseNation(args[1], out int id) && ScriptVars.NationOf(player) == id;
        if (args.Count != 3 || ScriptVars.NationOf(player) == 0 ||
            !int.TryParse(args[2], NumberStyles.None, CultureInfo.InvariantCulture, out int size)) return false;
        string op = args[1] switch { "=" => "==", "<>" => "!=", var other => other };
        return (op is "==" or "!=" or ">" or "<" or ">=" or "<=") && Compare(op, ScriptVars.NationPeople(player), size);
    }

    private void RunNationOrBlessing(PlayerObject player, List<string> args)
    {
        if (args[0].Equals("JOINNATIONAL", StringComparison.OrdinalIgnoreCase))
        {
            if (args.Count == 2 && ParseNation(args[1], out int id)) ScriptVars.JoinNation(player, id);
            else player.ReceiveChat("国家编号应为 0 到 100，未更改。", ChatType.System);
            return;
        }

        // 仅普通 NPC 的专用输入页可以广播，不能把任意输入页或默认脚本中的内容发给全服。
        if (args.Count != 1 || !string.Equals(Page?.Key, "[@@SendMsg]", StringComparison.OrdinalIgnoreCase) ||
            player.NPCObjectID == Envir.DefaultNPC.LoadedObjectID ||
            !player.NPCData.Remove("NPCInputStr", out object value) || value is not string blessing) return;
        player.SendNpcBlessing(blessing);
    }
}
