using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace GomImportCheck;

/// <summary>爆率、刷怪、地图、NPC 列表、守卫、安全区：检查，并转成引擎导入功能认得的格式。</summary>
public sealed class DataConverter
{
    private readonly Engine _engine;
    private readonly ScanResult _result;
    private readonly GameVersion _version;
    private readonly List<string> _spawns = [];
    private readonly StringBuilder _mapText = new();
    private readonly List<(int Line, string Text)> _mapLines = [];

    public HashSet<string> Maps { get; } = new(StringComparer.OrdinalIgnoreCase);

    public DataConverter(Engine engine, ScanResult result) => (_engine, _result, _version) = (engine, result, result.Version);

    // 搬入时再决定是否使用盛大编号。这里保留原文件位置，包括不能写入中间清单的值。
    private void CheckImageNumber(string kind, string file, int line, string name, string raw)
    {
        if (ushort.TryParse(raw, out var number) && number <= Import.Importer.MaxShandaImage) return;
        _result.ShandaNumberIssues.Add(new(kind, $"{file} 第 {line} 行", name, raw,
            $"原编号应为 0 到 {Import.Importer.MaxShandaImage} 的整数，未换成盛大编号"));
    }

    private TextFile? Open(string name)
    {
        if (_version.Find(name) is not { } path) return null;
        var file = TextFile.Read(path, name);
        if (file.State == FileState.Normal)
        {
            _result.Encodings[file.Encoding] = _result.Encodings.GetValueOrDefault(file.Encoding) + 1;
            return file;
        }
        (file.State == FileState.Encrypted ? _result.Encrypted : _result.Unreadable).Add(file);
        return null;
    }

    private void Bad(string title, string file, int line, string text, string reason) => _result.BadLines.Add(new(title, file, line, text, reason));

    private static bool Int(string text, out int value) => int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
    private static bool Fits(params int[] values) => values.All(v => v is >= short.MinValue and <= short.MaxValue);

    // ---------- 地图 ----------

    /// <summary>先读地图，脚本和刷怪要拿它来查地图在不在。</summary>
    /// <summary>引擎找地图分大小写，版本里 D001 和 d001 混着写，统一成登记时的写法，不然连接和出生点会悄悄丢掉。</summary>
    private string Real(string map) => Maps.TryGetValue(map, out string? own) ? own : map;

    public void ReadMaps()
    {
        if (Open("MapInfo.txt") is not { } file) return;
        for (int i = 0; i < file.Lines.Length; i++)
        {
            string line = file.Lines[i].Trim();
            if (TextFile.Skip(line)) continue;
            _mapLines.Add((i + 1, TextFile.StripComment(line)));
            if (Regex.Match(line, @"^\[\s*([^\s\]|]+)") is { Success: true } m) Maps.Add(m.Groups[1].Value);
        }
    }

    private sealed record Flag(string Name, string? Argument);

    public void ConvertMaps()
    {
        const string title = "地图（MapInfo）", name = "MapInfo.txt";
        if (_mapLines.Count == 0)
        {
            if (_version.Find(name) == null) _result.Data.Add(new(title, name, 0, 0, 0, 0, "没找到这个文件"));
            return;
        }
        // 认得哪些参数，从引擎导入地图的那段代码里读
        string source = Engine.Source("MapForm.cs");
        var known = Regex.Matches(source, @"""([A-Z]+)\(?""\.ToUpper").Select(m => m.Groups[1].Value).ToHashSet();
        var numeric = Regex.Matches(source, @"Convert\.To\w+\(mapAttributes\[index\]\.TrimStart\(""([A-Z]+)\(").Select(m => m.Groups[1].Value).ToHashSet();
        var renamed = new Dictionary<string, string> { ["NOCALLHERO"] = "NOHEROES", ["THUNDER"] = "LIGHTNING", ["LAVA"] = "FIRE", ["NIGHT"] = "DARK" };

        var minimaps = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (Open("MiniMap.txt") is { } mini)
            for (int i = 0; i < mini.Lines.Length; i++)
            {
                string line = mini.Lines[i];
                if (TextFile.Skip(line)) continue;
                string[] parts = TextFile.Columns(line);
                CheckImageNumber(Import.LookBook.MiniMap, "MiniMap.txt", i + 1, parts.FirstOrDefault() ?? "", parts.ElementAtOrDefault(1) ?? "");
                if (parts is [var map, var number, ..] && ushort.TryParse(number, out _)) minimaps[map] = number;
            }

        var flags = new Dictionary<string, (Outcome Outcome, int Count, string Example, string Note)>();
        int maps = 0, links = 0, direct = 0, changed = 0, failed = 0;
        _mapText.Append("; 由 GOM版本导入检查 整理，在服务端的地图页点导入\r\n");
        var body = new StringBuilder();
        foreach (var (number, line) in _mapLines)
        {
            if (line.StartsWith('['))
            {
                maps++;
                var head = Regex.Match(line, @"^\[\s*(\S+?)(?:\s+([^\]]*?))?\s*\](.*)$");
                if (!head.Success) { failed++; Bad(title, name, number, line, "方括号没写完整"); continue; }
                string[] mapNames = head.Groups[1].Value.Split('|', 2);
                string id = mapNames[0], caption = head.Groups[2].Value.Trim(), note = "";
                if (mapNames.Any(n => n.Length == 0 || n is "." or ".." || n.IndexOfAny(['/', '\\', ':', '|']) >= 0))
                {
                    failed++;
                    Bad(title, name, number, line, "地图号或引用的地图号无效");
                    continue;
                }
                _result.Sources.Maps.TryAdd(id, new(number, mapNames.ElementAtOrDefault(1)));
                string[] words = TextFile.Columns(caption);
                if (words.Length > 1 && Int(words[^1], out _)) words = words[..^1];
                if (words.Length == 0) { words = [id]; note = "没写地图名，先用编号当名字"; }

                var kept = new List<string>();
                foreach (var flag in Flags(head.Groups[3].Value))
                {
                    string key = flag.Name, target = renamed.GetValueOrDefault(key, key);
                    string? argument = flag.Argument;
                    if (target == "MINIMAP") CheckImageNumber(Import.LookBook.MiniMap, name, number, id, argument ?? "");
                    Outcome outcome = known.Contains(target) ? target == key ? Outcome.Ok : Outcome.Auto : Outcome.No;
                    string why = outcome == Outcome.Auto ? $"换成 {target}" : outcome == Outcome.No ? FlagHint(key) : "";
                    string? rule = key switch
                    {
                        "SAFE" => "整图安全",
                        "NODROPUSEITEMS" => "死亡保装备",
                        "NOALLOWUSEITEMS" or "NOTALLOWUSEITEMS" => "禁物品",
                        "NOALLOWUSEMAGIC" or "NOTALLOWUSEMAGIC" => "禁技能",
                        _ => null
                    };
                    if (rule != null)
                    {
                        (outcome, why) = (Outcome.Auto, "搬入时按地图另写 Configs/MapRestrictions.txt");
                        bool list = rule is "禁物品" or "禁技能";
                        string[] names = list ? (argument ?? "").Split([',', '，', '|'], StringSplitOptions.TrimEntries) : [""];
                        foreach (string value in names)
                            if (list ? value.Length != 0 && !value.Any(char.IsControl) : argument == null)
                            {
                                if (key == "SAFE") _result.Sources.SafeMaps.Add(id);
                                _result.Sources.MapRestrictions.Add((id, number, rule, value));
                            }
                            else
                            {
                                why = list ? $"{key} 需要在括号内写有效名称" : $"{key} 不带参数";
                                Bad("地图限制", name, number, line, why);
                                outcome = Outcome.No;
                            }
                    }
                    if (outcome != Outcome.No && numeric.Contains(target))
                    {
                        if (target == "MINE" && argument == null) (argument, outcome, why) = ("1", Outcome.Auto, "引擎要写矿区编号，先填 1");
                        else if (argument != null && !ushort.TryParse(argument, out _))
                            (outcome, why) = (Outcome.No, target == "MUSIC" ? "引擎的地图音乐填的是编号，不是文件名" : "引擎这里只收一个数字");
                    }
                    var old = flags.GetValueOrDefault(key, (Outcome.Ok, 0, line, ""));
                    // 同一个参数有的写法收、有的不收，按最差的显示
                    flags[key] = (outcome > old.Item1 ? outcome : old.Item1, old.Item2 + 1, old.Item3, outcome >= old.Item1 && why.Length > 0 ? why : old.Item4);
                    if (outcome == Outcome.No || rule != null) continue;
                    if (target == "NORECONNECT" && argument != null) argument = Real(argument);
                    kept.Add(argument == null ? target : $"{target}({argument})");
                }
                if (minimaps.TryGetValue(id, out string? image) && !kept.Any(k => k.StartsWith("MINIMAP("))) kept.Add($"MINIMAP({image})");
                string text = $"[{id} {string.Join('*', words)}]" + (kept.Count > 0 ? " " + string.Join(' ', kept) : "");
                body.Append(text).Append("\r\n");
                if (Regex.Replace(text, @"\s+", " ") == Regex.Replace(line, @"\s+", " ")) direct++; else changed++;
                if (note.Length > 0) Bad(title, name, number, line, note);
                continue;
            }
            var link = Regex.Match(line, @"^(\S+)\s+(-?\d+)\s*[,.:\s]\s*(-?\d+)\s*-+>\s*(\S+)\s+(-?\d+)\s*[,.:\s]\s*(-?\d+)\s*(.*)$");
            if (!link.Success) { failed++; Bad(title, name, number, line, "看不懂这一行"); continue; }
            links++;
            string from = link.Groups[1].Value, to = link.Groups[4].Value;
            bool good = true;
            foreach (string map in new[] { from, to })
                if (!Maps.Contains(map)) { good = false; _result.Missing.Add(new("地图", map, name, number, "地图连接：" + line)); }
            if (!good) { failed++; Bad(title, name, number, line, "连接的地图没有登记，引擎会跳过这一条"); continue; }
            string extra = Regex.IsMatch(link.Groups[7].Value, "NEEDHOLE", RegexOptions.IgnoreCase) ? " NEEDHOLE" : "";
            (from, to) = (Real(from), Real(to));
            _result.Sources.Entrances.Add((to, number, from, link.Groups[2].Value, link.Groups[3].Value));
            string clean = $"{from} {link.Groups[2].Value},{link.Groups[3].Value} -> {to} {link.Groups[5].Value},{link.Groups[6].Value}{extra}";
            body.Append(clean).Append("\r\n");
            if (clean == line) direct++; else changed++;
        }
        _mapText.Append(body);
        SafeZones();
        _result.MapFlags.AddRange(flags.OrderByDescending(f => f.Value.Outcome).ThenByDescending(f => f.Value.Count).Select(f => new MapFlag(f.Key, f.Value.Outcome, f.Value.Count, f.Value.Example, f.Value.Note)));
        _result.Data.Add(new(title, name, maps + links, direct, changed, failed, $"{maps} 张地图，{links} 条连接"));
        _result.Output["导入用/MapInfo.txt"] = _mapText.ToString();
    }

    private static IEnumerable<Flag> Flags(string text)
    {
        foreach (Match m in Regex.Matches(text, @"([A-Za-z_][A-Za-z_0-9]*)\s*(?:\(([^()]*)\))?"))
            yield return new(m.Groups[1].Value.ToUpperInvariant(), m.Groups[2].Success ? m.Groups[2].Value.Trim() : null);
    }

    private static string FlagHint(string flag) => flag switch
    {
        "SECRET" or "TIMEMAP" or "NEEDLEVELTIME" or "NEEDLEVEL" => "导入文件带不过来，在服务端的“地图参数”里给这张图设",
        "EXPRATE" => "导入文件带不过来，可以在 [@EnterMap] 里用 KILLMONEXPRATE 设",
        "FIGHT2" or "FIGHT3" or "FIGHT4" => "引擎只有一种战斗地图，没有自动改成 FIGHT，要的话自己加上",
        _ => "引擎没有这个地图参数，导入文件里去掉了",
    };

    private void SafeZones()
    {
        const string title = "安全区（StartPoint）", name = "StartPoint.txt";
        if (Open(name) is not { } file) return;
        int total = 0, good = 0, failed = 0;
        for (int i = 0; i < file.Lines.Length; i++)
        {
            string line = TextFile.StripComment(file.Lines[i]);
            if (TextFile.Skip(line)) continue;
            total++;
            string[] c = TextFile.Columns(line.Replace(',', ' '));
            if (c.Length < 3 || !Int(c[1], out int x) || !Int(c[2], out int y)) { failed++; Bad(title, name, i + 1, line, "看不懂这一行"); continue; }
            if (x < 0 || y < 0 || !Fits(x, y))
            {
                failed++;
                Bad(title, name, i + 1, line, "安全区坐标应在 0 到 32767 之间，请按地图大小核对");
                continue;
            }
            int size = 10;
            if (c.Length > 4 && (!Int(c[4], out size) || size > ushort.MaxValue))
            {
                failed++;
                Bad(title, name, i + 1, line, "方形安全区半径应为 1 到 65535 的整数");
                continue;
            }
            if (size <= 0) { failed++; Bad(title, name, i + 1, line, "多边形安全区，引擎只有方形的，要在地图编辑里自己画一个差不多大的"); continue; }
            if (Maps.Count > 0 && !Maps.Contains(c[0])) { failed++; _result.Missing.Add(new("地图", c[0], name, i + 1, line)); Bad(title, name, i + 1, line, "地图没有登记"); continue; }
            _result.Sources.Starts.Add(new(Real(c[0]), x, y, size, $"StartPoint.txt 第 {i + 1} 行"));
            _mapText.Append($"STARTZONE({Real(c[0])},{size},{x},{y})\r\n");
            good++;
        }
        _result.Data.Add(new(title, name, total, 0, good, failed, "并进了导入用的 MapInfo.txt"));
    }

    // ---------- 刷怪和守卫 ----------

    public void ConvertSpawns()
    {
        const string title = "刷怪（MonGen）";
        var queue = new Queue<string>(["MonGen.txt"]);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int total = 0, good = 0, failed = 0, extras = 0, files = 0;
        while (queue.TryDequeue(out string? name))
        {
            if (!seen.Add(name)) continue;
            if (Open(name) is not { } file) { if (name != "MonGen.txt" && _version.Find(name) == null) _result.Missing.Add(new("刷怪文件", name, "MonGen.txt", 0, "MonGen.txt 里引用了，但没有这个文件")); continue; }
            files++;
            for (int i = 0; i < file.Lines.Length; i++)
            {
                string line = TextFile.StripComment(file.Lines[i]);
                if (TextFile.Skip(line)) continue;
                string[] c = Quoted(line);
                if (c[0].Equals("loadgen", StringComparison.OrdinalIgnoreCase) && c.Length > 1)
                {
                    string inside = GameVersion.Normalize(c[1], "MonGen"), beside = GameVersion.Normalize(c[1]);
                    queue.Enqueue(_version.Find(inside) != null ? inside : beside);
                    continue;
                }
                total++;
                if (c.Length < 7 || !Int(c[1], out int x) || !Int(c[2], out int y) || !Int(c[4], out int range) || !Int(c[5], out int count) || !Int(c[6], out int delay))
                { failed++; Bad(title, name, i + 1, line, "列数不够或者数字写错，应该是 地图 X Y 怪物 范围 数量 间隔"); continue; }
                if (!Fits(x, y, range, count, delay)) { failed++; Bad(title, name, i + 1, line, "数字太大，引擎最多 32767"); continue; }
                if (x < 0 || y < 0 || range < 0 || count < 0 || delay < 0) { failed++; Bad(title, name, i + 1, line, "坐标、范围、数量、间隔不能是负数"); continue; }
                bool map = Maps.Count == 0 || Maps.Contains(c[0]), monster = _result.Database.Monsters.Count == 0 || _result.Database.Monsters.Contains(c[3]);
                if (!map) _result.Missing.Add(new("地图", c[0], name, i + 1, line));
                if (!monster) _result.Missing.Add(new("怪物", c[3], name, i + 1, line));
                if (!map) { failed++; Bad(title, name, i + 1, line, "地图没有登记"); continue; }
                if (c.Skip(7).Any(v => v is not "0")) extras++;
                _spawns.Add($"{Real(c[0])},{x},{y},{c[3]},{range},{count},{Math.Max(1, delay)},0");
                _result.Sources.Spawns.Add(new(name, i + 1, Real(c[0]), x, y, c[3], false));
                good++;
            }
        }
        if (files > 0) _result.Data.Add(new(title, "MonGen.txt", total, 0, good, failed, (files > 1 ? $"共 {files} 个文件。" : "") + "引擎用逗号隔开，已经转好" + (extras > 0 ? $"。{extras} 行带了集中刷怪、名字颜色这些附加列，引擎没有，去掉了" : "")));
        else if (_version.Find("MonGen.txt") == null) _result.Data.Add(new(title, "MonGen.txt", 0, 0, 0, 0, "没找到这个文件"));
        Guards();
        if (_spawns.Count > 0) _result.Output["导入用/MonGen.txt"] = string.Join("\r\n", _spawns) + "\r\n";
    }

    /// <summary>怪物名里有空格时会用引号框住。</summary>
    private static string[] Quoted(string line) => Regex.Matches(line, @"""([^""]*)""|\S+").Select(m => m.Groups[1].Success ? m.Groups[1].Value : m.Value).ToArray();

    private void Guards()
    {
        const string title = "守卫（GuardList）", name = "GuardList.txt";
        if (Open(name) is not { } file) return;
        int total = 0, good = 0, failed = 0;
        for (int i = 0; i < file.Lines.Length; i++)
        {
            string line = TextFile.StripComment(file.Lines[i]);
            if (TextFile.Skip(line)) continue;
            total++;
            var m = Regex.Match(line, @"^(\S+)\s+(\S+)\s+(\d+)\s*[,\s]\s*(\d+)\s*[:：\s]\s*(\d+)");
            if (!m.Success) { failed++; Bad(title, name, i + 1, line, "看不懂这一行"); continue; }
            string guard = m.Groups[1].Value, map = m.Groups[2].Value;
            if (Maps.Count > 0 && !Maps.Contains(map)) { failed++; _result.Missing.Add(new("地图", map, name, i + 1, line)); Bad(title, name, i + 1, line, "地图没有登记"); continue; }
            if (_result.Database.Monsters.Count > 0 && !_result.Database.Monsters.Contains(guard)) _result.Missing.Add(new("怪物", guard, name, i + 1, line));
            if (!Int(m.Groups[3].Value, out int x) || !Int(m.Groups[4].Value, out int y) || !Fits(x, y) || !Int(m.Groups[5].Value, out int direction))
            { failed++; Bad(title, name, i + 1, line, "守卫坐标应在 0 到 32767 之间，方向须为整数"); continue; }
            _spawns.Add($"{Real(map)},{x},{y},{guard},0,1,1,{direction % 8}");
            _result.Sources.Spawns.Add(new(name, i + 1, Real(map), x, y, guard, true));
            good++;
        }
        _result.Data.Add(new(title, name, total, 0, good, failed, "并进了导入用的 MonGen.txt"));
    }

    // ---------- NPC 列表 ----------

    /// <summary>脚本文件名 → 脚本开头写的价格倍率（%100）。</summary>
    public void ConvertNpcs(Func<string, int> rate)
    {
        var rows = new List<string>();
        int index = 0;
        foreach (var (name, folder, title) in new[] { ("Merchant.txt", "Market_Def", "商人 NPC（Merchant）"), ("Npcs.txt", "Npc_def", "普通 NPC（Npcs）") })
        {
            if (Open(name) is not { } file) { if (name == "Merchant.txt" && _version.Find(name) == null) _result.Data.Add(new(title, name, 0, 0, 0, 0, "没找到这个文件")); continue; }
            int total = 0, good = 0, failed = 0;
            for (int i = 0; i < file.Lines.Length; i++)
            {
                string line = TextFile.StripComment(file.Lines[i]);
                if (TextFile.Skip(line)) continue;
                total++;
                string[] c = Quoted(line);
                // Merchant：脚本 地图 X Y 名字 标志 外观；Npcs：名字 类型 地图 X Y 标志 外观
                bool merchant = name == "Merchant.txt";
                if (!merchant && c.Length >= 7) c = [c[0], c[2], c[3], c[4], c[0], c[5], c[6]];
                if (c.Length < 7 || !Int(c[2], out int x) || !Int(c[3], out int y) || !ushort.TryParse(c[6], out ushort look)) { failed++; Bad(title, name, i + 1, line, "列数不够或者数字写错"); continue; }
                string stem = c[0].Replace('\\', '/');
                string specific = $"{folder}/{stem}-{c[1]}.txt";
                string common = $"{folder}/{stem}.txt";
                string script = _version.Find(specific) == null && _version.Find(common) != null ? common : specific;
                if (Maps.Count > 0 && !Maps.Contains(c[1])) { failed++; _result.Missing.Add(new("地图", c[1], name, i + 1, line)); Bad(title, name, i + 1, line, "地图没有登记，引擎导入时会丢掉这个 NPC"); continue; }
                if (_version.Find(script) == null) _result.Missing.Add(new("脚本文件", script, name, i + 1, "NPC 没有脚本，点了没反应：" + line));
                _result.Sources.Npcs.Add(new(name, i + 1, c[4], Real(c[1]), _version.RealName(script) ?? script,
                    specific, common, x, y));
                string output = ScriptConverter.NpcPath(_version.RealName(script) ?? script)["Envir/NPCs/".Length..^4].Replace('/', '\\').Replace(',', '，');
                CheckImageNumber(Import.LookBook.Npc, name, i + 1, c[4], c[6]);
                rows.Add($"新{++index},{output},{Real(c[1])},{x},{y},{c[4].Replace(',', '，')},{look},{rate(script)},False,0,False,False,0,0,False,0,0,0,0");
                good++;
            }
            _result.Data.Add(new(title, name, total, 0, good, failed, "外观编号照抄，两边的 NPC 素材编号不一样，进游戏要对一遍"));
        }
        if (rows.Count > 0)
            _result.Output["导入用/NPC.csv"] = "Index,FileName,Map,X,Y,Name,Image,Rate,ShowOnBigMap,BigMapIcon,CanTeleportTo,ConquestVisible,MinLev,MaxLev,TimeVisible,HourStart,MinuteStart,HourEnd,MinuteEnd\r\n" + string.Join("\r\n", rows) + "\r\n";
    }

    // ---------- 爆率 ----------

    public void ConvertDrops()
    {
        const string title = "爆率（MonItems）";
        const string probe = "检查用的物品";
        _engine.AddNames([probe], []);
        int files = 0, total = 0, direct = 0, changed = 0, failed = 0;
        int groups = 0;
        foreach (var (name, _) in _version.TextsIn("MonItems"))
        {
            if (Open(name) is not { } file) continue;
            files++;
            string monster = Path.GetFileNameWithoutExtension(name);
            _result.Sources.References.Add(("怪物", monster, name, 0));
            if (_result.Database.Monsters.Count > 0 && !_result.Database.Monsters.Contains(monster))
                _result.Missing.Add(new("怪物", monster, name, 0, "有爆率文件，数据库里没有这个怪"));
            var output = new StringBuilder();
            groups = 0;
            Convert(name, file.Lines.Select((l, i) => (i + 1, l)), output, 0);
            _result.Output["Envir/Drops/" + name["MonItems/".Length..]] = output.ToString();
        }
        _result.Data.Add(files == 0 ? new(title, "MonItems", 0, 0, 0, 0, "没找到爆率文件")
            : new(title, "MonItems", total, direct, changed, failed, $"{files} 个怪物的爆率。文件夹在引擎里叫 Drops"));

        void Convert(string file, IEnumerable<(int Number, string Text)> lines, StringBuilder output, int depth)
        {
            bool random = false, waiting = false;
            foreach (var (number, raw) in lines)
            {
                string line = TextFile.StripComment(raw);
                // 老爆率表用横线分隔批次，有时带单引号、编号或编号范围。
                if (TextFile.Skip(line) || Regex.IsMatch(line, @"^'?-{3,}(?:[0-9]+(?:-[0-9]+)?)?$"))
                {
                    if (raw.Trim().Length > 0)
                        output.Append(';').Append(raw.Trim().TrimStart(';', '/')).Append("\r\n");
                    continue;
                }
                if (line is "(" or "{" or "[") { output.Append("{\r\n"); waiting = false; groups++; continue; }
                if (line is ")" or "}" or "]")
                {
                    if (groups == 0)
                    {
                        string reason = $"{file} 第 {number} 行，爆率分组多余的结束符 {line}，已在副本中注释。";
                        _result.Warnings.Add(reason);
                        _result.Changes.Add(new("", file, number, raw.Trim(), "; " + line, reason, false));
                        output.Append("; ").Append(line).Append("\r\n");
                        changed++;
                        total++;
                        continue;
                    }
                    output.Append("}\r\n");
                    random = false;
                    groups--;
                    continue;
                }
                total++;
                if (line.StartsWith('#'))
                {
                    var child = Regex.Match(line, @"^#CHILD\s+(\d+)\s*/\s*(\d+)\s*(RANDOM)?", RegexOptions.IgnoreCase);
                    if (child.Success && Chance(child.Groups[1].Value, child.Groups[2].Value) is { } chance)
                    {
                        random = child.Groups[3].Success;
                        output.Append($"{chance} GROUP{(random ? "*" : "")}\r\n");
                        waiting = true;
                        changed++;
                        _result.Changes.Add(new("", file, number, line, $"{chance} GROUP{(random ? "*" : "")}", random ? "组里随机出一件" : "组里逐件再判断", false));
                        continue;
                    }
                    var call = Regex.Match(line, @"^#CALL\s+\[([^\]]+)\]\s*(@\S+)", RegexOptions.IgnoreCase);
                    if (call.Success && depth < 5)
                    {
                        string target = GameVersion.Normalize(call.Groups[1].Value, "QuestDiary");
                        if (_version.Find(target) == null) target = GameVersion.Normalize(call.Groups[1].Value, "MonItems");
                        if (Open(target) is { } other && Block(other, call.Groups[2].Value) is { Count: > 0 } block)
                        {
                            changed++;
                            _result.Changes.Add(new("", file, number, line, $"（{block.Count} 行内容直接放进来）", "引擎的爆率文件不能引用页面", false));
                            Convert(target, block, output, depth + 1);
                            continue;
                        }
                        failed++;
                        _result.Missing.Add(new("爆率文件", target, file, number, line));
                        Fail("引用的爆率文件或页面不存在");
                        continue;
                    }
                    failed++;
                    Fail("引擎的爆率没有这种写法");
                    continue;
                }
                string[] c = TextFile.Columns(line);
                var odds = Regex.Match(c[0], @"^(\d+)/(\d+)$");
                if (!odds.Success || c.Length < 2 || Chance(odds.Groups[1].Value, odds.Groups[2].Value) is not { } rate) { failed++; Fail("看不懂，应该是 1/几率 物品"); continue; }
                string item = c[1];
                // 物品|@页面：中了几率再问脚本掉不掉，引擎认（claude/gom-cmd5-small）
                string page = "";
                if (Regex.Match(item, @"^([^|@]+)\|(@[^|@\s\[\]]+)$") is { Success: true } asks) (item, page) = (asks.Groups[1].Value, "|" + asks.Groups[2].Value);
                if (item.Contains('|') || item.Contains('@') || page.Length > 0 && item is "金币" or "Gold") { failed++; Fail("引擎的爆率没有这种写法"); continue; }
                if (random) rate = "1/1";
                string text;
                if (item is "金币" || item.Equals("Gold", StringComparison.OrdinalIgnoreCase))
                {
                    if (c.Length < 3 || !Int(c[2], out int gold) || gold <= 0) { failed++; Fail("金币后面要写数量"); continue; }
                    text = $"{rate} Gold {gold}";
                }
                else
                {
                    _result.Sources.References.Add(("物品", item, file, number));
                    if (_result.Database.ItemNames.Count > 0 && !_result.Database.ItemNames.Contains(item))
                    {
                        failed++;
                        _result.Missing.Add(new("物品", item, file, number, "爆率：" + line));
                        Fail("数据库里没有这个物品，引擎会跳过");
                        continue;
                    }
                    // 一次爆多件：引擎一行只出一件，写几行
                    int count = c.Length > 2 && Int(c[2], out int n) && n is > 1 and <= 20 ? n : 1;
                    text = string.Join("\r\n", Enumerable.Repeat($"{rate} {item}{page}", count));
                }
                if (!_engine.ReadsDrop(text.Split("\r\n")[0].Replace(" " + item + page, " " + probe + page))) { failed++; Fail("引擎不收这一行"); continue; }
                output.Append(text).Append("\r\n");
                if (text == line) direct++;
                else { changed++; _result.Changes.Add(new("", file, number, raw.Trim(), text.Replace("\r\n", " ⏎ "), c[0] != rate ? Exact(odds) ? "几率换成 1/几" : $"引擎只能写 1/几，{c[0]} 取了最近的 {rate}{(rate == "1/1" ? "，变成每次都出" : "")}" : "格式换成引擎的", c[0] != rate && !Exact(odds))); }

                void Fail(string reason) { Bad(title, file, number, line, reason); output.Append("; [不支持] ").Append(line).Append("\r\n"); }
            }
            if (depth == 0 && (groups != 0 || waiting)) _result.Warnings.Add($"{file}：爆率分组的括号不成对，进游戏前看一下");
        }

        static bool Exact(Match odds) => long.Parse(odds.Groups[2].Value, CultureInfo.InvariantCulture) % long.Parse(odds.Groups[1].Value, CultureInfo.InvariantCulture) == 0;

        static string? Chance(string top, string bottom)
        {
            if (!int.TryParse(top, out int a) || !int.TryParse(bottom, out int b) || a <= 0 || b <= 0) return null;
            return "1/" + Math.Max(1, (int)Math.Round((double)b / a));
        }

        static List<(int, string)> Block(TextFile file, string label)
        {
            var found = new List<(int, string)>();
            bool inside = false;
            for (int i = 0; i < file.Lines.Length; i++)
            {
                string line = file.Lines[i].Trim();
                if (line.StartsWith("[@")) { if (inside) break; inside = line.StartsWith($"[{label}]", StringComparison.OrdinalIgnoreCase); continue; }
                if (inside && line is not ("{" or "}" or "")) found.Add((i + 1, line));
            }
            return found;
        }
    }
}
