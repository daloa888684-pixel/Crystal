// SPDX-License-Identifier: GPL-3.0-only
using System.Text;
using Server.MirDatabase;

namespace DropTool.App;

/// <summary>批量改、模拟、检查、退回四页。</summary>
internal sealed partial class MainForm
{
    // ---------------- 批量改 ----------------

    private readonly TextBox _fItem = Ui.Box(170, "空着就是全部"), _fMonster = Ui.Box(170, "空着就是全部"), _fMap = Ui.Box(150, "空着就是全部");
    private readonly CheckBox _fWhole = new() { Text = "名字要一模一样", AutoSize = true, Margin = new Padding(6, 6, 3, 3) };
    private readonly ComboBox _fType = Ui.Pick(110, "全部"), _fGrade = Ui.Pick(80, "全部"), _fBoss = Ui.Pick(110, "全部", "只要首领", "不要首领"), _fPaged = Ui.Pick(90, "全部", "只要带的", "不要带的"), _eKind = Ui.Pick(140, Enum.GetValues<EditKind>().Cast<object>().ToArray());
    private readonly NumericUpDown _fItemLow = Ui.Number(0, 0, 255, 60), _fItemHigh = Ui.Number(255, 0, 255, 60), _fLow = Ui.Number(0, 0, 65535, 70), _fHigh = Ui.Number(65535, 0, 65535, 70),
        _fChanceLow = Ui.Number(1, 0, 99_999_999, 100), _fChanceHigh = Ui.Number(99_999_999, 0, 99_999_999, 100), _eNumber = Ui.Number(2, 0.01M, int.MaxValue, 130, 2);
    private readonly ItemBox _eItem = new(null) { Width = 240 };
    private readonly CheckBox _eQuest = new() { Text = "接了任务的人才掉", AutoSize = true, Margin = new Padding(6, 6, 3, 3) };
    private readonly Label _eUnit = Ui.Label(""), _matched = new() { AutoSize = true, Margin = new Padding(3, 10, 3, 6) };
    private Grid<Found> _batch = null!;
    private Control _which = null!;

    private Control BatchPage()
    {
        foreach (var type in Enum.GetValues<ItemType>()) if (Names.Type(type) != type.ToString() || type == ItemType.Nothing) _fType.Items.Add(new Choice<ItemType>(Names.Type(type), type));
        foreach (var grade in Enum.GetValues<ItemGrade>()) _fGrade.Items.Add(new Choice<ItemGrade>(Names.Grade(grade), grade));
        _batch = new Grid<Found>(("在哪", 230, f => f.Where, null), ("物品", 230, f => f.Node.Kind, null), ("爆率写法", 170, f => f.Node.Odds, f => f.Node.Chance), ("实际大约", 170, f => f.Table.Kind == TableKind.Monster ? f.Node.Say(f.PerKill) : "", f => -f.PerKill),
            ("文件", 260, f => f.Node == Nothing ? f.Table.File : $"{f.Node.File} 第 {f.Node.Line + 1} 行", null));

        _which = Ui.Row(Ui.Label("哪些东西：名字带"), _fItem, _fWhole, Ui.Label("类型"), _fType, Ui.Label("等级"), _fItemLow, Ui.Label("到"), _fItemHigh, Ui.Label("品质"), _fGrade, Ui.Label("脚本页"), _fPaged);
        var chance = Ui.Row(Ui.Label("现在是 1/"), _fChanceLow, Ui.Label("到 1/"), _fChanceHigh, Ui.Note("只改这个范围里的。1/1 到 1/50 就是现在比较容易爆的，组里的按「组 × 自己」算"));
        var monsters = Ui.Row(Ui.Label("哪些怪：名字带"), _fMonster, Ui.Label("等级"), _fLow, Ui.Label("到"), _fHigh, _fBoss, Ui.Label("刷在地图"), _fMap);
        var numbers = Ui.Row(Ui.Label("数字"), _eNumber, _eUnit);
        var items = Ui.Row(Ui.Label("物品"), _eItem);
        var what = Ui.Row(Ui.Label("怎么改："), _eKind, items, numbers, _eQuest);
        foreach (Control inner in new Control[] { numbers, items }) inner.Dock = DockStyle.None;
        var go = Ui.Row(Ui.Button("看看符合的", (_, _) => ShowMatched()), Ui.Button("看看会怎么变…", (_, _) => Offer(() => Planner.Batch(_world!, TheFilter(), TheEdit(), Rates)), true), Ui.Note("还不会写文件，下一步能看到每一行的对照"));
        void Arrange()
        {
            var kind = (EditKind)_eKind.SelectedItem!;
            EditDialog.Arrange(kind, numbers, _eNumber, _eUnit, items, _eQuest);
            _which.Enabled = chance.Enabled = kind != EditKind.加一行;
        }
        _eKind.SelectedIndexChanged += (_, _) => Arrange();
        Arrange();
        var page = Ui.Stack(_batch, _which, chance, monsters, what, go, _matched, _batch);
        _matched.WrapIn(page);
        return page;
    }

    private sealed record Choice<T>(string Text, T Value) { public override string ToString() => Text; }

    private Filter TheFilter() => new()
    {
        Item = _fItem.Text.Trim(), WholeName = _fWhole.Checked, Type = (_fType.SelectedItem as Choice<ItemType>)?.Value, Grade = (_fGrade.SelectedItem as Choice<ItemGrade>)?.Value,
        MinItemLevel = _fItemLow.Value > 0 ? (int)_fItemLow.Value : null, MaxItemLevel = _fItemHigh.Value < 255 ? (int)_fItemHigh.Value : null,
        Monster = _fMonster.Text.Trim(), Map = _fMap.Text.Trim(), Boss = _fBoss.SelectedIndex switch { 1 => true, 2 => false, _ => null }, Paged = _fPaged.SelectedIndex switch { 1 => true, 2 => false, _ => null },
        MinMonsterLevel = _fLow.Value > 0 ? (int)_fLow.Value : null, MaxMonsterLevel = _fHigh.Value < 65535 ? (int)_fHigh.Value : null,
        MinChance = _fChanceLow.Value > 1 ? (int)_fChanceLow.Value : null, MaxChance = _fChanceHigh.Value < _fChanceHigh.Maximum ? (int)_fChanceHigh.Value : null,
    };
    private Edit TheEdit() => new((EditKind)_eKind.SelectedItem!, (double)_eNumber.Value, _eItem.Text.Trim(), _eQuest.Checked);
    private static readonly DropNode Nothing = new() { File = "", Line = 0, Text = "", Chance = 0 };

    private void FillBatch()
    {
        _eItem.Use(_world);
        _batch.Show([]);
        _matched.Text = "";
    }

    private void ShowMatched()
    {
        var filter = TheFilter();
        var world = _world!;
        bool adding = (EditKind)_eKind.SelectedItem! == EditKind.加一行;
        var rows = new List<Found>();
        foreach (var table in world.Tables)
        {
            if (table.Kind == TableKind.Monster ? !table.Monsters.Any(m => filter.Matches(world, m)) : adding || !filter.AnyMonster || filter.Item.Length == 0) continue;
            if (adding) { rows.Add(new(Nothing, table, 0, table.Title, "")); continue; }
            foreach (var (node, odds) in Odds.PerKill(table.Nodes, Rates.For(table)).Where(o => filter.Matches(o.Key))) rows.Add(new(node, table, odds, table.Title, ""));
        }
        _batch.Show(rows);
        _matched.Text = adding ? $"符合的有 {rows.Count:N0} 个爆率文件，每个加一行。" : $"符合的有 {rows.Count:N0} 行。" + (filter.Item.Length == 0 ? "宝箱、钓鱼、火龙、脚本用的爆率要写上物品名才会一起改。" : "");
    }

    // ---------------- 模拟 ----------------

    private readonly ComboBox _sMonster = new() { Width = 260, DropDownStyle = ComboBoxStyle.DropDown, AutoCompleteMode = AutoCompleteMode.SuggestAppend, AutoCompleteSource = AutoCompleteSource.ListItems, Anchor = AnchorStyles.Left };
    private readonly NumericUpDown _sKills = Ui.Number(10000, 1, 10_000_000, 110);
    private readonly CheckBox _sLimits = new() { Text = "算上每日限爆（当成一天之内杀的）", AutoSize = true, Margin = new Padding(8, 6, 3, 3) };
    private readonly CheckBox _sAllow = new() { Text = "要看脚本的当成放行", Checked = true, AutoSize = true, Margin = new Padding(8, 6, 3, 3) };
    private readonly Label _sResult = new() { AutoSize = true, Margin = new Padding(3, 8, 3, 8) };
    private Button _sGo = null!;
    private Grid<SimRow> _sRows = null!;
    private CancellationTokenSource? _stop;

    private Control SimulatePage()
    {
        _sRows = new Grid<SimRow>(("物品", 280, r => r.Name + (r.Quest ? "　（接了任务才有）" : "") + PageWords(r.Page), null), ("这次掉了", 100, r => r.Got.ToString("N0"), r => r.Got), ("平均应该掉", 110, r => double.IsNaN(r.Expected) ? "几条抢名额" : r.Expected.ToString(r.Expected < 100 ? "0.##" : "N0"), r => r.Expected),
            ("平均多少只中 1 次", 140, r => Odds.Plain(r.PerKill).Replace("出 1 件", "中 1 次"), r => -r.PerKill), ("杀这么多九成能见到", 150, r => Odds.KillsFor90(r.PerKill) is var kills && double.IsInfinity(kills) ? "" : $"{kills:N0} 只", r => -r.PerKill),
            ("被限爆挡掉", 100, r => r.Blocked > 0 ? r.Blocked.ToString("N0") : "", r => r.Blocked), ("脚本没放行", 100, r => r.Refused > 0 ? r.Refused.ToString("N0") : "", r => r.Refused));
        _sGo = Ui.Button("开杀", async (_, _) => await SimulateAsync(), true);
        var page = Ui.Stack(_sRows, Ui.Row(Ui.Label("怪物"), _sMonster, Ui.Label("杀"), _sKills, Ui.Label("只"), _sLimits, _sAllow, _sGo), _sResult, _sRows);
        _sResult.WrapIn(page);
        return page;
    }

    private static string PageWords(PageRule? page) => page?.Gate switch
    {
        null or Gate.总是放行 => "",
        Gate.限量 => $"　（{page.Words.TrimStart('，')}）",
        Gate.看脚本 => $"　（要看脚本 [{page.Page}]）",
        _ => $"　（[{page.Page}] 不放行）",
    };

    private void FillSimulate()
    {
        string old = _sMonster.Text;
        _sMonster.BeginUpdate();
        _sMonster.Items.Clear();
        _sMonster.Items.AddRange(_world!.Monsters.Where(m => _world.TableOf(m) != null).Select(m => (object)new Choice<MonsterInfo>(Names.Monster(m), m)).ToArray());
        _sMonster.EndUpdate();
        _sMonster.Text = old;
        _sRows.Show([]);
        _sResult.Text = "几率按窗口上面那一排倍率算。抽不抽中用的是引擎自己的代码。";
    }

    private void GoSimulate(MonsterInfo monster)
    {
        _tabs.SelectedIndex = 2;
        _sMonster.Text = Names.Monster(monster);
        _ = SimulateAsync();
    }

    private async Task SimulateAsync()
    {
        if (_stop != null) { _stop.Cancel(); return; }
        var world = _world!;
        var monster = world.Monsters.FirstOrDefault(m => Names.Monster(m).Equals(_sMonster.Text.Trim(), StringComparison.OrdinalIgnoreCase) || m.Name.Equals(_sMonster.Text.Trim(), StringComparison.OrdinalIgnoreCase));
        if (monster == null || world.TableOf(monster) is not { } table) { _sResult.Text = monster == null ? "没有这只怪，从下拉里选一只。" : "这只怪还没有爆率文件。"; return; }
        int kills = (int)_sKills.Value;
        var rates = Rates.For(table, monster);
        var limits = _sLimits.Checked ? world.Limits : null;
        bool allow = _sAllow.Checked;
        _stop = new CancellationTokenSource();
        _sGo.Text = "停下";
        try
        {
            var progress = new Progress<int>(n => { if (_stop != null) _sResult.Text = $"杀了 {n:N0} 只…"; });
            var stop = _stop.Token;
            int step = Math.Max(1024, kills / 50 / 1024 * 1024);
            var result = await Task.Run(() => Simulator.Run(table, kills, rates, limits, n => { if (n % step == 0) ((IProgress<int>)progress).Report(n); }, stop, allow), stop);
            _sRows.Show(result.Rows);
            long items = result.Rows.Where(r => !r.Quest).Sum(r => r.Got);
            _sResult.Text = $"杀了 {kills:N0} 只{Names.Monster(monster)}，掉了 {items:N0} 件东西" + (result.Gold > 0 || result.ExpectedGold > 0 ? $"，金币 {result.Gold:N0}（平均每只 {result.ExpectedGold / kills:N0}）" : rates.Harvest ? "（要挖尸体，引擎不给金币）" : "") + "。"
                + (result.Rows.Any(r => r.Page is { Gate: Gate.限量 }) ? "\n限量的从 0 件数起，只算这一只怪的。别的怪也用同一页的话，名额是大家一起用。" : "")
                + (result.Rows.Any(r => r.Page is { Gate: Gate.看脚本 }) ? $"\n有的东西掉不掉要看脚本里的条件，工具不猜，这次当成{(allow ? "都放行" : "都不放行")}。" : "");
        }
        catch (OperationCanceledException) { _sResult.Text = "停下了。"; }
        catch (UserException error) { _sResult.Text = error.Message; }
        finally { _stop.Dispose(); _stop = null; _sGo.Text = "开杀"; }
    }

    // ---------------- 检查 ----------------

    private readonly ComboBox _cKind = Ui.Pick(180, "全部");
    private readonly NumericUpDown _cLevel = Ui.Number(40, 0, 255, 60), _cOdds = Ui.Number(50, 1, 1_000_000, 80), _cTimes = Ui.Number(10, 2, 10000, 70);
    private Grid<Issue> _check = null!;
    private List<Issue> _issues = [];

    private Control CheckPage()
    {
        _check = new Grid<Issue>(("要不要紧", 70, i => i.Level.ToString(), i => i.Level), ("哪一类", 100, i => i.Kind, null), ("说明", 360, i => i.Message, null), ("那一行写的", 180, i => i.Text.Trim(' ').Replace("\t", "［Tab］"), null),
            ("用到它的", 170, i => i.Who, null), ("文件", 200, i => i.File + (i.Line >= 0 ? $" 第 {i.Line + 1} 行" : ""), null))
        { Colour = i => i.Level <= Level.必须改 ? Color.Firebrick : i.Level == Level.建议改 ? Ui.Orange : null };
        _cKind.SelectedIndexChanged += (_, _) => ShowIssues();
        _check.Chosen += i => { if (i.File.Length > 0) OpenFile(Path.Combine(_world!.DropsFolder, i.File)); };
        return Ui.Stack(_check,
            Ui.Row(Ui.Label("只看"), _cKind, Ui.Button("能自动改的改好…", (_, _) => Offer(() => Planner.Fix(_world!, Rates)), true), Ui.Button("保存成文本…", (_, _) => SaveReport()), Ui.Note("双击打开那个文件")),
            Ui.Row(Ui.Label("几率太高怎么算："), _cLevel, Ui.Label("级以上的装备，普通怪不到"), _cOdds, Ui.Label("只就出，或者比别的怪容易"), _cTimes, Ui.Label("倍"), Ui.Button("重新检查", (_, _) => RunCheck())), _check);
    }

    private void RunCheck()
    {
        if (_world == null) return;
        _issues = Checker.Run(_world, new HighOdds((int)_cLevel.Value, (int)_cOdds.Value, (int)_cTimes.Value), Rates);
        string old = (_cKind.SelectedItem as Choice<string>)?.Value ?? "";
        _cKind.Items.Clear();
        _cKind.Items.Add($"全部（{_issues.Count}）");
        foreach (var kind in _issues.GroupBy(i => i.Kind)) _cKind.Items.Add(new Choice<string>($"{kind.Key}（{kind.Count()}）", kind.Key));
        _cKind.SelectedItem = _cKind.Items.OfType<Choice<string>>().FirstOrDefault(c => c.Value == old) ?? _cKind.Items[0];
        _tabs.TabPages[3].Text = _issues.Count(i => i.Level <= Level.必须改) is > 0 and var must ? $"检查（{must}）" : "检查";
    }

    private void ShowIssues() => _check.Show(_cKind.SelectedItem is Choice<string> kind ? _issues.Where(i => i.Kind == kind.Value) : _issues);

    private void SaveReport()
    {
        using var dialog = new SaveFileDialog { FileName = $"爆率检查_{DateTime.Now:yyyyMMdd_HHmm}.txt", Filter = "文本文件|*.txt", RestoreDirectory = true };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        File.WriteAllText(dialog.FileName, Checker.Report(_world!, _issues), new UTF8Encoding(true));
        OpenFile(dialog.FileName);
    }

    // ---------------- 退回 ----------------

    private Grid<Backup> _backups = null!;

    private Control UndoPage()
    {
        _backups = new Grid<Backup>(("什么时候", 150, b => b.Time.ToString("yyyy-MM-dd HH:mm:ss"), b => b.Time), ("改了什么", 420, b => b.Title, null), ("几个文件", 80, b => b.Files.Count.ToString(), b => b.Files.Count), ("备份在", 400, b => b.Folder, null)) { MultiSelect = false };
        var note = Ui.Note("每次写文件之前的样子都在这里。刚打开时已经替你选好最近一次还能退的，改了好几次就接着点，一次一次往回退。退回本身也会备份，退错了还能再退。");
        var page = Ui.Stack(_backups, note, _backups, Ui.Row(Ui.Button("退回到这次改之前", (_, _) => UndoPicked(), true),
            Ui.Button("打开备份文件夹", (_, _) => { if (_backups.Picked.FirstOrDefault() is { } b) OpenFile(b.Folder); })));
        note.WrapIn(page);
        return page;
    }

    private void FillBackups()
    {
        _backups.Show(Store.List(_world!));
        // 替用户选好最近一次还没退的：不是「退回」本身，而且文件还是那次改完的样子
        var next = _backups.Rows.Take(40).FirstOrDefault(b => !b.Title.StartsWith("退回") && Store.ChangedSince(_world!, b).Count == 0);
        if (next != null) _backups.Pick(next);
    }

    private void UndoPicked()
    {
        if (_backups.Picked.FirstOrDefault() is not { } backup) { Say(_backups.Rows.Count == 0 ? "还没有改过，没有可以退的。" : "先在表里点一行。"); return; }
        var changed = Store.ChangedSince(_world!, backup);
        string text = $"把 {backup.Files.Count} 个文件变回 {backup.Time:MM-dd HH:mm:ss} 改之前的样子？\n改动是：{backup.Title}"
            + (changed.Count > 0 ? $"\n\n注意：有 {changed.Count} 个文件在那之后又改过，退回会把后来的改动也去掉：\n{string.Join("\n", changed.Take(8))}" : "");
        if (MessageBox.Show(this, text, Program.Title, MessageBoxButtons.YesNo, changed.Count > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Question) != DialogResult.Yes) return;
        UndoNow(backup);
    }

    private void UndoNow(Backup backup)
    {
        try { Store.Undo(_world!, backup); }
        catch (Exception error) when (error is UserException or IOException or UnauthorizedAccessException) { Program.ShowError(this, error is UserException ? error : new UserException("没退成：" + error.Message)); return; }
        Recount();
        Say("退回好了。" + (_world!.IsRunning() ? "服务端开着，要重读爆率才生效。" : ""));
    }
}
