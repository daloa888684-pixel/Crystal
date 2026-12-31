using System.Reflection;
using Client;
using Client.MirControls;
using Client.MirGraphics;
using Client.MirScenes;
using Client.MirScenes.Dialogs;

internal static class CharacterCreationChecks
{
    private static void Check(bool success, string what)
    {
        if (!success) throw new InvalidOperationException(what);
    }

    public static void Run(string root)
    {
        string previous = Directory.GetCurrentDirectory();
        try
        {
            Directory.SetCurrentDirectory(root);
            var sample = SampleLibrary.Record(12, 10, 0, fullSize: true);
            foreach (var (name, count) in new[] { ("Prguse", 2441), ("Title", 670), ("ChrSel", 936) })
                SampleLibrary.Lib(root, Path.Combine("Data", name), count,
                    Enumerable.Range(0, count).ToDictionary(index => index, _ => sample));
            Settings.P_Client = root + Path.DirectorySeparatorChar;
            Settings.Load();
            Settings.FullScreen = Settings.TopMost = false;
            Client.Program.Form = new CMain();
            CMain.Cursors = Enumerable.Repeat(Cursors.Default, 8).ToArray();

            for (int bits = 0; bits <= (int)CreationClasses.All; bits++)
                Verify((CreationClasses)bits);

            using var shared = new NewCharacterDialog();
            shared.WizardButton.Visible = false;
            shared.Show();
            Check(!shared.WizardButton.Visible, "复用窗口设置的隐藏状态不能被重置");
            Console.WriteLine("建角职业通过 32 组，已有角色、关闭重开、性别、回车、复用窗口均通过");
        }
        finally
        {
            Client.Program.Form?.Dispose();
            foreach (var lib in new[] { Libraries.Prguse, Libraries.Title, Libraries.ChrSel }) lib.Dispose();
            Directory.SetCurrentDirectory(previous);
        }
    }

    private static void Verify(CreationClasses allowed)
    {
        var existing = new SelectInfo { Index = 1, Name = "旧法师", Class = MirClass.Wizard, Level = 20 };
        using var scene = new SelectScene([existing], allowed);
        scene.CharacterButtons[0].InvokeMouseClick(EventArgs.Empty);
        Check(scene.StartGameButton.Enabled && scene.CharacterDisplay.Index == 40, "原法师应能选中");
        Check(scene.NewCharacterButton.Visible == (allowed != CreationClasses.None), "新建按钮显示");
        scene.NewCharacterButton.InvokeMouseClick(EventArgs.Empty);
        var dialog = scene.Controls.OfType<NewCharacterDialog>().SingleOrDefault();
        if (allowed == CreationClasses.None)
        {
            Check(dialog == null, "职业全部关闭后不能新建");
            return;
        }

        MirButton[] buttons = [dialog.WarriorButton, dialog.WizardButton, dialog.TaoistButton,
            dialog.AssassinButton, dialog.ArcherButton];
        var first = (MirClass)Enumerable.Range(0, buttons.Length).First(i => ((int)allowed & 1 << i) != 0);
        Check(dialog.Class == first && !dialog.OKButton.Enabled, "初选职业和空名字");
        for (int index = 0; index < buttons.Length; index++)
        {
            bool visible = ((int)allowed & 1 << index) != 0;
            Check(buttons[index].Visible == visible, $"职业 {index} 在 {allowed} 的可见性");
            MirClass before = dialog.Class;
            buttons[index].InvokeMouseClick(EventArgs.Empty);
            Check(dialog.Class == (visible ? (MirClass)index : before), "只能切换到开放职业");
        }
        var selected = dialog.Class;
        dialog.FemaleButton.InvokeMouseClick(EventArgs.Empty);
        Check(dialog.Gender == MirGender.Female && dialog.Class == selected, "切性别保持职业");
        dialog.CancelButton.InvokeMouseClick(EventArgs.Empty);
        scene.NewCharacterButton.InvokeMouseClick(EventArgs.Empty);
        Check(dialog.Visible && dialog.Class == first && dialog.Gender == MirGender.Male, "重开仍选开放职业");

        // 独立窗口捕获回车事件，不向游戏连接提交。
        using var entry = new NewCharacterDialog(allowed);
        entry.Show();
        int requests = 0;
        entry.OnCreateCharacter += (_, _) => requests++;
        entry.NameTextBox.Text = "角色甲";
        Check(entry.OKButton.Enabled, "合法名字应可确认");
        var enter = typeof(Control).GetMethod("OnKeyPress", BindingFlags.NonPublic | BindingFlags.Instance)!;
        for (int press = 0; press < 2; press++)
            enter.Invoke(entry.NameTextBox.TextBox, [new KeyPressEventArgs((char)Keys.Enter)]);
        Check(requests == 1 && entry.Class == first, "连续回车只提交一次");
    }
}
