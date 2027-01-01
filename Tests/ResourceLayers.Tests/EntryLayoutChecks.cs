using System.Reflection;
using Client;
using Client.MirControls;
using Client.MirGraphics;
using Client.MirScenes;
using Client.MirScenes.Dialogs;
using static Client.MirScenes.LoginScene;

internal static class EntryLayoutChecks
{
    private static void MakeArt(string root)
    {
        var blocks = new Dictionary<Size, byte[]>();
        void Library(string name, int count)
        {
            var records = new Dictionary<int, byte[]>();
            for (int i = 0; i < count; i++)
            {
                var size = InterfaceImageIds.Find(InterfacePanel.Login, name, i).Canvas;
                if (size.IsEmpty) size = InterfaceImageIds.Find(InterfacePanel.Selection, name, i).Canvas;
                if (size.IsEmpty) size = new Size(12, 10);
                if (!blocks.TryGetValue(size, out var data))
                    blocks[size] = data = SampleLibrary.Record(size.Width, size.Height, 0, fullSize: true);
                records[i] = data;
            }
            SampleLibrary.Lib(root, Path.Combine("Data", name), count, records);
        }
        Library("Prguse", 2441);
        Library("Title", 670);
        Library("ChrSel", 936);
    }

    internal static void Prepare(string root)
    {
        PanelLayoutChecks.Prepare(root, MakeArt);
        Check(string.IsNullOrEmpty(Settings.AccountID) && string.IsNullOrEmpty(Settings.Password), "测试必须使用空白配置");
    }

    private static void Invoke(MirControl target, string method) =>
        target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(target, null);

    internal static void Visit(Action<string, MirControl> record)
    {
        // 登录场景的 Shown 会联网。仅构造控件，不激活场景，也不触发提交按钮。
        using (var scene = new LoginScene()) record("常规", scene);
        using (var login = new LoginDialog())
        {
            record("常规", login);
            using var keys = new InputKeyDialog(login);
            record("常规", keys);
            Invoke(keys, "UpdateKeys");
            record("常规", keys);
        }
        using (var account = new NewAccountDialog()) record("常规", account);
        using (var change = new ChangePasswordDialog()) record("常规", change);
        using (var select = new SelectScene([]))
        {
            record("未选人", select);
            select.Characters.Add(new SelectInfo { Index = 1, Name = "甲", Level = 20, Class = MirClass.Warrior });
            select.Characters.Add(new SelectInfo { Index = 2, Name = "乙", Level = 25, Class = MirClass.Wizard, Gender = MirGender.Female });
            select.CharacterButtons[0].InvokeMouseClick(EventArgs.Empty);
            record("已选人", select);
            select.CharacterButtons[1].InvokeMouseClick(EventArgs.Empty);
            record("已选人", select);
            select.Characters.Clear();
            Invoke(select, "UpdateInterface");
            record("未选人", select);
        }
        using var create = new NewCharacterDialog();
        create.Show();
        record("常规", create);
        create.WizardButton.InvokeMouseClick(EventArgs.Empty);
        create.FemaleButton.InvokeMouseClick(EventArgs.Empty);
        record("常规", create);
        create.TaoistButton.InvokeMouseClick(EventArgs.Empty);
        record("常规", create);
    }

    private static void Check(bool ok, string detail)
    {
        if (!ok) throw new InvalidOperationException(detail);
    }

    private static void CheckOverrides(string root)
    {
        LayoutStore.PatchDirectory = Path.Combine(root, "调整");
        string folder = Directory.CreateDirectory(Path.Combine(LayoutStore.PatchDirectory, LayoutStore.DirectoryName)).FullName;
        void Put(string name, string text) => File.WriteAllText(Path.Combine(folder, name + ".txt"), text);
        Put("LoginScene", "[常规/Version]\n位置=11,615");
        Put("LoginDialog", "[常规/窗口]\n大小=348,240\n[常规/AccountIDTextBox]\n位置=83,84\n[常规/PasswordTextBox]\n位置=83,107\n大小=138,16");
        Put("InputKeyDialog", "[常规/KeyButtons[0]]\n位置=10,44\n[常规/KeyEscButton]\n位置=10,10");
        Put("NewAccountDialog", "[常规/EMailTextBox]\n位置=220,310");
        Put("ChangePasswordDialog", "[常规/NewPassword2TextBox]\n位置=173,189");
        Put("SelectScene", "[未选人/NewCharacterButton]\n位置=220,700\n[已选人/CharacterButtons[1]]\n位置=621,288\n[已选人/StartGameButton]\n位置=120,710");
        Put("NewCharacterDialog", "[常规/NameTextBox]\n位置=320,265\n[常规/WizardButton]\n位置=372,295");
        using (var scene = new LoginScene())
            Check(scene.Version.Location == new Point(11, 615), "登录场景版本文字没有移动");
        using (var login = new LoginDialog())
        {
            Check(login.Location == new Point((Settings.ScreenWidth - 348) / 2, (Settings.ScreenHeight - 240) / 2) &&
                login.AccountIDTextBox.Location == new Point(83, 84) && login.PasswordTextBox.Location == new Point(83, 107) &&
                login.PasswordTextBox.Size == new Size(138, 16) && login.PasswordTextBox.Password && !login.OKButton.Enabled,
                "窗口改大后应居中，移动输入框保留密码遮罩和登录校验");
            using var keys = new InputKeyDialog(login);
            for (int i = 0; i < 3; i++)
            {
                var slots = keys.Controls.OfType<MirButton>().Where(b => b.BaseIndex == 1081).ToArray();
                Check(slots.Length == 36 && slots.Select(b => b.SkinSlot).SequenceEqual(Enumerable.Range(0, 36)) &&
                    slots[0].Location == new Point(10, 44) && keys.KeyEscButton.Location == new Point(10, 10),
                    "打乱键盘后应按固定键位重新排布");
                string digit = slots[0].Controls.OfType<MirLabel>().Single().Text;
                slots[0].InvokeMouseClick(EventArgs.Empty);
                Check(digit.Length == 1 && login.PasswordTextBox.Text == digit, "键面和实际按键不一致");
                keys.KeyDelButton.InvokeMouseClick(EventArgs.Empty);
                Check(login.PasswordTextBox.Text.Length == 0, "删除键失效");
                keys.KeyRandButton.InvokeMouseClick(EventArgs.Empty);
            }
        }
        using (var account = new NewAccountDialog())
            Check(account.EMailTextBox.Location == new Point(220, 310) && account.Password1TextBox.Password, "注册输入框");
        using (var change = new ChangePasswordDialog())
            Check(change.NewPassword2TextBox.Location == new Point(173, 189) && change.NewPassword2TextBox.Password, "改密输入框");
        using (var select = new SelectScene([]))
        {
            Check(!select.StartGameButton.Enabled && select.NewCharacterButton.Location == new Point(220, 700), "无角色不能开始");
            select.Characters.Add(new SelectInfo { Name = "甲", Class = MirClass.Warrior });
            select.Characters.Add(new SelectInfo { Name = "乙", Class = MirClass.Wizard, Gender = MirGender.Female });
            select.CharacterButtons[1].InvokeMouseClick(EventArgs.Empty);
            Check(select.CharacterButtons[1].Location == new Point(621, 288) && select.CharacterButtons[1].Selected &&
                select.CharacterButtons[1].Index == 666 && select.StartGameButton.Enabled &&
                select.CharacterDisplay.Index == 320 && select.StartGameButton.Location == new Point(120, 710) &&
                select.NewCharacterButton.Location != new Point(220, 700), "选人时应切换状态并保留选中图和角色动画");
            select.Characters.Clear();
            Invoke(select, "UpdateInterface");
            Check(!select.StartGameButton.Enabled && !select.CharacterDisplay.Visible &&
                select.CharacterButtons[1].Location == new Point(637, 298), "清空角色应撤销已选人布局");
        }
        using (var create = new NewCharacterDialog())
        {
            create.Show();
            create.WizardButton.InvokeMouseClick(EventArgs.Empty);
            Check(create.NameTextBox.Location == new Point(320, 265) && create.WizardButton.Location == new Point(372, 295) &&
                create.WizardButton.BaseIndex == 2430 && !create.OKButton.Enabled, "新建角色应保留职业切换和姓名校验");
        }
        Check(!File.Exists("Error.txt") || !File.ReadLines("Error.txt").Any(l => l.Contains("配置报错") && l.Contains(folder)),
            "有效配置不应报错");

        Put("SelectScene", "[未选人/NewCharacterButton]\n位置=210,710\n[未选人/ExitGame]\n位置=1900,717");
        using (var select = new SelectScene([]))
            Check(select.NewCharacterButton.Location != new Point(210, 710) && select.ExitGame.DisplayRectangle.Right <= Settings.ScreenWidth,
                "底图内按钮越界应还原整个状态");
        Put("NewCharacterDialog", "[常规/MaleButton]\n图=Title,30\n位置=320,343\n[常规/CharacterDisplay]\n图=Title,40");
        using (var create = new NewCharacterDialog())
            Check(create.MaleButton.BaseIndex == 2421 && create.MaleButton.Location == new Point(320, 343) &&
                create.CharacterDisplay.Index == 20, "性别和动画图号由程序控制，位置仍能调整");
        string log = File.ReadAllText("Error.txt");
        Check(log.Contains(Path.Combine(folder, "SelectScene.txt") + "｜第 4 行") && log.Contains("ExitGame」超出屏幕") &&
            log.Contains(Path.Combine(folder, "NewCharacterDialog.txt") + "｜第 2 行") && log.Contains("图由程序切换"),
            "报错应有路径、行号和原因");
    }

    public static void Run(string root)
    {
        string previous = Directory.GetCurrentDirectory();
        int total = 0;
        try
        {
            Prepare(root);
            foreach (var (width, height) in new[] { (1024, 768), (1280, 800), (1366, 768), (1920, 1080) })
            {
                Settings.ScreenWidth = Settings.Resolution = width;
                Settings.ScreenHeight = height;
                LayoutStore.PatchDirectory = Path.Combine(root, width.ToString());
                string folder = Directory.CreateDirectory(Path.Combine(LayoutStore.PatchDirectory, LayoutStore.DirectoryName)).FullName;
                Settings.UseLayoutFiles = false;
                var baseline = new List<string[]>();
                var exports = new Dictionary<(string Window, string State), string>();
                Visit((state, window) =>
                {
                    baseline.Add(PanelLayoutChecks.Snapshot(window));
                    string name = window.GetType().Name;
                    Check(PanelLayouts.States(name).Contains(state), $"{name} 没有登记 {state}");
                    exports.TryAdd((name, state), LayoutStore.ExportPanel(window, state));
                });

                void Compare(string title)
                {
                    int i = 0;
                    Visit((state, window) =>
                    {
                        var expected = baseline[i++];
                        var rows = PanelLayoutChecks.Snapshot(window);
                        Check(rows.SequenceEqual(expected), $"{title} {width} {window.GetType().Name} {state} {rows.Except(expected).FirstOrDefault()}");
                        total += rows.Length;
                    });
                    Check(i == baseline.Count, title + " 状态数不符");
                }
                Settings.UseLayoutFiles = true;
                Compare("无文件");
                foreach (var group in exports.GroupBy(p => p.Key.Window))
                    File.WriteAllText(Path.Combine(folder, group.Key + ".txt"), string.Concat(group.Select(p => p.Value)));
                Compare("导出回读");
                Check(!File.Exists("Error.txt") || !File.ReadLines("Error.txt").Any(l => l.Contains("配置报错")),
                    "内置排列导出后不能完整读取");
            }
            CheckOverrides(root);
            Console.WriteLine($"登录选人四档分辨率通过，逐控件比对 {total} 项，输入、打乱键位、切换角色和回退通过");
        }
        finally
        {
            Client.Program.Form?.Dispose();
            foreach (var lib in new[] { Libraries.Prguse, Libraries.Title, Libraries.ChrSel })
                lib.Dispose();
            Directory.SetCurrentDirectory(previous);
        }
    }
}
