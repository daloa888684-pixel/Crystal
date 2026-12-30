// SPDX-License-Identifier: GPL-3.0-only
#if WINDOWS
using StatTool.App;

namespace StatTool.Tests;

/// <summary>加 -p:WindowChecks=true 编译，传 --升级窗口自检。实际创建窗口，点击读库并改参数。</summary>
internal static class LevelingWindowTests
{
    public static int Run(string server)
    {
        int passed = 0;
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using var form = new MainForm(null) { Opacity = 0, ShowInTaskbar = false };
                form.Shown += async (_, _) =>
                {
                    try { await Test(form); }
                    catch (Exception e) { error = e; }
                    finally { Application.ExitThread(); }
                };
                Application.Run(form);
            }
            catch (Exception e) { error = e; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error != null) Console.Error.WriteLine(error);
        Console.WriteLine($"升级窗口通过 {passed}，失败 {(error == null ? 0 : 1)}");
        return error == null && passed > 0 ? 0 : 1;

        void Check(bool ok, string name)
        {
            if (!ok) throw new InvalidOperationException(name);
            Console.WriteLine("通过 " + name);
            passed++;
        }

        async Task Test(MainForm form)
        {
            string[] Files() => Directory.GetFiles(server, "*", SearchOption.AllDirectories).Order()
                .Select(f => $"{f} {File.GetLastWriteTimeUtc(f).Ticks} {Store.HashOf(File.ReadAllBytes(f))}").ToArray();
            var before = Files();
            T Get<T>(string name) where T : Control => (T)form.Controls.Find(name, true).Single();
            var tabs = Get<LevelingPage>("LevelingPage").Parent!.Parent as TabControl;
            Check(tabs != null && tabs.SelectedIndex == 0 && tabs.TabPages.Cast<TabPage>().Select(t => t.Text)
                .SequenceEqual(["改表格", "数值体检", "退回", "升级要多久"]), "原有三页与默认页不变");
            tabs!.SelectedIndex = 3;
            form.Size = form.MinimumSize;
            await Task.Yield();
            var folder = Get<TextBox>("ServerFolder");
            var reload = Get<Button>("LevelReload");
            var damage = Get<NumericUpDown>("LevelDamage");
            var walk = Get<NumericUpDown>("LevelWalk");
            var table = Get<DataGridView>("LevelGrid");
            var detail = Get<Label>("LevelDetail");
            Check(table.ReadOnly && table.Rows.Count == 0 && table.ColumnCount == 4, "初始空表且只读");
            Check(damage.Value == Leveling.DefaultDamage && walk.Value == Leveling.DefaultWalk, "界面默认值和计算使用同一组参数");
            foreach (var c in new Control[] { Get<Button>("LevelOpen"), reload, damage, walk, table, detail })
                Check(c.Visible && form.ClientRectangle.Contains(form.RectangleToClient(c.RectangleToScreen(c.ClientRectangle))),
                    $"最小窗口能看到 {c.Name}");
            folder.Text = Path.Combine(server, EngineHost.Database);
            reload.PerformClick();
            Check(!tabs.Enabled && !folder.Enabled, "读库期间不可改选服务端或改表");
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            while (!tabs.Enabled) await Task.Delay(40, limit.Token);
            string Cell(int col, int row) => table[col, row].Value?.ToString() ?? "";
            Check(table.Rows.Count > 5 && Cell(0, 1).StartsWith("5 → 6") && Cell(1, 1).Contains("青草坡") &&
                Cell(1, 1).Contains("经验/时") && Cell(2, 1) == "—", "读取实际数据库并列出单图，不重复补齐");
            table.CurrentCell = table[1, 4];
            string first = Cell(1, 4);
            damage.Value = 10;
            Check(Cell(1, 4) != first && table.CurrentCell?.RowIndex == 4, "调整伤害即时重算且不跳回第一行");
            string next = Cell(1, 4);
            walk.Value = 18;
            Check(Cell(1, 4) != next && detail.Text.Contains("每小时"), "找怪时间参与重算并可查看明细");
            var sample = new LevelData([new(35, 3600)], [new("测试鹿", 35, 50, [10])],
                [new("甲", "m1", 0, [new(0, 150)]), new("乙", "m2", 0, [new(0, 70)]),
                 new("丙", "m3", 0, [new(0, 20)]), new("丁", "m4", 0, [new(0, 10)])], 1, true, "");
            Get<LevelingPage>("LevelingPage").ShowData(sample);
            Check(Cell(1, 0).StartsWith("甲") && Cell(2, 0).StartsWith("乙") && Cell(3, 0).StartsWith("丙"),
                "同一行按快慢列三张图");
            Check(table[1, 0].Style.BackColor == Color.Empty && table[2, 0].Style.BackColor == Color.FromArgb(255, 239, 178) &&
                table[3, 0].Style.BackColor == Color.FromArgb(255, 218, 215), "三张地图分别标色");
            folder.Text = "";
            Check(table.Rows.Count == 0 && !detail.Text.Contains("测试鹿"), "更换路径后清空旧地图和明细");
            Check(Files().SequenceEqual(before), "窗口操作前后服务端文件都没变");
        }
    }
}
#endif