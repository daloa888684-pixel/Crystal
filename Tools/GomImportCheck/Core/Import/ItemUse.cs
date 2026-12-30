using System.Text.RegularExpressions;
using Server.MirEnvir;

namespace GomImportCheck.Import;

public sealed record ItemUse(int Index, string Name, string Original, string At, string Mode, string Shape,
    string AniCount, string Purpose, string State, string Why, string Sources);

public sealed partial class Importer
{
    private readonly List<(ItemInfo Item, Row Row, int Mode)> _useRows = [];
    private readonly Dictionary<int, string> _useReasons = [];
    private readonly Dictionary<int, List<string>> _usePages = [];
    private readonly HashSet<int> _reservedUses = [], _ambiguousUses = [];
    private readonly Dictionary<int, int> _newUseNumbers = [];
    private readonly List<(int Item, string Pack)> _packSources = [];
    private int _nextUse = short.MaxValue;

    private static bool ScriptName(string name) => name.Length > 0 && !name.Any(char.IsWhiteSpace) &&
        name.IndexOfAny(['"', ';', '/', '<', '>', '%', '$', '|']) < 0;

    // 这个编号只用于查拆包表。生成脚本用的 short 编号单独分配，不截断，也不与原有页合并。
    private bool IsBundle(Row row, int mode) => mode == 31 && (row.Text("AniCount") is "" or "0") &&
        int.TryParse(row.Text("Shape"), out int shape) && _unbind.ContainsKey(shape);

    private static bool Zero(Row row, string field) =>
        row.Text(field).Length == 0 || int.TryParse(row.Text(field), out int value) && value == 0;

    // 只有类型、用途、触发号、来源都明确时才采用原生用途。脚本物品先按来表的触发号处理。
    private static bool NativeSupply(Row row) => Zero(row, "AniCount") && Zero(row, "Source") &&
        int.TryParse(row.Text("Shape"), out int shape) && shape is 2 or 9;

    private void SetSupply(ItemInfo item, Row row)
    {
        if (row.Number("Shape") == 9)
        {
            item.Shape = ItemInfo.EquipmentRepairShape;
            return;
        }
        if (!Zero(row, "OverLap") || !int.TryParse(row.Text("DuraMax"), out int dura) ||
            dura < 1000 || dura / 1000 > ushort.MaxValue || dura % 1000 != 0)
        {
            item.Type = ItemType.Nothing;
            item.Shape = 0;
            Note("双击道具", item.Name, $"{row.Where}，随机传送次数不明确，OverLap 应为 0，DuraMax 应为 1000 到 65535000 的整千数，未启用", true);
            return;
        }
        item.Shape = ItemInfo.RandomStoneShape;
        item.Durability = (ushort)(dura / 1000);
        item.StackSize = 1;
        item.Bind |= BindMode.DontRepair | BindMode.NoSRepair;
    }

    // 底板的普通材料可以补一条确定的金币用途。旧编号、价格、叠数及其它属性原样保留。
    private bool AttachGoldPage(Row row, int mode, ItemInfo existing, ItemInfo incoming)
    {
        if (existing.Type is not (ItemType.Nothing or ItemType.CraftingMaterial) ||
            incoming.Type != ItemType.Script || IsBundle(row, mode) || incoming.Shape <= 0 ||
            _options.UseGom.Contains("物品") || _choices.GetValueOrDefault(("物品", incoming.Name.ToUpperInvariant()), "").Length != 0 ||
            _ambiguousUses.Contains(incoming.Shape) || !_usePages.TryGetValue(incoming.Shape, out var page) ||
            _newUseNumbers.GetValueOrDefault(incoming.Shape, incoming.Shape) == 0 ||
            row.Number("AniCount") != incoming.Shape || !Usable(page)) return false;

        var body = page.Where(line => !TextFile.Skip(line)).Select(line => TextFile.StripComment(line).Trim()).ToArray();
        if (!Regex.IsMatch(string.Join('\n', body), @"\A(?:#IF\n)?#ACT\nGIVEGOLD[ \t]+([0-9]+)(?:\nLOCALMESSAGE[^\n]+)*(?:\nBREAK(?:\n#IF\n#ACT)?)?\z",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) return false;
        string[] grant = TextFile.Columns(Actions(page).First());
        if (grant.Length != 2 || !uint.TryParse(grant[1], out var gold) || gold == 0) return false;
        _result.SameNames.Add(new("物品", incoming.Name, $"{existing.Index} 号，{existing.Type}", "保留底板属性，只补固定金币双击页", true, ""));
        existing.Type = ItemType.Script;
        existing.Shape = incoming.Shape;
        existing.Effect = incoming.Effect;
        TrackItemUse(existing, row, mode);
        _result.Items.Add(existing);
        Count("物品")[1]++;
        return true;
    }

    private int FreeUse()
    {
        while (_nextUse >= UnbindBase && !_reservedUses.Add(_nextUse)) _nextUse--;
        return _nextUse < UnbindBase ? 0 : _nextUse--;
    }

    private void ReadItemPages()
    {
        const string script = "Envir/NPCs/00Default.txt";
        static int Number(string label)
        {
            var m = Regex.Match(label, @"^\[@_UseItem\(([0-9]+)\)\]$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            return m.Success && int.TryParse(m.Groups[1].Value, out int id) ? id : -1;
        }
        void ReserveBase(string text)
        {
            foreach (var (key, _) in ServerWriter.Pages(text).Pages)
                if (Number(key) is >= 0 and var id) _reservedUses.Add(id);
        }

        string path = Path.Combine(_options.Server, "Envir", "NPCs", "00Default.txt");
        if (File.Exists(path) && TextFile.Read(path, "00Default.txt") is { State: FileState.Normal } file)
        {
            string main = string.Join("\r\n", file.Lines);
            ReserveBase(main);
            foreach (var (_, text) in ServerWriter.Insertions(_options.Server, main)) ReserveBase(text);
        }
        foreach (var item in Envir.Main.ItemInfoList.Where(i => i.Type == ItemType.Script)) _reservedUses.Add(item.Shape);
        var occupied = _reservedUses.ToHashSet();
        foreach (var item in _scan.Database.Items.Where(i => i.StdMode is 2 or 31)) _reservedUses.Add(item.AniCount);

        // 先登记全部来表编号，再分空号。否则会抢到后面一页、另一件道具或拆包的编号。
        var (head, pages) = ServerWriter.Pages(_scan.Output.GetValueOrDefault(script, ""));
        var collisions = new List<(int Index, int Id)>();
        for (int i = 0; i < pages.Count; i++)
        {
            var (key, lines) = pages[i];
            int id = Number(key);
            if (id < 0) continue;
            _reservedUses.Add(id);
            if (!key.Equals($"[@_UseItem({id})]", StringComparison.OrdinalIgnoreCase) || !_usePages.TryAdd(id, lines))
                _ambiguousUses.Add(id);
            if (occupied.Contains(id)) collisions.Add((i, id));
        }

        if (collisions.Count == 0) return;
        foreach (var (index, id) in collisions)
        {
            var (key, lines) = pages[index];
            if (id is > 0 and <= short.MaxValue && !_ambiguousUses.Contains(id) && Usable(lines))
            {
                int next = _newUseNumbers[id] = FreeUse();
                if (next != 0)
                {
                    _usePages.Add(next, lines);
                    pages[index] = ($"[@_UseItem({next})]", lines);
                    continue;
                }
            }
            // 没能搬入的页也不能接到底板同名页后面。保留注释，便于核对。
            pages[index] = ("; " + key, lines.Select(line => "; " + line).ToList());
        }
        _scan.Output[script] = string.Join("\r\n", head.Concat(pages.SelectMany(p => p.Lines.Prepend(p.Name))));
    }

    private void DisableUse(ItemInfo item, string why)
    {
        item.Type = ItemType.Nothing;
        item.Shape = item.Effect = 0;
        _useReasons[item.Index] = why;
        Note("双击道具", item.Name, $"{why}。已保留为普通物品，核实前不能双击。");
    }

    // 最终采用了这一行才登记。底板同名保留、跳过、冲突的行不能重复计数。
    private void TrackItemUse(ItemInfo item, Row row, int mode)
    {
        if (item.Type is not (ItemType.Nothing or ItemType.Script or ItemType.Quest) &&
            !(item.Type == ItemType.Scroll && item.Shape is 0 or 1 or 2 or 11 or ItemInfo.RandomStoneShape or ItemInfo.EquipmentRepairShape) &&
            !(item.Type == ItemType.Potion && item.Shape == 3)) return;
        _useRows.Add((item, row, mode));
        if (item.Type != ItemType.Script) return;
        if (IsBundle(row, mode))
        {
            int shape = (int)row.Number("Shape");
            int use = shape <= short.MaxValue - UnbindBase ? UnbindBase + shape : 0;
            if (use == 0 || !_reservedUses.Add(use)) use = FreeUse();
            if (use == 0)
            {
                DisableUse(item, $"{row.Where}，找不到空闲的拆包页编号");
                return;
            }
            (item.Shape, item.Effect) = ((short)use, 1);
            _packs.Add(use, (item, shape));
            return;
        }

        int id = item.Shape;
        string? issue = id <= 0 || row.Number("AniCount") != id ? "双击编号无效或超出范围"
            : _ambiguousUses.Contains(id) ? $"双击页 {id} 与其他页冲突"
            : !_usePages.TryGetValue(id, out var page) ? $"没有找到双击页 {id}"
            : !Usable(page) ? $"双击页 {id} 为空或已被停用" : null;
        if (issue != null) DisableUse(item, $"{row.Where}，{issue}");
        else if (!_newUseNumbers.TryGetValue(id, out int number))
            _useReasons[item.Index] = $"沿用双击页 {id}，具体效果按脚本条件核对";
        else if (number == 0) DisableUse(item, $"{row.Where}，底板已占用双击页 {id}，找不到空闲编号");
        else
        {
            item.Shape = (short)number;
            _useReasons[item.Index] = $"底板已占号，双击页 {id} 改为 {number}，具体效果按脚本条件核对";
        }
    }

    private static IEnumerable<string> Actions(List<string> lines, bool includeText = false)
    {
        bool active = false;
        foreach (string line in lines)
        {
            if (TextFile.Skip(line)) continue;
            string text = TextFile.StripComment(line);
            if (text.StartsWith('#'))
            {
                string role = text.ToUpperInvariant();
                active = role is "#ACT" or "#ELSEACT" || includeText && role is "#SAY" or "#ELSESAY";
                continue;
            }
            if (active && !text.Equals("BREAK", StringComparison.OrdinalIgnoreCase)) yield return text;
        }
    }

    private static bool Usable(List<string> lines)
    {
        bool hasBody = false;
        foreach (string text in Actions(lines, true))
        {
            if (text.Contains(ScriptConverter.StoppedMessage) || text.Contains(ScriptConverter.PartMessage)) return false;
            hasBody = true;
        }
        return hasBody;
    }

    // 用明确的类型、配表和实际转换出的动作归类，不按物品名字推断。
    private string Purpose(ItemInfo item, int mode)
    {
        if (item.Type == ItemType.Quest) return "任务";
        if (item.Type == ItemType.Potion) return "限时属性";
        if (item.Type == ItemType.Scroll) return item.Shape == ItemInfo.EquipmentRepairShape ? "全身特修" : "传送回城";
        if (item.Type == ItemType.Nothing) return mode == 4 ? "其他（技能书）" : "待核";
        if (_packs.ContainsKey(item.Shape)) return "开箱拆包";
        var kinds = new HashSet<string>();
        foreach (var line in Actions(_usePages[item.Shape]))
        {
            string? purpose = TextFile.Columns(line).FirstOrDefault()?.ToUpperInvariant() switch
            {
                "GIVEITEM" or "GIVE" => "开箱拆包",
                "CHANGEITEMADDVALUE" => "装备属性",
                "GIVEGOLD" or "GIVECREDIT" or "GIVEEXP" or "GAINEXP" => "经验或钱",
                "GOHOME" or "MAP" or "MAPMOVE" => "传送回城",
                "ADDBUFF" => "限时属性",
                "STARTQUEST" or "FINISHQUEST" => "任务",
                _ => null
            };
            if (purpose != null) kinds.Add(purpose);
        }
        return kinds.Count == 1 ? kinds.Single() : "待核";
    }

    private void ListItemUses()
    {
        if (_useRows.Count == 0) return;
        var sources = _useRows.ToDictionary(u => u.Item.Index, _ => new SortedSet<string>(StringComparer.Ordinal));
        void Add(string name, string text)
        {
            if (ItemNamed(name) is { } item && sources.TryGetValue(item.Index, out var found)) found.Add(text);
        }

        foreach (var row in Envir.Main.GameShopList)
            if (sources.TryGetValue(row.ItemIndex, out var found)) found.Add("商城");
        foreach (string name in _result.Recipes) Add(name, "打造配方");
        foreach (var (item, pack) in _packSources)
            if (sources.TryGetValue(item, out var found)) found.Add("拆包 " + pack);

        var npcs = _scan.Sources.Npcs.Where(n => _scan.Sources.BuyScripts.Contains(n.Script))
            .ToLookup(n => n.Script, StringComparer.OrdinalIgnoreCase);
        foreach (var f in _scan.Findings.Where(f => f.Category == "NPC 商店" && f.Outcome == Outcome.Auto))
            foreach (var npc in npcs[f.File]) Add(f.After, $"商店 {npc.Name}（地图 {npc.Map}）");

        var skipped = _result.SameNames.Where(s => s.Kind == "怪物" && !s.UseGom).Select(s => s.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var (file, text) in _scan.Output)
        {
            if (file.StartsWith("Envir/Drops/", StringComparison.OrdinalIgnoreCase))
            {
                string monster = Path.GetFileNameWithoutExtension(file);
                if (skipped.Contains(monster)) continue;
                foreach (var line in text.Split('\n'))
                {
                    var c = TextFile.Columns(line.Trim());
                    if (c.Length >= 2 && c[0].Contains('/') && !TextFile.Skip(line)) Add(c[1].Split('|')[0], "掉落 " + monster);
                }
            }
            else if (file.StartsWith("Envir/NPCs/", StringComparison.OrdinalIgnoreCase))
                foreach (var (page, lines) in ServerWriter.Pages(text).Pages)
                {
                    if (!Usable(lines)) continue;
                    foreach (var line in Actions(lines))
                    {
                        var c = TextFile.Columns(line.Trim());
                        if (c.Length > 1 && c[0].ToUpperInvariant() is "GIVE" or "GIVEITEM")
                            Add(c[1].Trim('"'), $"脚本发放 {Path.GetFileName(file)} {page}");
                    }
                }
        }

        foreach (var (item, row, mode) in _useRows)
        {
            string state = item.Type switch
            {
                ItemType.Nothing => "普通物品",
                ItemType.Script => "脚本",
                ItemType.Quest => "任务物品",
                _ => "原生用途"
            };
            string reason = _useReasons.GetValueOrDefault(item.Index) ?? (item.Type != ItemType.Nothing ? "按原类型使用" : mode switch
            {
                3 => "卷轴用途未确认", 4 => "没有匹配的技能", 31 => "缺少可用的双击页或拆包编号", _ => "没有明确的双击效果"
            });
            var found = sources[item.Index];
            _result.ItemUses.Add(new(item.Index, item.Name, FirstText(row, "Idx", "Index", "编号", "ID"), row.Where,
                row.Text("StdMode"), row.Text("Shape"), row.Text("AniCount"), Purpose(item, mode), state, reason,
                found.Count == 0 ? "未找到静态来源" : string.Join("、", found)));
        }
    }
}
