using System.Text.RegularExpressions;
using GomImportCheck;

namespace ArrivalCheck;

public enum State { Good, Look, Bad, Note }

public sealed record Line(string What, State State, string Text);

/// <summary>服务端这一半：脚本、数据库、地图、爆率、刷怪、商店。</summary>
public sealed class ServerCheck
{
    public string Envir { get; private set; } = "";
    public bool Found => Envir.Length > 0;
    public List<Line> Lines { get; } = [];
    public List<(string Table, string File, string Format, int Rows, string Trouble)> Databases { get; } = [];
    public bool Items { get; private set; }
    public bool Monsters { get; private set; }
    public bool Magics { get; private set; }
    public List<string> AbsentMaps { get; } = [];
    public int MapCount { get; private set; }
    public List<string> OddMaps { get; } = [];
    public int LuaScripts { get; private set; }
    /// <summary>导入检查工具扫出来的结果；没有服务端、或者只有清单时是空的。</summary>
    public ScanResult? Scan { get; private set; }
    public string ScanProblem { get; private set; } = "";
    public HashSet<string> Wanted { get; } = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _have = new(StringComparer.OrdinalIgnoreCase);
    public bool Has(string what) => _have.Contains(what);
    public IReadOnlyList<string> Encrypted => Scan == null ? [] : Scan.Encrypted.Select(f => f.Name).ToList();

    private static readonly string[] Marks = ["Market_Def", "Npc_def", "MonItems", "QuestDiary", "MapQuest_def", "Robot_def", "MapInfo.txt", "MonGen.txt", "Merchant.txt"];
    private readonly Inventory _all;
    private readonly Dictionary<string, Entry> _envir = new(StringComparer.OrdinalIgnoreCase);

    public ServerCheck(Inventory all, Action<string> progress)
    {
        _all = all;
        Envir = FindEnvir();
        if (!Found) return;
        string prefix = Envir + "/";
        foreach (var file in all.Files) if (Envir == "." || file.Path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) _envir.TryAdd(Envir == "." ? file.Path : file.Path[prefix.Length..], file);
        if (all.Real)
        {
            progress("检查脚本、爆率、刷怪…");
            try { Scan = Scanner.Scan(Envir == "." ? all.Root : Path.Combine(all.Root, Envir.Replace('/', Path.DirectorySeparatorChar)), progress); }
            catch (Exception error) when (error is not OutOfMemoryException) { ScanProblem = error is UserException ? error.Message : "脚本检查中途停了：" + error.Message; }
            if (Scan != null) foreach (var use in Scan.Pictures.Uses) Wanted.Add(use.Library);
        }
        Databases_();
        progress("核对地图…");
        Maps_();
        Files_();
        if (_spare.Count > 0) Lines.Add(new("别的 Envir", State.Note, $"还有 {_spare.Count} 个，多半是备份，没看：{string.Join("、", _spare.Take(3).Select(s => s.Replace('/', '\\')))}"));
    }

    private readonly List<string> _spare = [];

    /// <summary>哪个文件夹是 Envir：看里面有几样该有的东西，备份里的旧 Envir 排后面。</summary>
    private string FindEnvir()
    {
        var score = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (string path in _all.Folders.Concat(_all.Files.Select(f => f.Path)))
        {
            int at = path.LastIndexOf('/');
            string name = path[(at + 1)..], folder = at < 0 ? "." : path[..at];
            if (!Marks.Contains(name, StringComparer.OrdinalIgnoreCase)) continue;
            if (!score.TryGetValue(folder, out var set)) score[folder] = set = new(StringComparer.OrdinalIgnoreCase);
            set.Add(name);
        }
        var order = score.Where(s => s.Value.Count >= (s.Key.EndsWith("Envir", StringComparison.OrdinalIgnoreCase) ? 1 : 3))
            .OrderByDescending(s => s.Value.Count).ThenBy(s => s.Key.Count(c => c == '/')).Select(s => s.Key).ToList();
        _spare.AddRange(order.Skip(1));
        return order.FirstOrDefault("");
    }

    private Entry? Own(string name) => _envir.GetValueOrDefault(name);
    private int CountIn(string folder, string ext = ".txt") => _envir.Count(f => f.Key.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase) && f.Value.Ext == ext);
    private TextFile? Read(string name) => _all.Real && Own(name) is { } file ? TextFile.Read(file.Full!, name) : null;

    private void Add(string key, string what, State state, string text) { if (state is State.Good or State.Look) _have.Add(key); Lines.Add(new(what, state, text)); }

    private bool New996 => _envir.Keys.Any(k => Regex.IsMatch(k, @"^Data/cfg_.*\.xlsx?$", RegexOptions.IgnoreCase));

    private void Files_()
    {
        bool tables = New996;
        int npc = CountIn("Market_Def"), manager = CountIn("Npc_def"), diary = CountIn("QuestDiary"), drops = CountIn("MonItems");
        LuaScripts = _envir.Values.Count(f => f.Ext == ".lua");
        if (npc + manager > 0) Add("脚本", "NPC 脚本", State.Good, $"{npc + manager:N0} 个");
        else Add("脚本", "NPC 脚本", LuaScripts > 0 ? State.Look : State.Bad, LuaScripts > 0 ? "没有 txt 脚本，只有 Lua 的" : "Market_Def 是空的，或者没有");
        Whole("QFunction", "Market_Def/QFunction-0.txt", "触发脚本 QFunction", "杀怪、双击物品、点按钮这些都在里面");
        Whole("QManage", "MapQuest_def/QManage.txt", "登录脚本 QManage", "上线、定时器在里面");
        Add("QuestDiary", "公用脚本 QuestDiary", diary > 0 ? State.Good : State.Look, diary > 0 ? $"{diary:N0} 个" : "没有，脚本里要是调用了就会断");
        if (LuaScripts > 0) Add("Lua", "Lua 脚本", State.Look, $"有 {LuaScripts:N0} 个。雄哥引擎不跑 Lua，这些要重写，没算进下面的几成里");

        Table("MapInfo", "MapInfo.txt", "地图表 MapInfo", l => l.TrimStart().StartsWith('['), "张地图", null);
        Table("MonGen", "MonGen.txt", "刷怪表 MonGen", l => !TextFile.Skip(l), "行", tables ? "cfg_mongen" : null, CountIn("MonGen"));
        Table("Merchant", "Merchant.txt", "NPC 表 Merchant", l => !TextFile.Skip(l), "个 NPC", tables ? "cfg_npclist" : null);
        int monsters = Scan?.Database.Monsters.Count ?? 0;
        Add("爆率", "爆率 MonItems", drops == 0 ? State.Bad : monsters > 20 && drops * 5 < monsters ? State.Look : State.Good,
            drops == 0 ? "一个都没有，怪不掉东西" : $"{drops:N0} 个怪有爆率" + (monsters > 0 ? $"，数据库里一共 {monsters:N0} 个怪" : ""));
        if (Own("MiniMap.txt") != null) Add("小地图", "小地图表 MiniMap", State.Good, "有");
        else Add("小地图", "小地图表 MiniMap", State.Look, "没有，地图右上角会没图");
        Shops();

        void Whole(string key, string file, string what, string why)
        {
            if (Own(file) == null) { Add(key, what, tables || LuaScripts > 0 ? State.Look : State.Bad, $"没有。{why}"); return; }
            bool locked = Encrypted.Any(e => e.Equals(file, StringComparison.OrdinalIgnoreCase));
            Lines.Add(new(what, locked ? State.Bad : State.Good, locked ? $"有，但是加密了，看不了也改不了。{why}" : "有"));
            _have.Add(key);
        }

        void Table(string key, string file, string what, Func<string, bool> row, string unit, string? sheet, int more = 0)
        {
            if (Own(file) is not { } own)
            {
                if (sheet != null && _envir.Keys.Any(k => k.Contains(sheet, StringComparison.OrdinalIgnoreCase))) Add(key, what, State.Look, $"写在 {sheet}.xls 里，这个工具不读 Excel 里的内容");
                else Add(key, what, State.Bad, "没有");
                return;
            }
            if (Read(file) is not { } text) { Add(key, what, State.Good, "清单里有"); return; }
            if (text.State != FileState.Normal) { Lines.Add(new(what, State.Bad, "有，但是读不了：" + text.Reason)); _have.Add(key); return; }
            int count = text.Lines.Count(row);
            if (count + more > 0) Add(key, what, State.Good, $"{count:N0} {unit}" + (more > 0 ? $"，另外还有 {more} 个分文件" : ""));
            else Lines.Add(new(what, State.Bad, $"有这个文件，但是空的（{own.Size} 字节）"));
        }
    }

    /// <summary>商店：NPC 卖东西的单子，加上商城（商铺）的表。</summary>
    private void Shops()
    {
        int sellers = 0, goods = 0;
        if (_all.Real)
            foreach (var (name, file) in _envir)
            {
                if (!name.StartsWith("Market_Def/", StringComparison.OrdinalIgnoreCase) || file.Ext != ".txt") continue;
                var text = TextFile.Read(file.Full!, name, true);
                if (text.State != FileState.Normal) continue;
                int at = Array.FindIndex(text.Lines, l => l.Trim().Equals("[goods]", StringComparison.OrdinalIgnoreCase));
                if (at < 0) continue;
                int sold = text.Lines.Skip(at + 1).TakeWhile(l => !l.TrimStart().StartsWith('[')).Count(l => !TextFile.Skip(l));
                if (sold > 0) { sellers++; goods += sold; }
            }
        string? mall = _all.Files.FirstOrDefault(f => Regex.IsMatch(f.Name, @"^(ShopItemList|BuyItemList)\.txt$|^cfg_store\.xlsx?$", RegexOptions.IgnoreCase))?.Name;
        string other = mall != null ? $"商城表 {mall} 也在" : "没有商城表，有的版本本来就不带";
        if (!_all.Real) Add("商店", "商店", mall != null ? State.Good : State.Look, mall != null ? $"有商城表 {mall}" : "清单里看不出 NPC 卖不卖东西");
        else Add("商店", "商店", sellers > 0 || mall != null ? State.Good : State.Look, sellers > 0 ? $"{sellers} 个 NPC 卖东西，一共 {goods:N0} 样。{other}" : mall != null ? other : "没有 NPC 卖东西，也没有商城表，进游戏可能买不到药");
    }

    // ---------- 数据库 ----------

    private static string TableName(string name)
    {
        name = name.ToLowerInvariant();
        return name.Contains("stditem") || name.Contains("cfg_item") || name.Contains("cfg_equip") || name.Contains("物品") ? "物品"
            : name.Contains("monster") || name.Contains("怪物") ? "怪物" : name.Contains("magic") && !name.Contains("info") && !name.Contains("custom") || name.Contains("技能") ? "技能" : "";
    }

    private void Databases_()
    {
        foreach (var file in _all.Files.Where(f => f.Ext is ".db" or ".mdb" or ".accdb" or ".sqlite" or ".db3" or ".xls" or ".xlsx" or ".csv"))
        {
            // 配置器里的 UI.db、Mir.db 是界面，不是数据库
            string about = TableName(file.Stem);
            bool container = file.Ext is ".mdb" or ".accdb" || Regex.IsMatch(file.Name, @"^(GEEM2|ApexM2|HeroDB|MirDB|Mir2|Data|GameData)\.(db|sqlite|db3)$", RegexOptions.IgnoreCase);
            if (file.Ext == ".csv" && about.Length == 0 || file.Ext is ".xls" or ".xlsx" && about.Length == 0) continue;
            if (!_all.Real)
            {
                if (container) { Databases.Add(("整套", file.Path, Format(file), -1, "")); Items = Monsters = Magics = true; }
                else if (about.Length > 0) { Databases.Add((about, file.Path, Format(file), -1, "")); Mark(about); }
                continue;
            }
            if (!container && about.Length == 0 && !(file.Ext is ".db" or ".sqlite" or ".db3" && Sqlite(file))) continue;
            try { ReadDatabase(file, about); }
            catch (Exception error) when (error is UserException or IOException or UnauthorizedAccessException or ArgumentException or IndexOutOfRangeException or FormatException or OverflowException)
            {
                if (about.Length > 0 || container) Databases.Add((about.Length > 0 ? about : "整套", file.Path, Format(file), -1, error is UserException ? error.Message : "读不了，文件可能坏了或者加了密"));
            }
        }
        string lacking = string.Join("、", new[] { (Items, "物品"), (Monsters, "怪物"), (Magics, "技能") }.Where(t => !t.Item1).Select(t => t.Item2));
        var good = Databases.Where(d => d.Trouble.Length == 0).ToList();
        if (Databases.Count == 0) Lines.Add(new("数据库", State.Bad, "没找到。物品、怪物、技能三张表都要有"));
        else if (lacking.Length == 0) Add("数据库", "数据库", State.Good, string.Join("、", good.Select(d => d.Format).Distinct()) + (_all.Real ? "，" + string.Join("、", new[] { "物品", "怪物", "技能" }.Select(t => $"{t} {good.Where(d => d.Table == t && d.Rows >= 0).Select(d => d.Rows).DefaultIfEmpty(-1).Max()}").Where(t => !t.EndsWith("-1"))) : ""));
        else Lines.Add(new("数据库", State.Bad, $"缺 {lacking}" + (Databases.FirstOrDefault(d => d.Trouble.Length > 0) is { File: not null } bad ? $"。{bad.File}：{bad.Trouble}" : "")));
    }

    private static bool Sqlite(Entry file)
    {
        try { using var stream = File.OpenRead(file.Full!); var head = new byte[16]; stream.ReadAtLeast(head, 16, false); return SqliteFile.Is(head); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
    }

    private static string Format(Entry file) => file.Ext switch { ".mdb" or ".accdb" => "Access", ".xls" or ".xlsx" => "Excel", ".csv" => "CSV", ".sqlite" or ".db3" => "SQLite", _ => file.Full == null ? "DB" : Sqlite(file) ? "SQLite" : "DBC2000" };

    private void Mark(string table) { if (table == "物品") Items = true; else if (table == "怪物") Monsters = true; else if (table == "技能") Magics = true; }

    private void ReadDatabase(Entry file, string about)
    {
        string format = Format(file);
        if (format == "Excel") { Databases.Add((about, file.Path, format, -1, "")); Mark(about); return; }
        var tables = new List<(string Name, int Rows)>();
        if (format == "SQLite")
        {
            var database = new SqliteFile(file.Full!);
            foreach (var table in database.Tables) if (TableName(table.Name).Length > 0) tables.Add((table.Name, database.Rows(table).Count()));
        }
        else if (format == "Access") tables.AddRange(new AccessFile(file.Full!).ReadTables(t => TableName(t).Length > 0).Select(t => (t.Name, t.Rows.Count)));
        else tables.Add((file.Stem, (format == "CSV" ? TextTable.Read(file.Full!) : ParadoxFile.Read(file.Full!)).Rows.Count));
        if (tables.Count == 0 && (about.Length > 0 || format == "Access")) Databases.Add((about.Length > 0 ? about : "整套", file.Path, format, -1, "能打开，但里面没有物品、怪物、技能表"));
        foreach (var group in tables.GroupBy(t => TableName(t.Name)))
        {
            int rows = group.Max(t => t.Rows);
            Databases.Add((group.Key, file.Path, format, rows, rows == 0 ? "表是空的" : ""));
            if (rows > 0) Mark(group.Key);
        }
    }

    // ---------- 地图 ----------

    private void Maps_()
    {
        // 服务端和客户端补丁里都会有地图，先用服务端 Map 里的
        string server = Envir.Contains('/') ? Envir[..Envir.LastIndexOf('/')] + "/Map/" : "Map/";
        var files = _all.Files.Where(f => f.Ext == ".map").GroupBy(f => f.Stem, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(f => f.Path.StartsWith(server, StringComparison.OrdinalIgnoreCase)).First(), StringComparer.OrdinalIgnoreCase);
        MapCount = files.Count;
        var wanted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (Read("MapInfo.txt") is { State: FileState.Normal } table)
            foreach (string line in table.Lines)
                // [新编号|原来的图 名字]：副本共用原来那张图
                if (Regex.Match(line, @"^\s*\[\s*(?<id>[^\s\]|]+)(?:\|(?<file>[^\s\]|]+))?") is { Success: true } m) wanted.Add((m.Groups["file"].Success ? m.Groups["file"] : m.Groups["id"]).Value);
        if (!_all.Real) { Add("地图", "地图文件", files.Count > 0 ? State.Good : State.Bad, files.Count > 0 ? $"清单里有 {files.Count:N0} 个" : "清单里一个 .map 都没有"); return; }
        AbsentMaps.AddRange(wanted.Where(w => !files.ContainsKey(w)).Order(StringComparer.OrdinalIgnoreCase));
        int tall = 0;
        foreach (string id in wanted.Where(files.ContainsKey))
            switch (Odd(files[id])) { case null: break; case "高清": tall++; break; case var why: OddMaps.Add($"{files[id].Name}（{why}）"); break; }
        if (tall > 0) OddMaps.Insert(0, $"{tall} 张是高清地图（每格 38 字节），雄哥引擎现在读不了");
        if (files.Count == 0) Lines.Add(new("地图文件", State.Bad, "一个 .map 都没有"));
        else if (AbsentMaps.Count > 0) { Lines.Add(new("地图文件", AbsentMaps.Count * 10 > wanted.Count ? State.Bad : State.Look, $"有 {files.Count:N0} 个。地图表里写的 {wanted.Count:N0} 张图，少 {AbsentMaps.Count:N0} 张：{string.Join("、", AbsentMaps.Take(10))}{(AbsentMaps.Count > 10 ? "…" : "")}")); _have.Add("地图"); }
        else Add("地图", "地图文件", State.Good, $"有 {files.Count:N0} 个" + (wanted.Count > 0 ? $"，地图表里写的 {wanted.Count:N0} 张都在" : ""));
        if (OddMaps.Count > 0) Lines.Add(new("地图格式", State.Look, string.Join("；", OddMaps.Take(6)) + (OddMaps.Count > 6 ? $"；一共 {OddMaps.Count} 条" : "")));
    }

    /// <summary>引擎读不读得了这张地图。先只读开头，拿不准才读整个。</summary>
    private static string? Odd(Entry map)
    {
        try
        {
            using var stream = File.OpenRead(map.Full!);
            var head = new byte[4];
            if (stream.ReadAtLeast(head, 4, false) < 4) return "文件是空的";
            long cells = (long)BitConverter.ToInt16(head, 0) * BitConverter.ToInt16(head, 2), data = stream.Length - 52;
            if (BitConverter.ToInt16(head, 0) > 0 && cells > 0 && data > 0 && data % cells == 0 && data / cells is 12 or 14 or 36) return null;
            // ET 高清：52 字节头 + 每格 38 字节 + 104 字节尾
            if (cells > 0 && (data == cells * 38 || data - 104 == cells * 38)) return "高清";
            MapFileFormat.Detect(File.ReadAllBytes(map.Full!));
            return null;
        }
        catch (InvalidDataException error) { return error.Message.TrimEnd('。'); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return "打不开"; }
    }
}
