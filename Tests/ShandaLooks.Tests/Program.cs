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
            IconNumbers();
            Storage();
            Actions();
            Editors();
            ScriptAppearances();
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
        Check(menu.Items.OfType<ToolStripLabel>().Any(label => label.Text.Contains("未设置盛大图库")), "显示图库要求");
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

    private sealed class AppearanceTarget : Server.MirObjects.MonsterObject
    {
        public int Changes;
        public AppearanceTarget() : base(new MonsterInfo()) { }
        public override void BroadcastInfo() => Changes++;
    }

    private static void IconNumbers()
    {
        const BindingFlags read = BindingFlags.Static | BindingFlags.NonPublic;
        var fields = (Dictionary<string, Func<UserItem, string>>)typeof(NPCSegment)
            .GetField("ClassicGomItemFields", read)!.GetValue(null)!;
        var lookup = typeof(NPCSegment).GetMethod("ReadEtItemField", read)!;
        var instance = typeof(NPCSegment).GetMethod("ReadEtItemInstance", read)!;
        var tokens = new Dictionary<string, Func<Server.MirObjects.PlayerObject, int, string>>();
        typeof(NPCSegment).GetMethod("AddClassicGomValueTokens", read)!.Invoke(null, [tokens]);
        var actor = (Server.MirObjects.PlayerObject)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(
            typeof(Server.MirObjects.PlayerObject));
        var item = new UserItem(new ItemInfo { Name = "样例护符", Type = ItemType.Armour }) { UniqueID = 71, Count = 301 };
        actor.NPCData = new() { ["ScriptTriggerArgs"] = new Dictionary<string, string> { ["ITEMCODE"] = item.Info.Name } };
        Envir.Main.ItemInfoList.Add(item.Info);

        int Read(string key) => Convert.ToInt32(instance.Invoke(null, [item, key]), CultureInfo.InvariantCulture);
        try
        {
            foreach (ushort id in new ushort[] { 0, 15, 19999, 20000, 20015, 32767, 32768, 40015, 65535 })
            {
                int raw = id >= 20000 ? id - 20000 : id;
                string expected = raw.ToString(CultureInfo.InvariantCulture);
                item.Info.Image = id;
                Check(item.Image == id && fields["LOOKS"](item) == expected, $"物品编号 {id}");
                Check(tokens["CURRTEMLOOKS"](actor, 0) == expected && tokens["CURITEMLOOKS"](actor, 0) == expected,
                    $"触发变量 {id}");
                Check(Convert.ToInt32(lookup.Invoke(null, [item.Info, "LOOKS"])) == raw &&
                    Read("LOOKS") == raw && Read("IMAGE") == id, $"资料与实例 {id}");
            }
            // 覆盖单件外观的优先级。只改内存，结束后恢复空记录。
            var store = typeof(Envir).Assembly.GetType("Server.MirEnvir.ItemInstanceStore", true)!;
            var set = store.GetMethod("Set", read)!;
            object empty = store.GetMethod("Read", read)!.Invoke(null, [item])!;
            object details = empty.GetType().GetMethod("<Clone>$")!.Invoke(empty, null)!;
            details.GetType().GetProperty("LooksOverride")!.SetValue(details, (ushort)20015);
            try
            {
                set.Invoke(null, [item, details]);
                Check(Read("LOOKS") == 15 && Read("IMAGE") == 20015 && item.Info.Image == 65535, "单件优先且不改资料");

            var segment = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(NPCSegment));
            var run = typeof(NPCSegment).GetMethod("RunGomItemAct", Hidden)!;
            var pointType = typeof(NPCSegment).Assembly.GetType("Server.MirObjects.ScriptPoint", true)!;
            var log = Server.MessageQueue.Instance.MessageLog;
            actor.Info = new CharacterInfo { Name = "演练角色" };
            actor.Info.Equipment[(int)EquipmentSlot.Armour] = item;

            void Change(string raw, int expected, bool invalid = false, string op = "=")
            {
                const string command = "CHANGEITEMLOOKS";
                object point = Activator.CreateInstance(pointType, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                    null, ["外观原文件.txt", 29, command, null], null)!;
                using var scope = (IDisposable)pointType.GetMethod("Enter")!.Invoke(point, [null])!;
                int before = log.Count;
                var args = new List<string> { command, "0", op, raw };
                Check((bool)run.Invoke(segment, [actor, args])!, "识别修改物品外观命令");
                Check(Read("IMAGE") == expected && Read("LOOKS") == ShandaLooks.ScriptNumber(expected) &&
                    item.Info.Image == 65535 && item.Count == 301, $"单件图标 {op} {raw}，模板和数量不变");
                if (!invalid)
                    Check(log.Count == before, $"合法图标不报错 {raw}");
                else
                {
                    string report = log.Skip(before).Single();
                    Check(report.Contains("脚本报错｜外观原文件.txt｜第 29 行｜") && report.Contains("图标"),
                        $"图标出错只报一次，保留原文件和行号 {raw}");
                }
            }

            int originalNumber = Read("LOOKS");
            Change("15", 15);
            Change($"SD:{originalNumber}", 20015);
            Change("SD:0", 20000);
            Change("SD:45535", 65535);
            Change("sd:15", 20015);
            foreach (string raw in new[] { "SD:-1", "SD:45536", "SD:", "SD:1.5", "SD:2147483648", "65536", "-1" })
                Change(raw, 20015, invalid: true);
            Change("SD:15", 20015, invalid: true, op: "+");
            Change("20015", 20015);
            Change("0", 65535);
            }
            finally { set.Invoke(null, [item, empty]); }

            item.Info.Type = ItemType.Amulet;
            item.Info.StackSize = 500;
            foreach (var (shape, icon) in new[] { (0, 3662), (1, 3675), (2, 3672) })
            {
                item.Info.Shape = (short)shape;
                item.Info.Image = 15;
                Check(item.Image == icon, $"保留分堆图标 {shape}");
                item.Info.Image = 20015;
                Check(item.Image == 20015 && Read("LOOKS") == 15 && item.Count == 301, $"原版分堆图标 {shape}");
            }
        }
        finally { Envir.Main.ItemInfoList.Remove(item.Info); }
        Console.WriteLine("LOOKS: item fields, event tokens, instance, stacked icons.");
    }

    private static void ScriptAppearances()
    {
        var subject = (AppearanceTarget)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(AppearanceTarget));
        var run = typeof(NPCSegment).GetMethod("RunMonsterExtension", BindingFlags.Static | BindingFlags.NonPublic)!;
        var field = typeof(Server.MirObjects.MonsterObject).GetField("_scriptAppearance", Hidden)!;
        var pointType = typeof(NPCSegment).Assembly.GetType("Server.MirObjects.ScriptPoint", true)!;
        var log = Server.MessageQueue.Instance.MessageLog;
        void Run(string property, string raw, string op = "=", bool group = false)
        {
            string command = group ? "CHANGEMONABILITY" : "M.CHANGEMONABILITY";
            object point = Activator.CreateInstance(pointType, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                null, ["原脚本.txt", 17, command, null], null)!;
            using var scope = (IDisposable)pointType.GetMethod("Enter")!.Invoke(point, [null])!;
            List<string> args = group ? [command, "self", "Demo", property, op, raw, "0", "ALL"] :
                [command, property, op, raw, "0"];
            run.Invoke(null, [null, args, subject]);
        }
        void Good(string property, string raw, Monster? expected)
        {
            int changes = subject.Changes, before = log.Count;
            Run(property, raw);
            Check(Equals(field.GetValue(subject), expected) && subject.Changes == changes + 1 &&
                log.Count == before, $"换形 {property} {raw}");
        }
        Good("APPR", "Hen", Monster.Hen);
        Good("IMAGE", ((ushort)Monster.Hen).ToString(CultureInfo.InvariantCulture), Monster.Hen);
        Good("APPR", "SD:0", (Monster)20000);
        Good("appearance", "sd:15", (Monster)20015);
        Good("IMAGE", "SD:45535", (Monster)65535);
        foreach (string raw in new[] { "SD:-1", "SD:45536", "SD:", "SD:1.5", "20015", "SD:15" })
        {
            foreach (bool group in new[] { false, true })
            {
                int changes = subject.Changes, before = log.Count;
                Run("APPR", raw, raw == "SD:15" ? "+" : "=", group);
                string report = log.Skip(before).Single();
                Check(report.Contains("脚本报错｜原脚本.txt｜第 17 行｜") && report.Contains("外观"), $"换形报错 {raw}");
                Check(subject.Changes == changes && Equals(field.GetValue(subject), (Monster)65535), $"出错保留外观 {raw}");
            }
        }
        Good("APPR", "RESET", null);
        Console.WriteLine("Script appearances: legacy, SD limits, errors, reset.");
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

            string csv = Path.GetTempFileName();
            try
            {
                File.WriteAllText(csv, "MonsterIndex,MonsterImage\r\n2,40789\r\n1,65535\r\n");
                var import = form.GetType().GetMethod("ImportMonsters", Hidden)!;
                DataGridViewCell Cell(int id) => grid.Rows.Cast<DataGridViewRow>().Single(row =>
                    row.DataBoundItem is DataRowView item && (int)item["MonsterIndex"] == id).Cells["MonsterImage"];
                for (int pass = 0; pass < 2; pass++)
                {
                    import.Invoke(form, [csv]);
                    Check(Cell(2).FormattedValue?.ToString() == "40789" &&
                        Cell(1).FormattedValue?.ToString() == "65535", "导入后立即显示两行新外观");
                    Check(choices.Rows.Cast<DataRow>().Count(r => (ushort)r["Value"] == 40789) == 1,
                        "重复导入不重复添加选项");
                }
                EnterNumber(Cell(2).ContextMenuStrip!, "40789", "20015");
                form.GetType().GetMethod("SaveForm", Hidden)!.Invoke(form, null);
                Check((ushort)first.Image == 65535 && (ushort)second.Image == 20015, "导入后右键改号仍保存到正确行");
            }
            finally { File.Delete(csv); }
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