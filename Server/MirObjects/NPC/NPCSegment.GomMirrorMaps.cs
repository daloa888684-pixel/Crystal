using System.Globalization;
using Server.MirEnvir;

namespace Server.MirObjects
{
    public partial class NPCSegment
    {
        private bool ParseMirrorAction(List<NPCActions> actions, string[] parts, string line)
        {
            var command = parts[0].ToUpperInvariant();
            if (command is not ("ADDMIRRORMAP" or "DELMIRRORMAP" or "MIRRORMAPTIME")) return false;
            string[] args = GomFileTokens(line);
            bool valid = command switch
            {
                "ADDMIRRORMAP" => args.Length is 6 or 7,
                "DELMIRRORMAP" => args.Length == 2,
                _ => args.Length is >= 1 and <= 3
            };
            args[0] = command;
            if (valid) actions.Add(new NPCActions(ActionType.GomFile, args));
            else GomWarn($"{command} 的参数个数不正确。");
            return true;
        }

        private void RunMirrorAction(PlayerObject player, IList<string> args)
        {
            string action = args[0].ToUpperInvariant();
            string Value(int index) => SLValue(player, args[index]);
            string alias = args.Count >= 2 ? Value(1) : player?.CurrentMap?.Info.ScriptMirrorAlias ?? string.Empty;
            long result;
            switch (action)
            {
                case "ADDMIRRORMAP":
                    ushort miniMap = 0;
                    result = int.TryParse(Value(4), NumberStyles.None, CultureInfo.InvariantCulture, out int seconds)
                        && (args.Count == 6 || ushort.TryParse(Value(6), NumberStyles.None, CultureInfo.InvariantCulture, out miniMap))
                        && GomMirrorMaps.Create(Value(1), Value(2), Value(3), seconds, Value(5), miniMap) ? 1 : 0;
                    break;
                case "DELMIRRORMAP":
                    result = GomMirrorMaps.Delete(alias) ? 1 : 0;
                    break;
                default:
                    int? lifetime = null;
                    if (args.Count == 3)
                        lifetime = int.TryParse(Value(2), NumberStyles.None, CultureInfo.InvariantCulture, out int value) ? value : -1;
                    result = GomMirrorMaps.ChangeTime(alias, lifetime);
                    break;
            }

            if (player == null) return;
            string text = result.ToString(CultureInfo.InvariantCulture);
            if (ScriptVars.TryParseVar("D99", out _)) SLSet(player, "D99", text);
            else AddVariable(player, "D99", text);
        }
    }
}
