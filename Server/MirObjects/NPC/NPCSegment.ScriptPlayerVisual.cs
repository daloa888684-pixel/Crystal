namespace Server.MirObjects;

public partial class NPCSegment
{
    private bool ParseScriptPlayerVisualAct(List<NPCActions> actions, string command, string line)
    {
        if (!command.Equals("THROUGHHUM", StringComparison.Ordinal)) return false;

        string[] tokens = ParseArguments(ScriptLangTokens(line).ToArray());
        if (tokens.Length == 3)
            actions.Add(new NPCActions(ActionType.GomAdmin, tokens));
        else
            GomParseError($"THROUGHHUM 参数数量不正确（{line}）");
        return true;
    }

    private bool RunScriptPlayerVisualAct(PlayerObject player, IList<string> args)
    {
        if (!args[0].Equals("THROUGHHUM", StringComparison.OrdinalIgnoreCase)) return false;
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
    }
}
