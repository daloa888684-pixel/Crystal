using System.Text.RegularExpressions;
using Server.MirEnvir;
using Server.MirObjects;

namespace GomImportCheck.Import
{
    // 只记原始位置。报告和实际搬入沿用同一次解析的地图号、脚本路径和行号。
    internal sealed class SourceLocations
    {
        internal sealed record MapRow(int Line, string? Alias);
        internal sealed record Npc(string Table, int Line, string Name, string Map, string Script, string Specific, string Common, int X, int Y);
        internal HashSet<string> Interactive { get; } = new(StringComparer.OrdinalIgnoreCase);
        internal HashSet<string> BuyScripts { get; } = new(StringComparer.OrdinalIgnoreCase);
        internal Dictionary<string, MapRow> Maps { get; } = new(StringComparer.OrdinalIgnoreCase);
        internal HashSet<string> SafeMaps { get; } = new(StringComparer.OrdinalIgnoreCase);
        internal List<(string Map, int Line, string Rule, string Name)> MapRestrictions { get; } = [];
        internal List<(string To, int Line, string From, string X, string Y)> Entrances { get; } = [];
        internal List<StartChoice> Starts { get; } = [];
        internal HashSet<(string Map, int X, int Y, bool First)> Arrivals { get; } = [];
        internal List<Npc> Npcs { get; } = [];
        internal sealed record Spawn(string Table, int Line, string Map, int X, int Y, string Name, bool Guard);
        internal List<Spawn> Spawns { get; } = [];
        internal HashSet<(string Kind, string Name, string File, int Line)> References { get; } = [];
        internal List<string> BoxWarnings { get; } = [];
        internal Locations Scripts { get; } = new();
        internal Locations Buttons { get; } = new();
    }
}

namespace GomImportCheck
{
    public sealed partial class ScriptConverter
    {
        private static readonly Regex ItemBoxTag = new(@"<ITEMBOX:(\d{1,4})(?::[^>]*)?>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private void CheckItemBoxes()
        {
            foreach (var doc in _docs.Values)
                foreach (var page in doc.Pages)
                {
                    int last = ItemBoxSlotLimits.MaxSlots - 1, at = 0;
                    foreach (var (number, raw) in page.Lines)
                    {
                        if (TextFile.Skip(raw) || !raw.Contains("<ITEMBOX:", StringComparison.OrdinalIgnoreCase)) continue;
                        foreach (Match tag in ItemBoxTag.Matches(TextFile.StripComment(raw)))
                            if (int.TryParse(tag.Groups[1].Value, out int slot) && slot > last) (last, at) = (slot, number);
                    }
                    if (at == 0) continue;
                    string issue = $"这个强化要 {last + 1} 格，引擎只有 {ItemBoxSlotLimits.MaxSlots} 格。请核对放入位置和扣料条件。";
                    string message = $"{doc.Name} 第 {at} 行，{page.Label}，{issue}";
                    _result.Sources.BoxWarnings.Add(message);
                    _result.Warnings.Add(message);
                    Report("物品框", "格数超限", Outcome.No, doc.Name, at, page.Label, "", issue);
                }
        }

        // 只从引擎实际读回的登录页取落点。注释、停用页和只给假人的传送不能参与选点。
        private void ReadArrivals(IEnumerable<NPCScript> scripts)
        {
            foreach (var page in scripts.SelectMany(s => s.NPCPages))
            {
                if (!page.Key.Equals("[@_Login]", StringComparison.OrdinalIgnoreCase)) continue;
                foreach (var part in page.SegmentList)
                {
                    if (part.CheckNeed > 0) continue;
                    bool first = _rewriter.CountsLogins && part.CheckList.Any(c => !c.Not &&
                        c.Type == CheckType.ScriptVar && c.Params is ["=", Rewriter.LoginCount, "1"]);
                    var dummy = part.CheckList.Where(c => c.Type == CheckType.ClassicGom && c.Params is ["ISDUMMY"]).ToList();
                    if (dummy.Count > 0 && dummy.Any(c => !c.Not))
                    {
                        if (part.CheckList.Count == 1) Read(part.ElseActList, false);
                        continue;
                    }
                    if (first || dummy.Count > 0) Read(part.ActList, first);
                }
            }

            void Read(List<NPCActions> actions, bool first)
            {
                foreach (var action in actions)
                {
                    if (action.Type is ActionType.Goto or ActionType.Break) break;
                    if (action.Type != ActionType.Move || action.Params is not [var map, var x, var y] ||
                        !int.TryParse(x, out int column) || !int.TryParse(y, out int row) ||
                        column < 0 || row < 0 || (column == 0 && row == 0)) continue;
                    _result.Sources.Arrivals.Add((map, column, row, first));
                }
            }
        }

        // 在引擎载入之后核对，只认这个 NPC 实际能用的页面，包含引进来的页。
        internal void CheckNpcLinks()
        {
            CheckItemBoxes();
            var source = _result.Sources;
            var loaded = Envir.Main.Scripts.Values.ToLookup(s => s.FileName.Replace('\\', '/'), StringComparer.OrdinalIgnoreCase);
            ReadArrivals(loaded["00Default"]);
            foreach (var group in source.Npcs.GroupBy(n => n.Script, StringComparer.OrdinalIgnoreCase))
            {
                string file = group.Key;
                string key = NpcPath(file)["Envir/NPCs/".Length..^4];
                var live = loaded[key].SelectMany(s => s.NPCPages).Where(p => p.SegmentList.Count > 0).ToList();
                var pages = live.Select(p => Target(p.Key)).ToHashSet(StringComparer.OrdinalIgnoreCase);
                if (!_docs.TryGetValue(file, out var npc) || !pages.Contains("@main"))
                {
                    foreach (var n in group)
                    {
                        string why = _version.Find(file) == null ? $"找过 {n.Specific}、{n.Common}" : $"{file} 没有可用的 [@main] 入口";
                        source.Scripts.Add($"{n.Table} 第 {n.Line} 行，{n.Name}（地图 {n.Map}）可以显示，但没有可执行的对话。{why}。");
                    }
                    if (npc == null) continue;
                }
                else
                {
                    source.Interactive.Add(file);
                    if (HasBuyButton(live)) source.BuyScripts.Add(file);
                }

                foreach (var page in npc.Pages) Inspect(npc, page);
                foreach (var call in Closure(npc.Pages.Select(p => Key(npc, p))))
                    if (_docs.TryGetValue(call.File, out var external) && external != npc &&
                        external.Pages.Find(p => Key(external, p) == call) is { } used) Inspect(external, used);

                void Inspect(ScriptDoc doc, ScriptPage page)
                {
                    foreach (var (line, raw) in page.Lines)
                    {
                        if (TextFile.Skip(raw)) continue;
                        foreach (Match m in Regex.Matches(TextFile.StripComment(raw), @"<(?!\$)(?:<\$[^<>]*>|[^<>/])*/(~?@[^<>\s/|:]+)(?=[>\s/:|])"))
                        {
                            string label = Target(m.Groups[1].Value);
                            if (label.Length < 2 || label.StartsWith("@@") || label.Contains('$') ||
                                label.Equals("@exit", StringComparison.OrdinalIgnoreCase) || label.Equals("@close", StringComparison.OrdinalIgnoreCase) ||
                                FunctionPages.Contains($"[{label}]") || pages.Contains(label)) continue;
                            source.Buttons.Add($"{group.First().Name}，{doc.Name} 第 {line} 行，按钮指向的 {label} 页不存在。");
                        }
                    }
                }
            }

            // 只沿引擎实际载入的按钮和跳转走，不把注释或孤立的购买页当成药铺入口。
            bool HasBuyButton(List<NPCPage> live)
            {
                var links = live.ToLookup(p => Target(p.Key), StringComparer.OrdinalIgnoreCase);
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var queue = new Queue<string>();
                queue.Enqueue("@main");
                while (queue.TryDequeue(out var key))
                {
                    if (!seen.Add(key)) continue;
                    foreach (var button in links[key].SelectMany(p => p.Buttons))
                    {
                        string next = Target(button);
                        if (("[" + next.ToUpperInvariant() + "]") is NPCScript.BuyKey or NPCScript.BuySellKey or
                            NPCScript.BuyNewKey or NPCScript.BuySellNewKey) return true;
                        if (links.Contains(next)) queue.Enqueue(next);
                    }
                }
                return false;
            }

            string Target(string key) => PageLink(Bare(key).TrimStart('~').Split('(', 2)[0]);
        }
    }
}