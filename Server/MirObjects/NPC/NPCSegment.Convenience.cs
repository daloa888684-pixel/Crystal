using System.Drawing;
using System.Globalization;
using Server.MirEnvir;

namespace Server.MirObjects;

public partial class NPCSegment
{
    private bool ParseClientConvenience(List<NPCActions> acts, string[] parts)
    {
        string command = parts[0].ToUpperInvariant();
        if (command is not ("AUTOGOTOXY" or "GOTONOW" or "SHOWFASHION" or "SHOWPROGRESSBARDLG")) return false;
        bool valid = command switch
        {
            "AUTOGOTOXY" => parts.Length == 4,
            "GOTONOW" => parts.Length == 3,
            "SHOWFASHION" => parts.Length == 2,
            "SHOWPROGRESSBARDLG" => ParseProgressPages(parts),
            _ => false
        };
        if (valid) acts.Add(new NPCActions(ActionType.ClientConvenience, parts));
        else MessageQueue.Enqueue($"客户端便利功能：页面 {Key} 的 {command} 参数无效。");
        return true;
    }

    private bool ParseProgressPages(string[] parts)
    {
        if (parts.Length < 4 || !GameConvenience.IsLabel(parts[2])) return false;
        if (parts[^1].StartsWith('@'))
        {
            if (parts.Length < 6 || parts[^2] is not ("0" or "1") || !GameConvenience.IsLabel(parts[^1])) return false;
            Page.ProgressPages.Add("[" + parts[^1] + "]");
        }
        Page.ProgressPages.Add("[" + parts[2] + "]");
        return true;
    }

    private void RunClientConvenience(PlayerObject player, List<string> parts)
    {
        string command = parts[0].ToUpperInvariant();
        bool success;
        if (command == "SHOWFASHION")
        {
            success = parts[1] is "0" or "1";
            if (success) player.SetScriptFashion(parts[1] == "1");
        }
        else if (command == "SHOWPROGRESSBARDLG")
        {
            string cancellation = parts[^1].StartsWith('@') ? parts[^1] : string.Empty;
            int stopIndex = parts.Count - (cancellation.Length > 0 ? 1 : 0);
            string controls = stopIndex > 4 && parts[stopIndex - 1] is ("0" or "1")
                ? parts[--stopIndex] : "0";
            string label = string.Join(' ', parts.Skip(3).Take(stopIndex - 3)).Trim('"');
            success = int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int seconds) &&
                GameConvenience.StartProgress(player, seconds, label, parts[2], controls == "1", cancellation);
        }
        else
        {
            success = int.TryParse(parts[^2], NumberStyles.None, CultureInfo.InvariantCulture, out int x) &&
                int.TryParse(parts[^1], NumberStyles.None, CultureInfo.InvariantCulture, out int y) &&
                GameConvenience.SendRoute(player, parts.Count == 4 ? parts[1] : string.Empty, new Point(x, y));
        }
        if (!success) MessageQueue.Enqueue($"客户端便利功能：页面 {Key} 的 {command} 执行失败。");
    }
}
