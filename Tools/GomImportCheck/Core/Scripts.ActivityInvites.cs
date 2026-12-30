using System.Text.RegularExpressions;

namespace GomImportCheck;

public sealed partial class ScriptConverter
{
    private static readonly Regex BroadcastTrigger = new(@"^GMEXECUTE\s+@?TRIGGER\s+([0-9A-Za-z_\u4e00-\u9fff]{1,32})$", RegexOptions.IgnoreCase);
    private static readonly Regex TriggerPage = new(@"^\[@_?TRIGGER\(([0-9A-Za-z_\u4e00-\u9fff]{1,32})\)\]$", RegexOptions.IgnoreCase);
    private readonly Dictionary<string, ScriptPage> _invites = new(StringComparer.OrdinalIgnoreCase);

    // 只接能在全局脚本中找到唯一确认页的固定邀请。其余 GM 命令、带人名或带变量的写法不变。
    private void PrepareInvites()
    {
        _invites.Clear();
        var requested = _docs.Values.Where(doc => doc.Kind != ScriptKind.Robot)
            .SelectMany(doc => doc.Pages).SelectMany(page => page.Lines)
            .Where(row => row.Text.StartsWith("GMEXECUTE", StringComparison.OrdinalIgnoreCase))
            .Select(row => BroadcastTrigger.Match(TextFile.StripComment(row.Text).Trim()))
            .Where(m => m.Success).Select(m => m.Groups[1].Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (requested.Count == 0) return;
        var global = _docs.Values.Where(doc => doc.Kind == ScriptKind.Global).SelectMany(doc => doc.Pages).ToList();
        var pages = global.Where(page => page.Lines.Any(row => !TextFile.Skip(row.Text)))
            .Select(page => Bare(page.Label)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var group in global.Select(page => (Page: page, Match: TriggerPage.Match(page.Label)))
                     .Where(pair => pair.Match.Success).GroupBy(pair => pair.Match.Groups[1].Value, StringComparer.OrdinalIgnoreCase))
        {
            if (!requested.Contains(group.Key) || group.Count() != 1) continue;
            var page = group.Single().Page;
            var lines = page.Lines.Where(row => !TextFile.Skip(row.Text))
                .Select(row => TextFile.StripComment(row.Text).Trim()).Where(line => line.Length > 0).ToList();
            if (lines.Count > 0 && lines[0].Equals("#IF", StringComparison.OrdinalIgnoreCase)) lines.RemoveAt(0);
            if (lines.Count != 2 || !lines[0].Equals("#ACT", StringComparison.OrdinalIgnoreCase)) continue;
            var match = Regex.Match(lines[1], @"^MESSAGEBOX\s+.+?\s+(@[\w]+)(?:\s+(@[\w]+))?$", RegexOptions.IgnoreCase);
            if (!match.Success || !pages.Contains(match.Groups[1].Value)) continue;
            var cancel = match.Groups[2].Value;
            if (cancel.Length != 0 && cancel.ToUpperInvariant() is not ("@EXIT" or "@CLOSE") && !pages.Contains(cancel)) continue;
            _invites.Add(group.Key, page);
        }
    }

    private Rewrite? ActivityInvite(string line)
    {
        if (_invites.Count == 0 || !line.StartsWith("GMEXECUTE", StringComparison.OrdinalIgnoreCase)) return null;
        var call = BroadcastTrigger.Match(line);
        if (!call.Success || !_invites.ContainsKey(call.Groups[1].Value)) return null;
        return new(Outcome.Auto, "GMEXECUTE", ["ACTIVITYINVITE " + call.Groups[1].Value], "全服只发确认对话，收到的人各自决定是否参加");
    }
}
