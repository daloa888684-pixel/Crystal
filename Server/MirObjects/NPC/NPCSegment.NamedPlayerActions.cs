using System.Drawing;
using System.Globalization;

namespace Server.MirObjects;

public partial class NPCSegment
{
    private void RunNamedPlayerAction(IList<string> args)
    {
        string name = args[1].Trim();
        PlayerObject target = name.Length == 0 ? null : Envir.GetPlayer(name);
        if (target?.Connection?.Connected != true || target.Node == null)
        {
            MessageQueue.Enqueue($"{args[0]}：找不到在线角色 {name}，页面 {Key}。");
            return;
        }

        if (args[0] == "GIVEHUMITEM")
        {
            GiveScriptItems(target, args.Skip(2).ToList(), origin: null);
            return;
        }

        var map = Envir.GetMapByNameAndInstance(args[2].Trim());
        if (map == null ||
            !int.TryParse(args[3], NumberStyles.None, CultureInfo.InvariantCulture, out int x) ||
            !int.TryParse(args[4], NumberStyles.None, CultureInfo.InvariantCulture, out int y) ||
            !map.ValidPoint(new Point(x, y)))
        {
            MessageQueue.Enqueue($"MOVEHUMTO：地图或落点无效，页面 {Key}。");
            return;
        }

        target.Teleport(map, new Point(x, y));
    }
}
