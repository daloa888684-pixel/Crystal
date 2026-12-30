using System.ComponentModel;
using System.Data;
using System.Globalization;
using System.Reflection;
using Client.MirObjects;
using Server.Database;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;
using S = ServerPackets;

internal static class Program
{
    private static int checks;
    private const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;

    [STAThread]
    private static int Main()
    {
        try
        {
            Numbers();
            Storage();
            Actions();
            Editors();
            Console.WriteLine($"PASS {checks}/{checks}");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine($"Failed after {checks}: {error}");
            return 1;
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
        checks++;
    }

    private static void Numbers()
    {
        var fields = (Dictionary<string, Func<MonsterInfo, string>>)typeof(NPCSegment)
            .GetField("ClassicGomMonsterFields", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        foreach (int value in new[] { -1, 0, 999, 1000, 1099, 10000, 10014, 19999, 65536, int.MaxValue })
        {
            Check(!ShandaLooks.IsOriginal(value) && ShandaLooks.ScriptNumber(value) == value &&
                  !ShandaMonsterFrames.TryCreate(value, ShandaMonsterLayout.Common360, out _), $"unmapped {value}");
        }

        foreach (int invalid in new[] { int.MinValue, -1, 45536, 65535, int.MaxValue })
            Check(!ShandaLooks.TryEncode(invalid, out _), $"range {invalid}");

        var monster = new MonsterInfo();
        for (int n = 0; n <= ushort.MaxValue; n++)
        {
            monster.Image = (Monster)n;
            int raw = n < 20000 ? n : n - 20000;
            if (fields["APPR"](monster) != raw.ToString(CultureInfo.InvariantCulture) ||
                (n >= 20000 && (!ShandaLooks.TryEncode(raw, out ushort id) || id != n)))
                throw new InvalidOperationException($"APPR {n}");
        }
        Check(Enum.GetValues<Monster>().All(m => (ushort)m < 20000), "legacy monster range");
        Console.WriteLine("APPR 65536 values, checked round trip and rejected overflow.");
    }

    private static void Storage()
    {
        Envir.LoadVersion = Envir.Version;
        Envir.LoadCustomVersion = Envir.CustomVersion;
        Packet.IsServer = false;
        foreach (ushort id in new ushort[] { 0, 1000, 1099, 10000, 19999, 20000, 20015, 32768, 65535 })
        {
            using var data = new MemoryStream();
            using var writer = new BinaryWriter(data);
            new MonsterInfo { Name = "Sample", Image = (Monster)id, AI = 7 }.Save(writer);
            new NPCInfo { Name = "Guide", Image = id, Rate = 81 }.Save(writer);
            writer.Flush();
            data.Position = 0;
            using var reader = new BinaryReader(data);
            var monster = new MonsterInfo(reader);
            var npc = new NPCInfo(reader);
            Check((ushort)monster.Image == id && monster.AI == 7 && npc.Image == id &&
                  npc.Rate == 81 && data.Position == data.Length, $"records {id}");
            var m = new S.ObjectMonster { Image = (Monster)id };
            var n = new S.ObjectNPC { Image = id };
            Check(Packet.ReceivePacket(m.GetPacketBytes().ToArray(), out var a) is S.ObjectMonster received &&
                  (ushort)received.Image == id && a.Length == 0, $"monster packet {id}");
            Check(Packet.ReceivePacket(n.GetPacketBytes().ToArray(), out var b) is S.ObjectNPC guide &&
                  guide.Image == id && b.Length == 0, $"NPC packet {id}");
        }
        Console.WriteLine("Monster and NPC records and packets: 9 boundaries.");
    }

    private static void Actions()
    {
        Check(!ShandaMonsterFrames.TryCreate(20000, (ShandaMonsterLayout)99, out _), "unknown layout");
        foreach (var layout in Enum.GetValues<ShandaMonsterLayout>())
        {
            bool compact = layout == ShandaMonsterLayout.Short280;
            int length = compact ? 280 : 360;
            int[] starts = compact ? [0, 64, 128, 192, 208, 216, 208] : [0, 80, 160, 240, 260, 269, 260];
            int[] counts = compact ? [4, 6, 6, 2, 9, 1, 9] : [4, 6, 6, 2, 10, 1, 10];
            int[] strides = compact ? [8, 8, 8, 2, 9, 9, 9] : [10, 10, 10, 2, 10, 10, 10];
            MirAction[] actions = [MirAction.Standing, MirAction.Walking, MirAction.Attack1,
                MirAction.Struck, MirAction.Die, MirAction.Dead, MirAction.Revive];

            // 每格一像素，颜色标记怪物、方向、动作和帧序。留白格不填。
            using var markers = new Bitmap(length * 10, 1);
            for (int slot = 0; slot < 10; slot++)
            for (int i = 0; i < 5; i++)
            for (int d = 0; d < 8; d++)
            for (int k = 0; k < counts[i]; k++)
                markers.SetPixel(slot * length + starts[i] + d * strides[i] + k, 0, Color.FromArgb(slot, d, i * 16 + k));

            foreach (var (id, library, slot) in new[] { (20000, "Mon1", 0), (20009, "Mon1", 9),
                         (20010, "Mon2", 0), (20015, "Mon2", 5), (65535, "Mon4554", 5) })
            {
                Check(ShandaMonsterFrames.TryCreate(id, layout, out var table) &&
                      table.LibraryName == library && table.EffectSource == null, $"library {id}");
                for (int i = 0; i < actions.Length; i++)
                {
                    var frame = table.Frames[actions[i]];
                    Check(frame.Count == counts[i] && frame.OffSet == strides[i] &&
                          frame.Reverse == (i == 6), $"action {id} {actions[i]}");
                    for (int d = 0; d < 8; d++)
                    {
                        for (int k = 0; k < frame.Count; k++)
                        {
                            int offset = frame.Reverse ? frame.Count - 1 - k : k;
                            int index = frame.Start + d * frame.OffSet + offset;
                            int expected = i == 5 ? counts[4] - 1 : i == 6 ? counts[4] - 1 - k : k;
                            var color = Color.FromArgb(slot, d, Math.Min(i, 4) * 16 + expected);
                            if (markers.GetPixel(index, 0).ToArgb() != color.ToArgb())
                                throw new InvalidOperationException($"pixel {layout} {id} {actions[i]} {d} {k}");
                        }
                        checks++;
                    }
                }
            }
        }
        var legacy = FrameSet.DefaultMonster;
        Check(legacy[MirAction.Standing].Start == 0 && legacy[MirAction.Walking].Start == 32 &&
              legacy[MirAction.Attack1].Start == 80 && legacy[MirAction.Struck].Start == 128 &&
              legacy[MirAction.Die].Start == 144 && legacy[MirAction.Die].Count == 10 &&
              legacy[MirAction.Walking].OffSet == 6, "default packed frames");
        Console.WriteLine("Two candidate layouts, five appearances, seven actions, eight directions.");
    }

    private static T Field<T>(object instance, string name) =>
        (T)instance.GetType().GetField(name, Hidden)!.GetValue(instance)!;

    private static void EnterNumber(ContextMenuStrip menu, string current, string value)
    {
        menu.GetType().GetMethod("OnOpening", Hidden)!.Invoke(menu, [new CancelEventArgs()]);
        var input = (ToolStripTextBox)menu.Items["AppearanceNumber"]!;
        Check(input.Text == current, $"current {input.Text}, expected {current}");
        foreach (string invalid in new[] { "65536", "-1", "2e4", "", "19999" })
        {
            input.Text = invalid;
            Check(!menu.Items[2].Enabled, $"refuse {invalid}");
        }
        input.Text = value;
        Check(menu.Items[2].Enabled, $"accept {value}");
        menu.Items[2].PerformClick();
    }

    private static void Editors()
    {
        // 在独立进程的内存列表中操作真实控件，不触发 FormClosed 写库。
        var env = Envir.Edit;
        var first = new MonsterInfo { Index = 1, Name = "Alpha", Image = (Monster)20015 };
        var second = new MonsterInfo { Index = 2, Name = "Beta", Image = (Monster)0 };
        env.MonsterInfoList.AddRange([first, second]);
        using (var form = new Server.MonsterInfoForm())
        {
            _ = form.Handle;
            var list = Field<ListBox>(form, "MonsterInfoListBox");
            var combo = Field<ComboBox>(form, "ImageComboBox");
            list.SelectedItem = first;
            Check(Equals(combo.SelectedItem, (Monster)20015) && Field<Label>(form, "fileNameLabel").Text == "Mon2",
                "old form reads high image");
            EnterNumber(combo.ContextMenuStrip!, "20015", "65535");
            Check((ushort)first.Image == 65535 && (ushort)second.Image == 0, "old form single");
            form.ActiveControl = combo;
            list.SetSelected(list.Items.IndexOf(second), true);
            Check((ushort)first.Image == 65535 && (ushort)second.Image == 0, "selection leaves mixed rows alone");
            EnterNumber(combo.ContextMenuStrip!, "", "20010");
            Check((ushort)first.Image == 20010 && first.Image == second.Image, "old form multiple");
            list.ClearSelected();
            list.SelectedItem = second;
            form.ActiveControl = combo;
            combo.SelectedItem = (Monster)0;
            Check((ushort)second.Image == 0 && (ushort)first.Image == 20010, "old drop-down");
            list.SetSelected(list.Items.IndexOf(first), true);
            Check((ushort)second.Image == 0 && (ushort)first.Image == 20010 &&
                combo.SelectedItem == null, "read-only refresh when focused");
        }
        Console.WriteLine("Legacy editor: direct numbers, multiple selection and drop-down.");

        using (var form = new MonsterInfoFormNew())
        {
            _ = form.Handle;
            var grid = Field<DataGridView>(form, "monsterInfoGridView");
            _ = grid.Handle;
            var image = grid.Rows[0].Cells["MonsterImage"];
            Check(image.FormattedValue?.ToString() == "20010", "new grid reads high image");
            ((DataTable)grid.DataSource).DefaultView.Sort = "MonsterIndex DESC";
            var target = grid.Rows[0].Cells["MonsterImage"];
            Check(grid.Rows[0].Cells["MonsterName"].ContextMenuStrip == null, "image menu only");
            Check(target.OwningRow.DataBoundItem is DataRowView view && (int)view["MonsterIndex"] == 2, "bound row");
            EnterNumber(target.ContextMenuStrip!, "0", "32768");
            Check(target.FormattedValue?.ToString() == "32768", "new grid shows new choice");
            EnterNumber(target.ContextMenuStrip!, "32768", "32768");
            var choices = (DataTable)((DataGridViewComboBoxColumn)grid.Columns["MonsterImage"]).DataSource;
            Check(choices.Rows.Cast<DataRow>().Count(r => (ushort)r["Value"] == 32768) == 1, "no duplicate choice");
            form.GetType().GetMethod("SaveForm", Hidden)!.Invoke(form, null);
            Check((ushort)first.Image == 20010 && (ushort)second.Image == 32768, "new grid saves correct row");
        }
        Console.WriteLine("New editor: load, change bound row and save in memory.");

        var npc = new NPCInfo { Name = "Guide", Image = 1001 };
        env.NPCInfoList.Add(npc);
        using var npcForm = new Server.NPCInfoForm();
        _ = npcForm.Handle;
        Field<ListBox>(npcForm, "NPCInfoListBox").SelectedItem = npc;
        var box = Field<TextBox>(npcForm, "NImageTextBox");
        Check(box.Text == "1001", "NPC flag");
        npcForm.ActiveControl = box;
        box.Text = "65535";
        Check(npc.Image == 65535, "NPC maximum");
        box.Text = "65536";
        Check(npc.Image == 65535 && box.BackColor == Color.Red, "NPC overflow");
        box.Text = "20000";
        Check(npc.Image == 20000 && box.BackColor != Color.Red, "NPC raw zero");
        Console.WriteLine("NPC editor: flag, maximum, overflow and lower bound.");
    }
}