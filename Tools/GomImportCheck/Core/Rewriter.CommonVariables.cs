using System.Text.RegularExpressions;

namespace GomImportCheck;

public sealed partial class Rewriter
{
    private const RegexOptions VarOptions = RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private static readonly Regex TypedVariable = new(
        @"^(?:[NSPDMIJ](?:0|[1-9][0-9]{0,2})|[UTGA](?:0|[1-9][0-9]{0,3})|[NS]\$[\p{L}\p{N}_]+(?:-[\p{L}\p{N}_]+)*)$", VarOptions);
    private static readonly Regex DashedToken = new(@"<\$C?STR\(\s*([NS]\$[^()\s<>]*-[^()\s<>]*)\s*\)>", VarOptions);
    private static readonly Regex ReservedName = new(@"GOM_[NS]_[\p{L}\p{N}_]+", VarOptions);
    private static readonly Regex ReservedLevelNumber = new(@"(?<![\p{L}\p{N}_])N99[0-9]{2}(?![\p{L}\p{N}_])", VarOptions);
    private readonly HashSet<string> _reserved = new(StringComparer.OrdinalIgnoreCase);
    private string? _relativeLevelNumber = "N9900";
    private static readonly Regex GlobalDeclaration = new(@"^\s*VAR\s+(\S+)\s+GLOBAL\s+([\p{L}\p{N}_]+)(?:\s|$)", VarOptions);
    private readonly HashSet<string> _globalText = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _globalNonText = new(StringComparer.OrdinalIgnoreCase);

    internal void ReadGlobalDeclarations(IEnumerable<string> lines)
    {
        foreach (string line in lines)
        {
            var declaration = GlobalDeclaration.Match(TextFile.StripComment(line));
            if (!declaration.Success) continue;
            string kind = declaration.Groups[1].Value.ToUpperInvariant();
            string name = declaration.Groups[2].Value;
            if (kind is "STRING" or "STR" or "字符串") _globalText.Add(name);
            else _globalNonText.Add(name);
        }
    }

    private Plan? ClearNamedGlobalText(string[] parts)
    {
        if (parts is not [var scope, var name, "="] || !scope.Equals("GLOBAL", StringComparison.OrdinalIgnoreCase)) return null;
        if (!_globalText.Contains(name) || _globalNonText.Contains(name)) return null;
        return new([$"CALCVAR GLOBAL {name} = \"\""], "已声明的全局文字变量可明确赋成空串");
    }

    // 同一变量可以先读后写，或在另一份文件中出现。先检查命名空间，不能把已有的两个名字合并。
    internal void ReserveNames(IEnumerable<string> lines)
    {
        var usedLevelNumbers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string line in lines)
        {
            if (line.Contains("GOM_", StringComparison.OrdinalIgnoreCase))
                foreach (Match match in ReservedName.Matches(line)) _reserved.Add(match.Value);
            if (_etItemAttributes && line.Contains("N99", StringComparison.OrdinalIgnoreCase))
                foreach (Match match in ReservedLevelNumber.Matches(line)) usedLevelNumbers.Add(match.Value);
        }
        if (_etItemAttributes)
            _relativeLevelNumber = Enumerable.Range(9900, 100).Select(index => FormattableString.Invariant($"N{index}"))
                .FirstOrDefault(name => !usedLevelNumbers.Contains(name));
    }

    private Plan RelativeLevel(string operation, string value)
    {
        const string legacy = "U9999";
        string? target = _etItemAttributes ? _relativeLevelNumber : legacy;
        if (target == null || _etItemAttributes &&
            (!Server.MirEnvir.ScriptVars.TryParseTarget(target, out var variable) || !variable.Temporary))
            return No("等级加减没有可用的临时变量，整笔动作应先核对");

        string adjust = operation == "+" ? "INC" : "DEC";
        string note = _etItemAttributes
            ? "用未占用的临时变量计算目标等级，保留原角色存档变量"
            : "引擎只能直接设等级，先算好再设（用了变量 U9999）";
        return new([$"MOV {target} <$LEVEL>", $"{adjust} {target} {value}", $"CHANGELEVEL <$STR({target})>"], note);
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
        if (command is not ("MOV" or "INC" or "DEC" or "SETSTRINGBLANK" or "GAMEGOLD" or "GETRANDOMTEXT" or "GETRANDOMLINETEXT"))
            return null;

        // Tidy 已统一引号外的分隔符。带空格的文本和取行文件名仍分别占一个参数。
        string[] parts = Regex.Matches(line, @"""[^""]*""|\S+").Select(m => m.Value).ToArray();
        if (parts.Length < 2) return null;

        static bool Reference(string token) => token.StartsWith("$(", StringComparison.Ordinal) ||
            token.Length > 2 && token[1] == '$' && char.ToUpperInvariant(token[0]) is 'N' or 'S' && token.Contains('-');

        // 接收变量保留名字。数值参数显式取值，算术命令的右值则由 MapVariables 和引擎的变量读取规则处理。
        bool ConvertAt(int index, bool number, bool expand = false)
        {
            if (index >= parts.Length) return true;
            string token = parts[index];
            if (!Reference(token) && !(expand && token.StartsWith("N$", StringComparison.OrdinalIgnoreCase))) return true;
            if (token.StartsWith("$(", StringComparison.Ordinal) && token.EndsWith(')')) token = token[2..^1];
            if (VariableName(token, number) is not { } variable) return false;
            parts[index] = expand ? $"<$STR({variable})>" : variable;
            return true;
        }

        switch (command)
        {
            case "MOV" or "INC" or "DEC":
                if (!ConvertAt(1, command == "DEC")) return UnclearVariable;
                if (parts.Length > 2 && Reference(parts[2]))
                {
                    bool numeric = command == "DEC" || char.ToUpperInvariant(parts[1][0]) is not ('S' or 'T' or 'A');
                    if (parts.Length != 3 || !ConvertAt(2, numeric)) return UnclearVariable;
                }
                break;
            case "GETRANDOMTEXT" or "GETRANDOMLINETEXT":
                if (!ConvertAt(2, false) || !ConvertAt(3, true, true)) return UnclearVariable;
                break;
            case "SETSTRINGBLANK":
                if (!ConvertAt(1, false) || !ConvertAt(2, true, true) || !ConvertAt(3, true, true)) return UnclearVariable;
                break;
            case "GAMEGOLD":
                if (parts[1] == "+" && !ConvertAt(2, true, true)) return UnclearVariable;
                break;
        }
        line = string.Join(' ', parts);
        return null;
    }
}
