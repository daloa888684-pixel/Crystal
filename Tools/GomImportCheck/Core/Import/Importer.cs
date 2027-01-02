using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;

namespace GomImportCheck.Import;

/// <summary>
/// 把 GOM 版本搬进雄哥引擎数据库的一份副本。
/// 正式服文件夹只读：Server.MirDB 复制到临时目录，用引擎自己的 LoadDB / SaveDB 读写，所以存档格式和引擎永远一致。
/// </summary>
public sealed partial class Importer
{
    private readonly ImportOptions _options;
    private readonly Action<string> _progress;
    private readonly ScanResult _scan;
    private readonly ImportResult _result;
    private ReferenceNames _names = null!;
    private List<FieldRule> _rules = [];
    private readonly Dictionary<(string, string), string> _choices = [];
    private readonly Dictionary<string, string> _races = [];
    private readonly Dictionary<string, int[]> _counts = [];

    public string Tables => Path.Combine(_options.Output, "对照表");

    private Importer(ImportOptions options, ScanResult scan, Action<string> progress)
    {
        (_options, _scan, _progress) = (options, scan, progress);
        _result = new() { Options = options, Scan = scan };
    }

    public static ImportResult Run(ImportOptions options, Action<string>? progress = null)
    {
        progress ??= _ => { };
        options = Checked(options);
        var scan = Scanner.ForImport(options.Version, progress, options.Pictures, options.Server, options.EtItemAttributes);
        return RunChecked(options, scan, progress, false);
    }

    // 一键转没有外部底板。只取本次进程在空目录里生成的引擎默认库，复用刚检查过的版本。
    internal static ImportResult RunFresh(ScanResult scan, string output, Action<string> progress) => Scanner.Alone(() =>
    {
        using var blank = new Engine();
        Reload();
        var options = Checked(new ImportOptions { Version = scan.Version.Root, Server = blank.Sandbox, Output = output, Trial = false });
        return RunChecked(options, scan, progress, true);
    });

    private static ImportResult RunChecked(ImportOptions options, ScanResult scan, Action<string> progress, bool isolated)
    {
        // 少一张就停：物品没读到，爆率、商店、脚本里的东西全是空的，看着像搬完了
        string absent = string.Join("和", new[] { (scan.Database.ItemTables.Count, "物品"), (scan.Database.MonsterTables.Count, "怪物") }.Where(t => t.Count == 0).Select(t => t.Item2));
        if (absent.Length > 0)
            throw new UserException($"没读到{absent}数据库，搬不了。" + (scan.Database.Sources.FirstOrDefault(s => !s.Good) is { Result.Length: > 0 } why ? $"{why.File}：{why.Result}" : GomDatabase.HowToExport));
        return Scanner.Alone(() => new Importer(options, scan, progress).Work(isolated));
    }

    // ---------- 先把路径查清楚，宁可不搬也不能写错地方 ----------

    private static ImportOptions Checked(ImportOptions o)
    {
        string Full(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path.Trim().Trim('"')));
        if (o.Server.Trim().Length == 0) throw new UserException("还没选雄哥引擎服务端的文件夹（里面有 Server.MirDB 的那个）。");
        string version = Full(o.Version), server = Full(o.Server), output = Full(o.Output);
        if (!File.Exists(Path.Combine(server, "Server.MirDB")))
            throw new UserException("这个文件夹里没有 Server.MirDB：" + server + "。选雄哥引擎服务端程序所在的文件夹；新装的服务端先启动一次，会自动生成。");
        if (FolderTools.Inside(output, server) || FolderTools.Inside(server, output)) throw new UserException("结果不能放在正式服文件夹里面，换一个地方。");
        if (FolderTools.Inside(output, version) || FolderTools.Inside(version, output)) throw new UserException("结果不能放在版本文件夹里面，换一个地方。");
        if (Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any() && !Directory.Exists(Path.Combine(output, "对照表")))
            throw new UserException("结果文件夹里已经有别的东西了，换一个空的：" + output);
        return new() { Version = version, Server = server, Output = output, Trial = o.Trial, KeepWorld = o.KeepWorld, UseShandaNumbers = o.UseShandaNumbers, EtItemAttributes = o.EtItemAttributes, UseGom = o.UseGom, Pictures = o.Pictures, SelectedStart = o.SelectedStart };
    }

    private ImportResult Work(bool isolated)
    {
        // Engine 会切到临时目录，引擎读写 .\Server.MirDB 都落在那里，碰不到正式服
        using var engine = new Engine();
        _progress("读引擎现有的数据库…");
        byte[] original = LoadCopy(engine.Sandbox);
        _names = new(Localization(engine.Sandbox));
        FindBroken();
        ReadTables();
        ReadExtras();
        if (_scan.Output.TryGetValue(ScriptConverter.MenuFile, out var menu))
            Edit(ScriptConverter.MenuFile, old => old.TrimEnd('\r', '\n') + menu);
        _lastRespawn = Envir.Main.RespawnIndex;
        var before = Snapshot();
        (_oldMaps, _oldNpcs) = ([.. Envir.Main.MapInfoList], [.. Envir.Main.NPCInfoList]);
        if (!_options.KeepWorld) ClearWorld();

        _progress("搬物品…");
        ImportItems();
        CheckTradeProducts();
        bool canWear = EquipmentSettings();
        _progress("搬怪物…");
        ImportMonsters();
        _progress("对技能…");
        ImportMagics();
        _progress("搬地图、NPC、刷怪…");
        ImportWorld(engine.Sandbox);
        LostLines();
        _progress("搬商铺、打造、沙城、经验这些…");
        ImportExtras();
        CheckReferences();
        ListItemUses();
        _progress("核对出生点、地图、对话和商店…");
        _result.Checks.Inspect(_scan, _result);

        _progress("存盘，再用引擎读回来核对…");
        Envir.Main.SaveDB();
        Reload();
        Compare(before);
        WriteTables();

        if (!_options.Trial && canWear && _result.Checks.CanStart && (!isolated || ImportReport.Conclusion(_result).Good))
        {
            _result.TestServer = FolderTools.Fresh(Path.Combine(_options.Output, "测试服"));
            new ServerWriter(_result, _progress, isolated).Write(Path.Combine(engine.Sandbox, "Server.MirDB"));
            // 再看一眼正式服的数据库，一个字节都不能变
            if (!File.ReadAllBytes(Path.Combine(_options.Server, "Server.MirDB")).AsSpan().SequenceEqual(original))
                _result.Warnings.Add("搬的过程中，正式服的 Server.MirDB 被别的程序改过（多半是服务端开着在存盘）。这个工具没有写它，但搬入用的是改动之前的内容");
        }
        return _result;
    }

    // ---------- 数据库 ----------

    private byte[] LoadCopy(string sandbox)
    {
        byte[] data;
        try
        {
            using var stream = new FileStream(Path.Combine(_options.Server, "Server.MirDB"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            data = new byte[stream.Length];
            stream.ReadExactly(data);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { throw new UserException("正式服的 Server.MirDB 打不开：" + error.Message); }
        File.WriteAllBytes(Path.Combine(sandbox, "Server.MirDB"), data);
        Reload(preserveScrolls: true);
        RaiseCounters();
        // 这份工具编译时的引擎，要能原样写回去，才敢往里加东西
        if (Envir.LoadVersion == Envir.Version && Envir.LoadCustomVersion == Envir.CustomVersion)
        {
            Envir.Main.SaveDB();
            byte[] again = File.ReadAllBytes(Path.Combine(sandbox, "Server.MirDB"));
            if (!again.AsSpan().SequenceEqual(data))
                _result.Warnings.Add($"现有数据库读进来再原样存一遍，和原文件差 {Math.Abs(again.Length - data.Length):N0} 字节，一般是引擎自动补了缺的技能，或者去掉了没有物品的商城条目");
        }
        else _result.Warnings.Add($"现有数据库是 {Envir.LoadVersion} 版格式，存出来是 {Envir.Version} 版。测试服的服务端程序要用最新的");
        RepairScrollChecks.Check(Envir.Main.ItemInfoList, (item, reason) => Note("卷轴用途", item.Name, reason));
        return data;
    }

    /// <summary>
    /// 有的数据库里，记着的“最大编号”比实际用到的小。直接往上加会和原来的撞号，读回来就对不上，
    /// 所以先提到实际最大的那个。
    /// </summary>
    public static void RaiseCounters()
    {
        static int Top<T>(IEnumerable<T> list, Func<T, int> index, int counter) => Math.Max(counter, list.Select(index).DefaultIfEmpty(0).Max());
        var w = Envir.Main;
        w.ItemIndex = Top(w.ItemInfoList, i => i.Index, w.ItemIndex);
        w.MonsterIndex = Top(w.MonsterInfoList, i => i.Index, w.MonsterIndex);
        w.MapIndex = Top(w.MapInfoList, i => i.Index, w.MapIndex);
        w.NPCIndex = Top(w.NPCInfoList, i => i.Index, w.NPCIndex);
        w.RespawnIndex = Top(w.MapInfoList.SelectMany(m => m.Respawns), r => r.RespawnIndex, w.RespawnIndex);
        w.QuestIndex = Top(w.QuestInfoList, i => i.Index, w.QuestIndex);
        w.ConquestIndex = Top(w.ConquestInfoList, i => i.Index, w.ConquestIndex);
        w.GameshopIndex = Top(w.GameShopList, i => i.GIndex, w.GameshopIndex);
    }

    /// <summary>这几个文件少一个，版本就不算搬过来。</summary>
    private void FindBroken()
    {
        foreach (var list in _scan.BrokenLists) _result.Broken.Add($"名单 {list.Name} {list.Reason}，用到它的页面都停用了");
        foreach (var (name, what) in new[] { ("QManage.txt", "上线、每天这些全局功能"), ("QFunction-0.txt", "双击物品、自定义命令这些全局功能"), ("MapInfo.txt", "地图"), ("MonGen.txt", "刷怪"), ("Merchant.txt", "NPC") })
        {
            if (_scan.Encrypted.Concat(_scan.Unreadable).FirstOrDefault(f => Path.GetFileName(f.Name).Equals(name, StringComparison.OrdinalIgnoreCase) && (ScanResult.IsGlobal(f.Name) || !f.Name.Contains('/'))) is { } file)
                _result.Broken.Add($"{file.Name} {file.Reason}，{what}都没有搬");
            else if (name is "MapInfo.txt" or "MonGen.txt" && _scan.Version.Find(name) == null) _result.Broken.Add($"版本里没有 {name}，{what}都没有搬");
        }
    }

    /// <summary>扫描时就丢掉的刷怪、NPC（地图没登记、数字写错），也要算进“搬不了”，不能悄悄少掉。</summary>
    private void LostLines()
    {
        foreach (var bad in _scan.BadLines)
            if (bad.Title.StartsWith("刷怪", StringComparison.Ordinal) || bad.Title.StartsWith("守卫", StringComparison.Ordinal)) Lost("刷怪", bad);
            else if (bad.Title.Contains(" NPC（")) Lost("NPC", bad);

        void Lost(string kind, BadLine bad) { Count(kind)[3]++; Note(kind, bad.Text, $"{bad.File} 第 {bad.Line} 行：{bad.Reason}", true); }
    }

    private static void Reload(bool preserveScrolls = false)
    {
        // LoadDB 不会清技能列表，不清的话旧的会留着
        Envir.Main.MagicInfoList.Clear();
        MessageQueue.Instance.MessageLog.Clear();
        bool loaded;
        try { loaded = preserveScrolls ? Envir.Main.LoadDBForImportComparison() : Envir.Main.LoadDB(); }
        catch (Exception error) when (error is EndOfStreamException or IOException or ArgumentException or OutOfMemoryException) { throw new UserException("Server.MirDB 读不出来，文件可能坏了：" + error.Message); }
        if (!loaded) throw new UserException("Server.MirDB 读不出来：" + string.Join(" ", MessageQueue.Instance.MessageLog).Trim() + " 服务端比这个工具新的话，双击 编译.cmd 重新编译工具。");
    }

    /// <summary>英文内部名对中文显示名的表：先用服务端自己的，没有就用工具里带的。</summary>
    private string Localization(string sandbox)
    {
        string own = Path.Combine(_options.Server, "Localization", "Chinese");
        if (File.Exists(Path.Combine(own, "Items.txt")) && File.Exists(Path.Combine(own, "Monsters.txt"))) return own;
        string folder = Path.Combine(sandbox, "名字对照");
        Directory.CreateDirectory(folder);
        foreach (string name in new[] { "Items.txt", "Monsters.txt" }) File.WriteAllText(Path.Combine(folder, name), Engine.Source(name));
        return folder;
    }

    private static void ClearWorld()
    {
        var world = Envir.Main;
        world.MapInfoList = [];
        world.NPCInfoList = [];
        world.QuestInfoList = [];
        world.ConquestInfoList = [];
        world.DragonInfo.Enabled = false;
    }

    private sealed record State(Dictionary<int, string> Items, Dictionary<int, string> Monsters, Dictionary<string, string> Magics, Dictionary<int, string> Maps, Dictionary<int, string> Npcs, int Respawns, int Shop, int Castles);

    private int _lastRespawn;

    private State Snapshot()
    {
        static string Bytes(Action<BinaryWriter> save)
        {
            using var stream = new MemoryStream();
            using (var writer = new BinaryWriter(stream, Encoding.UTF8, true)) save(writer);
            return System.Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(stream.GetBuffer().AsSpan(0, (int)stream.Length)));
        }
        var w = Envir.Main;
        return new(First(w.ItemInfoList, i => i.Index, i => Bytes(i.Save)), First(w.MonsterInfoList, i => i.Index, i => Bytes(i.Save)), First(w.MagicInfoList, i => i.Spell.ToString(), i => Bytes(i.Save)),
            First(w.MapInfoList, i => i.Index, i => Bytes(writer => OldSpawnsOnly(i, writer))), First(w.NPCInfoList, i => i.Index, i => Bytes(i.Save)), w.MapInfoList.Sum(m => m.Respawns.Count), w.GameShopList.Count, w.ConquestInfoList.Count);

        // 往原有的地图里加了刷怪不算改动它，只比原来就有的那些
        void OldSpawnsOnly(MapInfo map, BinaryWriter writer)
        {
            var all = map.Respawns;
            map.Respawns = all.FindAll(r => r.RespawnIndex <= _lastRespawn);
            try { map.Save(writer); }
            finally { map.Respawns = all; }
        }

        static Dictionary<TKey, string> First<T, TKey>(IEnumerable<T> list, Func<T, TKey> key, Func<T, string> text) where TKey : notnull => list.GroupBy(key).ToDictionary(g => g.Key, g => text(g.First()));
    }

    /// <summary>存完再读回来的内容，和搬之前比：数量要对得上，原来就有、又没说要改的，一个字节都不能变。</summary>
    private void Compare(State before)
    {
        var after = Snapshot();
        void Kind<TKey>(string kind, Dictionary<TKey, string> old, Dictionary<TKey, string> now, int inVersion, string note = "", bool cleared = false) where TKey : notnull
        {
            int[] c = Count(kind);
            int expected = (cleared ? 0 : old.Count) + c[0];
            if (now.Count != expected) throw new UserException($"核对没通过：{kind}应该有 {expected} 个，存盘后读回来是 {now.Count} 个。没有写出任何东西，把这句话发给 Claude。");
            int changed = cleared ? 0 : old.Count(o => now.GetValueOrDefault(o.Key) != o.Value);
            if (changed > c[1]) throw new UserException($"核对没通过：引擎原有的{kind}有 {changed} 个变了，只应该变 {c[1]} 个。没有写出任何东西，把这句话发给 Claude。");
            _result.Tallies.Add(new(kind, inVersion, c[0], c[1], c[2], c[3], old.Count, now.Count, note));
        }
        string replaced = _options.KeepWorld ? "" : "引擎原来的没有带进来，正式服里还在";
        Kind("物品", before.Items, after.Items, _scan.Database.ItemTables.Sum(t => t.Rows.Count));
        Kind("怪物", before.Monsters, after.Monsters, _scan.Database.MonsterTables.Sum(t => t.Rows.Count));
        Kind("技能", before.Magics, after.Magics, _scan.Database.MagicTables.Sum(t => t.Rows.Count), "引擎的技能是写在程序里的，只能改等级和耗蓝，不能加新的");
        Kind("地图", before.Maps, after.Maps, Sum("地图"), replaced, !_options.KeepWorld);
        Kind("NPC", before.Npcs, after.Npcs, Sum("NPC"), replaced, !_options.KeepWorld);
        int[] spawn = Count("刷怪");
        int wanted = (_options.KeepWorld ? before.Respawns : 0) + spawn[0];
        if (after.Respawns != wanted) throw new UserException($"核对没通过：刷怪应该有 {wanted} 处，存盘后读回来是 {after.Respawns} 处。没有写出任何东西，把这句话发给 Claude。");
        _result.Tallies.Add(new("刷怪和守卫", Sum("刷怪"), spawn[0], 0, spawn[2], spawn[3], before.Respawns, after.Respawns, replaced));
        bool ownShop = _shopRows > 0 && !_options.KeepWorld;
        int[] shop = Count("商铺"), castle = Count("沙城");
        int goods = (ownShop ? 0 : before.Shop) + shop[0], castles = (_options.KeepWorld ? before.Castles : 0) + castle[0];
        if (after.Shop != goods) throw new UserException($"核对没通过：商铺应该有 {goods} 件，存盘后读回来是 {after.Shop} 件。没有写出任何东西，把这句话发给 Claude。");
        if (after.Castles != castles) throw new UserException($"核对没通过：城堡应该有 {castles} 个，存盘后读回来是 {after.Castles} 个。没有写出任何东西，把这句话发给 Claude。");
        if (_shopRows > 0) _result.Tallies.Add(new("商铺", _shopRows, shop[0], 0, 0, shop[3], before.Shop, after.Shop, ownShop ? replaced : ""));
        if (castle[0] > 0) _result.Tallies.Add(new("城堡", castle[0], castle[0], 0, 0, 0, before.Castles, after.Castles, replaced));
    }

    private int Sum(string kind) => Count(kind).Sum();
    /// <summary>新加、改用 GOM 数值、跳过、搬不了。</summary>
    private int[] Count(string kind) => _counts.TryGetValue(kind, out int[]? c) ? c : _counts[kind] = new int[4];

    // ---------- 对照表 ----------

    private void ReadTables()
    {
        if (!OwnTables()) { _rules = Import.Tables.DefaultFields(); return; }
        string fields = Path.Combine(Tables, Import.Tables.Fields), names = Path.Combine(Tables, Import.Tables.Names), races = Path.Combine(Tables, Import.Tables.Races);
        _rules = File.Exists(fields) ? Import.Tables.ReadFields(fields, Targets.Known) : Import.Tables.DefaultFields();
        if (File.Exists(names))
            foreach (string[] row in Csv.Read(names))
                if (row.Length > 5 && row[5].Length > 0)
                    _choices[(row[0], row[1].ToUpperInvariant())] = row[5].Contains("跳") ? "跳过" : row[5].Contains("GOM", StringComparison.OrdinalIgnoreCase) ? "用GOM的" : throw new UserException($"{Import.Tables.Names}：{row[1]} 的“我的选择”看不懂，写 跳过 或者 用GOM的");
        if (File.Exists(races))
            foreach (string[] row in Csv.Read(races))
                if (row.Length > 2 && row[2].Length > 0) _races[row[0]] = byte.TryParse(row[2], out _) ? row[2] : throw new UserException($"{Import.Tables.Races}：{row[0]} 填的“{row[2]}”不是引擎的行为编号（0 到 255）");
        _result.Looks.ReadFilled(Path.Combine(Tables, Import.Tables.Looks));
    }

    private const string Owner = "属于哪个版本.txt";

    /// <summary>别的版本填的表不能拿来用：同一个编号在两个版本里不是同一样东西。</summary>
    private bool OwnTables()
    {
        string path = Path.Combine(Tables, Owner), now = GameVersion.Whole(_options.Version);
        if (!File.Exists(path) || File.ReadAllText(path).Trim() is not { Length: > 0 } was || was.Equals(now, StringComparison.OrdinalIgnoreCase)) return true;
        _result.Warnings.Add($"对照表是给另一个版本（{Path.GetFileName(was)}）填的，这次没有用，挪到了“对照表”里带时间的文件夹");
        return false;
    }

    /// <summary>写新的之前，把现在的几张表另存一份，手填的内容不会丢。</summary>
    private void KeepOldTables()
    {
        if (!Directory.Exists(Tables)) return;
        var old = Directory.GetFiles(Tables, "*.csv");
        if (old.Length == 0) return;
        string folder = FolderTools.Fresh(Path.Combine(Tables, $"以前的_{DateTime.Now:yyyyMMdd_HHmmss}"));
        Directory.CreateDirectory(folder);
        try { foreach (string file in old) File.Copy(file, Path.Combine(folder, Path.GetFileName(file))); }
        catch (IOException error) { throw new UserException($"对照表备份不了：{error.Message}。先把 Excel 关掉再来一次"); }
    }

    private void WriteTables()
    {
        Directory.CreateDirectory(Tables);
        KeepOldTables();
        File.WriteAllText(Path.Combine(Tables, Owner), GameVersion.Whole(_options.Version), new UTF8Encoding(true));
        Import.Tables.WriteFields(Path.Combine(Tables, Import.Tables.Fields), _rules);
        _result.Looks.Write(Path.Combine(Tables, Import.Tables.Looks));
        Csv.Write(Path.Combine(Tables, Import.Tables.Races), ["GOM 的 Race", "现在用的引擎行为编号", "我填的引擎行为编号", "依据", "说明", "用在几个上", "例子"],
            _result.Behaviours.OrderBy(b => b.Basis == "拿不准" ? 0 : 1).ThenByDescending(b => b.Users.Count).Select(b => new object[] { b.Race, b.Engine, b.Filled, b.Basis, b.Detail, b.Users.Count, string.Join("、", b.Users.Take(4)) })
                .Concat(_races.Where(r => !_result.Behaviours.Any(b => b.Race == r.Key)).Select(r => new object[] { r.Key, r.Value, r.Value, "你填的", "这次没用到，先留着", 0, "" })));
        if (_result.Parameters.Count > 0) Csv.Write(Path.Combine(Tables, Import.Tables.Parameters), ["GOM 的参数", "意思", "版本里写的", "搬过去的值", "我填的（数字，或者 不搬）", "放在引擎哪里", "说明"], _result.Parameters);
        Csv.Write(Path.Combine(Tables, Import.Tables.Names), ["种类", "名字", "引擎里的", "GOM 的不同在哪", "现在怎么处理", "我的选择（跳过 / 用GOM的）"],
            _result.SameNames.Select(s => new object[] { s.Kind, s.Name, s.Engine, s.Difference, s.UseGom ? "用GOM的" : "跳过", s.Chosen })
                .Concat(_choices.Where(c => !_result.SameNames.Any(s => s.Kind == c.Key.Item1 && s.Name.Equals(c.Key.Item2, StringComparison.OrdinalIgnoreCase))).Select(c => new object[] { c.Key.Item1, c.Key.Item2, "", "这次没用到，先留着", c.Value, c.Value })));
    }

    /// <summary>同名怎么办：用户在清单里选的优先，其次看界面上勾的，都没有就跳过。</summary>
    private bool TakeGom(string kind, string name, string engine, string difference)
    {
        string chosen = _choices.GetValueOrDefault((kind, name.ToUpperInvariant()), "");
        bool gom = chosen.Length > 0 ? chosen == "用GOM的" : _options.UseGom.Contains(kind);
        _result.SameNames.Add(new(kind, name, engine, difference, gom, chosen));
        return gom;
    }

    private void Note(string kind, string name, string text, bool skipped = false) => _result.Remarks.Add(new(kind, name, text, skipped));
    private void Lose(string table, string field, string name, object value, string reason) => _result.Lost.Add(new(table, field, name, System.Convert.ToString(value, CultureInfo.InvariantCulture) ?? "", reason));

    /// <summary>一行数据，按列名取值。</summary>
    private sealed class Row(Table table, string[] cells, int index = 0)
    {
        public Table Table => table;
        public string[] Cells => cells;
        public string Where => table.SourceLines is { } lines ? $"{table.Source} 第 {lines[index]} 行" : $"{table.Source} 第 {index + 1} 条";
        public string Text(string column) => table.Column(column) is >= 0 and var i && i < cells.Length ? cells[i].Trim() : "";
        public double Number(string column) => double.TryParse(Text(column), NumberStyles.Any, CultureInfo.InvariantCulture, out double value) && double.IsFinite(value) ? value : 0;
        public bool Has(string column) => table.Column(column) >= 0;
    }

    /// <summary>按对照表把一行换成 引擎字段 → 数值；没有对应的、又不是空也不是 0 的，记进“没搬的字段”。</summary>
    private Dictionary<string, double> Convert(string kind, Row row, string name, int mode, out HashSet<string> handled, ItemType? type = null)
    {
        var values = new Dictionary<string, double>();
        Dictionary<string, List<(string Field, string Text)>>? equipment = null;
        handled = [];
        for (int column = 0; column < row.Table.Columns.Length; column++)
        {
            string field = row.Table.Columns[column].Trim();
            string text = column < row.Cells.Length ? row.Cells[column].Trim() : "";
            string At(string why) => kind == "物品" && field.ToUpperInvariant() is "HP" or "MP" or "体力" or "生命" or "生命值" or "魔法" or "魔法值" or "COLOR" or "NAMECOLOR" or "NAMECOLOUR" or "物品颜色" or "名字颜色" or "名称颜色" or "物品名称颜色"
                ? $"{row.Where}，{why}" : why;
            bool any = _rules.Any(r => r.Table == kind && r.From.Equals(field, StringComparison.OrdinalIgnoreCase));
            var rules = _rules.Where(r => r.Table == kind && r.From.Equals(field, StringComparison.OrdinalIgnoreCase) && r.Covers(mode)).ToList();
            bool empty = text.Length == 0 || double.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out double number) && number == 0;
            if (rules.Count == 0)
            {
                if (!empty) Lose(kind, field, name, text, At(any ? $"这个字段在 {mode} 类物品上没有对应的" : "引擎没有对应的字段"));
                continue;
            }
            foreach (var rule in rules)
            {
                if (rule.To is Import.Tables.Health or Import.Tables.Mana or Import.Tables.NameColor)
                {
                    if (text.Length == 0) continue;
                    equipment ??= [];
                    string target = rule.To switch { Import.Tables.Health => "HP", Import.Tables.Mana => "MP", _ => Import.Tables.NameColor };
                    if (!equipment.TryGetValue(target, out var entries)) equipment[target] = entries = [];
                    entries.Add((field, text));
                    continue;
                }
                if (rule.To == Import.Tables.Tell)
                {
                    // 换算完是 0 的，说明是平常值，不用提
                    if (!empty && !(double.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out double usual) && rule.Apply(usual) == 0)) Lose(kind, field, name, text, At(rule.Note));
                    continue;
                }
                if (rule.To.StartsWith('〔')) { handled.Add(rule.To); continue; }
                if (empty) { values.TryAdd(rule.To, 0); continue; }
                if (!double.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out double value) || !double.IsFinite(value)) { Lose(kind, field, name, text, "不是数字"); continue; }
                values[rule.To] = values.GetValueOrDefault(rule.To) + rule.Apply(value);
            }
        }
        if (equipment != null) EquipmentStats(row, name, type, values, equipment);
        return values;
    }

    /// <summary>超出引擎能放的范围就放到边上，并且列出来。</summary>
    private long Clamp(string kind, string name, string field, double value, long low, long high)
    {
        long whole = (long)Math.Clamp(Math.Round(value), long.MinValue / 2, long.MaxValue / 2);
        if (whole >= low && whole <= high) return whole;
        Lose(kind, field, name, whole, $"引擎这里只能放 {low} 到 {high}，放成了 {Math.Clamp(whole, low, high)}");
        return Math.Clamp(whole, low, high);
    }

    // ---------- 物品 ----------

    private static readonly Dictionary<int, SpecialItemMode> Specials = new()
    {
        [111] = SpecialItemMode.ClearRing, [112] = SpecialItemMode.Teleport, [113] = SpecialItemMode.Paralize, [114] = SpecialItemMode.Revival, [115] = SpecialItemMode.Flame,
        [116] = SpecialItemMode.Healing, [118] = SpecialItemMode.Protection, [119] = SpecialItemMode.Muscle, [120] = SpecialItemMode.Skill, [121] = SpecialItemMode.Probe,
    };


    private void ImportItems()
    {
        ReadItemPages();
        var rows = new List<(Row Row, string Name, int Mode, ItemType Type, ItemInfo? Reference)>();
        var seen = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var table in _scan.Database.ItemTables)
            foreach (var row in SourceRows(table))
            {
                string name = FirstText(row, "Name", "ItemName", "名称", "物品名称", "名字");
                if (name.Length == 0) { Count("物品")[3]++; continue; }
                if (Repeated(seen, name.Replace(" ", ""), "物品", name, row)) continue;
                int mode = (int)row.Number("StdMode");
                var type = TypeOf(mode);
                if (mode == 30 && row.Number("Source") == 1 && type == ItemType.Torch) type = ItemType.Medal;
                if (mode is 2 or 31 && row.Number("AniCount") > 0 || IsBundle(row, mode)) type = ItemType.Script;
                else if (mode == 2 && type == ItemType.Nothing && NativeSupply(row)) type = ItemType.Scroll;
                var reference = _names.Item(name, type);
                rows.Add((row, name, mode, type, reference));
                // 先把能按名字对上的外观全部记下来，再定没对上的
                string looks = LookNumber(row, "Looks");
                _result.Looks.Use(LookBook.Icon, looks, name);
                if (reference != null) _result.Looks.Learn(LookBook.Icon, looks, reference.Image, name);
                if (WornLook(type) is { } kind)
                {
                    string shape = LookNumber(row, "Shape");
                    _result.Looks.Use(kind, shape, name);
                    if (reference is { Shape: >= 0 }) _result.Looks.Learn(kind, shape, reference.Shape, name);
                }
            }
        foreach (string kind in new[] { LookBook.Icon, LookBook.Armour, LookBook.Weapon, LookBook.Shield })
            _result.Looks.Settle(kind, entry =>
            {
                // 没有依据：先借一件同类、已经对上的，再不行借引擎里随便一件同类的，保证看得见、好认
                var type = rows.First(r => r.Name == entry.Users[0]).Type;
                var regular = type switch { ItemType.FashionArmour => ItemType.Armour, ItemType.FashionWeapon => ItemType.Weapon, _ => type };
                var borrowed = rows.FirstOrDefault(r => r.Type == type && r.Reference != null).Reference ??
                    _names.Items.FirstOrDefault(i => i.Type == type) ?? _names.Items.FirstOrDefault(i => i.Type == regular) ??
                    (kind == LookBook.Icon ? _names.Items.FirstOrDefault() : null);
                if (borrowed == null) return (0, "引擎里一个同类物品都没有，先放 0 号");
                return (kind == LookBook.Icon ? borrowed.Image : Math.Max((short)0, borrowed.Shape), $"没有依据，先借“{borrowed.Name}”的");
            });

        var world = Envir.Main;
        _duplicateBaseItems = world.ItemInfoList.GroupBy(i => i.Name.Replace(" ", ""), StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Skip(1).Any()).Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        int lastDigit = 0;
        var etNecklaces = new List<string>();
        foreach (var (row, name, mode, type, reference) in rows)
        {
            string key = name.Replace(" ", "");
            if (_duplicateBaseItems.Contains(key))
            {
                Count("物品")[3]++;
                _unmapped.Add(row.Cells);
                Note("物品", name, $"{row.Where}，底板中有多个同名物品，请先按编号核对，未改动。", true);
                continue;
            }
            var existing = world.GetItemInfo(key);
            var item = BuildItem(row, name, mode, type, reference, out var fields, out byte? color);
            if (Regex.IsMatch(name, @"(\d|\[[^\]]*\])$")) lastDigit++;
            if (existing != null)
            {
                if (AttachGoldPage(row, mode, existing, item)) continue;
                if (!TakeGom("物品", name, $"{existing.Index} 号，{existing.Type}", Describe(existing, item))) { Count("物品")[2]++; continue; }
                item.Index = existing.Index;
                item.Name = existing.Name;
                (item.StartItem, item.RandomStatsId, item.Grade, item.Set) = (existing.StartItem, existing.RandomStatsId, existing.Grade, item.Set == ItemSet.None ? existing.Set : item.Set);
                world.ItemInfoList[world.ItemInfoList.IndexOf(existing)] = item;
                Count("物品")[1]++;
            }
            else
            {
                item.Index = ++world.ItemIndex;
                world.ItemInfoList.Add(item);
                Count("物品")[0]++;
            }
            // 只核对实际采用的行。借用底板外观时，最终用途也可能和来表不同。
            if (item.Type == ItemType.Scroll)
            {
                string tip = FirstText(row, "ToolTip", "Description", "物品说明", "说明");
                if (tip.Length == 0) tip = existing?.ToolTip ?? reference?.ToolTip ?? "";
                if (RepairScrollChecks.DescribesRepair(tip))
                {
                    item.ToolTip = tip;
                    string conflict = RepairScrollChecks.Conflict(item);
                    if (conflict.Length != 0)
                        Note("卷轴用途", name, $"{row.Where}，物品编号 {item.Index}，{conflict}保留原值，核对前不能使用。");
                }
            }
            if (_options.UseShandaNumbers)
            {
                if (fields.Contains(Import.Tables.Look))
                    item.Image = (ushort)ShandaNumber(LookBook.Icon, LookNumber(row, "Looks"), name, item.Image);
                if (fields.Contains(Import.Tables.Shape) && type is ItemType.Armour or ItemType.Weapon or ItemType.FashionArmour or ItemType.FashionWeapon)
                    item.Shape = (short)ShandaNumber(WornLook(type)!, LookNumber(row, "Shape"), name, item.Shape);
            }
            if (color.HasValue) _result.ItemNameColors[item.Index] = color.Value;
            _result.Items.Add(item);
            if (_options.EtItemAttributes && mode is (19 or 20 or 21) && item.Type == ItemType.Necklace)
                etNecklaces.Add(FormattableString.Invariant($"{item.Index}\t{mode}\t{item.Name}"));
            TrackItemUse(item, row, mode);
        }
        if (_options.EtItemAttributes)
            Edit("Configs/EtNecklaceTypes.txt", _ => "; 编号、原 StdMode、原名。只登记已采用的 ET 项链。" + Environment.NewLine + string.Join(Environment.NewLine, etNecklaces));
        if (lastDigit > 0) _result.Warnings.Add($"有 {lastDigit} 件物品的名字结尾带数字或方括号，引擎显示时会把这一段去掉（只是显示，脚本和爆率不受影响）");
    }

    private static string FirstText(Row row, params string[] columns) => columns.Select(row.Text).FirstOrDefault(t => t.Length > 0) ?? "";
    private static string Whole(double value) => ((long)Math.Clamp(value, -1e15, 1e15)).ToString(CultureInfo.InvariantCulture);
    private static string? WornLook(ItemType type) => type switch { ItemType.Armour or ItemType.FashionArmour => LookBook.Armour, ItemType.Weapon or ItemType.FashionWeapon => LookBook.Weapon, ItemType.Shield => LookBook.Shield, _ => null };

    private ItemType TypeOf(int mode) =>
        _rules.FirstOrDefault(r => r.Table == "分类" && r.Modes != "*" && r.Covers(mode)) is { } rule && Enum.TryParse(rule.To, true, out ItemType type) ? type : ItemType.Nothing;

    private ItemInfo BuildItem(Row row, string name, int mode, ItemType type, ItemInfo? reference, out HashSet<string> fields, out byte? color)
    {
        const string kind = "物品";
        var item = new ItemInfo { Name = name, Type = type, ToolTip = "" };
        var values = Convert(kind, row, name, mode, out var special, type);
        color = values.Remove(Import.Tables.NameColor, out double palette) ? (byte)palette : null;
        fields = special;
        if (type == ItemType.Nothing && mode is not (44 or 45 or 46 or 47)) Note(kind, name, $"{mode} 类在引擎里没有对应的物品类型，搬成了普通物品，只能放背包、交给脚本");
        if (mode == 31 && type == ItemType.Nothing && row.Number("Shape") > 0) Note(kind, name, "捆装物品在引擎里不会自动拆开，UnbindList.txt 里也没有它的编号");
        if (type == ItemType.Medal) Note(kind, name, "当勋章搬的，要在引擎里打开扩展装备位才戴得上");
        if (mode is 10 or 66) item.RequiredGender = RequiredGender.Male;
        if (mode is 11 or 67) item.RequiredGender = RequiredGender.Female;

        int shape = (int)Math.Clamp(row.Number("Shape"), int.MinValue, int.MaxValue), seconds = special.Contains(Import.Tables.Time) ? (int)Math.Clamp(row.Number("MAC2"), 0, int.MaxValue) : 0;
        if (special.Contains(Import.Tables.Look)) item.Image = (ushort)Pick(LookBook.Icon, LookNumber(row, "Looks"), reference?.Image);
        bool supply = mode == 2 && type == ItemType.Scroll && NativeSupply(row);
        if (!supply && special.Contains(Import.Tables.Shape)) SetShape();
        if (special.Contains(Import.Tables.Requirement)) SetRequirement();
        if (special.Contains(Import.Tables.Stack)) SetStack();
        if (special.Contains(Import.Tables.Count) && type == ItemType.Script && row.Number("AniCount") is > 0 and <= short.MaxValue and var page)
            (item.Shape, item.Effect) = ((short)page, 1);
        if (special.Contains(Import.Tables.Speed) && row.Number("MAC2") is not 0 and var speed) values["AttackSpeed"] = values.GetValueOrDefault("AttackSpeed") + (speed > 10 ? speed - 10 : -speed);
        if (special.Contains(Import.Tables.Source) && row.Number("Source") is not 0 and var source)
        {
            if (source is >= 1 and <= 10) values["Strong"] = source;
            else if (source is <= -1 and >= -50) values["Holy"] = -source;
            else Lose(kind, "Source", name, source, "引擎没有对应的意思");
        }
        if (special.Contains(Import.Tables.Special) && row.Number("AniCount") is not 0 and var code) SetSpecial((int)code, "AniCount");
        if (type == ItemType.Torch)
        {
            item.Light = reference?.Light ?? _names.Items.FirstOrDefault(i => i.Type == ItemType.Torch && i.Light > 0)?.Light ?? 3;
            if (reference == null) Note(kind, name, $"亮度 GOM 里没有写，先照引擎的照明物给了 {item.Light}");
        }

        foreach (var (field, value) in values) Targets.SetItem(item, field, value, (f, v, low, high) => Clamp(kind, name, f, v, low, high));
        if (supply) SetSupply(item, row);
        if (item.StackSize == 0) item.StackSize = 1;
        return item;

        void SetShape()
        {
            switch (type)
            {
                case ItemType.Armour or ItemType.Weapon or ItemType.FashionArmour or ItemType.FashionWeapon or ItemType.Shield:
                    item.Shape = (short)Math.Min(short.MaxValue, Pick(WornLook(type)!, _options.UseShandaNumbers ? LookNumber(row, "Shape") : Whole(shape), reference?.Shape));
                    break;
                case ItemType.Potion:
                    item.Shape = (short)(seconds > 0 ? 3 : shape switch { 1 => 1, 2 => 2, _ => 0 });
                    if (seconds > 0) { item.Durability = (ushort)Math.Clamp((seconds + 59) / 60, 1, ushort.MaxValue); if (seconds % 60 != 0) Note(kind, name, $"药效 {seconds} 秒，引擎按分钟算，进成 {item.Durability} 分钟"); }
                    else if (shape is not (0 or 1 or 2)) Note(kind, name, $"药品用途 {shape} 引擎没有，当作普通药慢慢回血");
                    break;
                case ItemType.Scroll:
                    // 引擎：0 地牢逃脱 1 回城 2 随机 3 祝福油 4 修复油 5 战神油 11 行会回城 12 彩票
                    int? use = reference?.Shape ?? shape switch { 1 => 0, 2 => 2, 3 => 1, 4 => 3, 5 => 11, 9 => 4, 10 => 5, 11 => 12, _ => null };
                    if (use is { } known) item.Shape = (short)known;
                    else { item.Type = ItemType.Nothing; Note(kind, name, $"卷轴用途 {shape} 引擎没有，搬成了普通物品，双击没反应"); }
                    if (item.Type == ItemType.Scroll && reference != null) item.Effect = reference.Effect;
                    break;
                case ItemType.Book:
                    var spell = _names.SkillReference(name, out string issue, _options.EtItemAttributes);
                    if (spell == Spell.None) { item.Type = ItemType.Nothing; Note(kind, name, $"{row.Where}，{issue}，书搬成了普通物品，学不了"); }
                    else item.Shape = (byte)spell;
                    item.RequiredClass = shape switch { 0 => RequiredClass.Warrior, 1 => RequiredClass.Wizard, 2 => RequiredClass.Taoist, _ => RequiredClass.None };
                    if (row.Number("DuraMax") is > 0 and <= 255 and var level) item.RequiredAmount = (byte)level;
                    break;
                case ItemType.Amulet:
                    int? kindOf = reference?.Shape ?? shape switch { 5 => 0, 1 => 1, 2 => 2, _ => null };
                    if (kindOf is { } amulet) item.Shape = (short)amulet;
                    else { item.Shape = 99; Note(kind, name, $"25 类里的用途 {shape} 引擎没有，搬进来了，但施法用不上它"); }
                    break;
                case ItemType.Ring or ItemType.Bracelet or ItemType.Necklace or ItemType.Helmet or ItemType.Belt or ItemType.Boots or ItemType.Stone or ItemType.Hat:
                    if (shape != 0) SetSpecial(shape, "Shape");
                    break;
                default:
                    if (shape != 0 && type is not (ItemType.Nothing or ItemType.Script)) item.Shape = (short)Clamp(kind, name, "Shape", shape, short.MinValue, short.MaxValue);
                    else if (shape != 0 && type == ItemType.Nothing) Lose(kind, "Shape", name, shape, "普通物品用不上");
                    break;
            }
        }

        void SetSpecial(int code, string field)
        {
            if (Specials.TryGetValue(code, out var mode)) item.Unique |= mode;
            else if (code is >= 122 and <= 138 && reference is { Set: not ItemSet.None }) item.Set = reference.Set;
            else Lose(kind, field, name, code, code is >= 122 and <= 138 ? "套装或神秘装备的功能，引擎里没有同名的可以照着设" : "引擎没有这个特殊功能");
        }

        void SetRequirement()
        {
            int need = (int)row.Number("Need");
            long level = (long)Math.Clamp(row.Number("NeedLevel"), int.MinValue, uint.MaxValue);
            if (type == ItemType.Book) return;
            RequiredType? wanted = need switch { 0 or 14 => RequiredType.Level, 1 => RequiredType.MaxDC, 2 => RequiredType.MaxMC, 3 => RequiredType.MaxSC, 10 => RequiredType.Level, 11 => RequiredType.MaxDC, 12 => RequiredType.MaxMC, 13 => RequiredType.MaxSC, _ => null };
            if (wanted == null) { Lose(kind, "Need", name, $"{need}（NeedLevel {level}）", "转生、声望、行会、会员这些条件引擎的物品没有，现在谁都能戴"); return; }
            if (need is >= 10 and <= 13)
            {
                // 两个数拼成一个：低 16 位是职业，高 16 位是数值
                long job = level & 0xFFFF;
                if (job > 2) { Lose(kind, "NeedLevel", name, level, "职业看不出来，没有限制职业"); return; }
                item.RequiredClass = (RequiredClass)(1 << (int)job);
                level = level >> 16 & 0xFFFF;
            }
            if (need == 14) Note(kind, name, "GOM 里要正好这个等级才能戴，引擎只能写成到这个等级就能戴");
            item.RequiredType = wanted.Value;
            item.RequiredAmount = (byte)Clamp(kind, name, "NeedLevel", level, 0, 255);
        }

        void SetStack()
        {
            double dura = row.Number("DuraMax");
            int overlap = (int)row.Number("OverLap");
            if (overlap > 0 && dura > 1)
            {
                item.StackSize = (ushort)Clamp(kind, name, "DuraMax", dura, 1, ushort.MaxValue);
                if (overlap == 1 && values.TryGetValue("Weight", out double weight)) values["Weight"] = Math.Ceiling(weight / 10);
            }
            else if (type == ItemType.Amulet && item.Shape is 0 or 1 or 2 && dura >= 100)
            {
                // GOM 一包符用一次扣 100 持久；引擎是一张一张叠着用
                int count = (int)Math.Min(ushort.MaxValue, dura / 100);
                item.StackSize = (ushort)count;
                _sheets[name.Replace(" ", "")] = count;
                if (values.TryGetValue("Price", out double price) && price > 0) values["Price"] = Math.Max(1, Math.Round(price / count));
                Note(kind, name, $"GOM 一包能用 {count} 次，引擎按张算：最多叠 {count} 张，价格按张折算。脚本和爆率里给 1 个就是 1 张，要改数量");
            }
            else if (type is ItemType.Potion or ItemType.Scroll or ItemType.Book or ItemType.Script or ItemType.Quest) { }
            else item.Durability = (ushort)Clamp(kind, name, "DuraMax", dura, 0, ushort.MaxValue);
        }
    }

    /// <summary>自己按名字对上了就用自己那件的；用户填了编号的，以用户填的为准。</summary>
    private int Pick(string kind, string number, int? own)
    {
        var entry = _result.Looks[kind, number];
        return entry.Basis != LookBasis.Filled && own is >= 0 ? own.Value : entry.Target;
    }

    private static string Describe(ItemInfo a, ItemInfo b)
    {
        var parts = new List<string>();
        void Part(string what, object x, object y) { if (!x.Equals(y)) parts.Add($"{what} {x}→{y}"); }
        Part("类型", a.Type, b.Type);
        Part("要求", $"{a.RequiredType} {a.RequiredAmount}", $"{b.RequiredType} {b.RequiredAmount}");
        foreach (var (what, low, high) in new[] { ("防御", Stat.MinAC, Stat.MaxAC), ("魔防", Stat.MinMAC, Stat.MaxMAC), ("攻击", Stat.MinDC, Stat.MaxDC), ("魔法", Stat.MinMC, Stat.MaxMC), ("道术", Stat.MinSC, Stat.MaxSC) })
            Part(what, $"{a.Stats[low]}-{a.Stats[high]}", $"{b.Stats[low]}-{b.Stats[high]}");
        foreach (var (what, stat) in new[] { ("血", Stat.HP), ("蓝", Stat.MP), ("幸运", Stat.Luck), ("准确", Stat.Accuracy), ("敏捷", Stat.Agility), ("攻速", Stat.AttackSpeed) }) Part(what, a.Stats[stat], b.Stats[stat]);
        Part("价格", a.Price, b.Price);
        Part("持久", a.Durability, b.Durability);
        Part("重量", a.Weight, b.Weight);
        return parts.Count == 0 ? "主要数值一样" : string.Join("；", parts);
    }

    // ---------- 怪物 ----------

    /// <summary>GOM 资料里写明了打法、引擎也有同样打法的那几个。其他的不猜。</summary>
    private static readonly Dictionary<string, (byte Ai, string Note)> KnownRaces = new()
    {
        ["11"] = (6, "守卫"), ["12"] = (6, "守卫"), ["82"] = (4, "两格喷毒"), ["95"] = (24, "从地下爬出来"), ["100"] = (23, "召唤的骷髅"), ["101"] = (15, "靠近才从石像活过来"),
        ["107"] = (14, "全屏攻击加毒，不会动"), ["113"] = (18, "召唤的神兽"), ["114"] = (18, "召唤的神兽"), ["115"] = (13, "不会动，地刺攻击"), ["112"] = (57, "弓箭守卫"), ["110"] = (81, "沙城的城门"), ["111"] = (82, "沙城的城墙"),
    };

    private void ImportMonsters()
    {
        var rows = new List<(Row Row, string Name, string Race, string Appr, MonsterInfo? Reference, bool Uncertain)>();
        var seen = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var table in _scan.Database.MonsterTables)
            foreach (var row in SourceRows(table))
            {
                string name = FirstText(row, "Name", "MonName", "名称", "怪物名称", "名字");
                if (name.Length == 0) { Count("怪物")[3]++; continue; }
                if (Repeated(seen, name.Replace(" ", ""), "怪物", name, row)) continue;
                string appr = LookNumber(row, "Appr"), race = Whole(row.Number("Race"));
                var reference = _names.Monster(name, out bool uncertain);
                rows.Add((row, name, race, appr, reference, uncertain));
                _result.Looks.Use(LookBook.Monster, appr, name);
                if (reference != null && !uncertain) _result.Looks.Learn(LookBook.Monster, appr, (int)reference.Image, name);
            }

        // 打法：Race 相同的里面，按名字对上的如果全是同一种打法，就跟着用
        // 同名有多种外观或打法时，临时选中的只给这一只用，不能用来推定同组其他怪物。
        var known = rows.Where(r => r.Reference != null && !r.Uncertain).ToList();
        var byRace = known.GroupBy(r => r.Race).ToDictionary(g => g.Key, g => g.Select(r => r.Reference!.AI).Distinct().ToList());
        var byBoth = known.GroupBy(r => (r.Race, r.Appr))
            .Where(g => g.Select(r => (r.Reference!.Image, r.Reference.AI)).Distinct().Count() == 1)
            .ToDictionary(g => g.Key, g => g.First().Reference!);
        var samples = MonsterSamples();
        var names = rows.Select(r => r.Name).Concat(Envir.Main.MonsterInfoList.Select(m => m.Name)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var chosen = new Dictionary<string, (byte Ai, string Basis, string Detail)>();
        foreach (var group in rows.GroupBy(r => r.Race))
        {
            var (ai, basis, detail) = _races.GetValueOrDefault(group.Key) is { } filled ? (byte.Parse(filled), "你填的", "")
                : byRace.GetValueOrDefault(group.Key) is [var only] ? (only, "按名字对上", $"对上名字的“{known.First(r => r.Race == group.Key).Name}”在引擎里是这种打法")
                : KnownRaces.TryGetValue(group.Key, out var fixedRace) ? (fixedRace.Ai, "资料写明", fixedRace.Note)
                : !byRace.ContainsKey(group.Key) && BehaviourSample(group.Select(r => (r.Row, r.Name)), samples, names) is { } sample
                    ? (sample.Ai, "按同组推定", sample.Detail)
                : ((byte)0, "拿不准", byRace.ContainsKey(group.Key) ? "对上名字的那些打法不一样，没对上的先当普通近身怪" : "没有依据，先当普通近身怪");
            chosen[group.Key] = (ai, basis, detail);
            if (basis == "按同组推定") Note("怪物行为", "Race " + group.Key, detail);
            _result.Behaviours.Add(new(group.Key, ai, _races.GetValueOrDefault(group.Key, ""), basis, detail, group.Select(r => r.Name).ToList()));
        }

        byte AiOf(string race, string appr, MonsterInfo? own) => _races.ContainsKey(race) ? chosen[race].Ai : own?.AI ?? byBoth.GetValueOrDefault((race, appr))?.AI ?? chosen[race].Ai;
        foreach (var r in rows.Where(r => r.Uncertain))
        {
            var entry = _result.Looks[LookBook.Monster, r.Appr];
            if (entry.Basis == LookBasis.Unsure) entry.Conflicting = true;
        }
        _result.Looks.Settle(LookBook.Monster, entry =>
        {
            // 借一个打法一样的，动作才不会错
            var user = rows.First(r => r.Name == entry.Users[0]);
            if (entry.UserCount == 1 && user.Uncertain && user.Reference is { } candidate)
                return ((int)candidate.Image, $"同名怪物外观或打法拿不准，暂用“{candidate.Name}”的");
            byte ai = AiOf(user.Race, user.Appr, user.Uncertain ? null : user.Reference);
            var borrowed = known.FirstOrDefault(r => r.Reference!.AI == ai).Reference ?? _names.Monsters.FirstOrDefault(m => m.AI == ai) ?? _names.Monsters.FirstOrDefault();
            return borrowed == null ? ((int)Monster.Deer, "引擎里一个怪物都没有，先用鹿") : ((int)borrowed.Image, $"没有依据，先借“{borrowed.Name}”的");
        });

        var world = Envir.Main;
        var own = world.MonsterInfoList.GroupBy(m => m.Name.Replace(" ", ""), StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        foreach (var (row, name, race, appr, reference, uncertain) in rows)
        {
            var existing = own.GetValueOrDefault(name.Replace(" ", ""));
            var monster = new MonsterInfo { Name = name };
            var values = Convert("怪物", row, name, 0, out var special);
            if (special.Contains(Import.Tables.Behaviour))
            {
                monster.AI = AiOf(race, appr, reference);
                var same = reference ?? byBoth.GetValueOrDefault((race, appr));
                if (same != null && same.AI == monster.AI) (monster.Effect, monster.ViewRange) = (same.Effect, same.ViewRange);
            }
            if (special.Contains(Import.Tables.Look)) monster.Image = (Monster)Pick(LookBook.Monster, appr, reference == null ? null : (int)reference.Image);
            foreach (var (low, high, column) in new[] { ("MinAC", "MaxAC", "AC2"), ("MinMAC", "MaxMAC", "MAC2"), ("MinMC", "MaxMC", "MCMAX"), ("MinSC", "MaxSC", "SCMAX"), ("MinDC", "MaxDC", "DCMAX") })
                if (!row.Has(column) && values.TryGetValue(low, out double value)) values[high] = value;
            foreach (var (field, value) in values) Targets.SetMonster(monster, field, value, (f, v, low, high) => Clamp("怪物", name, f, v, low, high));
            if (monster.Stats[Stat.HP] == 0) Note("怪物", name, "血量是 0，引擎里一刷出来就是死的");
            if (monster.MoveSpeed == 0) monster.MoveSpeed = 1800;
            if (monster.AttackSpeed == 0) monster.AttackSpeed = 2500;
            if (existing != null)
            {
                if (!TakeGom("怪物", name, $"{existing.Index} 号，{existing.Level} 级", Describe(existing, monster))) { Count("怪物")[2]++; continue; }
                monster.Index = existing.Index;
                monster.Name = existing.Name;
                (monster.DropPath, monster.IsBoss, monster.CanRecall, monster.CanTame, monster.CanPush, monster.AutoRev, monster.Light) = (existing.DropPath, existing.IsBoss, existing.CanRecall, existing.CanTame, existing.CanPush, existing.AutoRev, existing.Light);
                world.MonsterInfoList[world.MonsterInfoList.IndexOf(existing)] = monster;
                Count("怪物")[1]++;
            }
            else
            {
                monster.Index = ++world.MonsterIndex;
                world.MonsterInfoList.Add(monster);
                Count("怪物")[0]++;
            }
            if (_options.UseShandaNumbers && special.Contains(Import.Tables.Look))
                monster.Image = (Monster)ShandaNumber(LookBook.Monster, appr, name, (int)monster.Image);
            _result.Monsters.Add(monster);
            var basis = _result.Looks[LookBook.Monster, appr].Basis;
            bool imageUncertain = special.Contains(Import.Tables.Look) &&
                (uncertain ? basis != LookBasis.Filled : reference == null && basis == LookBasis.Unsure);
            bool aiUncertain = special.Contains(Import.Tables.Behaviour) &&
                (uncertain ? !_races.ContainsKey(race) : reference == null && !byBoth.ContainsKey((race, appr)) && chosen[race].Basis == "拿不准");
            if (imageUncertain || aiUncertain)
            {
                _result.MonsterPlaceholders.Add(monster);
                string what = imageUncertain && aiUncertain ? "外观和打法" : imageUncertain ? "外观" : "打法";
                string reason = uncertain ? $"同名怪物拿不准，{what}暂用底板“{reference!.Name}”（{reference.Index} 号）" : $"{what} 暂用占位";
                Note("怪物", name, $"{row.Where}，原 Appr {appr}，Race {race}，{reason}。请核对外观和行为对照表。");
            }
        }
    }

    private static string Describe(MonsterInfo a, MonsterInfo b)
    {
        var parts = new List<string>();
        void Part(string what, object x, object y) { if (!x.Equals(y)) parts.Add($"{what} {x}→{y}"); }
        Part("等级", a.Level, b.Level);
        Part("血", a.Stats[Stat.HP], b.Stats[Stat.HP]);
        Part("经验", a.Experience, b.Experience);
        Part("防御", $"{a.Stats[Stat.MinAC]}-{a.Stats[Stat.MaxAC]}", $"{b.Stats[Stat.MinAC]}-{b.Stats[Stat.MaxAC]}");
        Part("攻击", $"{a.Stats[Stat.MinDC]}-{a.Stats[Stat.MaxDC]}", $"{b.Stats[Stat.MinDC]}-{b.Stats[Stat.MaxDC]}");
        Part("走路", a.MoveSpeed, b.MoveSpeed);
        Part("攻速", a.AttackSpeed, b.AttackSpeed);
        return parts.Count == 0 ? "主要数值一样" : string.Join("；", parts);
    }

    // ---------- 技能 ----------

    private void ImportMagics()
    {
        // 脚本可以查技能表里没有的招，单独列出原行供核对。
        foreach (var check in _scan.Findings.Where(f => f.Confirm && f.Outcome != Outcome.No &&
                     f.Name is "CHECKSKILL" or "CHECKMAGIC"))
            Note("技能判断", check.Before, $"{check.File} 第 {check.Line} 行，{check.Note}");

        var seen = new Dictionary<Spell, string>();
        var missing = new List<(string Name, string Job, string Where, string Issue)>();
        foreach (var table in _scan.Database.MagicTables)
            foreach (var row in SourceRows(table))
            {
                string name = FirstText(row, "MagName", "Name", "名称", "技能名称");
                if (name.Length == 0) { Count("技能")[3]++; continue; }
                var alias = _options.EtItemAttributes ? SkillNames.EtReferenceAlias(name) : Spell.None;
                if (alias != Spell.None && _names.SkillReference(name, out _, true) == alias)
                {
                    Count("技能")[3]++;
                    Note("技能", name, $"{row.Where}，引用名转为 {alias}，沿用底板技能参数");
                    continue;
                }
                var spell = _names.Skill(name, out string issue);
                int at = spell == Spell.None ? -1 : Envir.Main.MagicInfoList.FindIndex(m => m.Spell == spell);
                if (at < 0)
                {
                    Count("技能")[3]++;
                    Note("技能", name, $"{row.Where}，{issue}", true);
                    missing.Add((name, FirstText(row, "Job", "Class", "职业", "职业要求"), row.Where, issue));
                    continue;
                }
                if (Repeated(seen, spell, "技能", name, row)) continue;
                var old = Envir.Main.MagicInfoList[at];
                var magic = Copy(old);
                var values = Convert("技能", row, name, 0, out var special);
                if (special.Contains(Import.Tables.Cost) && row.Has("Spell"))
                {
                    double each = row.Number("Spell") / 4;
                    values["BaseCost"] = each + row.Number("DefSpell");
                    values["LevelCost"] = each;
                }
                foreach (var (field, value) in values) Targets.SetMagic(magic, field, value, (f, v, low, high) => Clamp("技能", name, f, v, low, high));
                string text = $"等级 {old.Level1}/{old.Level2}/{old.Level3}→{magic.Level1}/{magic.Level2}/{magic.Level3}；熟练度 {old.Need1}/{old.Need2}/{old.Need3}→{magic.Need1}/{magic.Need2}/{magic.Need3}；耗蓝 {old.BaseCost}+{old.LevelCost}×级→{magic.BaseCost}+{magic.LevelCost}×级";
                if (!TakeGom("技能", name, old.Name, text)) { Count("技能")[2]++; continue; }
                Envir.Main.MagicInfoList[at] = magic;
                _result.Magics.Add(magic);
                Count("技能")[1]++;
            }
        _result.SkillGaps.AddRange(SkillGaps(missing, _scan));
    }

    private static IEnumerable<SkillGap> SkillGaps(
        List<(string Name, string Job, string Where, string Issue)> missing, ScanResult scan)
    {
        if (missing.Count == 0) yield break;
        // 只数脚本中真的引用这一招的命令行。同一行多次扫描、技能表同名多行都不重复计数。
        var uses = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var found in scan.Findings.Where(f => f.Name is "ADDSKILL" or "GIVESKILL" or "DELSKILL"
                     or "REMOVESKILL" or "CHECKSKILL" or "CHECKMAGIC" or "SKILLLEVEL" or "CHANGETRANPOINT"
                     or "SETSKILLDECCD" or "GETSKILLDECCD" or "GETSKILLCD" or "CLEARSKILLWAITTIME")
                 .DistinctBy(f => (f.File, f.Line)))
        {
            var words = TextFile.Columns(TextFile.StripComment(found.Before));
            int index = words.Length > 0 && words[0].Equals("NOT", StringComparison.OrdinalIgnoreCase) ? 2 : 1;
            if (words.Length <= index) continue;
            string name = ReferenceNames.Key(words[index].Trim('"'));
            uses[name] = uses.GetValueOrDefault(name) + 1;
        }

        var groups = missing.GroupBy(m => ReferenceNames.Key(m.Name), StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                var jobs = g.Select(r => Rewriter.Job(r.Job)).Distinct().ToArray();
                string job = jobs.Length > 1 ? "职业冲突" : jobs[0] switch
                {
                    "Warrior" => "战士", "Wizard" => "法师", "Taoist" => "道士", _ => "未标明或其他职业"
                };
                var first = g.First();
                bool candidate = first.Issue == SkillNames.Unmatched && job is "战士" or "法师" or "道士";
                return (first.Name, Job: job, first.Issue, Uses: uses.GetValueOrDefault(g.Key), Candidate: candidate,
                    Rows: g.Count(), Source: string.Join("、", g.Select(r => r.Where)));
            }).OrderByDescending(g => g.Candidate).ThenByDescending(g => g.Uses)
              .ThenBy(g => g.Job, StringComparer.Ordinal).ThenBy(g => g.Name, StringComparer.Ordinal);
        int priority = 0;
        foreach (var g in groups)
        {
            int rank = g.Candidate ? ++priority : 0;
            string suggestion = rank is >= 1 and <= 5 ? Suggest(g.Name, g.Job) : "";
            yield return new(g.Name, g.Job, g.Issue, g.Uses, g.Rows, g.Source, rank, suggestion);
        }

        static string Suggest(string name, string job)
        {
            if (name.Contains("盾") || name.Contains("护体")) return "建议先核对护盾类效果，复用现有减伤和持续时间配置";
            if (name.Contains("治疗") || name.Contains("治愈")) return "建议先核对单体或群体，复用已有恢复逻辑";
            return job switch
            {
                "战士" when name.Contains("斩") => "建议先确认攻击距离和方向，复用现有直线剑术判定",
                "战士" => "建议先确认主动或被动，复用现有剑术的攻击和消耗流程",
                "法师" => "建议先确认单体或范围，复用现有法术的选点和伤害流程",
                _ => "建议先确认符毒消耗和目标，复用现有道术的施法流程"
            };
        }
    }

    private static MagicInfo Copy(MagicInfo magic)
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.UTF8, true)) magic.Save(writer);
        stream.Position = 0;
        using var reader = new BinaryReader(stream);
        return new MagicInfo(reader);
    }

    // ---------- 地图、NPC、刷怪 ----------

    private List<MapInfo> _oldMaps = [];
    private List<NPCInfo> _oldNpcs = [];

    private void ImportWorld(string sandbox)
    {
        var world = Envir.Main;
        var staged = Stage(sandbox);
        var numbers = new Dictionary<int, int>();
        var fresh = new List<MapInfo>();
        foreach (var map in staged)
        {
            var existing = world.MapInfoList.Find(m => m.FileName.Equals(map.FileName, StringComparison.OrdinalIgnoreCase));
            if (existing == null)
            {
                numbers[map.Index] = map.Index = ++world.MapIndex;
                world.MapInfoList.Add(map);
                fresh.Add(map);
                Count("地图")[0]++;
                continue;
            }
            numbers[map.Index] = existing.Index;
            if (!TakeGom("地图", map.FileName, $"{existing.Index} 号，{existing.Title}", $"{existing.Title}→{map.Title}；连接 {existing.Movements.Count}→{map.Movements.Count}；安全区 {existing.SafeZones.Count}→{map.SafeZones.Count}")) { Count("地图")[2]++; continue; }
            // 参数、连接、安全区换成 GOM 的，原来的刷怪和矿区留着
            map.Index = existing.Index;
            map.FileName = existing.FileName;
            map.Respawns = existing.Respawns;
            map.MineZones = existing.MineZones;
            world.MapInfoList[world.MapInfoList.IndexOf(existing)] = map;
            fresh.Add(map);
            Count("地图")[1]++;
        }
        foreach (var map in fresh)
            foreach (var link in map.Movements) link.MapIndex = numbers[link.MapIndex];
        ImportMapRestrictions(fresh);
        Spawns();
        if (_options.UseShandaNumbers)
        {
            _result.Lost.AddRange(_scan.ShandaNumberIssues);
            var added = fresh.ToHashSet();
            foreach (var (map, number) in _miniMaps)
                if (added.Contains(map))
                    map.MiniMap = (ushort)ShandaNumber(LookBook.MiniMap, number, map.FileName, map.MiniMap);
        }
        Npcs(numbers, staged);
    }

    /// <summary>用引擎自己的“导入地图信息”读，放在编辑用的那一份里，再搬过来。直接对着现有数据库导入的话，它会先清空所有地图的连接、矿区和安全区。</summary>
    private List<MapInfo> Stage(string sandbox)
    {
        var edit = Envir.Edit;
        edit.MapInfoList.Clear();
        edit.NPCInfoList.Clear();
        edit.MapIndex = edit.NPCIndex = 0;
        string text = _scan.Output.GetValueOrDefault("导入用/MapInfo.txt", "");
        if (text.Length == 0) { _result.Warnings.Add("版本里没有 MapInfo.txt，地图一张都没搬"); return []; }
        string path = Path.Combine(sandbox, "MapInfo.txt");
        File.WriteAllText(path, text, new UTF8Encoding(false));
        Server.MirForms.ConvertMapInfo.Path = path;
        Server.MirForms.ConvertMapInfo.Start(edit);
        var lines = text.Split("\r\n").Where(l => l.StartsWith('[')).GroupBy(l => l[1..l.IndexOf(' ')], StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Last());
        foreach (var map in edit.MapInfoList)
        {
            string line = lines.GetValueOrDefault(map.FileName, "");
            var flags = line[(line.IndexOf(']') + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            // 引擎的导入在这两处会读错：NOFIGHT 里含有 FIGHT，两个都会打开；NORECONNECT(N0) 会把开头的字母 N 也去掉
            map.Fight = flags.Contains("FIGHT");
            if (flags.FirstOrDefault(f => f.StartsWith("NORECONNECT(")) is { } back) map.NoReconnectMap = back["NORECONNECT(".Length..].TrimEnd(')');
            MiniMap(map, flags);
        }
        int wanted = text.Split("\r\n").Count(l => l.Contains(" -> ")), got = edit.MapInfoList.Sum(m => m.Movements.Count);
        if (got != wanted) _result.Warnings.Add($"地图连接写了 {wanted:N0} 条，引擎只收了 {got:N0} 条，进游戏把主要的传送口走一遍");
        return [.. edit.MapInfoList];
    }

    private void MiniMap(MapInfo map, string[] flags)
    {
        if (!flags.Any(f => f.StartsWith("MINIMAP("))) return;
        string number = map.MiniMap.ToString(CultureInfo.InvariantCulture);
        _miniMaps.Add((map, number));
        _result.Looks.Use(LookBook.MiniMap, number, map.FileName);
        if (_oldMaps.Find(m => m.FileName.Equals(map.FileName, StringComparison.OrdinalIgnoreCase)) is { MiniMap: > 0 } old)
        {
            _result.Looks.Learn(LookBook.MiniMap, number, old.MiniMap, map.FileName);
            if (map.BigMap == 0) map.BigMap = old.BigMap;
        }
    }
    private readonly List<(MapInfo Map, string Number)> _miniMaps = [];

    private void Spawns()
    {
        _result.Looks.Settle(LookBook.MiniMap, _ => (0, "没有依据，先不显示小地图"));
        foreach (var (map, number) in _miniMaps)
            map.MiniMap = (ushort)Pick(LookBook.MiniMap, number, _oldMaps.Find(m => m.FileName.Equals(map.FileName, StringComparison.OrdinalIgnoreCase))?.MiniMap is > 0 and var own ? own : null);

        var world = Envir.Main;
        int index = -1;
        foreach (string line in _scan.Output.GetValueOrDefault("导入用/MonGen.txt", "").Split("\r\n", StringSplitOptions.RemoveEmptyEntries))
        {
            index++;
            string[] c = line.Split(',');
            var map = world.MapInfoList.Find(m => m.FileName.Equals(c[0], StringComparison.OrdinalIgnoreCase));
            var monster = c.Length == 8 ? world.GetMonsterInfo(c[3]) : null;
            if (map == null || monster == null)
            {
                Count("刷怪")[3]++;
                Note("刷怪", line, map == null ? $"没有地图 {c[0]}" : c.Length != 8 ? "怪物名里有逗号" : $"数据库里没有怪物“{c[3]}”", true);
                continue;
            }
            map.Respawns.Add(new RespawnInfo
            {
                MonsterIndex = monster.Index, Location = new(int.Parse(c[1]), int.Parse(c[2])), Spread = ushort.Parse(c[4]), Count = ushort.Parse(c[5]), Delay = ushort.Parse(c[6]), Direction = byte.Parse(c[7]), RespawnIndex = ++world.RespawnIndex,
            });
            _result.Checks.SpawnTargets[index] = map.Respawns[^1];
            Count("刷怪")[0]++;
        }
    }

    private void Npcs(Dictionary<int, int> numbers, List<MapInfo> staged)
    {
        var world = Envir.Main;
        var edit = Envir.Edit;
        _result.Checks.PrepareNames(_scan, world.NPCInfoList.Select(n => n.Name));
        // 搬地图时编号已经改过，读 NPC 列表时按现在的编号找
        edit.MapInfoList.Clear();
        foreach (var map in staged) edit.MapInfoList.Add(world.MapInfoList.Find(m => m.FileName.Equals(map.FileName, StringComparison.OrdinalIgnoreCase)) ?? map);
        int index = -1;
        foreach (string line in _scan.Output.GetValueOrDefault("导入用/NPC.csv", "").Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Skip(1))
        {
            index++;
            int count = edit.NPCInfoList.Count;
            // 引擎按大小写完全一样找地图，版本里常常大小写混写
            string[] cells = line.Split(',');
            if (edit.MapInfoList.Find(m => m.FileName.Equals(cells[2], StringComparison.OrdinalIgnoreCase)) is { } map)
            {
                cells[2] = map.FileName;
                NPCInfo.FromText(string.Join(',', cells));
            }
            if (edit.NPCInfoList.Count == count) { Count("NPC")[3]++; Note("NPC", line, "引擎没有收下这一行", true); }
            else _result.Checks.NpcTargets[index] = edit.NPCInfoList[^1];
        }
        foreach (var npc in edit.NPCInfoList) _result.Looks.Use(LookBook.Npc, npc.Image.ToString(CultureInfo.InvariantCulture), npc.Name);
        _result.Looks.Settle(LookBook.Npc, entry =>
        {
            int number = int.Parse(entry.Number, CultureInfo.InvariantCulture);
            return _oldNpcs.Exists(n => n.Image == number) ? (number, "没有依据，先照抄 GOM 的编号（引擎里有这个外观，但不一定是同一个人）")
                : _oldNpcs.Count > 0 ? (_oldNpcs[0].Image, $"没有依据，引擎也没用过 {number} 号，先借“{_oldNpcs[0].Name}”的") : (number, "没有依据，先照抄 GOM 的编号");
        });
        foreach (var npc in edit.NPCInfoList)
        {
            if (_options.KeepWorld && world.NPCInfoList.Exists(n => n.MapIndex == npc.MapIndex && n.Location == npc.Location)) Note("NPC", npc.Name, "引擎里同一个位置已经有 NPC，两个会叠在一起");
            string number = npc.Image.ToString(CultureInfo.InvariantCulture);
            npc.Image = (ushort)Pick(LookBook.Npc, number, null);
            if (_options.UseShandaNumbers)
                npc.Image = (ushort)ShandaNumber(LookBook.Npc, number, npc.Name, npc.Image);
            npc.Index = ++world.NPCIndex;
            world.NPCInfoList.Add(npc);
            Count("NPC")[0]++;
        }
        edit.MapInfoList.Clear();
        edit.NPCInfoList.Clear();
    }
}
