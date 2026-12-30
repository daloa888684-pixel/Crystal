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

    private const string UnclearVariable = "变量名不明确、过长或改名后重名，请核对变量写法。";

    // 只在确定需要变量名或数字的参数位置解释 $(...)。没有类型的名字和动态表达式留给人核对。
    private string? CommonVariables(string command, ref string line)
    {
        if (!line.Contains('$')) return null;
        line = VariableTokens(line, out bool refused);
        if (refused) return UnclearVariable;
        if (command == "READCONFIGFILEITEM")
        {
            // 只转换接收变量，路径、区段、键和 FAST / OLDMODE 保持原样。
            var field = Regex.Match(line, @"(?<=\s)(\$\([^()\s]+\)|[NS]\$[\w-]+)(?=(?:\s+(?:FAST|OLDMODE))*$)", VarOptions);
            if (field.Success)
            {
                string token = field.Value;
                if (VariableName(token.StartsWith("$(") ? token[2..^1] : token, false) is not { } variable)
                    return UnclearVariable;
                line = line[..field.Index] + variable + line[(field.Index + field.Length)..];
            }
            return null;
        }
        if (command is not ("MOV" or "INC" or "DEC" or "SETSTRINGBLANK" or "GAMEGOLD")) return null;

        string[] parts = Spaces.Split(line);
        if (parts.Length < 2) return null;
        if (command != "GAMEGOLD")
        {
            string target = parts[1];
            bool wrapped = target.StartsWith("$(") && target.EndsWith(')');
            if (wrapped || target.Length > 2 && target[1] == '$' && target.Contains('-'))
            {
                if (VariableName(wrapped ? target[2..^1] : target, command is "INC" or "DEC") is not { } name)
                    return UnclearVariable;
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