using System.Text.RegularExpressions;

namespace GomImportCheck;

public sealed partial class Rewriter
{
    private const RegexOptions VarOptions = RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private static readonly Regex TypedVariable = new(
        @"^(?:[NSPDMIJ](?:0|[1-9][0-9]{0,2})|[UTGA](?:0|[1-9][0-9]{0,3})|[NS]\$[\p{L}\p{N}_]+(?:-[\p{L}\p{N}_]+)*)$", VarOptions);
    private static readonly Regex DashedToken = new(@"<\$C?STR\(\s*([NS]\$[^()\s<>]*-[^()\s<>]*)\s*\)>", VarOptions);
    private static readonly Regex ReservedName = new(@"GOM_[NS]_[\p{L}\p{N}_]+", VarOptions);
    private readonly HashSet<string> _reserved = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Regex BracketAlias = new(@"^\$\([\p{L}\p{N}_]+\)$", VarOptions);
    private readonly Dictionary<string, string?> _bracketAliases = new(StringComparer.OrdinalIgnoreCase);

    // 同名定义指向两处时保留歧义，防止从别的脚本选到错误的变量。
    internal bool DefineBracketAlias(string token, string value)
    {
        if (!BracketAlias.IsMatch(token)) return false;
        if (!_bracketAliases.TryAdd(token, value) &&
            !string.Equals(_bracketAliases[token], value, StringComparison.OrdinalIgnoreCase))
            _bracketAliases[token] = null;
        return true;
    }

    private string? BracketVariable(string token, bool number)
    {
        if (_bracketAliases.TryGetValue(token, out string? target))
            return target is { Length: >= 2 } && char.ToUpperInvariant(target[0]) is 'U' or 'G'
                ? VariableName(target, number)
                : null;
        return VariableName(token[2..^1], number);
    }

    private static bool IsBracketVariable(string token) => token.StartsWith("$(") && token.EndsWith(')');

    // 同一变量可以先读后写，或在另一份文件中出现。先检查命名空间，不能把已有的两个名字合并。
    internal void ReserveNames(IEnumerable<string> lines)
    {
        foreach (string line in lines)
            if (line.Contains("GOM_", StringComparison.OrdinalIgnoreCase))
                foreach (Match match in ReservedName.Matches(line)) _reserved.Add(match.Value);
    }

    private string? VariableName(string name, bool number)
    {
        if (name.Length > 66 || !TypedVariable.IsMatch(name)) return null;
        char type = char.ToUpperInvariant(name[0]);
        if (number && type is 'S' or 'T' or 'A') return null;
        if (!name.Contains('-')) return name;
        string encoded = $"GOM_{type}_" + name[2..].Replace("_", "__").Replace("-", "_H");
        return encoded.Length <= 64 && !_reserved.Contains(encoded) ? $"{type}${encoded}" : null;
    }

    // 只替换变量引用，不替换说明文字、物品名、文件名中的连字符。
    internal string VariableTokens(string text, out bool refused)
    {
        bool failed = false;
        if (text.Contains('-') && text.Contains("<$"))
            text = DashedToken.Replace(text, match =>
            {
                string name = match.Groups[1].Value;
                if (VariableName(name, false) is { } target) return match.Value.Replace(name, target);
                failed = true;
                return match.Value;
            });
        refused = failed;
        return text;
    }


    private static readonly Regex BracketRead = new(@"(<\$STR\(\s*)(\$\([^()\s]+\))(\s*\)>)", VarOptions);
    private static readonly Regex BracketCommand = new(@"^(NOT\s+|!)?([A-Z][A-Z0-9_]*)\s+(.*)$", VarOptions);

    internal string ExpandBracketReads(string text) =>
        BracketRead.Replace(text, m => BracketVariable(m.Groups[2].Value, false) is { } name
            ? m.Groups[1].Value + name + m.Groups[3].Value
            : m.Value);

    internal string ExpandBracketArguments(string line, bool check)
    {
        if (!line.Contains("$(")) return line;
        string expanded = ExpandBracketReads(line);
        Match command = BracketCommand.Match(Tidy(TextFile.StripComment(expanded)));
        if (!command.Success || !expanded.Contains("$(")) return expanded;
        string name = command.Groups[2].Value.ToUpperInvariant();
        string[] args = Regex.Matches(command.Groups[3].Value, @"""[^""]*""|\S+").Select(m => m.Value).ToArray();
        bool changed = false;

        if (check && (name is "CHECKVAR" or "CHKVAR") && args is [var scope, var target, _, _] &&
            IsBracketVariable(target) && BracketVariable(target, false) is { } canonical &&
            Server.MirEnvir.ScriptVars.TryParseScope(scope, out var expected) &&
            Server.MirEnvir.ScriptVars.TryParseVar(canonical, out var variable) && variable.Scope == expected)
        {
            args = args[1..];
            args[0] = canonical;
            changed = true;
        }

        if (check)
        {
            switch (name)
            {
                case "CHECKVAR": case "CHKVAR":
                    if (args.Length == 3) { Replace(0, false, false); Replace(2, true, false); }
                    break;
                case "CHECKCALC": case "CHKSTR":
                    Replace(0, false, name == "CHECKCALC");
                    Replace(2, true, name == "CHECKCALC");
                    break;
                case "SMALL": case "LARGE": case "EQUAL":
                    Replace(0, false, name != "EQUAL");
                    Replace(1, true, name != "EQUAL");
                    break;
                case "CHECKITEM": case "CHECKITEMW":
                    Replace(1, true, true);
                    break;
                case "CHECKGOLD": case "CHECKCREDIT":
                    Replace(args.Length - 1, true, true);
                    break;
            }
        }
        else
        {
            switch (name)
            {
                case "MOV": case "INC": case "DEC":
                    Replace(0, false, name != "MOV");
                    Replace(1, true, name != "MOV");
                    break;
                case "GIVE": case "GIVEITEM": case "TAKE": case "TAKEW":
                    Replace(1, true, true);
                    break;
                case "GIVEGOLD": case "TAKEGOLD": case "GIVECREDIT": case "TAKECREDIT":
                    Replace(0, true, true);
                    break;
                case "SETSTRINGBLANK":
                    Replace(0, false, false, false);
                    Replace(1, true, true);
                    break;
                case "GAMEGOLD" when args.Length >= 2 && args[0] == "+":
                    Replace(1, true, true, false);
                    break;
            }
        }

        return changed ? command.Groups[1].Value + command.Groups[2].Value + " " + string.Join(' ', args) : expanded;

        void Replace(int i, bool value, bool number, bool allowAlias = true)
        {
            if (i < 0 || i >= args.Length || !IsBracketVariable(args[i])) return;
            string? replacement = allowAlias ? BracketVariable(args[i], number) : VariableName(args[i][2..^1], number);
            if (replacement == null) return;
            args[i] = value ? $"<$STR({replacement})>" : replacement;
            changed = true;
        }
    }


    private const string UnclearVariable = "变量名不明确、过长或改名后重名，请核对变量写法。";

    // 只在确定需要变量名或数字的参数位置解释 $(...)。没有类型的名字和动态表达式留给人核对。
    private string? CommonVariables(string command, ref string line)
    {
        if (!line.Contains('$')) return null;
        line = VariableTokens(line, out bool refused);
        if (refused) return UnclearVariable;
        if (command is not ("MOV" or "INC" or "DEC" or "SETSTRINGBLANK" or "GAMEGOLD")) return null;

        string[] parts = Spaces.Split(line);
        if (parts.Length < 2) return null;
        if (command != "GAMEGOLD")
        {
            string target = parts[1];
            if (target.Length > 2 && target[1] == '$' && target.Contains('-'))
            {
                if (VariableName(target, command is "INC" or "DEC") is not { } name) return UnclearVariable;
                line = parts[0] + " " + name + line[(parts[0].Length + 1 + target.Length)..];
            }
        }
        if (parts.Length < 3 || !(command == "SETSTRINGBLANK" || command == "GAMEGOLD" && parts[1] == "+"))
            return null;
        string amount = parts[2];
        bool parens = amount.StartsWith("$(") && amount.EndsWith(')');
        if (!parens && !amount.StartsWith("N$", StringComparison.OrdinalIgnoreCase)) return null;
        if (VariableName(parens ? amount[2..^1] : amount, true) is not { } value) return UnclearVariable;
        string[] updated = Spaces.Split(line);
        updated[2] = $"<$STR({value})>";
        line = string.Join(' ', updated);
        return null;
    }
}