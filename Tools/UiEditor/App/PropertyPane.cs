// SPDX-License-Identifier: GPL-3.0-only
namespace UiEditor.App;

/// <summary>右边的属性栏。每一栏对应脚本里的一段；数字能填的范围现问引擎。</summary>
internal sealed class PropertyPane : Panel
{
    private readonly Session _session;
    private readonly TableLayoutPanel _table = new() { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, Padding = new Padding(6) };
    private readonly Label _title = new() { Dock = DockStyle.Top, AutoSize = false, Height = 30, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(6, 0, 0, 0) };
    private readonly ToolTip _tips = new();
    private readonly List<Action> _bind = [];
    private string _shape = "";
    private bool _binding;

    public Func<string, string?>? PickPicture;
    public Func<string, string?>? PickItem;

    public PropertyPane(Session session)
    {
        _session = session;
        AutoScroll = true;
        _title.Font = new Font(MainForm.UiFont, FontStyle.Bold);
        _table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        Controls.Add(_table);
        Controls.Add(_title);
        session.Changed += Rebuild;
    }

    private void Rebuild()
    {
        var window = _session.Window;
        var selected = _session.Selected;
        string shape = window == null ? "空" : selected.Count switch
        {
            0 => $"窗口 {window.Line} {window.Hud} {_session.Analysis.DefaultNpc}",
            1 => $"控件 {selected[0].Line} {selected[0].Command} " + string.Join(',', selected[0].Tokens.Select(t => int.TryParse(t, out _))),
            _ => $"多选 {selected.Count}"
        };
        if (shape != _shape)
        {
            // 正在输入框里打字时失去焦点会触发保存，那时候不能把输入框拆掉
            _shape = shape;
            SuspendLayout();
            _table.SuspendLayout();
            _bind.Clear();
            var old = _table.Controls.Cast<Control>().ToArray();
            _table.Controls.Clear();
            _table.RowCount = 0;
            BeginInvokeSafe(() => { foreach (var control in old) control.Dispose(); });
            if (window != null && selected.Count == 0) BuildWindow();
            else if (selected.Count == 1) BuildControl(selected[0].Command);
            else if (selected.Count > 1) Note($"选中了 {selected.Count} 个控件。\n可以一起拖，或者用上面的「对齐」。\n方向键一次挪 1，按住 Shift 一次挪 10。");
            _table.ResumeLayout();
            ResumeLayout();
        }
        _title.Text = window == null ? "没有窗口" : selected.Count switch
        {
            0 => window.Hud ? "常驻窗口" : "窗口",
            1 => UiSchema.Names[selected[0].Command] + (selected[0].Conditional ? "（满足条件才显示）" : ""),
            _ => "多个控件"
        };
        _binding = true;
        foreach (var bind in _bind) bind();
        _binding = false;
    }

    private void BeginInvokeSafe(Action action)
    {
        if (IsHandleCreated) BeginInvoke(action); else action();
    }

    // ---------------- 窗口 ----------------

    private void BuildWindow()
    {
        string[] Tokens() => _session.Window!.Tokens;
        int Line() => _session.Window!.Line;
        var schema = UiSchema.Commands[_session.Window!.Action.Command];
        if (!_session.Window.Editable) { Note("这个窗口的写法工具改不了，要在记事本里改。"); return; }
        for (int i = 0; i < schema.Length; i++) Field(schema[i], i + 1, Tokens, Line, null);
        if (_session.Window.Hud) { Note("常驻窗口一直在屏幕上，没有标题栏，只能写在 00Default 里。"); return; }

        Style("能用鼠标拖动", "UIOPTIONS", 3);
        Style("按 Esc 关闭", "UIOPTIONS", 4);
        var layer = Number();
        layer.Minimum = -20;
        layer.Maximum = 20;
        if (LimitFinder.Range(LimitFinder.Safe(["UIOPTIONS", "1", "0", "0", "0"], _session.Window), 2, _session.Window, true) is { } range) (layer.Minimum, layer.Maximum) = (range.Min, range.Max);
        layer.ValueChanged += (_, _) => { if (!_binding) SetStyle("UIOPTIONS", 2, ((int)layer.Value).ToString()); };
        _bind.Add(() => layer.Value = Math.Clamp(StyleValue("UIOPTIONS", 2), (int)layer.Minimum, (int)layer.Maximum));
        Row("层级（大的在上面）", layer);
        if (_session.Analysis.DefaultNpc) Style("换地图不关", "UIPERSIST", 2);
    }

    private int StyleValue(string command, int index)
    {
        var action = command == "UIOPTIONS" ? _session.Window?.Options : _session.Window?.Persist;
        return action != null && int.TryParse(action.Tokens[index], out int value) ? value : 0;
    }

    private void SetStyle(string command, int index, string value) =>
        _session.Edit($"{command}{index}", d => { Workspace.SetStyle(d, _session.Window!, command, index, value); return null; });

    private void Style(string label, string command, int index)
    {
        var box = new CheckBox { Text = label, AutoSize = true };
        box.CheckedChanged += (_, _) => { if (!_binding) SetStyle(command, index, box.Checked ? "1" : "0"); };
        _bind.Add(() => box.Checked = StyleValue(command, index) != 0);
        Row("", box);
    }

    // ---------------- 控件 ----------------

    private void BuildControl(string command)
    {
        string[] Tokens() => _session.Selected[0].Tokens;
        int Line() => _session.Selected[0].Line;
        var control = _session.Selected[0];
        if (!control.Editable) { Note("这一行的写法工具改不了，要在记事本里改。"); return; }
        var schema = UiSchema.Commands[command];
        for (int i = 1; i < schema.Length; i++) Field(schema[i], i + 1, Tokens, Line, control.Window);

        if (command is "UIIMAGE" or "UIICON")
        {
            var original = new Button { Text = "恢复原图大小", AutoSize = true };
            original.Click += (_, _) =>
            {
                var current = _session.Selected[0];
                if (_session.Images.Get(current.Shown) is not { } image) { _session.Say("还没找到这张图，先在「图库」里选好客户端的 Data 文件夹"); return; }
                _session.Edit("", d => { Workspace.SetBounds(d, current, current.Bounds with { Width = image.Width, Height = image.Height }); return null; });
            };
            Row("", original);
        }
        if (command is "UIINPUT" or "UICHECK")
        {
            var note = Note("");
            _bind.Add(() => note.Text = $"点按钮以后，在按钮那一页用 <$UIFIELD({_session.Selected[0].Id})> 取它的内容。");
        }
        var error = Note("");
        error.ForeColor = Color.Firebrick;
        _bind.Add(() => { error.Text = _session.Selected[0].Refused ?? ""; error.Visible = error.Text.Length > 0; });
    }

    // ---------------- 一栏一栏 ----------------

    private void Field(UiParam param, int index, Func<string[]> tokens, Func<int> line, UiWindow? window)
    {
        void Commit(string value)
        {
            if (_binding || tokens()[index] == value) return;
            int at = line();
            _session.Edit($"{at}/{index}", d => { d.SetToken(at, index, value); return null; });
        }

        string raw = tokens()[index];
        switch (param.Kind)
        {
            case ParamKind.WindowId or ParamKind.ControlId:
                // 号码别处可能在用（换文字、关窗口），默认不让随手改
                var id = new TextBox { ReadOnly = true, Dock = DockStyle.Fill, BorderStyle = BorderStyle.None };
                _bind.Add(() => id.Text = tokens()[index]);
                Row(param.Label, id);
                return;

            case ParamKind.Flag when raw is "0" or "1":
                var flag = new CheckBox { Text = param.Label, AutoSize = true };
                flag.CheckedChanged += (_, _) => Commit(flag.Checked ? "1" : "0");
                _bind.Add(() => flag.Checked = tokens()[index] == "1");
                Row("", flag);
                return;

            case ParamKind.Anchor when UiSchema.Anchors.Any(a => a.Code.Equals(raw, StringComparison.OrdinalIgnoreCase)):
                var anchor = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
                anchor.Items.AddRange(UiSchema.Anchors.Select(a => (object)a.Name).ToArray());
                anchor.SelectedIndexChanged += (_, _) => Commit(UiSchema.Anchors[anchor.SelectedIndex].Code);
                _bind.Add(() => anchor.SelectedIndex = Array.FindIndex(UiSchema.Anchors, a => a.Code.Equals(tokens()[index], StringComparison.OrdinalIgnoreCase)));
                Row(param.Label, anchor);
                return;

            case ParamKind.Page:
                var page = new ComboBox { Dock = DockStyle.Fill };
                page.Leave += (_, _) => { if (page.Text.Trim().Length > 1) Commit("@" + page.Text.Trim().TrimStart('@')); };
                page.SelectionChangeCommitted += (_, _) => Commit((string)page.SelectedItem!);
                _bind.Add(() =>
                {
                    page.Items.Clear();
                    page.Items.AddRange(_session.Analysis.Pages.Where(p => p.StartsWith('@')).Select(p => (object)p).ToArray());
                    page.Text = tokens()[index];
                });
                Row(param.Label, page);
                Row("", Buttons(("写动作…", () => WriteActions(tokens()[index])), ("新建一页", () => NewPage(index, false)), ("改成关窗口", () => NewPage(index, true))));
                return;

            case ParamKind.Text or ParamKind.List:
                bool list = param.Kind == ParamKind.List;
                var text = new TextBox { Multiline = true, Height = list ? 120 : 48, Dock = DockStyle.Fill, AcceptsReturn = list, ScrollBars = list ? ScrollBars.Vertical : ScrollBars.None };
                string Read() => ScriptDocument.Unquote(tokens()[index]);
                void Save() => Commit(ScriptDocument.Quote(list ? string.Join('|', text.Lines.Where(l => l.Length > 0)) : text.Text));
                text.Leave += (_, _) => { if (!_binding && text.Tag is string shown && shown != text.Text) Save(); };
                text.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter && !list) { e.SuppressKeyPress = true; Save(); } };
                _bind.Add(() =>
                {
                    text.Text = list ? string.Join(Environment.NewLine, Read().Split('|')) : Read();
                    text.Tag = text.Text;
                });
                Row(param.Label, text);
                if (!list) Row("", Buttons(("插入变量…", () => Variables(text, Save))));
                return;

            case ParamKind.Image:
                var image = Typed(index, tokens, v => Commit(ScriptDocument.QuoteIfNeeded(v)));
                Row(param.Label, image);
                Row("", Buttons(("去图库挑…", () =>
                {
                    if (PickPicture?.Invoke(ScriptDocument.Unquote(tokens()[index])) is { } picked) Commit(picked);
                })));
                return;

            case ParamKind.Item:
                Row(param.Label, Typed(index, tokens, v => Commit(ScriptDocument.QuoteIfNeeded(v))));
                Row("", Buttons(("从物品库挑…", () =>
                {
                    if (PickItem?.Invoke(ScriptDocument.Unquote(tokens()[index])) is { } picked) Commit(ScriptDocument.QuoteIfNeeded(picked));
                })));
                return;
        }

        if (!int.TryParse(raw, out _))
        {
            // 写成变量的数字原样给他改，不强行变成数字框
            Row(param.Label + "（变量）", Typed(index, tokens, v => { if (v.Trim().Length > 0) Commit(v.Trim()); }));
            return;
        }
        var number = Number();
        number.ValueChanged += (_, _) => Commit(((int)number.Value).ToString());
        _bind.Add(() =>
        {
            if (!int.TryParse(tokens()[index], out int value)) return;
            var range = LimitFinder.Range(tokens(), index, window == null ? null : _session.Window, _session.Analysis.DefaultNpc) ?? (-99999, 99999);
            number.Minimum = Math.Min(range.Min, value);
            number.Maximum = Math.Max(range.Max, value);
            number.Value = value;
            _tips.SetToolTip(number, $"能填 {range.Min} 到 {range.Max}");
        });
        Row(param.Label, number);
    }

    private TextBox Typed(int index, Func<string[]> tokens, Action<string> commit)
    {
        var box = new TextBox { Dock = DockStyle.Fill };
        box.Leave += (_, _) => { if (!_binding && box.Text != ScriptDocument.Unquote(tokens()[index])) commit(box.Text); };
        box.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; commit(box.Text); } };
        _bind.Add(() => box.Text = ScriptDocument.Unquote(tokens()[index]));
        return box;
    }

    private void NewPage(int index, bool close)
    {
        var control = _session.Selected[0];
        string id = control.Window.Tokens[1];
        string wanted = close ? "关窗口" : "按钮" + control.Id;
        if (_session.Analysis.DefaultNpc) wanted = "窗口" + control.Window.Id + wanted; // 00Default 里页多，名字带上窗口号不容易撞
        string? reuse = close ? FindClosePage(id) : null;
        _session.Edit("", d =>
        {
            string name = reuse ?? Workspace.AddPage(d, wanted, close ? [$"UICLOSE {id}"] : ["; 在这里写点了以后做什么", "LOCALMESSAGE \"点到了\" System"]);
            d.SetToken(control.Line, index, name);
            return null;
        });
        _session.Say(close ? "这个按钮现在点了就关窗口" : "已经加了一页，点「写动作」写里面做什么");
    }

    private void WriteActions(string page)
    {
        var lines = _session.Document.Lines;
        if (PageActions.Find(lines, page) is not { } found) { _session.Say($"{page} 不在这个文件里。要写新的就点「新建一页」"); return; }
        var pages = lines.Where(l => l.StartsWith("[@") && l.TrimEnd().EndsWith(']')).Concat(_session.OtherPages);
        string window = _session.Selected[0].Window.Tokens[1];
        using var dialog = new ActionDialog(page, lines.Skip(found.Start).Take(found.Count), pages, target => PageActions.Body(lines, target), window, () => PickItem?.Invoke(""));
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        var body = dialog.Lines.ToList();
        while (body.Count > 0 && body[^1].Trim().Length == 0) body.RemoveAt(body.Count - 1);
        if (body.SequenceEqual(lines.Skip(found.Start).Take(found.Count))) return;
        // 改的可能是控件前面的页，控件的行号会跟着挪
        int shift = body.Count - found.Count;
        var selected = _session.Selection.Select(line => line >= found.Start + found.Count ? line + shift : line).ToList();
        _session.Edit("", d => { PageActions.Replace(d, page, body); return selected; });
        _session.Say($"{page} 改好了，记得保存");
    }

    /// <summary>已经有一页只做「关这个窗口」就直接用它。</summary>
    private string? FindClosePage(string id)
    {
        var lines = _session.Document.Lines;
        for (int i = 0; i + 2 < lines.Count; i++)
            if (lines[i].StartsWith("[@") && lines[i].EndsWith(']') && lines[i + 1].Trim().Equals("#ACT", StringComparison.OrdinalIgnoreCase) &&
                lines[i + 2].Trim().Equals("UICLOSE " + id, StringComparison.OrdinalIgnoreCase) && (i + 3 >= lines.Count || lines[i + 3].Trim().Length == 0))
                return lines[i][1..^1];
        return null;
    }

    internal static readonly (string Name, string Token)[] VariableList =
        [("玩家名字", "<$USERNAME>"), ("等级", "<$LEVEL>"), ("金币", "<$GAMEGOLD>"), ("元宝", "<$CREDIT>"), ("现在几点", "<$TIME(HH:mm)>"), ("脚本变量 N1", "<$STR(N1)>"), ("脚本变量 S1", "<$STR(S1)>")];

    private void Variables(TextBox text, Action save)
    {
        var menu = new ContextMenuStrip { Font = MainForm.UiFont };
        foreach (var (name, token) in VariableList)
            menu.Items.Add($"{name}　{token}", null, (_, _) => { text.SelectedText = token; save(); });
        menu.Closed += (_, _) => BeginInvokeSafe(menu.Dispose);
        menu.Show(Cursor.Position);
    }

    // ---------------- 摆放 ----------------

    private static NumericUpDown Number() => new() { Dock = DockStyle.Fill, Minimum = -99999, Maximum = 99999 };

    private static FlowLayoutPanel Buttons(params (string Text, Action Click)[] buttons)
    {
        var panel = new FlowLayoutPanel { AutoSize = true, Margin = Padding.Empty, WrapContents = true };
        foreach (var (text, click) in buttons)
        {
            var button = new Button { Text = text, AutoSize = true, Margin = new Padding(0, 0, 4, 4) };
            button.Click += (_, _) => click();
            panel.Controls.Add(button);
        }
        return panel;
    }

    private void Row(string label, Control editor)
    {
        int row = _table.RowCount++;
        _table.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 6, 6, 3) }, 0, row);
        _table.Controls.Add(editor, 1, row);
    }

    private Label Note(string text)
    {
        var note = new Label { Text = text, AutoSize = true, MaximumSize = new Size(Math.Max(160, ClientSize.Width - 30), 0), ForeColor = SystemColors.GrayText, Margin = new Padding(0, 8, 0, 0) };
        int row = _table.RowCount++;
        _table.Controls.Add(note, 0, row);
        _table.SetColumnSpan(note, 2);
        return note;
    }
}
