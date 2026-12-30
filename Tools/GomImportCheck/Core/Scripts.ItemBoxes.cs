using System.Globalization;
using System.Text.RegularExpressions;

namespace GomImportCheck;

public sealed partial class ScriptConverter
{
    // 框号是同一份 NPC 文件里的引用。只改标签、回调、字段和命令规定的位置，
    // 不替换装备位置、金额、材料数量、坐标、变量名、提示文字或注释。
    private const RegexOptions BoxOptions = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private static readonly Regex BoxReference = new(
        @"<ITEMBOX:(?<tag>[0-9]{1,4})(?=:|>)|<\$BOXITEM\[(?<slot>[0-9]{1,4})\]\." +
        @"|@Item(?:Into|Out)Box(?<slot>[0-9]{1,4})(?=[\]>\s/]|$)" +
        @"|^(?:(?:(?:NOT\s+|!)?CHECKBOXITEMCOUNT|SETUPGRADEITEM|UPDATEBOXITEM|SENDUPGRADEITEM|DELBOXITEM|RETURNBOXITEM" +
        @"|BAGITEMINTOBOX\s+(?:""[^""]+""|\S+))\s+""?(?<slot>[0-9]{1,4})" +
        @"|ETGETITEMFIELDVALUE\s+""?(?<et>[0-9]{3,5}))(?=""?(?:\s|$))", BoxOptions);
    private static readonly Regex VariableBox = new(
        @"^((NOT\s+|!)?CHECKBOXITEMCOUNT|SETUPGRADEITEM|UPDATEBOXITEM|SENDUPGRADEITEM|DELBOXITEM|RETURNBOXITEM" +
        @"|BAGITEMINTOBOX\s+(""[^""]+""|\S+)|ETGETITEMFIELDVALUE)\s+""?(?:<\$|%|[NMPUG]\d+\b)" +
        @"|<(?:ITEMBOX:|\$BOXITEM\[)(?![0-9]{1,4}[:>\]])", BoxOptions);
    private static readonly Regex NativeBox = new(@"\bBOX([1-8])\b", BoxOptions);
    private static readonly Regex UsesSelectedBox = new(
        @"^(?:NOT\s+|!)?(?:(?:GETITEMFIELDVALUE|SETNEWITEMVALUE|CHECKNEWITEMVALUE|GETITEMADDVALUE|CHANGEITEMADDVALUE|CHECKITEMADDVALUE)\s+-1\b|CHECKITEMUPGRADECOUNT\s+0\b)", BoxOptions);

    private readonly Dictionary<ScriptPage, Stop> _boxStops = [];

    private void PrepareItemBoxes(ScriptDoc doc)
    {
        if (doc.Kind != ScriptKind.Npc || doc.Converted ||
            !doc.File.Lines.Any(s => s.Contains("<ITEMBOX:", StringComparison.OrdinalIgnoreCase))) return;

        var tags = new HashSet<int>();
        var used = new HashSet<int>();
        var pages = new Dictionary<ScriptPage, (int Line, string Text)>();
        bool dynamic = false;
        foreach (var page in doc.Pages)
        {
            Inspect(page, page.Line, page.Label);
            foreach (var (line, text) in page.Lines)
                if (!TextFile.Skip(text)) Inspect(page, line, TextFile.StripComment(text));
        }
        int limit = ItemBoxSlotLimits.MaxSlots;
        var spare = new Queue<int>(Enumerable.Range(0, limit).Except(tags).Except(used));
        var sparse = tags.Where(id => id >= limit).Order().ToArray();
        if (sparse.Length == 0) return;
        string problem = dynamic ? "框号需要运行时计算，无法确定所选装备" :
            sparse.Length > spare.Count ? $"实际使用的物品框超过 {limit} 格" :
            used.Any(id => id >= limit && !tags.Contains(id)) ? "引用了没有标签的高编号格子" :
            sparse.Any(id => !used.Contains(id)) ? "高编号物品框缺少对应的回调或格子命令" : "";
        if (problem.Length > 0)
        {
            StopBoxes(problem);
            return;
        }

        var map = sparse.ToDictionary(id => id, _ => spare.Dequeue());
        var labels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var page in doc.Pages)
            if (BoxReference.IsMatch(page.Label) && !labels.Add(Replace(page.Label)))
            {
                StopBoxes("物品框回调页重名，无法区分放入或取回的物品");
                return;
            }

        for (int i = 0; i < doc.Pages.Count; i++)
        {
            var original = doc.Pages[i];
            if (!pages.ContainsKey(original)) continue;
            var page = new ScriptPage(ConvertLine(original.Line, original.Label), original.Line);
            foreach (var (line, text) in original.Lines)
                page.Lines.Add((line, TextFile.Skip(text) ? text : ConvertLine(line, text)));
            doc.Pages[i] = page;
        }

        void Inspect(ScriptPage page, int number, string line)
        {
            if (VariableBox.IsMatch(line))
            {
                dynamic = true;
                pages[page] = (number, line);
            }
            if (UsesSelectedBox.IsMatch(line)) pages.TryAdd(page, (number, line));
            foreach (Match m in NativeBox.Matches(line)) used.Add(m.Groups[1].Value[0] - '1');
            foreach (Match m in BoxReference.Matches(line))
            {
                var (_, id, _) = Position(m);
                if (id < 0) continue;
                (m.Groups["tag"].Success ? tags : used).Add(id);
                pages.TryAdd(page, (number, line));
            }
        }

        void StopBoxes(string why)
        {
            foreach (var (page, spot) in pages)
            {
                _boxStops[page] = new(spot.Line, spot.Text, why, true, 0);
                Report("物品框", "核对格号", Outcome.No, doc.Name, spot.Line, spot.Text, "", why);
            }
        }

        string ConvertLine(int line, string raw)
        {
            string code = TextFile.StripComment(raw);
            string after = Replace(code) + raw[code.Length..];
            if (after != raw)
                Report("物品框", "对应格号", Outcome.Auto, doc.Name, line, raw, after, "保留原有格子，关联同一件装备");
            return after;
        }

        string Replace(string code) => BoxReference.Replace(code, m =>
        {
            var (group, id, offset) = Position(m);
            if (!map.TryGetValue(id, out int slot)) return m.Value;
            int start = group.Index - m.Index;
            return m.Value[..start] + (slot + offset).ToString(CultureInfo.InvariantCulture) + m.Value[(start + group.Length)..];
        });

        static (System.Text.RegularExpressions.Group Group, int Slot, int Offset) Position(Match m)
        {
            int offset = m.Groups["et"].Success ? 100 : 0;
            var group = m.Groups[offset != 0 ? "et" : m.Groups["tag"].Success ? "tag" : "slot"];
            return (group, int.Parse(group.Value, CultureInfo.InvariantCulture) - offset, offset);
        }
    }
}
