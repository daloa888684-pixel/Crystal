using System.Globalization;
using System.Text.RegularExpressions;

namespace GomImportCheck;

public sealed partial class ScriptConverter
{
    private static readonly Regex BoxLuckCheck = new(
        @"^CHECKITEMADDVALUE\s+-1\s+1\s+(=|[<>]=?|!=|<>)\s+(-?\d+)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static int? LuckBoxFromEntrance(ScriptDoc doc, ScriptPage page)
    {
        if (doc.Kind != ScriptKind.Npc || doc.Converted ||
            !page.Lines.Any(line => BoxLuckCheck.IsMatch(TextFile.StripComment(line.Text).Trim()))) return null;

        if (LuckBoxFromPutPage(doc, page) is { } directSlot) return directSlot;

        // 只处理唯一入口是物品放入触发，且入口明确核对了同一格 StdMode 19 的读取页。
        // 收费、跨格转移、重新关联和一般项链判断继续走原保护。
        if (page.Lines.Any(line => Regex.IsMatch(line.Text,
            @"^(SETUPGRADEITEM|CLEARLINKITEM|UPDATEBOXITEM|RETURNBOXITEM|SENDUPGRADEITEM|LINK\w*|#CALL\w*|TAKE\w*|GAMEGOLD|CHANGEITEMADDVALUE)\b",
            RegexOptions.IgnoreCase))) return null;

        string label = Bare(page.Label);
        var reference = new Regex($@"(?<![\p{{L}}\p{{N}}_]){Regex.Escape(label)}(?![\p{{L}}\p{{N}}_])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var entrances = doc.Pages.SelectMany(source => source.Lines
            .Where(line => reference.IsMatch(TextFile.StripComment(line.Text))).Select(line => (source, line.Line))).Take(2).ToArray();
        if (entrances is not [(var entrance, var lineNumber)]) return null;

        var marker = Regex.Match(entrance.Label, @"^\[@ItemIntoBox([0-7])\]$", RegexOptions.IgnoreCase);
        if (!marker.Success) return null;
        string slot = marker.Groups[1].Value;
        string[] prefix = entrance.Lines.Where(line => line.Line <= lineNumber)
            .Select(line => Regex.Replace(TextFile.StripComment(line.Text).Trim(), @"\s+", " "))
            .Where(line => line.Length != 0 && !line.StartsWith("//")).ToArray();
        string[] expected = ["#ACT", $"SETUPGRADEITEM {slot}", "#OR", $"EQUAL <$BOXITEM[{slot}].STDMODE> 19", "#ACT", $"GOTO {label}"];
        return prefix.SequenceEqual(expected, StringComparer.OrdinalIgnoreCase) ? int.Parse(slot, CultureInfo.InvariantCulture) : null;
    }

    private static int? LuckBoxFromPutPage(ScriptDoc doc, ScriptPage page)
    {
        var put = Regex.Match(page.Label, @"^\[@ItemIntoBox([0-7])\]$", RegexOptions.IgnoreCase);
        if (!put.Success) return null;
        string slot = put.Groups[1].Value;
        string[] lines = page.Lines.Select(line => Regex.Replace(TextFile.StripComment(line.Text).Trim(), @"\s+", " "))
            .Where(line => line.Length > 0 && !line.StartsWith("//")).ToArray();
        if (lines.Length < 4 || !lines.Take(3).SequenceEqual(["#IF", "#ACT", $"SETUPGRADEITEM {slot}"], StringComparer.OrdinalIgnoreCase))
            return null;

        string[] allowed = ["#IF", "#ACT", "BREAK", $"RETURNBOXITEM {slot}"];
        if (lines.Skip(3).Any(line => !allowed.Contains(line, StringComparer.OrdinalIgnoreCase) && !BoxLuckCheck.IsMatch(line) &&
            !Regex.IsMatch(line, @"^(MOV N\$[\p{L}\p{N}_]+ -?\d+|MESSAGEBOX [^@<>]+)$", RegexOptions.IgnoreCase)))
            return null;

        var tags = doc.Pages.SelectMany(source => source.Lines)
            .SelectMany(line => Regex.Matches(TextFile.StripComment(line.Text), @"<ITEMBOX:(\d{1,4})(:[^<>]*)?>", RegexOptions.IgnoreCase))
            .Where(tag => int.TryParse(tag.Groups[1].Value, out int number) &&
                number.ToString(CultureInfo.InvariantCulture) == slot)
            .Select(tag => tag.Groups[2].Value.Split(':')).ToArray();
        return tags.Length > 0 && tags.All(fields => fields.Length > 7 && fields[7].Trim() == "19")
            ? int.Parse(slot, CultureInfo.InvariantCulture) : null;
    }

    private Rewrite? EtLuckCheck(string line, int slot)
    {
        var value = BoxLuckCheck.Match(TextFile.StripComment(line).Trim());
        if (!value.Success || !int.TryParse(value.Groups[2].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int expected))
            return null;
        string converted = FormattableString.Invariant($"ETCHECKBOXLUCK {slot} {value.Groups[1]} {expected}");
        return _engine.Probe(converted, true).Verdict == Verdict.Ok
            ? new(Outcome.Auto, "CHECKITEMADDVALUE", [converted], "放入触发已核对同一格原库类型 19，运行时再核对框内实物的附加幸运")
            : null;
    }
}
