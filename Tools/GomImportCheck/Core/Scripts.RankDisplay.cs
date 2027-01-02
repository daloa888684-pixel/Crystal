using System.Text.RegularExpressions;

namespace GomImportCheck;

public sealed partial class ScriptConverter
{
    private static readonly Regex EmptyRankString = new(@"^MOV\s+(S\d{1,4})$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static Dictionary<int, string> RankEmptySuffixes(ScriptPage page)
    {
        if (!page.Lines.Any(line => line.Text.StartsWith("SETRANKLEVELNAME ", StringComparison.OrdinalIgnoreCase))) return [];
        var lines = page.Lines.Select(line => (line.Line, Text: TextFile.StripComment(line.Text).Trim()))
            .Where(line => line.Text.Length != 0 && line.Text is not ("{" or "}") && !line.Text.StartsWith("//")).ToArray();
        if (lines.Length < 4 || !lines[0].Text.Equals("#IF", StringComparison.OrdinalIgnoreCase) ||
            !lines[1].Text.Equals("#ACT", StringComparison.OrdinalIgnoreCase)) return [];

        var assignment = EmptyRankString.Match(lines[2].Text);
        if (!assignment.Success) return [];
        string variable = assignment.Groups[1].Value;
        string suffix = $@"\<$STR({variable})>";
        var replacements = new Dictionary<int, string>();

        foreach (var (number, text) in lines.Skip(3))
        {
            string[] words = TextFile.Columns(text);
            if (words.Length == 0) continue;
            switch (words[0].ToUpperInvariant())
            {
                case "#IF" or "#ACT" or "#ELSEACT" or "BREAK" or "CHECK" or "CHECKLEVEL" or "CHECKLEVELEX" or "CHECKTITLE":
                    continue;
                case "NOT" when words.Length >= 2 && words[1].ToUpperInvariant() is ("CHECK" or "CHECKTITLE"):
                    continue;
                case "MOV" or "INC" or "DEC" or "DIV" when words.Length >= 2 &&
                    Regex.IsMatch(words[1], @"^[NSPDMIJU]\d{1,4}$", RegexOptions.IgnoreCase) &&
                    !words[1].Equals(variable, StringComparison.OrdinalIgnoreCase):
                    continue;
                case "SETRANKLEVELNAME":
                    if (text.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                        replacements[number] = text[..^suffix.Length];
                    continue;
                default:
                    // 变量写法、调用或跳转拿不准时，从这里往后保持原来的隐私保护。
                    return replacements;
            }
        }

        return replacements;
    }
}
