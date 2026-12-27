using System.Globalization;
using Server.MirEnvir;

namespace Server.MirObjects;

public partial class NPCSegment
{
    private bool ParseEtHumanVarAct(List<NPCActions> actions, string command, string line)
    {
        if (command is not ("ETGETHUMVAR" or "ETSETHUMVAR" or "SORTHUMVARTOLIST" or "SORTHUMVARTOLISTEX")) return false;
        var parameters = ParseArguments(ScriptLangTokens(line).ToArray());
        bool valid = command switch
        {
            "SORTHUMVARTOLIST" => parameters.Length is 4 or 5,
            "SORTHUMVARTOLISTEX" => parameters.Length == 6,
            _ => parameters.Length == 4
        };
        if (!valid)
        {
            GomParseError($"{command} 参数数量不正确");
            return true;
        }

        if (command == "ETGETHUMVAR") parameters[2] = parameters[2].Replace('<', VFEscape);
        actions.Add(new NPCActions(ActionType.VarsFetch, parameters));
        return true;
    }

    private bool RunEtHumanVarAct(PlayerObject player, IList<string> parameters)
    {
        string command = parameters[0].ToUpperInvariant();
        switch (command)
        {
            case "ETGETHUMVAR":
            case "ETSETHUMVAR":
                string name = EtHumanValue(player, parameters[1]);
                VFFindCharacter(name.Trim(), out PlayerObject target);
                if (command == "ETGETHUMVAR")
                {
                    string token = parameters[2].Trim().Trim('"').Replace(VFEscape, '<');
                    string value = target == null ? "" : token.Contains("<$", StringComparison.Ordinal)
                        ? ReplaceValue(target, token)
                        : EtHumanValue(target, token);
                    SetEtHumanValue(player, parameters[3], value);
                }
                else if (target != null)
                    SetEtHumanValue(target, parameters[2], EtHumanValue(player, parameters[3]));
                return true;
            case "SORTHUMVARTOLIST":
            case "SORTHUMVARTOLISTEX":
                SortEtHumanVars(player, parameters, command == "SORTHUMVARTOLISTEX");
                return true;
            default:
                return false;
        }
    }

    private static bool IsEtTemporaryVar(string token) =>
        token.Length is >= 2 and <= 7 && (char.ToUpperInvariant(token[0]) is 'S' or 'N') &&
        int.TryParse(token.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out int index) &&
        index <= ScriptVars.MaxIndex && !ScriptVars.TryParseVar(token, out _);

    private static string EtHumanValue(PlayerObject player, string token)
    {
        if (ScriptVars.IsFilled(token)) return token;
        var spec = token.Trim().Trim('"');
        if (IsEtTemporaryVar(spec))
        {
            foreach (var (name, value) in player.NPCVar)
                if (string.Equals(name, spec, StringComparison.OrdinalIgnoreCase)) return value;
            return char.ToUpperInvariant(spec[0]) == 'N' ? "0" : "";
        }
        if (SLVarRef(player, spec, out var variable)) return ScriptVars.GetString(player, variable);
        return SLValue(player, token);
    }

    private void SetEtHumanValue(PlayerObject player, string token, string value)
    {
        var spec = token.Trim().Trim('"');
        if (IsEtTemporaryVar(spec))
        {
            if (char.ToUpperInvariant(spec[0]) == 'N')
            {
                if (value.Length == 0) value = "0";
                else if (!long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long number)) return;
                else value = number.ToString(CultureInfo.InvariantCulture);
            }
            AddVariable(player, spec.ToUpperInvariant(), value);
        }
        else if (IsPlayerScopeSpec(spec)) SLSet(player, spec, value);
    }

    private void SortEtHumanVars(PlayerObject player, IList<string> parameters, bool fromFile)
    {
        string variable = EtHumanValue(player, parameters[1]).Trim();
        string mode = EtHumanValue(player, parameters[3]);
        string output = EtHumanValue(player, parameters[fromFile ? 4 : 2]);
        string names = !fromFile && parameters.Count == 5 ? EtHumanValue(player, parameters[4]) : "";
        string saveMode = fromFile ? EtHumanValue(player, parameters[5]) : "0";
        if (variable.Length == 0 || mode is not ("0" or "1") || saveMode is not ("0" or "1")) return;

        if (!GomTextFiles.TryResolve(output, out string full, out string error))
        {
            GomParseError(error);
            return;
        }
        string namesPath = null;
        if (names.Length > 0 && (!GomTextFiles.TryResolve(names, out namesPath, out error) ||
            string.Equals(full, namesPath, StringComparison.OrdinalIgnoreCase)))
        {
            GomParseError(error ?? "两份排行输出需要不同的路径");
            return;
        }

        var rows = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        if (fromFile)
        {
            if (!GomTextFiles.TryResolve(EtHumanValue(player, parameters[2]), out string input, out error) ||
                string.Equals(input, full, StringComparison.OrdinalIgnoreCase))
            {
                GomParseError(error ?? "排行输入和输出需要不同的路径");
                return;
            }
            var lines = GomTextFiles.PeekLines(input, out error);
            if (lines == null || error != null)
            {
                GomParseError(error ?? "未读到排行输入文件");
                return;
            }
            string current = "";
            foreach (string line in lines.Select(line => line.Trim()).Where(line => !GomTextFiles.IsComment(line)))
            {
                if (line.Length > 2 && line[0] == '[' && line[^1] == ']')
                {
                    current = line[1..^1].Trim();
                    continue;
                }
                string[] pair = line.Split(current.Length == 0 ? '\t' : '=', 2, StringSplitOptions.TrimEntries);
                if (pair.Length == 2 && pair[0].Length > 0 &&
                    (current.Length == 0 || string.Equals(pair[0], variable, StringComparison.OrdinalIgnoreCase)) &&
                    long.TryParse(pair[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out long score))
                    rows[current.Length == 0 ? pair[0] : current] = score;
            }
        }
        else
        {
            foreach (var role in Envir.Players)
                if (role.Node != null && role.Connection.Connected && ScriptVars.TryReadNamedPlayerInt(role.Info.Index, variable, out long score))
                    rows[role.Name] = score;
        }

        var ordered = (mode == "1" ? rows.OrderByDescending(entry => entry.Value) : rows.OrderBy(entry => entry.Value))
            .ThenBy(entry => entry.Key, StringComparer.OrdinalIgnoreCase).ToArray();
        var result = ordered.Select(entry => saveMode == "1" ? entry.Key :
            entry.Key + "\t" + entry.Value.ToString(CultureInfo.InvariantCulture)).ToList();
        if (!GomTextFiles.WriteLines(full, result, out error, atomic: true) ||
            namesPath != null && !GomTextFiles.WriteLines(namesPath, ordered.Select(entry => entry.Key).ToList(), out error, atomic: true))
            GomParseError(error);
    }
}
