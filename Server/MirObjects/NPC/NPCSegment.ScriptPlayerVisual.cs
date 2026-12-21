using System.Drawing;
using System.Globalization;

namespace Server.MirObjects;

public partial class NPCSegment
{
    private bool ParseScriptPlayerVisualAct(List<NPCActions> actions, string command, string line)
    {
        int expected = command switch { "THROUGHHUM" => 3, "SETBODYCOLOR" => 2, _ => 0 };
        if (expected == 0) return false;

        string[] tokens = ParseArguments(ScriptLangTokens(line).ToArray());
        if (tokens.Length == expected)
            actions.Add(new NPCActions(ActionType.GomAdmin, tokens));
        else
            GomParseError($"{command} 参数数量不正确（{line}）");
        return true;
    }

    private bool RunScriptPlayerVisualAct(PlayerObject player, IList<string> args)
    {
        switch (args[0].ToUpperInvariant())
        {
            case "THROUGHHUM":
                if (player == null) return true;
                ScriptWalkThroughFlags flags = SLValue(player, args[1]).Trim().ToUpperInvariant() switch
                {
                    "HUMAN" or "人" => ScriptWalkThroughFlags.Humans,
                    "MONSTER" or "怪" => ScriptWalkThroughFlags.Monsters,
                    "ALL" or "全部" => ScriptWalkThroughFlags.All,
                    _ => ScriptWalkThroughFlags.None
                };
                string state = SLValue(player, args[2]).Trim().ToUpperInvariant();
                if (flags == ScriptWalkThroughFlags.None || state is not ("ON" or "OFF" or "1" or "0" or "开" or "关"))
                    GomParseError("THROUGHHUM 写法为 THROUGHHUM HUMAN|MONSTER|ALL ON|OFF");
                else
                    player.SetScriptWalkThrough(flags, state is "ON" or "1" or "开");
                return true;

            case "SETBODYCOLOR":
                if (player == null) return true;
                if (TryScriptBodyColour(SLValue(player, args[1]), out int argb))
                    player.SetScriptBodyColour(argb);
                else
                    GomParseError("SETBODYCOLOR 需要颜色名、#RRGGBB 或 DEFAULT");
                return true;

            default:
                return false;
        }
    }

    private static bool TryScriptBodyColour(string input, out int argb)
    {
        string value = input.Trim();
        argb = 0;
        if (value.Equals("DEFAULT", StringComparison.OrdinalIgnoreCase)) return true;
        if (value.Length == 7 && value[0] == '#' && int.TryParse(value.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int rgb))
        {
            argb = unchecked((int)0xff000000) | rgb;
            return true;
        }

        Color colour = Color.FromName(value);
        if (!colour.IsKnownColor || colour.IsSystemColor || colour.A == 0) return false;
        argb = colour.ToArgb();
        return true;
    }
}
