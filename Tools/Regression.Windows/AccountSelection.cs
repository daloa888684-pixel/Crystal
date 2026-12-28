using CustomFormControl;

namespace Regression.Windows;

internal static class AccountSelection
{
    private sealed class RowList : ListViewNF
    {
        public void Reopen() => RecreateHandle();
        public void SortBy(int column) => OnColumnClick(new ColumnClickEventArgs(column));
    }

    [STAThread]
    private static int Main()
    {
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        var errors = new List<string>();
        foreach (string mode in new[] { "关闭", "重建", "清空", "替换", "选行和排序" })
        {
            try { Check(mode); }
            catch (Exception ex) { errors.Add($"{mode}：{ex}"); }
        }
        foreach (string error in errors) Console.Error.WriteLine(error);
        Console.WriteLine($"M2 列表选行和窗口关闭，通过 {5 - errors.Count}，失败 {errors.Count}");
        return errors.Count == 0 ? 0 : 1;
    }

    private static void Check(string mode)
    {
        using var form = new Form { ShowInTaskbar = false };
        var list = new RowList { Dock = DockStyle.Fill, View = View.Details, MultiSelect = true };
        list.Columns.Add("账号");
        var a = list.Items.Add("B");
        var b = list.Items.Add("A");
        form.Controls.Add(list);
        form.Show();
        Pump();
        int items = 0, selections = 0;
        list.ItemSelectionChanged += (_, e) =>
        {
            items++;
            if (e.ItemIndex < 0 || e.ItemIndex >= list.Items.Count || list.Items[e.ItemIndex] != e.Item)
                throw new InvalidOperationException("事件与当前行不符");
        };
        list.SelectedIndexChanged += (_, _) => selections++;
        a.Selected = true;
        switch (mode)
        {
            case "关闭": form.Close(); break;
            case "重建": list.Reopen(); break;
            case "清空": list.Items.Clear(); break;
            case "替换":
                list.Items.Remove(a);
                list.Items.Insert(0, "C");
                break;
            default:
                Pump();
                Require(items == 1 && selections == 1 && a.Selected, "单选");
                b.Selected = true;
                list.SortBy(0);
                Pump();
                Require(list.Items[0] == b && list.SelectedIndices.Count == 2 && items == 2 && selections == 2, "多选和升序");
                list.SortBy(0);
                a.Selected = false;
                b.Selected = false;
                a.Selected = true;
                Pump();
                Require(list.Items[0] == a && list.SelectedItems.Count == 1 && a.Selected && items == 4 && selections == 4, "连续选行和降序");
                return;
        }
        items = selections = 0;
        Pump();
        Require(items == 0 && selections == 0, $"仍触发了 {items} 次行事件、{selections} 次选择事件");
        if (mode != "重建") return;
        a.Selected = !a.Selected;
        Pump();
        Require(items == 1 && selections == 1, "重建后无法继续选行");
    }

    private static void Pump()
    {
        for (int i = 0; i < 8; i++)
        {
            Thread.Sleep(10);
            Application.DoEvents();
        }
    }

    private static void Require(bool valid, string message)
    {
        if (!valid) throw new InvalidOperationException(message);
    }
}
