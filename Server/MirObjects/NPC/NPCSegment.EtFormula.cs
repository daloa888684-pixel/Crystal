using System.Globalization;
using Server.MirEnvir;

namespace Server.MirObjects;

public partial class NPCSegment
{
    private bool ParseEtFormulaAct(List<NPCActions> actions, string command, string line)
    {
        if (command != "ETMOVEXP") return false;
        var tokens = ScriptLangTokens(line);
        if (tokens.Count < 3)
        {
            GomParseError("ETMOVEXP 需要目标变量和算式");
            return true;
        }

        string mode = "0";
        if (tokens.Count >= 4 && (tokens[^1] is "0" or "1" or "2") &&
            tokens[^2].Length > 0 && !tokens[^2].EndsWith("MOD", StringComparison.OrdinalIgnoreCase) &&
            "+-*/\\^(,".IndexOf(tokens[^2][^1]) < 0)
        {
            mode = tokens[^1];
            tokens.RemoveAt(tokens.Count - 1);
        }

        string expression = string.Join(' ', tokens.Skip(2)).Trim('"');
        actions.Add(new NPCActions(ActionType.VarsFetch, command, tokens[1].Trim('"'), expression, mode));
        return true;
    }

    private bool RunEtFormulaAct(PlayerObject player, IList<string> args)
    {
        if (args[0] != "ETMOVEXP") return false;

        string target = args[1].Trim();
        bool temporary = IsEtTemporaryVar(target);
        ScriptVars.VarRef reference = default;
        if (!temporary && !SLVarRef(player, target, out reference)) return true;

        string value;
        try
        {
            double number = VFFormula.EvaluateEt(args[2], name => IsEtTemporaryVar(name) || SLVarRef(player, name, out _)
                ? EtHumanValue(player, name) : null);
            number = args[3] switch
            {
                "1" => Math.Truncate(number),
                "2" => Math.Round(number, MidpointRounding.AwayFromZero),
                _ => Math.Round(number, 2, MidpointRounding.AwayFromZero),
            };
            bool integer = temporary ? char.ToUpperInvariant(target[0]) == 'N' : !reference.IsString;
            value = integer
                ? checked((long)number).ToString(CultureInfo.InvariantCulture)
                : number.ToString(args[3] == "0" ? "0.00" : "0", CultureInfo.InvariantCulture);
        }
        catch (OverflowException)
        {
            ScriptPoint.RejectNumber(ScriptVars.TooLarge);
            return true;
        }
        catch (Exception error) when (error is FormatException or DivideByZeroException)
        {
            value = "0";
        }

        if (temporary) SetEtHumanValue(player, target, value);
        else ScriptVars.SetString(player, reference, value);
        return true;
    }
}
