using System.Text.RegularExpressions;
using PageKey = (string File, string Label);

namespace GomImportCheck
{
    // 正反两支互斥。调用点所属的分支要留到物品最终选型之后再核。
    internal readonly record struct TradeSite(int Line, int Block, bool Otherwise)
    {
        internal bool CanMeet(TradeSite other) => Block != other.Block || Otherwise == other.Otherwise;
    }

    internal sealed record TradePage(string Output, string Label, string Original)
    {
        internal List<TradeSite> Charges { get; } = [];
        internal List<(TradeSite At, string Name)> Products { get; } = [];
        internal List<(TradeSite At, PageKey Target)> Calls { get; } = [];
    }

    public sealed partial class ScriptConverter
    {
        // 只记实际转换的命令。共用脚本用原文件、原页名追踪，写回时才用引擎里的文件和标签。
        private void ReadTradePages(Dictionary<ScriptDoc, List<(ScriptPage Page, string Label, List<string> Lines)>> bodies)
        {
            var actions = _result.Findings.Where(f => f.Category == "命令" && f.Outcome != Outcome.No &&
                (f.Name is "GIVE" or "GIVEITEM" or "GIVEEX" or "GIVESTATEITEM" || Deducts(f.Name, f.Before)))
                .ToLookup(f => (f.File, f.Line));
            foreach (var (doc, pages) in bodies)
            {
                if (doc.Kind == ScriptKind.Robot) continue;
                string output = doc.Kind switch
                {
                    ScriptKind.Global => "Envir/NPCs/00Default.txt",
                    ScriptKind.Diary => "Envir/" + OutputPath(doc.Name),
                    _ => NpcPath(doc.Name)
                };
                var links = Links(doc);
                foreach (var (page, label, _) in pages)
                {
                    var key = Key(doc, page);
                    if (_stops.ContainsKey(key) || IsTrigger(doc, page, links) || _result.Trades.ContainsKey(key)) continue;
                    var route = new TradePage(output, label, page.Label);
                    var calls = _callSites.GetValueOrDefault(key)?.ToLookup(site => site.Line);
                    int block = 0;
                    bool otherwise = false;
                    foreach (var (line, text) in page.Lines)
                    {
                        if (text.StartsWith('#'))
                        {
                            string part = Regex.Replace(text, @"^#\s*", "#").ToUpperInvariant();
                            if (part.StartsWith("#IF") || part.StartsWith("#OR")) { block = line; otherwise = false; }
                            else if (part is "#ELSEACT" or "#ELSESAY") otherwise = true;
                            else if (part is "#ACT" or "#SAY") otherwise = false;
                        }
                        var at = new TradeSite(line, block, otherwise);
                        if (calls != null)
                            foreach (var site in calls[line]) route.Calls.Add((at, site.Target));
                        foreach (var action in actions[(doc.Name, line)])
                        {
                            if (Deducts(action.Name, action.Before)) route.Charges.Add(at);
                            else if (TextFile.Columns(TextFile.StripComment(action.Before)) is [_, var item, ..])
                                route.Products.Add((at, item.Trim('"')));
                        }
                    }
                    if (route.Charges.Count + route.Products.Count + route.Calls.Count > 0)
                        _result.Trades.Add(key, route);
                }
            }
        }
    }
}

namespace GomImportCheck.Import
{
    public sealed partial class Importer
    {
        private void CheckTradeProducts()
        {
            // 只看实际采用而且没有分类对照的原表行。材料、脚本物品、明确填为普通物品的行照旧。
            var plain = _useRows.Where(r => r.Item.Type == ItemType.Nothing && r.Mode is not (2 or 31 or 44 or 45 or 46 or 47) &&
                !_rules.Any(rule => rule.Table == "分类" && rule.Modes != "*" && rule.Covers(r.Mode)))
                .ToDictionary(r => r.Item.Index);
            if (plain.Count == 0) return;
            var routes = _scan.Trades;
            var callers = routes.SelectMany(r => r.Value.Calls.Select(c => (From: r.Key, c.At, c.Target)))
                .ToLookup(c => c.Target);
            var fees = new Dictionary<PageKey, List<TradeSite>>();
            var losses = new Dictionary<PageKey, List<(TradeSite At, string Reason)>>();
            foreach (var (key, route) in routes)
            {
                if (route.Charges.Count > 0) fees[key] = [.. route.Charges];
                foreach (var (at, name) in route.Products)
                {
                    if (ItemNamed(name) is not { } item || !plain.TryGetValue(item.Index, out var original)) continue;
                    if (!losses.TryGetValue(key, out var list)) losses[key] = list = [];
                    list.Add((at, $"{key.File} 第 {at.Line} 行发放的“{name}”来自 {original.Row.Where}，StdMode {original.Mode} 没有分类对照，当前只能当普通物品。请先核对成品用途。"));
                }
            }
            if (losses.Count == 0) return;

            // 每页向调用者传一次，循环跳转也能收尾。菜单里要另点的选项互不影响。
            var pending = new Queue<PageKey>(fees.Keys);
            while (pending.TryDequeue(out var target))
                foreach (var call in callers[target])
                {
                    if (fees.TryAdd(call.From, [])) pending.Enqueue(call.From);
                    fees[call.From].Add(call.At);
                }
            pending = new(losses.Keys);
            while (pending.TryDequeue(out var target))
                foreach (var call in callers[target])
                {
                    if (losses.TryAdd(call.From, [])) pending.Enqueue(call.From);
                    losses[call.From].Add((call.At, losses[target][0].Reason));
                }

            var held = new Dictionary<(string Output, string Label), string>();
            foreach (var (key, charges) in fees)
            {
                if (!losses.TryGetValue(key, out var products)) continue;
                var page = routes[key];
                foreach (var (at, reason) in products)
                {
                    var fee = charges.FirstOrDefault(c => c.Line != at.Line && c.CanMeet(at));
                    if (fee.Line == 0) continue;
                    held[(page.Output, page.Label)] = reason;
                    _scan.Stopped.Add(new(key.File, page.Original, fee.Line, Stopping.Whole, reason));
                    Note("交易成品", page.Original, $"{key.File} 第 {fee.Line} 行，收取前已停用。{reason}", true);
                    break;
                }
            }

            foreach (string file in held.Keys.Select(k => k.Output).Distinct())
            {
                var (head, pages) = ServerWriter.Pages(_scan.Output[file]);
                foreach (var (label, lines) in pages)
                {
                    if (!held.TryGetValue((file, label), out var why)) continue;
                    bool diary = lines.FirstOrDefault() == "{";
                    var old = lines.Where(l => l is not ("{" or "}")).ToArray();
                    lines.Clear();
                    if (diary) lines.Add("{");
                    lines.AddRange(["#ACT", $"LOCALMESSAGE \"{ScriptConverter.StoppedMessage}\" System", $"; ---- 整页停用：{why} ----"]);
                    lines.AddRange(old.Select(l => l.StartsWith(';') ? l : "; " + l));
                    if (diary) lines.Add("}");
                    lines.Add("");
                }
                _scan.Output[file] = string.Join("\r\n", head.Concat(pages.SelectMany(p => p.Lines.Prepend(p.Name))));
            }
        }
    }
}
