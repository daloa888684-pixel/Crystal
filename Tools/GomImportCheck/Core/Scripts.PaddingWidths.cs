
using System.Globalization;
using System.Text.RegularExpressions;

namespace GomImportCheck;

public sealed partial class ScriptConverter
{
    private const string BracketWidth = @"\$\([\p{L}\p{N}_]+\)";
    private static readonly Regex WidthDefinition = new(
        @"^#\s*DEFINE\s+(" + BracketWidth + @")(?:\s+(.*))?$", RegexOptions.IgnoreCase);
    private static readonly Regex WidthLiteral = new(@"^([0-9]+)(?:\s+←【[^】]+】.*)?$");
    private static readonly Regex WidthArgument = new(
        @"^SETSTRINGBLANK\s+\S+\s+(" + BracketWidth + @")(?=\s|$)", RegexOptions.IgnoreCase);
    private readonly Dictionary<string, List<(string Source, int? Width)>> _paddingWidths =
        new(StringComparer.OrdinalIgnoreCase);

    private void ReadPaddingWidths(string source, IEnumerable<string> lines)
    {
        foreach (string line in lines)
        {
            Match definition = WidthDefinition.Match(TextFile.StripComment(line));
            if (!definition.Success) continue;

            Match literal = WidthLiteral.Match(definition.Groups[2].Value);
            int? width = literal.Success &&
                int.TryParse(literal.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int value) &&
                value is >= 1 and <= 100 ? value : null;
            string alias = definition.Groups[1].Value;
            if (!_paddingWidths.TryGetValue(alias, out var definitions))
                _paddingWidths.Add(alias, definitions = []);
            definitions.Add((source, width));
        }
    }

    private Rewrite? RewritePaddingWidth(string line, string script, bool robot)
    {
        Match argument = WidthArgument.Match(line);
        var alias = argument.Groups[1];
        if (!argument.Success || !_paddingWidths.TryGetValue(alias.Value, out var definitions)) return null;

        string? folder = Path.GetDirectoryName(script);
        var widths = definitions.Where(d => d.Source.Equals(script, StringComparison.OrdinalIgnoreCase) ||
            d.Source.StartsWith("Defines/", StringComparison.OrdinalIgnoreCase) ||
            d.Source.EndsWith(".ini", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(Path.GetDirectoryName(d.Source), folder, StringComparison.OrdinalIgnoreCase))
            .Select(d => d.Width).Distinct().ToArray();
        if (widths.Length == 0) return null;
        if (widths is not [int width])
            return new(Outcome.No, "SETSTRINGBLANK", [], "宽度声明无效或冲突，请填写 1 至 100 的整数。");

        string expanded = line[..alias.Index] + width.ToString(CultureInfo.InvariantCulture) + line[(alias.Index + alias.Length)..];
        var rewrite = _rewriter.Line(expanded, false, robot);
        return rewrite.Outcome == Outcome.No ? rewrite : rewrite with
        {
            Outcome = Outcome.Auto,
            Note = "补空格宽度按配置中的明确数字转换。"
        };
    }
}
