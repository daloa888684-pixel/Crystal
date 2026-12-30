using System.Net;
using System.Text;
using Server.MirEnvir;

namespace GomImportCheck.Import;

public sealed partial class ImportChecks
{
    public bool NeedsStartChoice { get; private set; }
    private int OtherStarts { get; set; }
    public bool MultipleStarts { get; private set; }
    public Locations NamesToCheck { get; } = new();
    public Locations NamesFilled { get; } = new();
    public Locations Pharmacies { get; } = new();
    private readonly HashSet<(string Table, int Line)> _shopsOnLand = [];
    private string? _startMap;

    private bool _arrivalSelected;

    // 首登和回城可在不同地图。普通真人的转场还须有同一区内可交互的接待员佐证。
    private List<StartChoice> ArrivalChoices(ScanResult scan)
    {
        var source = scan.Sources;
        if (source.Arrivals.Count == 0) return [];
        var desks = source.Npcs.Where(n => source.Interactive.Contains(n.Script) &&
            (n.Name.Contains("接待") || Path.GetFileNameWithoutExtension(n.Common).Contains("接待"))).ToList();
        var newcomers = new HashSet<StartChoice>();
        var reception = new HashSet<StartChoice>();
        foreach (var zone in Choices)
        {
            bool Contains(string map, int x, int y) => zone.Map.Equals(map, StringComparison.OrdinalIgnoreCase) &&
                Functions.InRange(new(zone.X, zone.Y), new(x, y), zone.Size);
            foreach (var move in source.Arrivals)
            {
                if (!Contains(move.Map, move.X, move.Y)) continue;
                if (move.First) newcomers.Add(zone);
                else if (desks.Any(n => Contains(n.Map, n.X, n.Y))) reception.Add(zone);
            }
        }
        return (newcomers.Count != 0 ? newcomers : reception).ToList();
    }

    // 多处安全区不等于允许新角色在每一处随机出生。按原表顺序显示，不能让地图载入顺序决定开局。
    private void ChooseStart(ScanResult scan, ImportResult? moved, List<StartChoice> valid)
    {
        MultipleStarts = true;
        OtherStarts = scan.Sources.Starts.DistinctBy(Key).Count() - 1;
        var home = Choices.FirstOrDefault(p => p.Exact);
        Choices.Clear();
        var available = valid.Select(Key).ToHashSet();
        foreach (var start in scan.Sources.Starts)
            if (available.Remove(Key(start))) Choices.Add(start);

        var selected = moved?.Options.SelectedStart;
        StartChoice? pick = null;
        if (selected != null) pick = Choices.Find(c => c == selected);
        else if (Choices.Count == 1) pick = Choices[0];
        else if (ArrivalChoices(scan) is { Count: > 0 } arrivals)
        {
            if (arrivals.Count == 1)
            {
                pick = arrivals[0];
                _arrivalSelected = true;
            }
        }
        else if (home != null)
        {
            var matches = Choices.Where(p => p.Map.Equals(home.Map, StringComparison.OrdinalIgnoreCase) &&
                Functions.InRange(new(p.X, p.Y), new(home.X, home.Y), p.Size)).Take(2).ToList();
            if (matches.Count == 1) pick = matches[0];
        }

        Applied = pick;
        CanStart = pick != null;
        NeedsStartChoice = !CanStart;
        _startMap = pick?.Map;
        if (moved != null)
        {
            foreach (var map in Envir.Main.MapInfoList)
                foreach (var zone in map.SafeZones)
                    if (zone.StartPoint)
                        zone.StartPoint = pick != null && map.FileName.Equals(pick.Map, StringComparison.OrdinalIgnoreCase) &&
                            zone.Location.X == pick.X && zone.Location.Y == pick.Y;
        }

        // 检查页导出的地图文本与数据库中的出生标记保持一致。
        const string key = "导入用/MapInfo.txt";
        if (scan.Output.TryGetValue(key, out string? content))
        {
            string[] lines = content.Split("\r\n");
            string? keep = pick == null ? null : $"STARTZONE({pick.Map},{pick.Size},{pick.X},{pick.Y})";
            for (int i = 0; i < lines.Length; i++)
                if (lines[i].StartsWith("STARTZONE(", StringComparison.Ordinal) && lines[i] != keep)
                    lines[i] = "SAFEZONE" + lines[i]["STARTZONE".Length..];
            scan.Output[key] = string.Join("\r\n", lines);
        }
        static (string, int, int) Key(StartChoice p) => (p.Map.ToUpperInvariant(), p.X, p.Y);
    }

    internal void PrepareNames(ScanResult scan, IEnumerable<string> existing)
    {
        const string file = "导入用/NPC.csv";
        if (!scan.Output.TryGetValue(file, out string? text)) return;
        var rows = text.Split("\r\n");
        var source = scan.Sources;
        var used = new HashSet<string>(existing, StringComparer.OrdinalIgnoreCase);
        used.UnionWith(source.Npcs.Select(n => n.Name));
        var candidates = source.Npcs.Where(n => Empty(n.Name)).ToLookup(Candidate, StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < source.Npcs.Count; i++)
        {
            var npc = source.Npcs[i];
            if (!Empty(npc.Name)) continue;
            string name = Candidate(npc);
            string where = $"{npc.Table} 第 {npc.Line} 行，地图 {npc.Map}（{npc.X},{npc.Y}），{npc.Script}";
            if (name.Length is < 2 or > 12 || !name.All(c => c is >= '\u4e00' and <= '\u9fff') ||
                !source.Interactive.Contains(npc.Script) || used.Contains(name) || candidates[name].Count() != 1)
            {
                NamesToCheck.Add($"{where}。原名“{npc.Name}”看不出用途，不能唯一确定，保留原名。");
                continue;
            }
            string[] cells = rows[i + 1].Split(',');
            cells[5] = name;
            rows[i + 1] = string.Join(',', cells);
            source.Npcs[i] = npc with { Name = name };
            NamesFilled.Add($"{where}。把“{npc.Name}”补为脚本名“{name}”，请核对实际用途。");
        }
        scan.Output[file] = string.Join("\r\n", rows);

        static bool Empty(string value) => value.All(c => char.IsWhiteSpace(c) || c is '.' or '。' or '．' or '·' or '…');
        static string Candidate(SourceLocations.Npc npc) => Path.GetFileNameWithoutExtension(npc.Common);
    }

    private void WriteOpening(StringBuilder h)
    {
        if (_arrivalSelected) h.Append("<p>根据登录分流选定新角色接待点，原有回城坐标不变。请核对接待和登记流程。</p>");
        if (MultipleStarts && Applied != null)
            h.Append($"<p>新角色出生点只留上述一处，其他 {OtherStarts} 处仍是安全区。可以在窗口改选后再试搬。</p>");
        if (_startMap == null) return;
        string map = WebUtility.HtmlEncode(_startMap);
        h.Append(Pharmacies.Count > 0
            ? $"<p>出生地图 {map} 已核到购药入口。进游戏再核实购买条件、价格和扣款。</p>"
            : $"<p class=\"red\">出生地图 {map} 未核到购药入口。请查 Merchant.txt 的坐标、[@main] 通往购买的按钮、[goods] 里的药品和单价。商城记录不等于地图药店。</p>");
    }
}
