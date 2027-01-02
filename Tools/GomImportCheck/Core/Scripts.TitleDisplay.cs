using System.Text.RegularExpressions;

namespace GomImportCheck;

public sealed partial class ScriptConverter
{
    private static readonly Regex OnlineCall = new(@"^GMEXECUTE\s+TRIGGER\s+@([\p{L}\d_]{1,48})$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private readonly HashSet<string> _onlineNames = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _configuredTitles = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _onlyFreeTitles = new(StringComparer.OrdinalIgnoreCase);

    private void ReadConfiguredTitles(string? server)
    {
        if (string.IsNullOrEmpty(server)) return;
        string path = Path.Combine(server, "Configs", "Titles.txt");
        if (!File.Exists(path)) return;

        var rows = File.ReadLines(path).Select(line => line.Split('|'))
            .Where(parts => parts.Length >= 2 && short.TryParse(parts[0].Trim(), out short index) && index > 0)
            .Select(parts => (Id: short.Parse(parts[0].Trim()), Name: parts[1].Trim(),
                FreeOnly: parts.Length > 6 && parts[6].Trim() is not ("" or "0"))).ToArray();
        foreach (var row in rows)
        {
            if (rows.Count(other => other.Id == row.Id) != 1) continue;
            string id = row.Id.ToString(System.Globalization.CultureInfo.InvariantCulture);
            _configuredTitles.Add(id);
            if (row.FreeOnly) _onlyFreeTitles.Add(id);
            if (row.Name.Length > 0 && !row.Name.All(char.IsDigit) &&
                rows.Count(other => other.Name.Equals(row.Name, StringComparison.OrdinalIgnoreCase)) == 1)
            {
                _configuredTitles.Add(row.Name);
                if (row.FreeOnly) _onlyFreeTitles.Add(row.Name);
            }
        }
    }

    private static bool TryWornTitle(string line, out string title)
    {
        string[] words = TextFile.Columns(TextFile.StripComment(line));
        if (words is [_, var name, "1"])
        {
            title = name.Trim('"');
            return title.Length > 0;
        }
        title = "";
        return false;
    }

    // 只接独立的、唯一的全局页。不把定时文件当成一个有 GM 权限的玩家。
    private void PrepareOnlineNames()
    {
        var requested = _docs.Values.Where(d => d.Kind == ScriptKind.Robot)
            .SelectMany(d => d.Pages).SelectMany(p => p.Lines)
            .Select(l => OnlineCall.Match(TextFile.StripComment(l.Text).Trim()))
            .Where(m => m.Success).Select(m => m.Groups[1].Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (requested.Count == 0) return;
        var pages = _docs.Values.Where(d => d.Kind == ScriptKind.Global)
            .SelectMany(d => d.Pages.Select(p => (Doc: d, Page: p)))
            .ToLookup(pair => Bare(pair.Page.Label), StringComparer.OrdinalIgnoreCase);
        foreach (string name in requested)
        {
            var matches = pages["@" + name].ToList();
            if (matches.Count != 1 || pages.Contains($"@_Online({name})") || TriggerNames.ContainsKey(name) ||
                PageNames.ContainsKey("@" + name) || name.StartsWith('_') || TitlePage(name) != null) continue;
            var (doc, page) = matches[0];
            if (Links(doc).Contains("@" + name) || _engine.AutoLoadsPage(page.Label)) continue;
            // 再由引擎核对载入后的动作，防止载入其他脚本后把通知变成发物、跳页等操作。
            if (page.Lines.All(l => TextFile.Skip(l.Text) ||
                Regex.IsMatch(TextFile.StripComment(l.Text).Trim(),
                    @"^(?:#(?:IF|ACT|ELSEACT|OR)|[{}]|(?:NOT\s+|!)?(?:CHECKTITLE|CHECKCALC|CHECKVAR|CONFERTITLE|DELTITLE|DEPRIVETITLE|WEARTITLE|SETICON|SETRANKLEVELNAME|BREAK|LOCALMESSAGE)(?:\s+.*)?)$",
                    RegexOptions.IgnoreCase)))
                _onlineNames.Add(name);
        }
    }

    // 标记只收不授、只授不收的分支。已能在同一支核对的一档不牵连另一档。
    private readonly Dictionary<(string File, string Label), Dictionary<(int At, bool Else), (int Line, bool Cost, bool Grant, bool FreeOnly)>> _titleParts = new();

    private void TitlePart((string File, string Label) page, int at, bool otherwise, int line, string name, bool deducts, string text)
    {
        bool grant = name is "CONFERTITLE" or "GIVETITLE";
        // 与服务端相同，撤旧称号不是支付。TAKETITLE 也会匹配通用的 TAKE 前缀。
        bool cost = deducts && name is not ("DEPRIVETITLE" or "DELTITLE" or "TAKETITLE");
        if (!grant && !cost) return;
        if (!_titleParts.TryGetValue(page, out var parts)) _titleParts[page] = parts = [];
        var old = parts.GetValueOrDefault((at, otherwise));
        string[] option = grant ? TextFile.Columns(TextFile.StripComment(text)) : [];
        bool onlyFree = option.Length >= 2 && _onlyFreeTitles.Contains(option[1].Trim('"'));
        parts[(at, otherwise)] = (onlyFree || !old.FreeOnly ? line : old.Line, old.Cost || cost, old.Grant || grant, old.FreeOnly || onlyFree);
    }

    private void ProtectSplitTitles()
    {
        foreach (var (key, parts) in _titleParts)
        {
            var blocked = parts.Values.FirstOrDefault(part => part.FreeOnly && part.Cost);
            if (blocked.Line == 0 || PageAt(key) is not { } page) continue;
            if (!_stops.TryGetValue(key, out var stops)) _stops[key] = stops = [];
            stops.Add(new(blocked.Line, page.Label, "称号仍在核对，禁止在收费或耗材分支授予", true, 0));
        }
        if (!_titleParts.Values.Any(p => p.Values.Any(v => v.Grant && !v.Cost))) return;
        var callers = _callSites.SelectMany(pair => pair.Value.Select(site => (From: pair.Key, site.Target, site.Line)))
            .ToLookup(s => s.Target);
        var costs = new Dictionary<(string File, string Label), int>();
        var grants = new Dictionary<(string File, string Label), int>();
        foreach (var (key, parts) in _titleParts)
            foreach (var (line, cost, grant, _) in parts.Values)
                if (cost != grant) (cost ? costs : grants).TryAdd(key, line);

        // 只沿自动跳转和调用回溯。菜单里能点击的几项互不相干。循环引用每页最多访问一次。
        Trace(costs);
        Trace(grants);
        foreach (var (key, line) in costs)
        {
            if (!grants.ContainsKey(key) || _stops.ContainsKey(key) || PageAt(key) is not { } page) continue;
            string text = page.Lines.FirstOrDefault(l => l.Line == line).Text ?? page.Label;
            _stops[key] = [new(line, text, "称号授予和收取分在不同分支或调用页，无法在收取前一起核对，请放到同一支", true, 0)];
        }

        void Trace(Dictionary<(string File, string Label), int> marks)
        {
            var queue = new Queue<(string File, string Label)>(marks.Keys);
            while (queue.TryDequeue(out var target))
                foreach (var caller in callers[target])
                    if (marks.TryAdd(caller.From, caller.Line)) queue.Enqueue(caller.From);
        }
    }

    private static string? TitlePage(string name)
    {
        var m = Regex.Match(name, @"^(?:Take(On|Off)Title|Title(On|Off))(?:([1-9]\d{0,4})|\(([\p{L}\d_]{1,48})\))?$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (!m.Success) return null;
        string key = (m.Groups[1].Value + m.Groups[2].Value).Equals("On", StringComparison.OrdinalIgnoreCase) ? "TitleOn" : "TitleOff";
        string id = m.Groups[3].Value + m.Groups[4].Value;
        if (id.Length > 0 && id.All(char.IsDigit) && (!short.TryParse(id, out short index) || index <= 0)) return null;
        return id.Length == 0 ? $"[@_{key}]" : $"[@_{key}({id})]";
    }
}
