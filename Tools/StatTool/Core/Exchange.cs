// SPDX-License-Identifier: GPL-3.0-only
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Server;
using Server.MirEnvir;

namespace StatTool;

/// <summary>一处改动。Row 是表格里第几行。</summary>
public sealed record Change(string Table, string Key, string Who, string Field, string Old, string New, int Row, string Note = "")
{
    public bool IsNew { get; init; }
}

/// <summary>表格和数据库对下来的结果。Errors 不空就不许写。</summary>
public sealed record Difference(List<Change> Changes, List<string> Errors, List<string> Notes, string Stamp)
{
    /// <summary>把每处改动原样放回去的动作，和 Changes 里的旧行一一对应，只在写的那个进程里用。</summary>
    [JsonIgnore] public Dictionary<Change, Action<object>> Undo { get; init; } = [];
}

/// <summary>导出成表格，改完对差别，再写回去。</summary>
public static class Exchange
{
    private const string Guide = "说明", Memory = "底稿（别动）", Lists = "选项（别动）";
    private static readonly JsonSerializerOptions Json = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static string Export(string server, string path)
    {
        EngineHost.Start(server);
        var tables = Tables.All();
        var guide = new Sheet(Guide) { Wrap = true, FrozenColumns = 0 };
        guide.Widths.AddRange([12, 20, 90]);
        guide.Rows.Add(["哪一页", "哪一列", "什么意思，怎么填"]);
        foreach (string line in new[]
        {
            "只改白底的格子，改完存盘（还是 .xlsx），回到工具里点「看差别」。没改过的格子不会写。",
            "灰底的列是给你认的，改了不算。编号、技能、等级这些第一列是用来对号的，不要改。",
            "属性的空格子就是 0。别的数字空着会报错。",
            "删掉一行不会删数据库里的东西，只是这次不管它。",
            "要加新物品、新怪物：在最下面加一行，编号空着，内部名填一个没用过的。照着抄一行再改最省事。",
            "不常用、又没有哪一行用到的属性列先藏起来了。选中两边的列，右键「取消隐藏」就能填。",
            "底稿那一页藏着，记的是导出时的样子，用来认你改了哪几格，别删。",
        }) guide.Rows.Add(["", "", line]);
        var memory = new Sheet(Memory) { Hidden = true, Header = false };
        memory.Rows.Add(["雄哥数值表", "1", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")]);
        var lists = new Sheet(Lists) { Hidden = true, Header = false };
        var choices = new List<string[]>();
        var pages = new List<Sheet>();
        foreach (var table in tables)
        {
            var rows = table.Rows().ToList();
            var values = rows.Select(row => table.Fields.Select(f => f.Get(row)).ToArray()).ToList();
            var page = new Sheet(table.Name) { FrozenColumns = 1 + table.Fields.Count(f => f.Set == null) };
            page.Rows.Add([table.KeyTitle, .. table.Fields.Select(f => (object?)f.Title)]);
            page.Widths.Add(table.KeyTitle == "技能" ? 16 : 7);
            page.Grey.Add(0);
            memory.Rows.Add(["表", table.Name, JsonSerializer.Serialize(table.Fields.Select(f => f.Title), Json)]);
            for (int f = 0; f < table.Fields.Count; f++)
            {
                var field = table.Fields[f];
                page.Widths.Add(field.Width);
                if (field.Set == null) page.Grey.Add(f + 1);
                if (field.Rare && values.All(v => v[f] == "0")) page.HiddenColumns.Add(f + 1);
                if (field.Options.Length > 0)
                {
                    int at = choices.FindIndex(c => c.SequenceEqual(field.Options));
                    if (at < 0) { at = choices.Count; choices.Add(field.Options); }
                    page.Choices[f + 1] = $"'{Lists}'!${Xlsx.Column(at)}$1:${Xlsx.Column(at)}${field.Options.Length}";
                }
                if (field.Help.Length > 0) guide.Rows.Add([table.Name, field.Title, field.Help]);
            }
            for (int r = 0; r < rows.Count; r++)
            {
                string key = table.Key(rows[r]);
                page.Rows.Add([Cell(key, long.TryParse(key, out _)), .. table.Fields.Select((f, i) => f.BlankIsZero && values[r][i] == "0" ? null : Cell(values[r][i], f.Number))]);
                // 属性是 0 的不记，省地方
                memory.Rows.Add(["行", key, JsonSerializer.Serialize(table.Fields.Select((f, i) => (f, i)).Where(p => !(p.f.BlankIsZero && values[r][p.i] == "0")).ToDictionary(p => p.i.ToString(), p => values[r][p.i]), Json)]);
            }
            pages.Add(page);
        }
        for (int r = 0; r < choices.Max(c => c.Length); r++) lists.Rows.Add([.. choices.Select(c => r < c.Length ? (object?)c[r] : null)]);
        Xlsx.Write(path, [.. pages, guide, memory, lists]);
        return string.Join("，", tables.Select(t => $"{t.Name} {t.Rows().Count():N0} 行"));

        static object? Cell(string text, bool number) => text.Length == 0 ? null : !number ? text : long.TryParse(text, out long whole) && Math.Abs(whole) < 1L << 53 ? whole : text.Length < 16 && double.TryParse(text, System.Globalization.CultureInfo.InvariantCulture, out double value) ? value : text;
    }

    /// <summary>只对差别，不写。引擎要先读好数据库。</summary>
    private static Difference Compare(List<Table> tables, string path)
    {
        var sheets = Xlsx.Read(path);
        var changes = new List<Change>();
        var errors = new List<string>();
        var notes = new List<string>();
        var undoes = new Dictionary<Change, Action<object>>();
        var memory = ReadMemory(sheets, notes, out string stamp);
        if (!tables.Any(t => sheets.ContainsKey(t.Name))) throw new UserException("这个表格里没有「物品」「怪物」「技能」「升级经验」任何一页。要用这个工具导出的表格来改。");
        foreach (var table in tables)
        {
            if (!sheets.TryGetValue(table.Name, out var cells)) { notes.Add($"没有「{table.Name}」这一页，这次不管它"); continue; }
            int top = cells.FindIndex(row => row.GetValueOrDefault(0)?.Trim() == table.KeyTitle);
            if (top < 0) { errors.Add($"「{table.Name}」页的第一列找不到「{table.KeyTitle}」这个表头"); continue; }
            var columns = new Dictionary<Field, int>();
            foreach (var (at, title) in cells[top].Where(c => c.Key > 0 && c.Value.Trim().Length > 0))
                if (table.Find(title.Trim()) is not { } field) notes.Add($"「{table.Name}」页的「{title.Trim()}」列不认识，不管它");
                else if (!columns.TryAdd(field, at)) errors.Add($"「{table.Name}」页有两列都叫「{title.Trim()}」");
            var old = memory.GetValueOrDefault(table.Name);
            var known = table.ByKey();
            var twice = table.Rows().GroupBy(table.Key).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
            var seen = new HashSet<string>();
            for (int r = top + 1; r < cells.Count; r++)
            {
                var row = cells[r];
                if (row.Values.All(string.IsNullOrWhiteSpace)) continue;
                string where = $"「{table.Name}」页第 {r + 1} 行", key = row.GetValueOrDefault(0)?.Trim() ?? "";
                if (twice.Contains(key))
                {
                    if (seen.Add(key)) notes.Add($"数据库里有两行{table.KeyTitle}都是 {key}（{table.Call(known[key])}），分不清改哪一个，这两行都不管");
                    continue;
                }
                if (key.Length > 0 && !seen.Add(key)) { errors.Add($"{where}：{table.KeyTitle} {key} 前面已经有一行了。加新东西的话编号要空着"); continue; }
                if (key.Length == 0)
                {
                    if (table.Create == null) { errors.Add($"{where}：这一页不能加新的一行"); continue; }
                    string name = table.Find(Tables.Inner) is { } inner && columns.TryGetValue(inner, out int nameAt) ? row.GetValueOrDefault(nameAt)?.Trim() ?? "" : "";
                    if (table.Rows().FirstOrDefault(x => table.Find(Tables.Inner)!.Get(x) == name) is { } same && name.Length > 0 &&
                        columns.All(c => c.Key.Set == null || c.Key.Normal(row.GetValueOrDefault(c.Value) ?? "") is var text && (text.Length == 0 || text == c.Key.Get(same))))
                    {
                        notes.Add($"{where}：{name} 已经加过了，和表里一样，不再加");
                        continue;
                    }
                    try
                    {
                        object made = table.Create(name);
                        string index = table.Key(made);
                        changes.Add(new Change(table.Name, index, name, Tables.Inner, "", name, r + 1, "新加的") { IsNew = true });
                        foreach (var (field, at) in columns)
                        {
                            if (field.Set == null) continue;
                            string now = field.Get(made), text = Read(field, row.GetValueOrDefault(at) ?? "", now);
                            if (text != now) Try(table, made, field, now, text, r + 1, index, name, "新加的", true);
                        }
                    }
                    catch (UserException error) { errors.Add($"{where}：{error.Message}"); }
                    continue;
                }
                if (!known.TryGetValue(key, out object? target)) { errors.Add($"{where}：数据库里没有{table.KeyTitle} {key}。是不是用了别的服务端的表？"); continue; }
                string who = table.Call(target);
                var was = old?.GetValueOrDefault(key);
                foreach (var (field, at) in columns)
                {
                    string now = field.Get(target), text;
                    string? before = was == null ? null : was.GetValueOrDefault(field.Title) ?? (field.BlankIsZero ? "0" : null);
                    try { text = Read(field, row.GetValueOrDefault(at) ?? "", before ?? now); }
                    catch (UserException error) { errors.Add($"{where} {who} 的「{field.Title}」：{error.Message}"); continue; }
                    if (text == (before ?? now) || text == now) continue;
                    if (field.Set == null)
                    {
                        // 灰底的中文名列多半是顺手改的，提醒一声就行；内部名改了一定要说清楚
                        if (field.Title == Tables.Inner) errors.Add($"{where} {who}：内部名不能改（爆率和脚本都按它找）。表里写的是「{text}」，请改回「{now}」");
                        else notes.Add($"{where} {who} 的「{field.Title}」改了不算");
                        continue;
                    }
                    Try(table, target, field, now, text, r + 1, key, who, before != null && before != now ? $"导出以后在别处从 {Say(before)} 改成了 {Say(now)}" : "", false);
                }
            }

            void Try(Table t, object target, Field field, string now, string text, int line, string key, string who, string note, bool made)
            {
                try
                {
                    var undo = field.Keep(target);
                    field.Set!(target, text);
                    string read = field.Get(target);
                    if (read == now) { undo(target); return; } // 换了个写法，意思一样，数据库里原来怎么存的还怎么存
                    var change = new Change(t.Name, key, who, field.Title, now, read, line, note) { IsNew = made };
                    changes.Add(change);
                    undoes[change] = undo;
                }
                catch (UserException error) { errors.Add($"「{t.Name}」页第 {line} 行 {who} 的「{field.Title}」：{error.Message}"); }
            }
        }
        Pairs(tables, changes, notes);
        return new Difference(changes, errors, notes, stamp) { Undo = undoes };

        static string Read(Field field, string text, string otherwise)
        {
            text = field.Normal(text);
            if (text.Length > 0 || !field.Number && field.Options.Length == 0) return text;
            return field.Number || field.Options.Length > 0 ? otherwise : text; // 数字和选项空着，当作没改
        }
    }

    private static string Say(string text) => text.Length == 0 ? "空" : text;

    /// <summary>改完以后下限比上限大的，引擎会按上限算，多半是手误，提醒一声。</summary>
    private static void Pairs(List<Table> tables, List<Change> changes, List<string> notes)
    {
        foreach (var table in tables.Where(t => t.Name is "物品" or "怪物"))
        {
            var touched = changes.Where(c => c.Table == table.Name && (c.Field.EndsWith("上限") || c.Field.EndsWith("下限"))).Select(c => (c.Key, Kind: c.Field[..^2])).ToHashSet();
            if (touched.Count == 0) continue;
            var rows = table.ByKey();
            foreach (var (key, kind) in touched)
                if (table.Find(kind + "下限") is { } low && table.Find(kind + "上限") is { } high && long.Parse(low.Get(rows[key])) > long.Parse(high.Get(rows[key])))
                    notes.Add($"「{table.Name}」{table.Call(rows[key])}：{kind}下限比上限还大，请看看是不是填错了");
        }
    }

    private static Dictionary<string, Dictionary<string, Dictionary<string, string>>> ReadMemory(Dictionary<string, List<Dictionary<int, string>>> sheets, List<string> notes, out string stamp)
    {
        stamp = "";
        var result = new Dictionary<string, Dictionary<string, Dictionary<string, string>>>();
        if (!sheets.TryGetValue(Memory, out var cells) || cells.Count == 0 || cells[0].GetValueOrDefault(0) != "雄哥数值表")
        {
            notes.Add("表格里没有底稿那一页，只能直接和现在的数据库比。导出以后在别处改过的数，会被表格里的旧数盖回去，请看仔细");
            return result;
        }
        stamp = cells[0].GetValueOrDefault(2) ?? "";
        string[] titles = [];
        Dictionary<string, Dictionary<string, string>> table = [];
        try
        {
            foreach (var row in cells.Skip(1))
            {
                string text = row.GetValueOrDefault(2) ?? "";
                if (row.GetValueOrDefault(0) == "表") { titles = JsonSerializer.Deserialize<string[]>(text)!; result[row[1]] = table = []; }
                else if (row.GetValueOrDefault(0) == "行") table[row[1]] = JsonSerializer.Deserialize<Dictionary<string, string>>(text)!.ToDictionary(p => titles[int.Parse(p.Key)], p => p.Value);
            }
        }
        catch (Exception error) when (error is JsonException or FormatException or KeyNotFoundException or IndexOutOfRangeException or ArgumentException) { throw new UserException("底稿那一页被改坏了，请重新导出一份再改。"); }
        return result;
    }

    /// <summary>看差别，不写。</summary>
    public static Difference Preview(string server, string path)
    {
        EngineHost.Start(server);
        var difference = Compare(Tables.All(), path);
        CheckFormat(difference.Notes, false);
        return difference;
    }

    private static void CheckFormat(List<string>? notes, bool strict)
    {
        // 自定义版本号只管角色存档的格式，数据库里的内容不受它影响，老一点也能写
        if (Envir.LoadVersion == Envir.Version && Envir.LoadCustomVersion <= Envir.CustomVersion) return;
        string text = $"这个数据库的格式和工具对不上（数据库 {Envir.LoadVersion}，工具 {Envir.Version}）。数据库老就先用新的服务端打开存一次；工具老就双击「编译.cmd」重新编译。";
        if (strict) throw new UserException(text + "什么都没写。");
        notes!.Add(text + "现在只能看，不能写");
    }

    /// <summary>
    /// 写进去。写之前核对三遍：引擎重新读出来的每一格都和想要的一样；把改动退掉再存，和没改过的一个字节不差；写完的文件和算好的一样。
    /// expected 是预览时看到的改动，对不上就不写。
    /// </summary>
    public static (Backup? Backup, Difference Difference) Apply(string server, string path, IReadOnlyList<Change>? expected = null)
    {
        ServerFolder.MustBeClosed(server);
        var (database, exp) = EngineHost.Start(server);
        CheckFormat(null, true);
        var levels = Settings.ExperienceList.ToList();
        var before = Picture(Tables.All());
        byte[] plain = EngineHost.Save();
        EngineHost.Load(plain);
        var (items, monsters) = (Envir.Main.ItemIndex, Envir.Main.MonsterIndex);

        var difference = Compare(Tables.All(), path);
        if (difference.Errors.Count > 0) throw new UserException("表格里有填错的，什么都没写：\n" + string.Join("\n", difference.Errors.Take(20)));
        if (expected != null && !expected.SequenceEqual(difference.Changes)) throw new UserException("和刚才看到的差别不一样了，表格或者数据库在中间被改过。重新点「看差别」，什么都没写。");
        if (difference.Changes.Count == 0) return (null, difference);

        var wanted = before.ToDictionary(p => p.Key, p => p.Value);
        foreach (var change in difference.Changes.Where(c => c.IsNew && c.Field == Tables.Inner))
        {
            var table = Tables.All().First(t => t.Name == change.Table);
            object row = table.ByKey()[change.Key];
            foreach (var field in table.Fields) wanted[(change.Table, change.Key, field.Title)] = field.Get(row);
        }
        foreach (var change in difference.Changes) wanted[(change.Table, change.Key, change.Field)] = change.New;

        var files = new Dictionary<string, byte[]?>();
        var levelChanges = difference.Changes.Where(c => c.Table == "升级经验").ToDictionary(c => int.Parse(c.Key), c => long.Parse(c.New));
        if (difference.Changes.Any(c => c.Table != "升级经验"))
        {
            byte[] made = EngineHost.Save();
            EngineHost.Load(made);
            files[EngineHost.Database] = made;
        }
        if (levelChanges.Count > 0)
        {
            byte[] made = ExpFile.With(exp, levels, levelChanges);
            EngineHost.ReadExp(made);
            files["Configs/" + ExpFile.Name] = made;
        }
        var after = Picture(Tables.All());
        var wrong = after.Keys.Union(wanted.Keys).Where(k => after.GetValueOrDefault(k) != wanted.GetValueOrDefault(k)).ToList();
        if (wrong.Count > 0) throw new UserException($"引擎重新读出来，有 {wrong.Count} 格和想要的不一样，所以没有写。比如「{wrong[0].Item1}」{wrong[0].Item2} 的「{wrong[0].Item3}」：想要 {wanted.GetValueOrDefault(wrong[0])}，读出来 {after.GetValueOrDefault(wrong[0])}。把这句话发给 Claude。");

        // 把改动退掉再存一遍，应该和没改过的一模一样，说明别的东西一点没碰
        if (files.ContainsKey(EngineHost.Database))
        {
            var tables = Tables.All().ToDictionary(t => t.Name, t => (Table: t, Rows: t.ByKey()));
            foreach (var change in difference.Changes.Where(c => c.Table != "升级经验").Reverse())
            {
                var (table, rows) = tables[change.Table];
                object row = rows[change.Key];
                if (!change.IsNew) difference.Undo[change](row);
                else if (change.Field == Tables.Inner) table.Remove!(row);
            }
            (Envir.Main.ItemIndex, Envir.Main.MonsterIndex) = (items, monsters);
            if (!EngineHost.Save().AsSpan().SequenceEqual(plain)) throw new UserException("核对时发现除了要改的格子，数据库里还有别的地方会变，所以没有写。把这句话发给 Claude。");
        }

        var backup = Store.Write(server, Title(difference.Changes), files, new Dictionary<string, byte[]> { [EngineHost.Database] = database, ["Configs/" + ExpFile.Name] = exp });
        return (backup, difference);
    }

    private static string Title(List<Change> changes)
    {
        int cells = changes.Count(c => !c.IsNew), rows = changes.Count(c => c.IsNew && c.Field == Tables.Inner);
        var first = changes[0];
        return string.Join("，", new[] { cells > 0 ? $"改了 {cells} 格" : "", rows > 0 ? $"加了 {rows} 行" : "" }.Where(t => t.Length > 0))
            + (changes.Count == 1 ? $"：{first.Who} {first.Field} {Say(first.Old)} → {Say(first.New)}" : $"：{string.Join("、", changes.Select(c => c.Who).Distinct().Take(3))}{(changes.Select(c => c.Who).Distinct().Skip(3).Any() ? " 等" : "")}");
    }

    private static Dictionary<(string, string, string), string> Picture(List<Table> tables) =>
        tables.SelectMany(t => t.ByKey().SelectMany(row => t.Fields.Select(f => ((t.Name, row.Key, f.Title), f.Get(row.Value))))).ToDictionary(p => p.Item1, p => p.Item2);
}
