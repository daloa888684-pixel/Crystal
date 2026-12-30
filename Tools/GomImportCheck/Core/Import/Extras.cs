using System.Drawing;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;

namespace GomImportCheck.Import;

/// <summary>要写进测试服的一处配置改动：拿到原来的内容（没有就是空的），给出改完的。</summary>
public sealed record FileEdit(string Path, Func<string, string> Change);

/// <summary>一项 GOM 功能搬得怎么样，报告里列成一张表。</summary>
public sealed record Feature(string Name, string Source, string State, string Text);

/// <summary>商铺、限爆、拆包、打造、经验、沙城、怪物说话、常用参数、套装、按编号写的触发页。引擎有对应功能的搬过去，没有的说清楚。</summary>
public sealed partial class Importer
{
    public const string Moved = "搬了", Partly = "搬了一部分", NotThere = "引擎没有", Unknown = "格式没把握，没搬";
    private readonly Dictionary<string, string> _setup = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (int Line, string Key)> _guildOrigins = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>捆装编号 → 拆出来的东西。</summary>
    private readonly Dictionary<int, (string Name, int Count, int Line)> _unbind = [];
    private const int UnbindBase = 20000;

    private string Mir200 => Path.GetDirectoryName(_scan.Version.Envir)!;

    /// <summary>不分大小写地找 Mir200 下面的文件，路径用 / 分开。</summary>
    private string? Outside(string relative)
    {
        string? at = Mir200;
        foreach (string part in relative.Split('/'))
        {
            if (at == null || !Directory.Exists(at)) return null;
            at = Directory.EnumerateFileSystemEntries(at, "*", new EnumerationOptions { IgnoreInaccessible = true }).FirstOrDefault(p => Path.GetFileName(p).Equals(part, StringComparison.OrdinalIgnoreCase));
        }
        return at;
    }

    private string[]? Lines(string? path, string name)
    {
        if (path == null || !File.Exists(path)) return null;
        var file = TextFile.Read(path, name);
        if (file.State == FileState.Normal) return file.Lines;
        Note("配置", name, file.Reason, true);
        return null;
    }

    private void Tell(string name, string source, string state, string text) => _result.Features.Add(new(name, source, state, text));
    private void Edit(string path, Func<string, string> change) => _result.Edits.Add(new(path, change));

    private ItemInfo? ItemNamed(string name)
    {
        string key = name.Replace(" ", "");
        if (!_itemsByName.TryGetValue(key, out var item))
            _itemsByName[key] = item = _duplicateBaseItems.Contains(key) ? null : Envir.Main.GetItemInfo(key);
        return item;
    }

    private readonly Dictionary<string, ItemInfo?> _itemsByName = new(StringComparer.OrdinalIgnoreCase);
    private HashSet<string> _duplicateBaseItems = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>搬物品之前要先知道的：参数、拆包表。</summary>
    private void ReadExtras()
    {
        foreach (string name in new[] { "!Setup.txt", "Exps.ini" })
        {
            string section = "";
            int number = 0;
            foreach (string raw in Lines(Outside(name), name) ?? [])
            {
                number++;
                string line = raw.Trim();
                if (line.StartsWith('[')) { section = line; continue; }
                if (TextFile.Skip(line) || line.IndexOf('=') is not (> 0 and var at)) continue;
                string key = line[..at].Trim(), value = line[(at + 1)..].Trim();
                string? guildKey = name == "!Setup.txt" ? GuildParameter(key) : null;
                if (guildKey != null)
                {
                    if (_guildOrigins.TryAdd(guildKey, (number, key))) _setup[guildKey] = value;
                    else Note("参数", key, $"!Setup.txt 第 {number} 行，{key} 和第 {_guildOrigins[guildKey].Line} 行设置了同一项，只用第一处", true);
                }
                else if (Regex.IsMatch(key, @"^Level\d+$", RegexOptions.IgnoreCase)) { if (section.Equals("[Exp]", StringComparison.OrdinalIgnoreCase) || name == "Exps.ini") _setup[key] = value; }
                else _setup.TryAdd(key, value);
            }
        }
        const string file = "UnbindList.txt";
        var lines = Lines(_scan.Version.Find(file), file) ?? [];
        var seen = new HashSet<int>();
        for (int i = 0; i < lines.Length; i++)
        {
            string line = TextFile.StripComment(lines[i]);
            if (TextFile.Skip(line) || string.IsNullOrWhiteSpace(line)) continue;
            string[] c = TextFile.Columns(line);
            void Invalid(string why) => Note("拆包", line, $"{file} 第 {i + 1} 行，{why}", true);
            if (c.Length < 2 || !int.TryParse(c[0], out int shape) || shape < 0) { Invalid("看不懂这一行的编号或物品名"); continue; }
            if (!seen.Add(shape))
            {
                _unbind.Remove(shape);
                Invalid($"拆包编号 {shape} 重复，未启用");
                continue;
            }
            // 只有省略数量的老格式才默认给六件。
            int count = 6;
            if (c.Length > 2 && (!int.TryParse(c[2], out count) || count is <= 0 or > ushort.MaxValue))
            { Invalid("数量必须是 1 到 65535 的整数"); continue; }
            _unbind.Add(shape, (c[1], count, i + 1));
        }
    }

    private IEnumerable<string> Rows(string? path, string name) => (Lines(path, name) ?? []).Where(l => !TextFile.Skip(l)).Select(TextFile.StripComment).Where(l => l.Length > 0);

    private void ImportExtras()
    {
        Shop();
        Limits();
        Unbind();
        Recipes();
        Levels();
        Castles();
        Speech();
        Parameters();
        ConfigItems();
        Suits();
        Numbers();
        if (_scan.Version.Files.Any(f => f.Name.StartsWith("MonUseItems/", StringComparison.OrdinalIgnoreCase))) Tell("人形怪的装备", "MonUseItems", NotThere, "引擎的怪物没有“穿装备”这一说，人形怪搬过来是普通怪物，外观要自己找一个像的");
        foreach (var (file, what) in new[] { ("CheckItemList.txt", "物品规则（禁止丢、卖、存、修）"), ("FoundryList.txt", "物品合成表"), ("RefineItem.txt", "淬炼表"), ("BoxList.txt", "宝箱") })
            if ((_scan.Version.Find(file) ?? Outside(file)) is { } path && Rows(path, file).Count() is > 0 and var rows) Tell(what, file, Unknown, $"有 {rows:N0} 行。引擎有相近的功能，但这个文件每一列的意思没有可靠的资料，不猜。把这个文件发给 Claude 就能补上");
    }

    // ---------- 商铺 ----------

    private static readonly string[] ShopTabs = ["装饰", "补给", "强化", "好友", "限量", "奇珍"];
    private int _shopRows, _shopBefore;

    private void Shop()
    {
        var world = Envir.Main;
        _shopBefore = world.GameShopList.Count;
        string? path = _scan.Version.Find("ShopItemList.txt");
        // 另一种写法：没有图标那一列，简介和描述分两列
        bool buy = path == null && (path = Outside("BuyItemList.txt") ?? _scan.Version.Find("UserData/BuyItemList.txt")) != null;
        if (path == null) return;
        string source = Path.GetFileName(path);
        var rows = Rows(path, source).ToList();
        _shopRows = rows.Count;
        if (rows.Count == 0) return;
        if (!_options.KeepWorld) world.GameShopList.Clear();
        var notes = new List<(int Id, int Item, long Ticks, string Text)>();
        var date = new DateTime(DateTime.Now.Year, DateTime.Now.Month, DateTime.Now.Day);
        int odd = 0;
        foreach (string line in rows)
        {
            string[] c = TextFile.Columns(line);
            int at = buy ? 2 : 3;
            string[] price = c.Length > at ? c[at].Split('|') : [];
            if (c.Length <= at || !int.TryParse(c[0], out int tab) || !uint.TryParse(price[0], out uint cost)) { Skip("看不懂这一行，应该是：栏目 物品名 图标 价格 …"); continue; }
            if (Regex.IsMatch(c[1], "^(金币|元宝|泡点|声望|经验)")) { Skip("GOM 里买这个是直接加点数，引擎的商城只能卖物品"); continue; }
            if (ItemNamed(c[1]) is not { } item) { Skip($"数据库里没有物品“{c[1]}”"); continue; }
            if (cost == 0) { Skip("价格是 0，引擎里会变成白送"); continue; }
            if (price.Length > 1 && price[1] is not ("" or "0")) { odd++; Note("商铺", c[1], $"价格写的是 {c[at]}，竖线后面的 {price[1]} 各家说法不一样（数量或者货币），先按元宝 {cost} 卖"); }
            var entry = new GameShopItem { GIndex = ++world.GameshopIndex, ItemIndex = item.Index, Info = item, GoldPrice = 0, CreditPrice = cost, CanBuyCredit = true, CanBuyGold = false, Count = (ushort)Sheets(item), Class = "All", Category = tab >= 0 && tab < ShopTabs.Length ? ShopTabs[tab] : "其他", Date = date };
            world.GameShopList.Add(entry);
            Count("商铺")[0]++;
            string text = string.Join("\n", string.Join(' ', c.Skip(at + (buy ? 4 : 3))).Split('|', '\\').Select(t => t.Trim()).Where(t => t.Length > 0));
            if (text.Length > 0) notes.Add((entry.GIndex, item.Index, date.Ticks, text.Length > GameShopDescriptions.MaxLength ? text[..GameShopDescriptions.MaxLength] : text));

            void Skip(string why) { Count("商铺")[3]++; Note("商铺", line, why, true); }
        }
        if (notes.Count > 0)
            Edit("Configs/GameShopDescriptions.json", old =>
            {
                var entries = new SortedDictionary<int, object>();
                if (_options.KeepWorld && old.Length > 0)
                    try
                    {
                        using var json = JsonDocument.Parse(old);
                        foreach (var e in json.RootElement.GetProperty("Entries").EnumerateObject()) entries[int.Parse(e.Name, CultureInfo.InvariantCulture)] = e.Value.Clone();
                    }
                    catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException or FormatException) { Note("商铺", "GameShopDescriptions.json", "原来的商品说明读不出来，测试服里只有版本的"); }
                foreach (var n in notes) entries[n.Id] = new { ItemIndex = n.Item, DateTicks = n.Ticks, n.Text };
                return JsonSerializer.Serialize(new { Enabled = true, Entries = entries }, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
            });
        int[] counts = Count("商铺");
        Tell("商铺（元宝商城）", source, counts[3] > 0 || odd > 0 ? Partly : Moved, $"{counts[0]:N0} 件，全部按元宝卖，分类用原来的栏目名。展示动画没有搬。" + (_options.KeepWorld ? "" : $"引擎自带的 {_shopBefore:N0} 件没有放进测试服。"));
    }

    // ---------- 限爆 ----------

    private void Limits()
    {
        var limits = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        int bad = 0;
        foreach (string line in Rows(_scan.Version.Find("MonDropLimitList.txt"), "MonDropLimitList.txt"))
        {
            string[] c = line.Split([' ', '\t', ',', '=', '/'], StringSplitOptions.RemoveEmptyEntries);
            if (c.Length < 2 || !int.TryParse(c[1], out int count) || count < 0) { bad++; Note("限爆", line, "看不懂这一行，应该是：物品名 数量", true); continue; }
            if (ItemNamed(c[0]) is not { } item) { bad++; Note("限爆", line, $"数据库里没有物品“{c[0]}”", true); continue; }
            if (c.Length > 2) Note("限爆", c[0], $"这一行有好几个数（{string.Join(" ", c.Skip(1))}），用第一个当上限");
            if (!limits.TryAdd(item.Name, count)) Note("限爆", line, "前面已经写过这件，用前面那一行", true);
        }
        if (limits.Count == 0) { if (bad > 0) Tell("限爆", "MonDropLimitList.txt", Partly, "一行都没搬成，原因在下面"); return; }
        Edit("Configs/MonDropLimitList.txt", old =>
        {
            // 引擎不许重名，一行写错整张表都不生效
            var kept = old.Replace("\r\n", "\n").Split('\n').Where(l => l.Split(';', 2)[0].Trim() is var row && (row.Length == 0 || row.LastIndexOfAny([' ', '\t', '=']) is var cut and > 0 && !limits.ContainsKey(row[..cut].TrimEnd(' ', '\t', '=').Trim())));
            return string.Join("\r\n", kept).TrimEnd() + "\r\n; 从 GOM 版本搬进来的\r\n" + string.Concat(limits.Select(l => $"{l.Key} {l.Value}\r\n"));
        });
        Tell("限爆", "MonDropLimitList.txt", bad > 0 ? Partly : Moved, $"{limits.Count:N0} 件。引擎按每天算：当天爆够这个数就不再爆，零点重新开始");
    }

    // ---------- 捆装拆包 ----------

    private readonly Dictionary<int, (ItemInfo Box, int Shape)> _packs = [];

    /// <summary>护身符这类 GOM 按包、引擎按张的，一包是几张。</summary>
    private readonly Dictionary<string, int> _sheets = new(StringComparer.OrdinalIgnoreCase);
    private int Sheets(ItemInfo item) => _sheets.GetValueOrDefault(item.Name.Replace(" ", ""), 1);

    private void Unbind()
    {
        if (_unbind.Count == 0) return;
        var pages = new StringBuilder();
        int done = 0;
        foreach (var (use, (box, shape)) in _packs.OrderBy(p => p.Key))
        {
            string pack = box.Name;
            var (name, packs, line) = _unbind[shape];
            ItemInfo? item = ItemNamed(name);
            string? issue = item == null || _firstRows.ContainsKey(ReferenceKey("物品", name)) ? $"找不到唯一的拆出物品“{name}”"
                : item.Index == box.Index ? "不能拆出自身"
                : !ScriptName(item.Name) || !ScriptName(pack) ? "物品名不能直接写入脚本"
                : null;
            long amount = item == null ? 0 : (long)packs * Sheets(item);
            if (issue == null && amount is <= 0 or > ushort.MaxValue) issue = "按张换算的数量超出范围";
            if (issue != null || item == null)
            {
                DisableUse(box, $"UnbindList.txt 第 {line} 行，{issue}");
                continue;
            }
            int stack = Math.Max(1, (int)item.StackSize);
            int count = (int)amount, slots = (count + stack - 1) / stack;
            _packSources.Add((item.Index, pack));
            _useReasons[box.Index] = $"UnbindList.txt 第 {line} 行，拆出{item.Name} {count} 件";
            pages.Append(Page(use, $"#IF\r\nHASBAGSPACE >= {slots}\r\n#ACT\r\nGIVEITEM {item.Name} {count}\r\n#ELSEACT\r\nGIVEITEM {pack} 1\r\nLOCALMESSAGE \"背包满了，先腾出 {slots} 格再拆\" System\r\n"));
            done++;
        }
        if (pages.Length > 0) Edit("Envir/NPCs/00Default.txt", old => ServerWriter.Merge(old, pages.ToString(), _result.SharedPages));
        int idle = _unbind.Keys.Count(k => !_packs.Values.Any(p => p.Shape == k));
        Tell("捆装拆包", "UnbindList.txt", done == _packs.Count ? Moved : Partly, $"{done:N0} 种捆装，双击拆开，做成了 00Default 里的脚本。药吃完自动拆下一捆是 GOM 内挂的功能，引擎没有。" + (idle > 0 ? $"表里另外 {idle:N0} 行没有对应的捆装物品。" : ""));

        static string Page(int use, string body) => $"[@_UseItem({use})]\r\n{body}\r\n";
    }

    // ---------- 打造 ----------

    private void Recipes()
    {
        string? path = _scan.Version.Find("MakeItem.txt");
        var recipes = new List<(string Name, List<(string Name, int Count)> Parts)>();
        string[] raw = Lines(path, "MakeItem.txt") ?? [];
        for (int i = 0; i < raw.Length; i++)
        {
            if (TextFile.Skip(raw[i])) continue;
            string line = TextFile.StripComment(raw[i]);
            if (line.Length == 0) continue;
            if (line.StartsWith('[') && line.IndexOf(']') is > 1 and var end)
            {
                string product = line[1..end].Trim();
                _scan.Sources.References.Add(("物品", product, "MakeItem.txt", i + 1));
                recipes.Add((product, []));
                continue;
            }
            string[] c = TextFile.Columns(line);
            if (recipes.Count == 0 || c.Length == 0) { Note("打造", line, "前面没有 [物品名]，不知道是谁的材料", true); continue; }
            _scan.Sources.References.Add(("物品", c[0], "MakeItem.txt", i + 1));
            recipes[^1].Parts.Add((c[0], c.Length > 1 && int.TryParse(c[1], out int count) && count > 0 ? count : 1));
        }
        if (recipes.Count == 0) return;
        uint gold = uint.TryParse(_setup.GetValueOrDefault("MakeDurg"), out uint fee) ? fee : 100;
        foreach (var (name, parts) in recipes)
        {
            if (ItemNamed(name) is not { } made) { Fail(name, "数据库里没有这件物品"); continue; }
            if (parts.Count == 0) { Fail(name, "没有写材料"); continue; }
            if (parts.FirstOrDefault(p => ItemNamed(p.Name) == null) is { Name: { } missing }) { Fail(name, $"材料“{missing}”数据库里没有"); continue; }
            if (made.Name.IndexOfAny(Path.GetInvalidFileNameChars().Concat("\\/:*?\"<>| ").ToArray()) >= 0 || parts.Any(p => ItemNamed(p.Name)!.Name.Contains(' '))) { Fail(name, "名字里有空格或者符号，引擎的配方文件写不了"); continue; }
            var rows = new List<string>();
            foreach (var part in parts)
            {
                // 引擎一格只认一叠；不能叠加的材料，要几个就占几格
                var item = ItemNamed(part.Name)!;
                for (int left = part.Count * Sheets(item), stack = Math.Max(1, (int)item.StackSize); left > 0; left -= stack) rows.Add($"{item.Name} {Math.Min(left, stack)}");
            }
            if (rows.Count > 6) { Fail(name, $"材料要占 {rows.Count} 格，引擎的打造窗口只有 6 格。可以在 NPC 脚本里用 CHECKITEM、TAKE、GIVE 写"); continue; }
            string text = $"[Recipe]\r\nAmount {Sheets(made)}\r\nChance 100\r\nGold {gold}\r\n\r\n[Ingredients]\r\n{string.Join("\r\n", rows)}\r\n";
            if (!_result.Recipes.Add(made.Name)) { Fail(name, "前面已经有一份配方，用前面的"); continue; }
            Edit($"Envir/Recipe/{made.Name}.txt", old => { if (old.Length > 0) Note("打造", made.Name, "引擎里已经有这份配方，测试服里换成了版本的"); return text; });
        }
        Tell("打造（炼药）", "MakeItem.txt", _result.Recipes.Count < recipes.Count ? Partly : Moved, $"{_result.Recipes.Count:N0} 份配方，每次收 {gold:N0} 金币，必定成功。有打造功能的 NPC，按它 [goods] 里的物品列出来");

        void Fail(string name, string why) => Note("打造", name, why, true);
    }

    // ---------- 升级经验 ----------

    private void Levels()
    {
        var levels = _setup.Where(p => Regex.IsMatch(p.Key, @"^Level\d+$", RegexOptions.IgnoreCase)).Select(p => (Level: int.TryParse(p.Key[5..], out int level) ? level : 0, Good: long.TryParse(p.Value, out long exp) && exp > 0, Exp: exp)).Where(l => l.Level > 0).OrderBy(l => l.Level).ToList();
        if (levels.Count == 0) return;
        string source = Outside("Exps.ini") != null ? "Exps.ini" : "!Setup.txt";
        foreach (var bad in levels.Where(l => !l.Good)) Note("升级经验", $"Level{bad.Level}", "不是大于 0 的数，用前一级的", true);
        var good = levels.Where(l => l.Good && l.Level <= 500).ToList();
        if (good.Count == 0) return;
        Edit("Configs/ExpList.ini", old => Ini.Set(old, good.Select(l => ("Exp", "Level" + l.Level, l.Exp.ToString(CultureInfo.InvariantCulture)))));
        int above = levels.Count(l => l.Level > 500), last = good[^1].Level;
        if (above > 0) Note("升级经验", $"500 级以后的 {above:N0} 级", "引擎的经验表最多 500 级，到 500 级就不再升", true);
        // 引擎的表总是 500 级，后面没写的一直沿用，角色能一直升上去
        if (last < 500) Edit("Configs/ExpList.ini", old => Ini.Set(old, Enumerable.Range(last + 1, 500 - last).Select(l => ("Exp", "Level" + l, good[^1].Exp.ToString(CultureInfo.InvariantCulture)))));
        Tell("升级经验", source, above > 0 ? Partly : Moved, $"1 到 {last} 级" + (last < 500 ? $"，{last + 1} 级以后沿用 {last} 级的" : ""));
    }

    // ---------- 沙城 ----------

    private void Castles()
    {
        string? folder = Outside("Castle");
        if (folder == null || !Directory.Exists(folder)) return;
        var world = Envir.Main;
        int done = 0, found = 0;
        foreach (string file in Directory.EnumerateFiles(folder, "*", new EnumerationOptions { IgnoreInaccessible = true, RecurseSubdirectories = true, MaxRecursionDepth = 2 }).Where(f => Path.GetFileName(f).Equals("SabukW.txt", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.OrdinalIgnoreCase))
        {
            found++;
            string where = "Castle/" + Path.GetRelativePath(folder, file).Replace('\\', '/');
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string line in Lines(file, where) ?? [])
                if (line.IndexOf('=') is > 0 and var at && !TextFile.Skip(line)) values.TryAdd(line[..at].Trim(), line[(at + 1)..].Trim());
            string Text(string key) => values.GetValueOrDefault(key, "");
            int Number(string key, int fallback = 0) => int.TryParse(Text(key), out int value) ? value : fallback;
            MapInfo? Map(string name) => world.MapInfoList.Find(m => m.FileName.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase));

            string name = Text("CastleName") is { Length: > 0 } given ? given : "沙巴克";
            if (Map(Text("CastleMap")) is not { } main) { Note("沙城", name, $"城堡地图“{Text("CastleMap")}”没有搬进来", true); continue; }
            if (world.ConquestInfoList.Exists(c => c.MapIndex == main.Index)) { Note("沙城", name, "引擎里这张地图已经有城堡了，跳过", true); continue; }
            var castle = new ConquestInfo { Index = ++world.ConquestIndex, Name = name, MapIndex = main.Index, Location = new(Number("CastleHomeX"), Number("CastleHomeY")), Size = (ushort)Math.Clamp(Math.Max(Number("CastleWarRangeX", 100), Number("CastleWarRangeY", 100)), 1, 1000) };
            var palace = Map(Text("CastlePlaceMap"));
            if (palace != null) castle.PalaceIndex = palace.Index;
            else Note("沙城", name, $"皇宫地图“{Text("CastlePlaceMap")}”没有搬进来，攻城时占不了皇宫，要在攻城配置里另选");
            foreach (string extra in Text("CastleMapList").Split([',', '|', ' ', ';'], StringSplitOptions.RemoveEmptyEntries).Append(Text("CastleSecretMap")).Where(m => m.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
                if (Map(extra) is { } map) { if (map != palace && map != main && !castle.ExtraMaps.Contains(map.Index)) castle.ExtraMaps.Add(map.Index); }
                else Note("沙城", name, $"附属地图“{extra}”没有搬进来");

            int hour = int.TryParse(_setup.GetValueOrDefault("StartCastlewarTime"), out int start) && start is >= 0 and < 24 ? start : 20;
            int minutes = long.TryParse(_setup.GetValueOrDefault("CastleWarTime"), out long length) && length >= 60000 ? (int)Math.Min(length / 60000, 1440) : 180;
            // 引擎按“当天几点几分”判断结束，跨过零点就永远不结束
            if (hour * 60 + minutes > 1439) { Note("沙城", name, $"{hour} 点开始打 {minutes} 分钟会过零点，引擎只能当天结束，缩到 {1439 - hour * 60} 分钟"); minutes = 1439 - hour * 60; }
            (castle.StartHour, castle.WarLength, castle.Type, castle.Game) = ((byte)hour, minutes, ConquestType.Request, ConquestGame.CapturePalace);
            castle.Monday = castle.Tuesday = castle.Wednesday = castle.Thursday = castle.Friday = castle.Saturday = castle.Sunday = true;

            if (Unit(Text("MainDoorName"), 81, "城门") is { } gate && Point("MainDoor") is { } door) castle.ConquestGates.Add(new() { Index = ++castle.GateIndex, Location = door, MobIndex = gate.Index, Name = "城门", RepairCost = Cost("RepairDoor", 2000000) });
            foreach (var (key, title) in new[] { ("LeftWall", "左城墙"), ("CenterWall", "中城墙"), ("RightWall", "右城墙") })
                if (Point(key) is { } spot && Unit(Text(key + "Name"), 82, title) is { } wall) castle.ConquestWalls.Add(new() { Index = ++castle.WallIndex, Location = spot, MobIndex = wall.Index, Name = title, RepairCost = Cost("RepairWall", 500000) });
            for (int i = 1; i <= 20; i++)
                if (Point($"Archer_{i}_") is { } spot && Unit(Text($"Archer_{i}_Name"), 80, "弓箭手") is { } archer) castle.ConquestGuards.Add(new() { Index = ++castle.GuardIndex, Location = spot, MobIndex = archer.Index, Name = $"弓箭手{i}", RepairCost = (uint)Cost("HireArcher", 300000) });
            int guards = Enumerable.Range(1, 20).Count(i => Point($"Guard_{i}_") != null);
            if (guards > 0) Note("沙城", name, $"有 {guards} 个守卫（卫士）没放，引擎的城堡只有弓箭手、城门、城墙", true);
            world.ConquestInfoList.Add(castle);
            done++;
            Count("沙城")[0]++;
            Tell("沙城", where, Partly, $"{name}：{castle.ConquestGates.Count} 个城门、{castle.ConquestWalls.Count} 段城墙、{castle.ConquestGuards.Count} 个弓箭手，每天 {hour} 点起打 {minutes} 分钟，要先报名。归属和金库不搬，从没人占开始。NPC 上的管理页面（雇人、修墙、收税）两边写法不一样，要按引擎的写");

            Point? Point(string key) => Number(key + "X") is > 0 and var x && Number(key + "Y") is > 0 and var y ? new Point(x, y) : null;
            int Cost(string key, int fallback) => int.TryParse(_setup.GetValueOrDefault(key), out int cost) && cost >= 0 ? cost : fallback;
            MonsterInfo? Unit(string monster, byte ai, string title)
            {
                if (monster.Length == 0) return null;
                if (world.GetMonsterInfo(monster) is not { } info) { Note("沙城", name, $"{title}用的怪物“{monster}”数据库里没有", true); return null; }
                if (info.AI == ai)
                {
                    // 城门要写明是哪种门，不然门关着人也能从旁边穿过去
                    if (ai == 81 && info.Effect == 0 && _result.Monsters.Contains(info)) info.Effect = _names.Monsters.FirstOrDefault(m => m.AI == ai && m.Effect > 0)?.Effect ?? 1;
                    return info;
                }
                // 引擎的城堡只认专门的打法；平时站岗的同一只怪物不能动，另外复制一份
                string copy = $"{info.Name}_攻城";
                if (world.GetMonsterInfo(copy) is { } made) return made;
                var model = _names.Monsters.FirstOrDefault(m => m.AI == ai);
                var unit = new MonsterInfo { Index = ++world.MonsterIndex, Name = copy, AI = ai, Image = ai == 80 || model == null ? info.Image : model.Image, Effect = ai == 81 ? model?.Effect ?? 1 : info.Effect, ViewRange = info.ViewRange, CoolEye = info.CoolEye, Level = info.Level, Light = info.Light, AttackSpeed = info.AttackSpeed, MoveSpeed = info.MoveSpeed, CanTame = false, CanPush = false, Stats = new Stats(info.Stats) };
                world.MonsterInfoList.Add(unit);
                Count("怪物")[0]++;
                _result.Monsters.Add(unit);
                Note("沙城", monster, $"平时的打法不能守城，另外加了一只“{copy}”给{title}用" + (unit.Image == info.Image ? "" : "，外观借引擎的"));
                return unit;
            }
        }
        if (found > 0 && done == 0) Tell("沙城", "Castle", Partly, "没搬成，原因在下面");
    }

    // ---------- 怪物说话 ----------

    private void Speech()
    {
        var lines = new Dictionary<(string, string), string>();
        int total = 0;
        foreach (string row in (Lines(_scan.Version.Find("MonSayMsg.txt"), "MonSayMsg.txt") ?? []).Where(l => !TextFile.Skip(l)))
        {
            total++;
            string[] c = row.Trim().Split([' ', '\t'], 5, StringSplitOptions.RemoveEmptyEntries);
            if (c.Length < 5 || !int.TryParse(c[0], out int state)) { Skip("看不懂这一行"); continue; }
            string? when = state switch { 2 => "Death", 3 => "Spawn", 1 => "Attack", _ => null };
            if (when == null) { Skip("引擎没有“杀了人以后说话”这个时机"); continue; }
            if (Envir.Main.GetMonsterInfo(c[3]) is not { } monster) { Skip($"数据库里没有怪物“{c[3]}”"); continue; }
            string text = c[4].Trim().Replace("%d", monster.GameName).Replace("|", "，");
            if (Regex.IsMatch(text, "%[a-zA-Z]")) { Skip("话里有 %s 这样的玩家名、地图名，引擎的怪物说话不会替换"); continue; }
            if (text.Length > 160) { text = text[..160]; Note("怪物说话", c[3], "超过 160 字，截断了"); }
            if (!lines.TryAdd((monster.Name, when), text)) Skip("同一只怪同一个时机，引擎只能说一句，用第一句");

            void Skip(string why) => Note("怪物说话", row.Trim(), why, true);
        }
        if (total == 0) return;
        if (lines.Count > 0) Edit("Envir/MonsterSay.txt", old => (old.Length > 0 ? old.TrimEnd() + "\r\n" : "") + "; 从 GOM 版本搬进来的\r\n" + string.Concat(lines.Select(l => $"{l.Key.Item1}|{l.Key.Item2}|{l.Value}\r\n")));
        Tell("怪物说话", "MonSayMsg.txt", lines.Count == total ? Moved : Partly, $"{total:N0} 行里搬了 {lines.Count:N0} 行。“被打的时候说”换成了引擎的“攻击时说”，没有几率，至少隔 12 秒");
    }

    // ---------- !Setup.txt 里的参数 ----------

    private static string? GuildParameter(string key) => key.ToUpperInvariant() switch
    {
        "GUILDMEMBERMAXLIMIT" => "GuildMemberMaxLimit",
        "GUILDNAMELEN" or "GUILDNAMELENGTH" or "GUILDNAMEMAXLEN" or "GUILDNAMEMAXLENGTH" or
            "GUILDNAMELENLIMIT" or "MAXGUILDNAMELEN" => "GuildNameLen",
        "GUILDRANKNAMELEN" or "GUILDRANKNAMELENGTH" or "GUILDRANKNAMEMAXLEN" or "GUILDRANKNAMEMAXLENGTH" or
            "GUILDRANKNAMELENLIMIT" or "MAXGUILDRANKNAMELEN" or
            "GUILDTITLELEN" or "GUILDOFFICIALNAMELEN" or "GUILDJOBNAMELEN" => "GuildRankNameLen",
        _ => null
    };

    private sealed record Parameter(string Key, string Meaning, string File, string Section, string Name, Func<long, long>? Convert = null);
    private static readonly Parameter[] KnownParameters =
    [
        new("KillMonExpMultiple", "杀怪经验倍数", "Configs/Setup.ini", "Game", "ExpRate"),
        new("RedHomeMap", "红名村地图", "Configs/Setup.ini", "PKTown", "PKTownMapName"),
        new("RedHomeX", "红名村 X", "Configs/Setup.ini", "PKTown", "PKTownPositionX"),
        new("RedHomeY", "红名村 Y", "Configs/Setup.ini", "PKTown", "PKTownPositionY"),
        new("CanShoutMsgLevel", "几级能喊话", "Configs/Setup.ini", "Optional", "MinimumShoutLevel", v => Math.Max(1, v)),
        new("SuperRepairPriceRate", "特殊修理贵几倍", "Configs/Setup.ini", "Optional", "SpecialRepairPriceMultiplier"),
        new("ClearDropOnFloorItemTime", "地上的东西多久消失（毫秒→分钟）", "Configs/Setup.ini", "Game", "ItemTimeOut", v => Math.Max(1, (v + 59999) / 60000)),
        new("KillHumanAddPKPoint", "杀一个人加多少 PK 值", "Configs/PKRules.ini", "PK", "KillAddPoints"),
        new("DecPkPointTime", "多久减一次 PK 值（毫秒→秒）", "Configs/PKRules.ini", "PK", "DecayIntervalSeconds", v => Math.Max(1, v / 1000)),
        new("DecPkPointCount", "每次减多少 PK 值", "Configs/PKRules.ini", "PK", "DecayAmount"),
        new("PKFlagTime", "打人以后灰名多久（毫秒→秒）", "Configs/PKRules.ini", "PK", "BrownSeconds", v => v / 1000),
        new("GuildWarFee", "行会战费用", "Configs/GuildSettings.ini", "Guilds", "WarCost"),
        new("GuildWarTime", "行会战多久（毫秒→分钟）", "Configs/GuildSettings.ini", "Guilds", "WarTime", v => Math.Max(1, v / 60000)),
        new("BuildGuild", "建行会的金币", "Configs/GuildSettings.ini", "", "", null),
        new("GuildMemberMaxLimit", "行会最多几个人", "Configs/GuildSettings.ini", "Guilds", "MemberLimit"),
        new("GuildNameLen", "行会名最多几个字", "Configs/GuildSettings.ini", "Guilds", "NameLength"),
        new("GuildRankNameLen", "行会职位名最多几个字", "Configs/GuildSettings.ini", "Guilds", "RankNameLength"),
    ];
    private static readonly (string Key, string Meaning, string Why)[] OtherParameters =
    [
        ("DieDropUseItemRate", "死亡掉装备几率", "这个数是百分比还是几分之一，各家资料说法相反，没有照抄。引擎在“红名 PK 规则”里设"),
        ("DieRedDropUseItemRate", "红名死亡掉装备几率", "同上"),
        ("DieScatterBagRate", "死亡掉背包几率", "同上"),
        ("GroupMembersMax", "队伍最多几个人", "引擎写在程序里，改不了"),
        ("HumanMaxGold", "身上最多带多少金币", "引擎没有这个设置，上限约 42 亿"),
        ("UpgradeWeaponPrice", "武器升级费用", "两边的升级规则不一样，引擎在“武器升级”里设"),
        ("GetCastleTime", "结束前多久不能占领", "引擎没有"),
        ("StartCastleWarDays", "报名几天后开打", "引擎写在报名的脚本命令里"),
        ("HireGuard", "雇守卫的费用", "引擎的城堡没有守卫"),
    ];

    private void Parameters()
    {
        if (Outside("!Setup.txt") == null && _setup.Count == 0) return;
        string path = Path.Combine(Tables, Import.Tables.Parameters);
        var filled = File.Exists(path) ? Csv.Read(path).Where(r => r.Length > 4 && r[4].Length > 0).GroupBy(r => r[0], StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Last()[4], StringComparer.OrdinalIgnoreCase) : [];
        var rows = new List<object[]>();
        int moved = 0;
        bool prison = Envir.Main.MapInfoList.Exists(m => m.FileName.Equals(_setup.GetValueOrDefault("RedHomeMap", ""), StringComparison.OrdinalIgnoreCase));
        foreach (var p in KnownParameters)
        {
            string raw = _setup.GetValueOrDefault(p.Key, ""), mine = filled.GetValueOrDefault(p.Key, "");
            if (raw.Length == 0 && mine.Length == 0 && !_guildOrigins.ContainsKey(p.Key)) continue;
            string value, note = "";
            if (mine == "不搬") { value = ""; note = "你选了不搬"; }
            else if (GuildParameter(p.Key) != null)
            {
                bool members = p.Name == "MemberLimit";
                int low = members ? 0 : 3, high = members ? int.MaxValue : 20;
                value = mine.Length > 0 ? mine : raw;
                if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int limit) || limit < low || limit > high)
                {
                    string why = $"{p.Meaning}要填 {low} 到 {high} 的整数，本项未搬";
                    if (mine.Length > 0) throw new UserException($"{Import.Tables.Parameters} 的 {p.Key}，{why}");
                    var source = _guildOrigins[p.Key];
                    note = $"!Setup.txt 第 {source.Line} 行，{source.Key}={value}，{why}";
                    Note("参数", source.Key, note, true);
                    value = "";
                }
            }
            else if (mine.Length > 0) value = mine;
            else if (p.Key == "RedHomeMap") value = raw;
            else if (!long.TryParse(raw, out long number) || number is < 0 or > int.MaxValue) { value = ""; note = "不是能用的数字，没搬"; }
            else value = (p.Convert?.Invoke(number) ?? number).ToString(CultureInfo.InvariantCulture);
            if (value.Length > 0 && mine.Length == 0 && p.Section == "PKTown" && !prison) { value = ""; note = "红名村的地图没有搬进来，没改"; }
            if (value.Length > 0 && p.Key != "RedHomeMap" && (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double check) || check < 0)) throw new UserException($"{Import.Tables.Parameters}：{p.Key} 填的“{value}”不是数字。要保留引擎的就写 不搬");
            if (value.Length > 0)
            {
                moved++;
                string set = value;
                Edit(p.File, p.Key == "BuildGuild" ? old => GuildCost(old, set) : old => Ini.Set(p.Section == "Guilds" ? GuildFile(old) : old, [(p.Section, p.Name, set)]));
            }
            rows.Add([p.Key, p.Meaning, raw, value, mine, p.File.Replace('/', '\\') + (p.Section.Length > 0 ? $" [{p.Section}] {p.Name}" : " 建会条件"), note]);
        }
        foreach (var (key, meaning, why) in OtherParameters)
            if (_setup.TryGetValue(key, out string? raw)) rows.Add([key, meaning, raw, "", "", "", why]);
        if (rows.Count == 0) return;
        _result.Parameters.AddRange(rows);
        if (_setup.TryGetValue("KillMonExpMultiple", out string? rate) && int.TryParse(rate, out int times) && times > 20) Note("参数", "KillMonExpMultiple", $"版本的杀怪经验是 {times} 倍，照搬了。嫌快就在“{Import.Tables.Parameters}”里改");
        Tell("常用参数", "!Setup.txt", Partly, $"搬了 {moved} 项影响玩法的（经验倍数、红名村、PK 值、行会费用这些），每一项在“对照表\\{Import.Tables.Parameters}”里能改。这个文件有几百项，其余的没有看");
    }

    /// <summary>引擎没有这个文件时，建会要 100 万金币和一个沃玛号角；有了文件就只认文件里写的，所以新建时要把这两条带上。</summary>
    private static string GuildFile(string old) => old.Trim().Length > 0 ? old : "[Required-0]\r\nItemName=\r\nAmount=1000000\r\n\r\n[Required-1]\r\nItemName=WoomaHorn\r\nAmount=1\r\n";

    /// <summary>建会条件是一组一组写的，没写物品名的那一组是金币。</summary>
    private static string GuildCost(string old, string gold)
    {
        old = GuildFile(old);
        for (int i = 0; ; i++)
        {
            string amount = Ini.Get(old, $"Required-{i}", "Amount") ?? "";
            if (amount.Length > 0 && Ini.Get(old, $"Required-{i}", "ItemName") is { Length: > 0 }) continue;
            return Ini.Set(old, [($"Required-{i}", "ItemName", ""), ($"Required-{i}", "Amount", gold)]);
        }
    }

    // ---------- 套装 ----------

    private void Suits()
    {
        string? path = _scan.Version.Find("SuitItemList.txt") ?? _scan.Version.Find("GroupItemList.txt");
        if (path == null) return;
        string source = Path.GetFileName(path);
        int line = 0;
        // 每一列的意思各版本说法不一：物品和名字认得出来就填好，编号、件数、属性要人看过才能生效，所以行首都留着分号
        var draft = new List<string> { $"; 从 GOM 版本的 {source} 搬来的草稿。对一下编号、件数，把“无”换成属性，再去掉行首的分号就生效。每一套上面是版本里原来的那一行。" };
        foreach (string raw in Lines(path, source) ?? [])
        {
            line++;
            if (TextFile.Skip(raw)) continue;
            var words = raw.Split([' ', '\t', ',', '|', '/', ';', '=', ':'], StringSplitOptions.RemoveEmptyEntries).Where(w => !double.TryParse(w, NumberStyles.Any, CultureInfo.InvariantCulture, out _)).ToList();
            var worn = words.Select(ItemNamed).OfType<ItemInfo>().Select(i => i.Name).ToList();
            var items = worn.Distinct().ToList();
            var strange = words.Where(w => ItemNamed(w) == null).ToList();
            string name = strange.FirstOrDefault() ?? $"套装{_result.Suits.Count}";
            draft.Add($"; 第 {line} 行：{raw.Trim()}");
            if (strange.Count > 1) draft.Add($"; 上面这几个字没认出来：{string.Join("、", strange.Skip(1))}。要是装备，数据库里没有它，补上以后件数也要加");
            draft.Add(items.Count == 0 ? "; 这一行里一件认得的装备都没有" : $";{_result.Suits.Count}\t{name}\t{worn.Count}\t{string.Join('|', items)}\t无");
            _result.Suits.Add(new(line, items, raw.Trim()));
        }
        if (_result.Suits.Count == 0) return;
        int pages = _scan.Output.Values.Sum(t => Regex.Count(t, @"(?im)^\[@GroupItemO(n|ff)\d+\]"));
        Edit("Configs/CustomSets.txt", old => (old.Length > 0 ? old.TrimEnd() + "\r\n;\r\n" : "") + string.Join("\r\n", draft) + "\r\n");
        int ready = _result.Suits.Count(s => s.Items.Count > 0);
        Tell("套装", source, Partly, $"{ready:N0} 套的名字和装备已经填进测试服的 Configs\\CustomSets.txt，还没生效。这个文件每一列是什么意思各版本不一样，属性不猜：打开它，照上面那一行原文把编号、件数、属性填对，去掉行首的分号。" + (pages > 0 ? $"脚本里有 {pages} 个凑齐、拆散触发页，编号要和它们对上。" : "") + "全部在“明细\\套装.csv”。");
    }

    // ---------- 技能号、物品号 ----------

    /// <summary>GOM 按编号写的触发页：技能号写进对照表；扔物品的号也写进去；捡物品的页直接换成引擎的编号。</summary>
    private void Numbers()
    {
        var used = new Dictionary<string, SortedSet<int>>(StringComparer.OrdinalIgnoreCase);
        foreach (string text in _scan.Output.Where(o => o.Key.StartsWith("Envir/NPCs/", StringComparison.OrdinalIgnoreCase)).Select(o => o.Value))
            foreach (Match m in Regex.Matches(text, @"(?im)^\s*\[@(MagSelfFunc|MagTagFuncEx|MagTagFunc|MagMonFunc|DropItem|PickUpItem)(\d{1,8})\]"))
            {
                string kind = m.Groups[1].Value.StartsWith("Mag", StringComparison.OrdinalIgnoreCase) ? "技能" : m.Groups[1].Value;
                (used.TryGetValue(kind, out var set) ? set : used[kind] = []).Add(int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture));
            }
        if (used.Count == 0) return;

        var blockedItems = new Dictionary<int, string>();
        var blockedSkills = new Dictionary<int, string>();
        var items = new Dictionary<int, ItemInfo>();
        foreach (var (id, row) in ByNumber(_scan.Database.ItemTables, "Idx", blockedItems))
        {
            string name = FirstText(row, "Name", "ItemName", "名称", "物品名称", "名字");
            if (ItemNamed(name) is { } item) items[id] = item;
            else blockedItems[id] = $"{row.Where}，物品“{name}”没找到或有重名";
        }
        // 普通行和英雄行可以共用编号。同一招只搬一次，触发页仍按各自的原编号对应。
        var spells = new Dictionary<int, (string Name, Spell Spell, string Where)>();
        foreach (var row in _scan.Database.MagicTables.SelectMany(SourceRows))
        {
            if (!int.TryParse(row.Text("MagID"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int id) || id <= 0) continue;
            string name = FirstText(row, "MagName", "Name", "名称", "技能名称");
            var spell = _names.Skill(name, out string issue);
            if (spell == Spell.None) blockedSkills.TryAdd(id, $"{row.Where}，“{name}”{issue}");
            else if (!spells.TryAdd(id, (name, spell, row.Where)) && spells[id].Spell != spell)
                blockedSkills[id] = $"{row.Where} 和 {spells[id].Where} 原编号重复，对应不同技能";
        }
        foreach (int id in blockedSkills.Keys) spells.Remove(id);

        Dictionary<int, Row> ByNumber(IEnumerable<Table> tables, string column, Dictionary<int, string> blocked)
        {
            var first = new Dictionary<int, Row>();
            foreach (var row in tables.SelectMany(SourceRows))
            {
                if (!int.TryParse(row.Text(column), NumberStyles.Integer, CultureInfo.InvariantCulture, out int id) || id <= 0) continue;
                if (!first.TryAdd(id, row)) blocked[id] = $"{row.Where} 和 {first[id].Where} 原编号重复";
                else if (_unmapped.Contains(row.Cells)) blocked[id] = $"{row.Where} 重名跳过";
            }
            foreach (int id in blocked.Keys) first.Remove(id);
            return first;
        }

        var rows = new List<string>();
        int lost = 0;
        foreach (int id in used.GetValueOrDefault("技能") ?? [])
            if (spells.TryGetValue(id, out var magic)) rows.Add($"; {id} 号是“{magic.Name}”\r\n技能 {id} {magic.Spell}");
            else if (!blockedSkills.ContainsKey(id) && id > 33) Lost($"技能 {id}", "技能表里没有这个号，它的触发页不会响");
        foreach (int id in used.GetValueOrDefault("DropItem") ?? [])
            if (items.TryGetValue(id, out var item)) rows.Add($"物品 {id} {item.Name}");
            else if (id > 0 && !blockedItems.ContainsKey(id)) Lost($"物品 {id}", "物品表里没有这个号，[@DropItem] 这一页不会响");
        foreach (int id in (used.GetValueOrDefault("PickUpItem") ?? []).Where(id => id > 0 && !items.ContainsKey(id) && !blockedItems.ContainsKey(id)))
            Lost($"物品 {id}", "物品表里没有这个号，[@PickUpItem] 这一页可能对到别的物品上，检查一下");

        // 0 号页是“捡任何东西都触发”，不是物品表里的第 0 件
        int moved = used.GetValueOrDefault("PickUpItem")?.Count(id => id > 0 && items.ContainsKey(id)) ?? 0;
        if (moved > 0 || blockedItems.Count > 0 || blockedSkills.Count > 0)
            foreach (string name in _scan.Output.Keys.Where(k => k.StartsWith("Envir/NPCs/", StringComparison.OrdinalIgnoreCase)).ToList())
            {
                // 只把冲突的入口改成普通页，保留整页内容供逐项核查。避免原号碰巧命中其他物品或默认技能。
                string text = Regex.Replace(_scan.Output[name], @"(?im)^([ \t]*\[@)(MagSelfFunc|MagTagFuncEx|MagTagFunc|MagMonFunc|DropItem|PickUpItem)(\d{1,8})\]", m =>
                {
                    var blocked = m.Groups[2].Value.StartsWith("Mag", StringComparison.OrdinalIgnoreCase) ? blockedSkills : blockedItems;
                    int id = int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
                    if (!blocked.TryGetValue(id, out string? why)) return m.Value;
                    string page = m.Groups[2].Value + m.Groups[3].Value;
                    Lost(page, $"{why}，{name} 的 [@{page}] 已停用，按原编号核对后再启用。");
                    return m.Groups[1].Value + "GomDisabled_" + page + "]";
                });
                _scan.Output[name] = Regex.Replace(text, @"(?i)(@PickUpItem)(\d{1,8})\b", m =>
                    items.TryGetValue(int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), out var item) ? m.Groups[1].Value + item.Index : m.Value);
            }
        if (rows.Count > 0)
            Edit("Configs/GomIds.txt", old => (old.Length > 0 ? old.TrimEnd() + "\r\n;\r\n" : "") + "; 从 GOM 版本搬来的，脚本里用到的号都在这里\r\n" + string.Join("\r\n", rows) + "\r\n");
        Tell("编号触发", "Magic.DB、StdItems.DB", lost > 0 ? Partly : Moved, $"脚本里按技能号、物品号写的触发页：{rows.Count:N0} 个号写进测试服的 Configs\\GomIds.txt" + (moved > 0 ? $"，{moved:N0} 个捡物品的页换成了引擎的物品编号" : "") + (lost > 0 ? $"，{lost:N0} 个号对不上，见“明细”" : "") + "。");

        void Lost(string name, string why) { lost++; Note("编号触发", name, why, true); }
    }
}

/// <summary>改 ini：只动要改的那几行，其余原样。</summary>
internal static class Ini
{
    public static string Set(string text, IEnumerable<(string Section, string Key, string Value)> values)
    {
        var lines = text.Length == 0 ? [] : text.Replace("\r\n", "\n").TrimEnd('\n').Split('\n').ToList();
        foreach (var section in values.GroupBy(v => v.Section))
        {
            int head = lines.FindIndex(l => l.Trim() == $"[{section.Key}]");
            if (head < 0)
            {
                if (lines.Count > 0) lines.Add("");
                head = lines.Count;
                lines.Add($"[{section.Key}]");
            }
            int end = lines.FindIndex(head + 1, l => l.TrimStart().StartsWith('[')) is >= 0 and var next ? next : lines.Count;
            var at = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = head + 1; i < end; i++)
                if (lines[i].IndexOf('=') is > 0 and var cut && lines[i][0] != ';') at.TryAdd(lines[i][..cut].Trim(), i);
            while (end > head + 1 && lines[end - 1].Trim().Length == 0) end--;
            var added = new List<string>();
            foreach (var (_, key, value) in section)
                if (at.TryGetValue(key, out int line)) lines[line] = $"{key}={value}";
                else added.Add($"{key}={value}");
            lines.InsertRange(end, added);
        }
        return string.Join("\r\n", lines) + "\r\n";
    }

    public static string? Get(string text, string section, string key)
    {
        bool inside = false;
        foreach (string line in text.Replace("\r\n", "\n").Split('\n'))
            if (line.TrimStart().StartsWith('[')) inside = line.Trim() == $"[{section}]";
            else if (inside && line.IndexOf('=') is > 0 and var at && line[..at].Trim() == key) return line[(at + 1)..].Trim();
        return null;
    }
}
