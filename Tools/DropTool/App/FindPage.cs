// SPDX-License-Identifier: GPL-3.0-only
using Server.MirDatabase;

namespace DropTool.App;

/// <summary>查：一件物品在哪些怪身上爆；一只怪爆什么。查到的可以直接改。</summary>
internal sealed partial class MainForm
{
    private sealed record Entry(string Text, string Extra, ItemInfo? Item, MonsterInfo? Monster);
    private sealed record Found(DropNode Node, DropTable Table, double PerKill, string Where, string Maps);

    private readonly RadioButton _byItem = new() { Text = "查物品", Checked = true, AutoSize = true }, _byMonster = new() { Text = "查怪物", AutoSize = true };
    private readonly TextBox _search = new() { Dock = DockStyle.Fill, PlaceholderText = "打几个字就行" };
    private readonly Label _about = new() { AutoSize = true, Margin = new Padding(3, 6, 3, 6) };
    private Grid<Entry> _names = null!;
    private Grid<Found> _found = null!;
    private Entry? _current;

    private Control FindPage()
    {
        _names = new Grid<Entry>(("名字", 170, n => n.Text, null), ("", 70, n => n.Extra, null)) { MultiSelect = false };
        _found = new Grid<Found>(
            ("在哪", 170, f => f.Where, null), ("爆率写法", 150, f => f.Node.Odds, f => f.Node.Chance), ("实际大约", 170, f => f.Node.Top.Quest ? "接了任务才掉" : f.Table.Kind == TableKind.Monster ? f.Node.Say(f.PerKill) : "", f => -f.PerKill),
            ("在哪些地图刷", 205, f => f.Maps, null), ("文件", 155, f => $"{f.Node.File} 第 {f.Node.Line + 1} 行", null));
        _names.SelectedIndexChanged += (_, _) => { if (_names.Picked.FirstOrDefault() is { } name && name != _current) { _current = name; ShowFound(); } };
        _search.TextChanged += (_, _) => FillNames();
        _byItem.CheckedChanged += (_, _) => FillNames();
        // 双击换个方向查：物品 → 爆它的怪 → 这只怪还爆什么
        _found.Chosen += f => { if (f.Table.Monsters.Count > 0 && _byItem.Checked) Go(f.Table.Monsters[0]); else if (f.Node.Item != null) Go(f.Node.Item); };

        var left = Ui.Stack(_names, Ui.Row(_byItem, _byMonster), _search, _names);
        var buttons = Ui.Row(
            Ui.Button("改选中的…", (_, _) => EditFound(EditKind.更容易爆, EditKind.更难爆, EditKind.几率改成, EditKind.换成别的物品, EditKind.停掉不爆), true),
            Ui.Button("改它所在的组…", (_, _) => EditGroup()), Ui.Button("加一行…", (_, _) => AddLine()),
            Ui.Button("模拟这只怪", (_, _) => { if (TheMonster() is { } monster) GoSimulate(monster); else Say("先在表里点一行怪物。"); }),
            Ui.Button("打开文件", (_, _) => { if ((_found.Picked.FirstOrDefault() ?? _found.Rows.FirstOrDefault()) is { } f) OpenFile(Path.Combine(_world!.DropsFolder, f.Node.File)); }),
            Ui.Note("双击一行换个方向查"));
        var right = Ui.Stack(_found, _about, _found, buttons);
        _about.WrapIn(right);
        var split = new SplitContainer { Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel1, Size = new Size(1000, 500), SplitterDistance = 270 };
        split.Panel1.Controls.Add(left);
        split.Panel2.Controls.Add(right);
        return split;
    }

    private void FillNames()
    {
        if (_world == null) return;
        var all = _byItem.Checked
            ? _world.Items.Select(i => new Entry(Names.Item(i), Names.Type(i.Type), i, null))
            : _world.Monsters.Select(m => new Entry(Names.Monster(m), m.IsBoss ? "首领" : $"{m.Level} 级", null, m));
        _names.Show(all.Where(n => Filter.Has(n.Text, _search.Text)));
        var same = _names.Rows.FirstOrDefault(n => _current != null && n.Item == _current.Item && n.Monster == _current.Monster) ?? _names.Rows.FirstOrDefault();
        _current = same;
        if (same != null) _names.Pick(same);
        ShowFound();
    }

    private void Go(ItemInfo item) => Go(true, Names.Item(item), n => n.Item == item);
    private void Go(MonsterInfo monster) => Go(false, Names.Monster(monster), n => n.Monster == monster);
    private void Go(bool item, string text, Func<Entry, bool> wanted)
    {
        _search.Text = "";
        (item ? _byItem : _byMonster).Checked = true;
        _tabs.SelectedIndex = 0;
        if (_names.Rows.FirstOrDefault(wanted) is not { } name) return;
        _current = name;
        _names.Pick(name);
        ShowFound();
    }

    private string MapsOf(IEnumerable<MonsterInfo> monsters)
    {
        var spawns = monsters.SelectMany(m => _world!.Spawns.GetValueOrDefault(m) ?? []).GroupBy(s => s.Map).Select(g => (g.Key, Count: g.Sum(s => s.Count))).OrderByDescending(s => s.Count).ToList();
        if (spawns.Count == 0) return monsters.Any(_world!.InScripts) ? "地图没刷，脚本里提到了" : "没有刷";
        return string.Join("、", spawns.Take(6).Select(s => $"{Names.Map(s.Key)}×{s.Count}" +
            (_world!.MapRules.TryGetValue(s.Key.FileName, out var rule) && rule.DropPercent != 100 ? $" 爆率{rule.DropPercent}%" : "") + (s.Key.NoDropMonster ? " 禁止掉落" : ""))) + (spawns.Count > 6 ? $" 等 {spawns.Count} 张" : "");
    }

    private void ShowFound()
    {
        if (_world == null) return;
        _found.Columns[0].Text = _byItem.Checked ? "在哪" : "爆什么";
        _found.Columns[3].Text = _byItem.Checked ? "在哪些地图刷" : "哪一类";
        if (_current is { Monster: { } monster })
        {
            var odd = (_world.Spawns.GetValueOrDefault(monster) ?? []).Where(s => _world.MapRules.TryGetValue(s.Map.FileName, out var rule) && rule.DropPercent != 100).ToList();
            var table = _world.TableOf(monster);
            if (table != null) table = _world.Tables.First(t => t.File == table.File);
            var odds = table == null ? [] : Odds.PerKill(table.Nodes, Rates.For(table, monster));
            _found.Show(odds.Select(o => new Found(o.Key, table!, o.Value, o.Key.Kind, o.Key.Item is { } i ? Names.Type(i.Type) + (i.RequiredType == RequiredType.Level && i.RequiredAmount > 1 ? $"，{i.RequiredAmount} 级" : "") : "")).OrderByDescending(f => f.PerKill));
            int bad = table?.Bad.Count ?? 0;
            _about.Text = $"{Names.Monster(monster)}　{monster.Level} 级{(monster.IsBoss ? "，首领" : "")}{(World.IsHarvest(monster) ? "，要挖尸体才有东西" : "")}\n刷在：{MapsOf([monster])}\n爆率文件：{(table == null ? "还没有" : table.File)}"
                + (table is { Monsters.Count: > 1 } ? $"（{table.Monsters.Count} 只怪共用：{table.Title}）" : "") + (bad > 0 ? $"　有 {bad} 行引擎读不了，在「检查」里看" : "")
                + (odd.Count > 0 ? "\n有的地图单独设了爆率。要算那张地图上的，把上面的「地图爆率」改成那个数，再点「按这个算」。" : "");
        }
        else if (_current is { Item: { } item })
        {
            var rows = new List<Found>();
            foreach (var table in _world.Tables.Where(t => t.Leaves.Any(l => l.Item == item)))
                foreach (var (node, odds) in Odds.PerKill(table.Nodes, Rates.For(table)).Where(o => o.Key.Item == item))
                    rows.Add(new Found(node, table, odds, table.Title + (node.Level > 0 ? $" {node.Level} 级" : ""), table.Kind == TableKind.Monster ? MapsOf(table.Monsters) : ""));
            _found.Show(rows.OrderByDescending(r => r.Table.Kind == TableKind.Monster).ThenByDescending(r => r.PerKill));
            _about.Text = $"{Names.Item(item)}　{Names.Type(item.Type)}{(item.RequiredType == RequiredType.Level ? $"，{item.RequiredAmount} 级" : "")}，{Names.Grade(item.Grade)}"
                + (_world.Limits.TryGetValue(item.Name, out int limit) ? $"，每天最多爆 {limit} 件" : "")
                + (rows.Count == 0 ? "\n没有任何怪爆它。" : $"\n{rows.Count} 处会爆，最容易的在上面。");
        }
        else { _found.Show([]); _about.Text = "没有找到。"; }
    }

    private MonsterInfo? TheMonster() => _current?.Monster ?? _found.Picked.FirstOrDefault()?.Table.Monsters.FirstOrDefault();

    private void EditFound(params EditKind[] kinds)
    {
        var picked = _found.Picked;
        if (picked.Count == 0) { Say("先在表里点一行。按住 Ctrl 可以多选。"); return; }
        Ask(picked.Select(p => p.Node).ToList(), picked.Count == 1 ? $"{picked[0].Table.Title}：{picked[0].Node.Kind}，现在 {picked[0].Node.Odds}" + (picked[0].Node.Page is { } page ? $"，中了还要过脚本页 [{page.Page}]" : "") : $"选中的 {picked.Count} 行", kinds);
    }

    private void EditGroup()
    {
        var groups = _found.Picked.Where(p => p.Node.Parent != null).Select(p => p.Node.Parent!).Distinct().ToList();
        if (groups.Count == 0) { Say("选中的这一行不在组里。"); return; }
        Ask(groups, "整个组一起变，现在 " + groups[0].Odds, EditKind.更容易爆, EditKind.更难爆, EditKind.几率改成, EditKind.停掉不爆);
    }

    private void Ask(List<DropNode> nodes, string about, params EditKind[] kinds)
    {
        using var dialog = new EditDialog(_world!, Font, about, kinds);
        if (dialog.ShowDialog(this) == DialogResult.OK) Offer(() => Planner.Change(_world!, nodes, dialog.Result, Rates));
    }

    private void AddLine()
    {
        if (TheMonster() is not { } monster) { Say("先选一只怪。"); return; }
        using var dialog = new EditDialog(_world!, Font, "给 " + Names.Monster(monster) + " 加一行", [EditKind.加一行]);
        if (dialog.ShowDialog(this) == DialogResult.OK) Offer(() => Planner.AddTo(_world!, [monster], dialog.Result, Rates));
    }
}
