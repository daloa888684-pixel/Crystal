using System.Text.RegularExpressions;
using GomImportCheck;

namespace ArrivalCheck;

public enum State { Good, Look, Bad, Note }

public sealed record Line(string What, State State, string Text)
{
    /// <summary>东西在，但是打不开、加了密或者是空的。</summary>
    public bool Useless => State == State.Bad && Text.StartsWith('有') && !Text.Contains("少 ");
}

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
    /// <summary>东西在，但是这个工具看不到里面的。有这些就不能说“齐了”。</summary>
    public List<string> Unseen { get; } = [];
    /// <summary>数量明显对不上：要问卖家的，和报告里怎么写。</summary>
    public List<(bool Must, string What, string Ask)> Mismatches { get; } = [];
    /// <summary>NPC 表里写了、脚本没给的。</summary>
    public List<string> AbsentScripts { get; } = [];
    private readonly HashSet<string> _monsterNames = new(StringComparer.OrdinalIgnoreCase), _itemNames = new(StringComparer.OrdinalIgnoreCase);
    public IReadOnlyList<string> Encrypted => Scan == null ? [] : Scan.Encrypted.Select(f => f.Name).ToList();

    private static readonly string[] Marks = ["Market_Def", "Npc_def", "MonItems", "QuestDiary", "MapQuest_def", "Robot_def", "MapInfo.txt", "MonGen.txt", "Merchant.txt"];
    /// <summary>有文件，可是打不开看不懂的表。</summary>
    public List<string> Unreadable { get; } = [];
    public int TallMaps { get; private set; }
    public List<string> BadMaps { get; } = [];
    public int WantedMaps { get; private set; }
    public int ServerMaps { get; private set; }
    public bool HasProgram { get; }
    /// <summary>另外还有几个像样的服务端，不是备份。</summary>
    public List<string> Others { get; } = [];
    private readonly Inventory _all;
    private readonly Secrets _secrets;
    private readonly Dictionary<string, Entry> _envir = new(StringComparer.OrdinalIgnoreCase);

    public ServerCheck(Inventory all, Action<string> progress, Secrets secrets)
    {
        (_all, _secrets) = (all, secrets);
        Envir = FindEnvir();
        HasProgram = all.Files.Any(f => f.Ext == ".exe" && f.Name.Contains("M2", StringComparison.OrdinalIgnoreCase));
        if (!Found) { Databases_(); Lines.Clear(); return; }
        string prefix = Envir + "/";
        foreach (var file in all.Files) if (Envir == "." || file.Path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) _envir.TryAdd(Envir == "." ? file.Path : file.Path[prefix.Length..], file);
        if (all.Real)
        {
            progress("检查脚本、爆率、刷怪…");
            try { Scan = Scanner.Scan(Envir == "." ? all.Root : Path.Combine(all.Root, Envir.Replace('/', Path.DirectorySeparatorChar)), progress); }
            catch (Exception error) when (error is not OutOfMemoryException) { ScanProblem = error is UserException ? secrets.Hide(error.Message.Replace(all.Root, "")) : error is IOException or UnauthorizedAccessException ? "检查脚本要用系统的临时文件夹，没写进去。看看 C 盘是不是满了" : $"检查到一半出错了（{error.GetType().Name}）"; }
            if (Scan != null)
            {
                foreach (var use in Scan.Pictures.Uses) Wanted.Add(use.Library);
                int big = 0;
                foreach (var text in Scan.Unreadable.Concat(Scan.BrokenLists).DistinctBy(t => t.FullPath))
                    if (!Inventory.Blocked(text)) { if (text.State == FileState.Unreadable) big++; }
                    else if (Own(text.Name.Replace('\\', '/')) is { } file) all.Shut(file);
                    else all.Closed.Add(Path.GetRelativePath(all.Root, text.FullPath).Replace('\\', '/'));
                if (big > 0) Unseen.Add($"有 {big} 个脚本或者表太大（超过 32 MB），没读");
            }
        }
        Databases_();
        progress("核对地图…");
        Maps_();
        Files_();
        if (all.Real) Compare();
        Lines.Add(new("引擎程序", HasProgram ? State.Good : State.Look, HasProgram ? "有" : "没看到 M2Server.exe，想先看看原版长什么样就开不起来"));
        if (Others.Count > 0) Lines.Add(new("别的服务端", State.Look, $"还有 {Others.Count} 个像样的，这次没看：{Show(Others)}。要看哪个，把那个文件夹单独拖进来"));
        if (_spare.Count > 0) Lines.Add(new("备份的 Envir", State.Note, $"还有 {_spare.Count} 个，看名字是备份，或者只有零碎几个文件，没看：{Show(_spare)}"));

        string Show(List<string> folders) => string.Join("、", folders.Take(3).Select(s => _secrets.Hide(s.Replace('/', '\\'))));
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
            .Select(s => (Path: s.Key, Marks: s.Value.Count, Backup: Regex.IsMatch(s.Key, "备份|旧|副本|backup|(?<![a-z])(bak|old)(?![a-z])|- 复制", RegexOptions.IgnoreCase)))
            // 名字像备份的排后面；旁边有 Map 或者引擎程序的，是真在用的那个；再看东西齐不齐、层数浅不浅
            .OrderByDescending(s => !s.Backup && s.Marks >= 3).ThenByDescending(s => Beside(s.Path)).ThenByDescending(s => s.Marks).ThenBy(s => s.Path.Count(c => c == '/')).ToList();
        foreach (var rest in order.Skip(1)) (rest.Backup || rest.Marks < 5 ? _spare : Others).Add(rest.Path);
        return order.Count > 0 ? order[0].Path : "";

        bool Beside(string path)
        {
            string up = path.Contains('/') ? path[..path.LastIndexOf('/')] + "/" : "";
            return _all.Folders.Contains(up + "Map") || _all.Files.Any(f => f.Ext == ".exe" && f.Path.StartsWith(up + "M2", StringComparison.OrdinalIgnoreCase));
        }
    }

    private Entry? Own(string name) => _envir.GetValueOrDefault(name);
    private int CountIn(string folder, string ext = ".txt") => _envir.Count(f => f.Key.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase) && f.Value.Ext == ext && f.Value.Size != 0);
    private TextFile? Read(string name) => _all.Real && Own(name) is { } file ? _all.Read(file, name) : null;

    private void Add(string key, string what, State state, string text) { if (state is State.Good or State.Look) _have.Add(key); Lines.Add(new(what, state, text)); }

    private bool New996 => _envir.Keys.Any(k => Regex.IsMatch(k, @"^Data/cfg_.*\.xlsx?$", RegexOptions.IgnoreCase));

    private void Files_()
    {
        bool tables = New996;
        int npc = CountIn("Market_Def"), manager = CountIn("Npc_def"), diary = CountIn("QuestDiary"), drops = CountIn("MonItems");
        LuaScripts = _envir.Values.Count(f => f.Ext == ".lua");
        if (npc + manager > 0) Add("脚本", "NPC 脚本", State.Good, $"{npc + manager:N0} 个");
        else Add("脚本", "NPC 脚本", LuaScripts > 0 ? State.Look : State.Bad, LuaScripts > 0 ? "没有 txt 脚本，只有 Lua 的" : "没有，或者全是空文件");
        Whole("QFunction", "Market_Def/QFunction-0.txt", "触发脚本 QFunction", "杀怪、双击物品、点按钮这些都在里面");
        Whole("QManage", "MapQuest_def/QManage.txt", "登录脚本 QManage", "上线、定时器在里面");
        Add("QuestDiary", "公用脚本 QuestDiary", diary > 0 ? State.Good : State.Look, diary > 0 ? $"{diary:N0} 个" : "没有，脚本里要是调用了就会断");
        if (LuaScripts > 0) Add("Lua", "Lua 脚本", State.Look, $"有 {LuaScripts:N0} 个。雄哥引擎不跑 Lua，这些要重写，没算进下面的几成里");

        Table("MapInfo", "MapInfo.txt", "地图表 MapInfo", l => l.TrimStart().StartsWith('['), "张地图", null);
        Table("MonGen", "MonGen.txt", "刷怪表 MonGen", l => !TextFile.Skip(l), "行", tables ? "cfg_mongen" : null, CountIn("MonGen"));
        Table("Merchant", "Merchant.txt", "NPC 表 Merchant", l => !TextFile.Skip(l), "个 NPC", tables ? "cfg_npclist" : null);
        int monsters = Scan?.Database.Monsters.Count ?? 0;
        Add("爆率", "爆率 MonItems", drops == 0 ? State.Bad : monsters > 20 && drops * 5 < monsters ? State.Look : State.Good,
            drops == 0 ? "没有，或者全是空文件，怪不掉东西" : $"{drops:N0} 个怪有爆率" + (monsters > 0 ? $"，数据库里一共 {monsters:N0} 个怪" : ""));
        if (Own("MiniMap.txt") != null) Add("小地图", "小地图表 MiniMap", State.Good, "有");
        else Add("小地图", "小地图表 MiniMap", State.Look, "没有，地图右上角会没图");
        Shops();

        void Whole(string key, string file, string what, string why)
        {
            if (Own(file) is not { Size: not 0 }) { Add(key, what, tables || LuaScripts > 0 ? State.Look : State.Bad, $"没有。{why}"); return; }
            if (_all.Real && Scan == null) { Add(key, what, State.Look, "有，里面没查成"); return; }
            bool locked = Encrypted.Any(e => e.Equals(file, StringComparison.OrdinalIgnoreCase));
            Lines.Add(new(what, locked ? State.Bad : State.Good, locked ? $"有，但是加密了，看不了也改不了。{why}" : "有"));
            _have.Add(key);
        }

        void Table(string key, string file, string what, Func<string, bool> row, string unit, string? sheet, int more = 0)
        {
            if (Own(file) is not { } own)
            {
                if (sheet != null && _envir.Keys.Any(k => k.Contains(sheet, StringComparison.OrdinalIgnoreCase))) { Add(key, what, State.Look, $"写在 {sheet}.xls 里，这个工具不读 Excel 里的内容"); if (_all.Real) Unseen.Add($"{what} 写在 {sheet}.xls 里，没看里面写得对不对"); }
                else Add(key, what, State.Bad, "没有");
                return;
            }
            if (Read(file) is not { } text) { Add(key, what, State.Good, "清单里有"); return; }
            if (text.State != FileState.Normal) { Lines.Add(new(what, State.Bad, "有，但是读不了：" + (Inventory.Blocked(text) ? "打不开" : text.Reason))); _have.Add(key); Unreadable.Add(file); return; }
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
                var text = _all.Read(file, name, true);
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
        // “物品说明”“怪物爆率表”这种不是数据表
        var match = Regex.Match(name, @"^(?:tbl_?|t_|db_)?(?:(?<i>cfg_item|cfg_equip|stditems?|(?:物品|装备)(?:数据)?(?:库|表)?)|(?<m>cfg_monster|monsters?|怪物(?:数据)?(?:库|表)?)|(?<s>cfg_magic|magics?|(?:技能|魔法)(?:数据)?(?:库|表)?))(?:[\s_\-.(（]?(?:\d.*|bak|备份|副本|新|旧|old|new))?$", RegexOptions.IgnoreCase);
        return match.Groups["i"].Success ? "物品" : match.Groups["m"].Success ? "怪物" : match.Groups["s"].Success ? "技能" : "";
    }

    private void Databases_()
    {
        foreach (var file in _all.Files.Where(f => f.Ext is ".db" or ".mdb" or ".accdb" or ".sqlite" or ".db3" or ".xls" or ".xlsx" or ".csv"))
        {
            // 配置器里的 UI.db、Mir.db 是界面，不是数据库
            string about = TableName(file.Stem);
            bool container = Regex.IsMatch(file.Name, @"^(GEEM2|ApexM2|ETM2|HeroDB|MirDB|Mir2|Mud2|GameDB|GameData)\.(db|sqlite|db3|mdb|accdb)$", RegexOptions.IgnoreCase);
            if (file.Size == 0) { if (container || about.Length > 0) Databases.Add((about.Length > 0 ? about : "整套", file.Path, Format(file), 0, "是空文件")); continue; }
            if (file.Ext == ".csv" && about.Length == 0 || file.Ext is ".xls" or ".xlsx" && about.Length == 0) continue;
            if (!_all.Real)
            {
                if (container) { Databases.Add(("整套", file.Path, Format(file), -1, "")); Items = Monsters = Magics = true; }
                else if (about.Length > 0) { Databases.Add((about, file.Path, Format(file), -1, "")); Mark(about); }
                continue;
            }
            if (!container && about.Length == 0 && file.Ext is not (".mdb" or ".accdb") && !(file.Ext is ".db" or ".sqlite" or ".db3" && Sqlite(file))) continue;
            try { ReadDatabase(file, about); }
            catch (Exception error) when (error is UserException or IOException or UnauthorizedAccessException or ArgumentException or IndexOutOfRangeException or FormatException or OverflowException)
            {
                bool shut = error is IOException and not EndOfStreamException or UnauthorizedAccessException || error.Message.StartsWith("打不开");
                if (shut) _all.Shut(file);
                if (about.Length > 0 || container) Databases.Add((about.Length > 0 ? about : "整套", file.Path, Format(file), -1, shut ? "打不开" : error is UserException ? error.Message : "读不了，文件可能坏了或者加了密"));
            }
        }
        if (_all.Real)
            foreach (string table in new[] { "物品", "怪物", "技能" })
                if (Databases.Where(d => d.Table == table && d.Trouble.Length == 0).ToList() is { Count: > 0 } some && some.All(d => d.Format == "Excel")) Unseen.Add($"{table}表是 Excel 的，没看里面：{_secrets.Hide(some[0].File.Replace('/', '\\'))}");
        string lacking = string.Join("、", new[] { (Items, "物品"), (Monsters, "怪物"), (Magics, "技能") }.Where(t => !t.Item1).Select(t => t.Item2));
        var good = Databases.Where(d => d.Trouble.Length == 0).ToList();
        if (Databases.Count == 0) Lines.Add(new("数据库", State.Bad, "没找到。物品、怪物、技能三张表都要有"));
        else if (lacking.Length == 0) Add("数据库", "数据库", State.Good, string.Join("、", good.Select(d => d.Format).Distinct()) + Rows(good));
        else Lines.Add(new("数据库", State.Bad, $"缺 {lacking}" + (Databases.FirstOrDefault(d => d.Trouble.Length > 0) is { File: not null } bad ? $"。{_secrets.Hide(bad.File)}：{bad.Trouble}" : "")));
    }

    private static string Rows(List<(string Table, string File, string Format, int Rows, string Trouble)> good)
    {
        var rows = new[] { "物品", "怪物", "技能" }.Select(t => (t, good.Where(d => d.Table == t).Select(d => d.Rows).DefaultIfEmpty(-1).Max())).Where(t => t.Item2 >= 0).Select(t => $"{t.t} {t.Item2}").ToList();
        return rows.Count > 0 ? "，" + string.Join("、", rows) : good.Any(d => d.Format == "Excel") ? "，里面的内容这个工具不读" : "";
    }

    private bool Sqlite(Entry file)
    {
        try { using var stream = File.OpenRead(file.Full!); var head = new byte[16]; stream.ReadAtLeast(head, 16, false); return SqliteFile.Is(head); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { _all.Shut(file); return false; }
    }

    private string Format(Entry file) => file.Ext switch { ".mdb" or ".accdb" => "Access", ".xls" or ".xlsx" => "Excel", ".csv" => "CSV", ".sqlite" or ".db3" => "SQLite", _ => file.Full == null ? "DB" : Sqlite(file) ? "SQLite" : "DBC2000" };

    private void Mark(string table) { if (table == "物品") Items = true; else if (table == "怪物") Monsters = true; else if (table == "技能") Magics = true; }

    private void ReadDatabase(Entry file, string about)
    {
        string format = Format(file);
        if (format == "Excel") { Databases.Add((about, file.Path, format, -1, "")); Mark(about); return; }
        var tables = new List<(string Name, int Rows)>();
        if (format == "SQLite")
        {
            var database = new SqliteFile(file.Full!);
            foreach (var table in database.Tables)
            {
                if (TableName(table.Name).Length == 0) continue;
                var rows = database.Rows(table).ToList();
                tables.Add((table.Name, rows.Count));
                Names(table.Name, table.Columns, rows);
            }
        }
        else if (format == "Access") foreach (var table in new AccessFile(file.Full!).ReadTables(t => TableName(t).Length > 0)) { tables.Add((table.Name, table.Rows.Count)); Names(table.Name, table.Columns, table.Rows); }
        else
        {
            var table = format == "CSV" ? TextTable.Read(file.Full!) : ParadoxFile.Read(file.Full!);
            tables.Add((file.Stem, table.Rows.Count));
            Names(file.Stem, table.Columns, table.Rows);
        }
        if (tables.Count == 0 && about.Length > 0) Databases.Add((about.Length > 0 ? about : "整套", file.Path, format, -1, "能打开，但里面没有物品、怪物、技能表"));
        foreach (var group in tables.GroupBy(t => TableName(t.Name)))
        {
            int rows = group.Max(t => t.Rows);
            Databases.Add((group.Key, file.Path, format, rows, rows == 0 ? "表是空的" : ""));
            if (rows > 0) Mark(group.Key);
        }
    }

    private static readonly string[] NameColumns = ["Name", "FName", "ItemName", "MonName", "MonsterName", "名称", "名字", "物品名称", "怪物名称"];

    /// <summary>抄下物品和怪物的名字，等下跟刷怪、爆率对。</summary>
    private void Names(string table, string[] columns, IEnumerable<string[]> rows)
    {
        if ((TableName(table) switch { "物品" => _itemNames, "怪物" => _monsterNames, _ => null }) is not { } names) return;
        int at = Array.FindIndex(columns, c => NameColumns.Contains(c.Trim(), StringComparer.OrdinalIgnoreCase));
        if (at >= 0) foreach (var row in rows) if (at < row.Length && row[at]?.Trim() is { Length: > 0 } name) names.Add(name);
    }

    // ---------- 数量对不对得上 ----------

    /// <summary>少得明显：十个以上并且超过一成，或者东西本来就不多、少了一大半。</summary>
    public static bool Many(int absent, int total) => absent > 10 && absent * 10 > total || absent >= 3 && absent * 2 > total;

    /// <summary>NPC 和脚本、刷怪和爆率、刷怪和数据库互相对一遍。卖家漏打包，文件夹都在，数量对不上。</summary>
    private void Compare()
    {
        string Few(IEnumerable<string> names, int most) { var list = names.Select(n => _secrets.Hide(n.Replace('/', '\\'))).ToList(); return string.Join("、", list.Take(most)) + (list.Count > most ? $" 等 {list.Count} 个" : ""); }

        // NPC 表点了名的脚本
        if (Scan != null)
        {
            bool Table(string file) => file.Equals("Merchant.txt", StringComparison.OrdinalIgnoreCase) || file.Equals("Npcs.txt", StringComparison.OrdinalIgnoreCase);
            var npcs = Scan.Missing.Where(m => m.Kind == "脚本文件" && Table(m.File)).ToList();
            int total = Scan.Data.Where(d => Table(d.File)).Sum(d => d.Total);
            AbsentScripts.AddRange(npcs.Select(m => m.Name).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase));
            if (npcs.Count > 0) Mismatches.Add((Many(npcs.Count, total), $"NPC 表里一共 {total:N0} 个 NPC，有 {npcs.Count:N0} 个没有脚本，点了没反应：{Few(AbsentScripts, 6)}", $"NPC 表里写了、包里没有的脚本：{Few(AbsentScripts, 30)}"));
            var called = Scan.Missing.Where(m => m.Kind == "脚本文件" && !Table(m.File)).Select(m => m.Name).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();
            if (called.Count > 0) Mismatches.Add((Many(called.Count, Math.Max(20, Scan.ScriptFiles)), $"脚本里要调用、却没有的脚本 {called.Count:N0} 个：{Few(called, 6)}", $"脚本里调用了、包里没有的脚本文件：{Few(called, 30)}"));
            if (Scan.Findings.Count == 0 && Scan.Encrypted.Count == 0 && LuaScripts == 0 && _have.Contains("脚本")) Unseen.Add("脚本文件在，但是一条命令都没读出来，用记事本打开两个看一眼");
        }
        if (LuaScripts > 0 && (CountIn("Market_Def") + CountIn("Npc_def") == 0 || Own("Market_Def/QFunction-0.txt") is not { Size: not 0 })) Unseen.Add("主要的脚本是 Lua 写的，雄哥引擎不跑 Lua，这部分没检查，也搬不过来");

        // 刷怪表点了名的怪
        var spawned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, file) in _envir)
            if (name.Equals("MonGen.txt", StringComparison.OrdinalIgnoreCase) || name.StartsWith("MonGen/", StringComparison.OrdinalIgnoreCase) && file.Ext == ".txt")
                foreach (string line in _all.Read(file, name).Lines)
                    if (!TextFile.Skip(line) && Regex.Matches(line, @"""([^""]*)""|\S+") is { Count: >= 7 } cells && !cells[0].Value.Equals("loadgen", StringComparison.OrdinalIgnoreCase)) spawned.Add(cells[3].Groups[1].Success ? cells[3].Groups[1].Value : cells[3].Value);
        // 有的引擎几种同名的怪在后面加数字，共用一份
        static string Plain(string name) => name.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9') is { Length: > 0 } cut ? cut : name;
        var drops = _envir.Where(f => f.Key.StartsWith("MonItems/", StringComparison.OrdinalIgnoreCase) && f.Value.Ext == ".txt" && f.Value.Size != 0).Select(f => f.Value).ToList();
        var dropped = drops.Select(f => f.Stem).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var bare = spawned.Where(m => !dropped.Contains(m) && !dropped.Contains(Plain(m))).Order(StringComparer.OrdinalIgnoreCase).ToList();
        // 练功的靶子、弓箭手这些本来就不掉东西，少一半以上才算不对劲
        if (drops.Count > 0 && bare.Count >= 10 && bare.Count * 2 > spawned.Count) Mismatches.Add((true, $"刷怪表里有 {spawned.Count:N0} 种怪，{bare.Count:N0} 种没有爆率：{Few(bare, 6)}", $"MonItems 里的爆率不全，刷怪表里有 {bare.Count:N0} 种怪没有，比如 {Few(bare.Take(20), 20)}"));
        if (Monsters && !Unseen.Any(u => u.StartsWith("怪物表")))
        {
            if (_monsterNames.Count == 0) Unseen.Add("怪物表里没认出写名字的那一列，没跟刷怪表对过");
            else if (spawned.Where(m => !_monsterNames.Contains(m)).Order(StringComparer.OrdinalIgnoreCase).ToList() is var strange && strange.Count >= 10 && Many(strange.Count, spawned.Count))
                Mismatches.Add((true, $"刷怪表里有 {strange.Count:N0} 种怪，数据库里没有，数据库可能不是这个版本的：{Few(strange, 6)}", $"数据库和版本对不上，刷怪表里这些怪数据库里没有：{Few(strange, 20)}。麻烦发这个版本自己的数据库"));
        }
        if (Items && !Unseen.Any(u => u.StartsWith("物品表")))
        {
            if (_itemNames.Count == 0) Unseen.Add("物品表里没认出写名字的那一列，没跟爆率对过");
            else
            {
                var wanted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var file in drops)
                    foreach (string line in _all.Read(file, file.Name).Lines)
                        // 名字取到空格为止，后面的“|@页面”是问脚本的，不是名字
                        if (Regex.Match(line, @"^\s*\d+/\d+\s+(?:""(?<n>[^""]+)""|(?<n>[^\s;|]+))") is { Success: true } m && m.Groups["n"].Value.Split('|')[0].Trim() is { Length: > 0 } item && item.ToLowerInvariant() is not ("金币" or "元宝" or "gold")) wanted.Add(item);
                // 金创药(小量) 的括号是名字里的；找不到再当备注去掉试一次，两个都没有才算少
                var strange = wanted.Where(i => !_itemNames.Contains(i) && !_itemNames.Contains(i.Split('(', '（', '{')[0])).Order(StringComparer.OrdinalIgnoreCase).ToList();
                // 老版本爆率里留着几样删掉的东西很平常，两成以上才算不对劲
                if (strange.Count >= 10 && strange.Count * 5 > wanted.Count) Mismatches.Add((true, $"爆率里写了 {wanted.Count:N0} 种物品，{strange.Count:N0} 种数据库里没有，数据库可能不是这个版本的：{Few(strange, 6)}", $"数据库和版本对不上，爆率里这些物品数据库里没有：{Few(strange, 20)}。麻烦发这个版本自己的数据库"));
            }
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
        ServerMaps = _all.Files.Count(f => f.Ext == ".map" && f.Path.StartsWith(server, StringComparison.OrdinalIgnoreCase));
        var wanted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (Read("MapInfo.txt") is { State: FileState.Normal } table)
            foreach (string line in table.Lines)
                // [新编号|原来的图 名字]：副本共用原来那张图
                if (Regex.Match(line, @"^\s*\[\s*(?<id>[^\s\]|]+)(?:\|(?<file>[^\s\]|]+))?") is { Success: true } m) wanted.Add((m.Groups["file"].Success ? m.Groups["file"] : m.Groups["id"]).Value);
        if (!_all.Real) { Add("地图", "地图文件", files.Count > 0 ? State.Good : State.Bad, files.Count > 0 ? $"清单里有 {files.Count:N0} 个" : "清单里一个 .map 都没有"); return; }
        AbsentMaps.AddRange(wanted.Where(w => !files.ContainsKey(w)).Order(StringComparer.OrdinalIgnoreCase));
        WantedMaps = wanted.Count;
        foreach (string id in wanted.Where(files.ContainsKey).Order(StringComparer.OrdinalIgnoreCase))
            switch (Odd(files[id])) { case null: break; case "打不开": _all.Shut(files[id]); OddMaps.Add($"{files[id].Name}（打不开）"); break; case "高清": TallMaps++; break; case var why: BadMaps.Add(files[id].Name); OddMaps.Add($"{files[id].Name}（{why}）"); break; }
        if (TallMaps > 0) OddMaps.Insert(0, $"{TallMaps} 张是高清地图（每格 38 字节），雄哥引擎现在读不了");
        if (files.Count == 0) Lines.Add(new("地图文件", State.Bad, "一个 .map 都没有"));
        else if (AbsentMaps.Count > 0) { Lines.Add(new("地图文件", AbsentMaps.Count * 10 > wanted.Count ? State.Bad : State.Look, $"有 {files.Count:N0} 个。地图表里写的 {wanted.Count:N0} 张图，少 {AbsentMaps.Count:N0} 张：{string.Join("、", AbsentMaps.Take(10))}{(AbsentMaps.Count > 10 ? "…" : "")}")); _have.Add("地图"); }
        else Add("地图", "地图文件", State.Good, $"有 {files.Count:N0} 个" + (wanted.Count > 0 ? $"，地图表里写的 {wanted.Count:N0} 张都在" : ""));
        if (files.Count > 0 && ServerMaps == 0) Lines.Add(new("地图在哪", State.Look, $"服务端自己没有 Map 文件夹，这些是在 {_secrets.Hide(files.Values.First().Folder.Replace('/', '\\'))} 里找到的。搬的时候拿那里的"));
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
