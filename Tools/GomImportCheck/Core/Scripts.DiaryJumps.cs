using System.Text;
using System.Text.RegularExpressions;
using GomImportCheck.Import;

namespace GomImportCheck;

public sealed partial class ScriptConverter
{
    private static readonly Regex PlainDiaryGoto = new(@"^GOTO\s+(@[\p{L}\p{N}_]+)$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly HashSet<string> DisplayChecks = new(StringComparer.OrdinalIgnoreCase)
        { "CHECK", "EQUAL", "LARGE", "SMALL", "LEVEL", "CHECKCALC", "CHECKTEXTLIST" };

    private static readonly HashSet<string> DisplayActs = new(StringComparer.OrdinalIgnoreCase)
        { "MOV", "INC", "DEC", "MUL", "DIV", "SETSTRINGBLANK", "GETSTRINGPOS", "GETLISTSTRING", "OPENMERCHANTBIGDLG", "LOCALMESSAGE", "BREAK" };

    private readonly HashSet<string> _defaultDiaryPageNames = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Dictionary<string, List<string>>> _diaryPages = new(StringComparer.OrdinalIgnoreCase);

    private void ReadDefaultDiaryPageNames(string? server)
    {
        if (server == null) return;
        string path = Path.Combine(server, "Envir", "NPCs", "00Default.txt");
        if (!File.Exists(path)) return;
        var script = TextFile.Read(path, "00Default.txt", false);
        if (script.State != FileState.Normal) return;
        _defaultDiaryPageNames.UnionWith(ServerWriter.Pages(string.Join("\r\n", script.Lines)).Pages.Select(p => Bare(p.Name)));
    }

    private static void WriteDiaryReference(StringBuilder text, string file, string alias, string label) =>
        text.Append($"\r\n[{alias}]\r\n#INCLUDE [{OutputPath(file).Replace('/', '\\')}] {label}\r\n");

    private void AppendDiaryDisplayJumps(StringBuilder text, string caller, List<(string File, string Label)> targets)
    {
        if (targets.Count == 0) return;
        var existing = ServerWriter.Pages(text.ToString()).Pages.Select(p => Bare(p.Name)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        existing.UnionWith(_defaultDiaryPageNames);
        var plans = new List<(string File, string[] Pages)>();
        foreach (var target in targets)
        {
            if (_docs[target.File].Kind != ScriptKind.Diary || ReadDisplayJumps(target) is not { Count: > 0 } links) continue;
            if (links.Any(link => existing.Contains(link) || ReferencesDiaryPage(caller, link) ||
                    targets.Any(other => other.File != target.File && PageAt(other)?.Lines.Any(line => ReferencesDiaryPage(line.Text, link)) == true)))
                continue;
            plans.Add((target.File, links.ToArray()));
        }
        var ambiguous = plans.SelectMany(plan => plan.Pages.Select(page => (plan.File, Page: page)))
            .GroupBy(plan => plan.Page, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Select(page => page.File).Distinct(StringComparer.OrdinalIgnoreCase).Skip(1).Any())
            .Select(group => group.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var plan in plans.Where(plan => !plan.Pages.Any(ambiguous.Contains)))
            foreach (string page in plan.Pages)
                if (existing.Add(page)) WriteDiaryReference(text, plan.File, page, page);
    }

    private static bool ReferencesDiaryPage(string text, string label) =>
        Regex.IsMatch(text, Regex.Escape(label) + @"(?![\p{L}\p{N}_])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private HashSet<string>? ReadDisplayJumps((string File, string Label) entry)
    {
        if (!_diaryPages.TryGetValue(entry.File, out var pages))
        {
            if (!_result.Output.TryGetValue("Envir/" + OutputPath(entry.File), out string? output)) return null;
            pages = ServerWriter.Pages(output).Pages.GroupBy(page => Bare(page.Name), StringComparer.OrdinalIgnoreCase)
                .Where(group => group.Count() == 1).ToDictionary(group => group.Key, group => group.Single().Lines, StringComparer.OrdinalIgnoreCase);
            _diaryPages.Add(entry.File, pages);
        }

        var links = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var pending = new Queue<string>();
        pending.Enqueue(entry.Label);
        while (pending.TryDequeue(out var name))
        {
            if (!pages.TryGetValue(name, out var lines) || _stops.ContainsKey((entry.File, name.ToLowerInvariant()))) return null;
            Section section = Section.Act;
            foreach (string raw in lines)
            {
                string line = TextFile.StripComment(raw);
                if (TextFile.Skip(line) || line is "{" or "}") continue;
                string command = First(line).ToUpperInvariant();
                if (command.StartsWith('#'))
                {
                    switch (command)
                    {
                        case "#ACT": case "#ELSEACT": section = Section.Act; break;
                        case "#IF": case "#OR": section = Section.If; break;
                        case "#SAY": case "#ELSESAY": section = Section.Say; break;
                        default: return null;
                    }
                    continue;
                }
                if (section == Section.Say) continue;
                if (section == Section.If && DisplayChecks.Contains(command)) continue;
                if (section != Section.Act) return null;
                if (DisplayActs.Contains(command))
                {
                    if (command is ("MOV" or "INC" or "DEC" or "MUL" or "DIV") &&
                        !Regex.IsMatch(line, @"^\S+\s+[UNST](?:\d{1,4}|\$[\p{L}\p{N}_]+)(?:\s|$)", RegexOptions.IgnoreCase))
                        return null;
                    continue;
                }
                var jump = PlainDiaryGoto.Match(line);
                if (!jump.Success) return null;
                string next = jump.Groups[1].Value;
                if (next.Equals(entry.Label, StringComparison.OrdinalIgnoreCase) || next.StartsWith("@_", StringComparison.Ordinal) ||
                    FunctionPages.Contains($"[{next}]") || PageNames.ContainsKey(next)) return null;
                if (links.Add(next)) pending.Enqueue(next);
                if (links.Count > 16) return null;
            }
        }
        return links;
    }
}
