using System.Reflection;
using System.Runtime.CompilerServices;
using Client;
using Client.MirControls;
using Client.MirGraphics;
using Client.MirObjects;
using Client.MirScenes;
using Client.MirScenes.Dialogs;

internal static class PanelLayoutChecks
{
    private static readonly (int Width, int Height)[] Screens =
        [(1024, 768), (1280, 800), (1366, 768), (1920, 1080)];

    private static void MakeArt(string root)
    {
        // 只用自制尺寸样本。两端像素不透明，取可见区域时有明确的宽高。
        static byte[] Block(int w, int h) => SampleLibrary.Record(w, h, 95, fullSize: true);
        var generic = Block(12, 10);
        void Library(string name, int count, params (int Index, int Width, int Height)[] sizes)
        {
            var records = Enumerable.Range(0, count).ToDictionary(i => i, _ => generic);
            foreach (var (index, w, h) in sizes) records[index] = Block(w, h);
            SampleLibrary.Lib(root, Path.Combine("Data", name), count, records);
        }
        Library("Prguse", 2300, (1, 1024, 150), (2, 1024, 150), (8, 1004, 7), (76, 74, 12),
            (12, 65, 95), (13, 69, 104), (2012, 2, 21), (2013, 2, 69), (2014, 2, 116), (2015, 7, 14),
            (2034, 629, 15), (2090, 126, 154), (2091, 126, 45), (2221, 629, 67), (2224, 629, 115), (2227, 629, 163));
        Library("Title", 500, (466, 222, 180), (467, 222, 180));
        Library("Prguse2", 400, (360, 21, 21));
    }

    internal static void Prepare(string root)
    {
        Directory.SetCurrentDirectory(root);
        MakeArt(root);
        Settings.P_Client = root + Path.DirectorySeparatorChar;
        Settings.Load();
        Settings.FullScreen = Settings.TopMost = false;
        Settings.TransparentChat = false;
        Client.Program.Form = new CMain();
        CMain.Cursors = Enumerable.Repeat(Cursors.Default, 8).ToArray();
        GameScene.User = new UserObject { Inventory = new UserItem[86] };
    }

    internal static void Visit(Action<string, MirImageControl> record)
    {
        var scene = (GameScene)RuntimeHelpers.GetUninitializedObject(typeof(GameScene));
        GameScene.Scene = scene;
        using var main = scene.MainDialog = new MainDialog();
        using var chat = scene.ChatDialog = new ChatDialog();
        using var channels = scene.ChatControl = new ChatControlBar();
        using var map = scene.MiniMapDialog = new MiniMapDialog();
        using var durability = scene.DuraStatusPanel = new DuraStatusDialog();
        using var options = scene.ChatOptionDialog = new ChatOptionDialog();
        record(Settings.Resolution == 1024 ? "标准" : "宽屏", main);
        record("常规", channels);
        record("四行", chat);
        chat.ChangeSize();
        record("七行", chat);
        chat.ChangeSize();
        record("十一行", chat);
        chat.ChangeSize();
        record("四行", chat);
        record("展开", map);
        map.Toggle();
        record("收起", map);
        map.Toggle();
        record("展开", map);
        record("过滤", options);
        var tab = typeof(ChatOptionDialog).GetMethod("SwitchTab", BindingFlags.NonPublic | BindingFlags.Instance)!;
        tab.Invoke(options, [1]);
        record("背景", options);
        tab.Invoke(options, [0]);
        record("过滤", options);
    }

    internal static string[] Snapshot(MirControl window)
    {
        var rows = new List<string>();
        void Capture(MirControl control, string path)
        {
            string image = "";
            if (control is MirImageControl graphic)
            {
                string library = typeof(Libraries).GetFields(BindingFlags.Public | BindingFlags.Static)
                    .FirstOrDefault(f => f.FieldType == typeof(MLibrary) && f.GetValue(null) == graphic.Library)?.Name;
                image = control is MirButton button
                    ? $"{library} {button.BaseIndex} {button.HoverIndex} {button.PressedIndex} {button.DisabledIndex}"
                    : $"{library} {graphic.Index}";
            }
            rows.Add($"{path} {control.GetType().Name} {control.Location} {control.Size} {image} {control.Visible} {control.Enabled}");
            for (int i = 0; i < control.Controls.Count; i++) Capture(control.Controls[i], $"{path}.{i}");
        }
        Capture(window, window.GetType().Name);
        return rows.ToArray();
    }

    private static void Check(bool ok, string title)
    {
        if (!ok) throw new InvalidDataException(title);
    }

    private static void CheckFeatureSwitches()
    {
        var scene = (GameScene)RuntimeHelpers.GetUninitializedObject(typeof(GameScene));
        GameScene.Scene = scene;
        typeof(MirControl).GetProperty(nameof(MirControl.Controls))!.SetValue(scene, new List<MirControl>());
        var disabled = typeof(GameScene).GetProperty("DisabledFeatures", BindingFlags.Instance | BindingFlags.NonPublic)!;
        disabled.SetValue(scene, GameFeature.Ranking | GameFeature.AutoPlay | GameFeature.Appearance | GameFeature.Market);
        scene.KeyboardLayoutDialog = (KeyboardLayoutDialog)RuntimeHelpers.GetUninitializedObject(typeof(KeyboardLayoutDialog));
        using var main = scene.MainDialog = new MainDialog();
        using var chat = scene.ChatDialog = new ChatDialog();
        using var rank = scene.RankingDialog = new RankingDialog { Visible = false };
        using var auto = scene.AutoPlayDialog = new AutoPlayDialog { Visible = false };
        using var looks = scene.ExtraLookDialog = new ExtraLookDialog { Visible = false };
        using var market = scene.TrustMerchantDialog = new TrustMerchantDialog { Visible = false };
        var keyDown = typeof(GameScene).GetMethod("GameScene_KeyDown", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var original = CMain.InputKeys.Keylist;
        try
        {
            CMain.InputKeys.Keylist = [
                new KeyBind { function = KeybindOptions.AutoPlayWindow, Key = Keys.F12 },
                new KeyBind { function = KeybindOptions.Ranking, Key = Keys.R },
                new KeyBind { function = KeybindOptions.AutoPlayToggle, Key = Keys.F11 }];
            foreach (Keys key in new[] { Keys.F12, Keys.R, Keys.F11 })
                Closed(() => keyDown.Invoke(scene, [scene, new KeyEventArgs(key)]), key.ToString());
            Closed(auto.Show, "内挂");
            Closed(rank.Show, "排行");
            Closed(looks.Toggle, "外观页");
            Closed(() => market.Show(), "公共市场");
            using var bag = scene.InventoryDialog = new InventoryDialog();
            market.Show(collect: MarketPanelType.Auction);
            foreach (var tab in new[] { MarketPanelType.Auction, MarketPanelType.Consign })
            {
                market.TMerchantDialog(tab, received: true);
                Check(market.Visible && !market.MarketButton.Visible && market.CollectSoldButton.Visible &&
                    !market.SellNowButton.Visible && !market.SellItemButton.Visible && !market.PriceTextBox.Visible &&
                    !market.ItemCell.Visible && market.ConsignmentButton.Visible && market.AuctionButton.Visible,
                    $"取回页显示错误 {tab}");
            }
            market.Hide();
            disabled.SetValue(scene, GameFeature.None);
            looks.Toggle();
            Check(looks.Visible, "重新开放后外观页无法打开");
        }
        finally { CMain.InputKeys.Keylist = original; }

        void Closed(Action action, string name)
        {
            int before = chat.FullHistory.Count;
            action();
            Check(!auto.Visible && !rank.Visible && !looks.Visible && !market.Visible && !AutoPlay.Hunting &&
                chat.FullHistory.Count == before + 1 && chat.FullHistory[^1].Text == "本区没开",
                $"{name} 关闭时应只显示一次提示");
        }
    }

    public static void Run(string root)
    {
        string previous = Directory.GetCurrentDirectory();
        int checkedControls = 0;
        try
        {
            Prepare(root);
            foreach (var (width, height) in Screens)
            {
                Settings.ScreenWidth = Settings.Resolution = width;
                Settings.ScreenHeight = height;
                string folder = Path.Combine(root, width.ToString());
                LayoutStore.PatchDirectory = folder;
                string path = Directory.CreateDirectory(Path.Combine(folder, LayoutStore.DirectoryName)).FullName;
                var expected = new List<string[]>();
                Settings.UseLayoutFiles = false;
                var exports = new Dictionary<(string File, string State), string>();
                Visit((state, panel) =>
                {
                    expected.Add(Snapshot(panel));
                    exports.TryAdd((panel.GetType().Name, state), LayoutStore.ExportPanel(panel, state));
                });
                Settings.UseLayoutFiles = true;
                void Compare(string label)
                {
                    int next = 0;
                    Visit((state, panel) =>
                    {
                        var actual = Snapshot(panel);
                        var match = expected[next++];
                        Check(match.SequenceEqual(actual), $"{label} {width} {panel.GetType().Name} {state} {actual.Except(match).FirstOrDefault()}");
                        checkedControls += actual.Length;
                    });
                    Check(next == expected.Count, "没有遍历所有状态");
                }
                Compare("无文件");
                int previousErrors = File.Exists("Error.txt") ? File.ReadLines("Error.txt").Count() : 0;
                void Put(string window, string text) => File.WriteAllText(Path.Combine(path, window + ".txt"), text);
                foreach (var file in exports.GroupBy(e => e.Key.File))
                    Put(file.Key, string.Concat(file.Select(e => e.Value)));
                Compare("导出回读");
                Check(!File.Exists("Error.txt") || !File.ReadLines("Error.txt").Skip(previousErrors).Any(s => s.Contains("配置报错｜") && s.Contains(path)),
                    "导出文件应该能直接读回");
                Put("MainDialog", "[标准/InventoryButton]\n位置=865,60\n大小=23,24\n图=Prguse,100,101,102,103\n" +
                    "[宽屏/InventoryButton]\n位置=877,62\n大小=23,24\n图=Prguse,100,101,102,103\n" +
                    "[标准/ExperienceBar]\n位置=2,3\n[宽屏/ExperienceBar]\n位置=2,3");
                Put("ChatDialog", "[四行/HomeButton]\n位置=601,1\n[七行/ChatTextBox]\n位置=2,101\n" +
                    "[十一行/EndButton]\n位置=601,141\n[四行/PositionBar]\n位置=20,30\n[七行/CountBar]\n图=Prguse,100");
                Put("ChatControlBar", "[常规/SizeButton]\n位置=555,1\n[常规/NormalButton]\n图=Prguse,100");
                Put("MiniMapDialog", "[展开/MailButton]\n位置=6,131\n[收起/MailButton]\n位置=8,22\n[收起/LightSetting]\n图=Prguse,100");
                Put("ChatOptionDialog", "[过滤/CloseButton]\n位置=193,5\n[背景/CloseButton]\n位置=191,7");
                Settings.UseLayoutFiles = false;
                Compare("关开关");
                Settings.UseLayoutFiles = true;
                Visit((state, panel) =>
                {
                    bool ok = panel switch
                    {
                        MainDialog bar => bar.InventoryButton.Location == (width == 1024 ? new Point(865, 60) : new Point(877, 62)) &&
                            bar.InventoryButton.Size == new Size(23, 24) && bar.InventoryButton is
                                { BaseIndex: 100, HoverIndex: 101, PressedIndex: 102, DisabledIndex: 103 } &&
                            bar.ExperienceBar.Location == new Point(9, 143),
                        ChatDialog box => box.PositionBar.Location == new Point(619, 16) &&
                            box.CountBar.Index == 2012 + box.WindowSize &&
                            box.HomeButton.Location == new Point(state == "四行" ? 601 : 618, 1) &&
                            box.ChatTextBox.Location == (state == "七行" ? new Point(2, 101) : new Point(1, state == "四行" ? 54 : 150)) &&
                            box.EndButton.Location == (state == "十一行" ? new Point(601, 141) : new Point(618, state == "四行" ? 45 : 93)),
                        ChatControlBar controls => controls.SizeButton.Location == new Point(555, 1) && controls.NormalButton.BaseIndex != 100,
                        MiniMapDialog mini => mini.MailButton.Location == (state == "展开" ? new Point(6, 131) : new Point(8, 22)) &&
                            mini.LightSetting.Index == 2093 && mini.Location == new Point(width - 126, 0),
                        ChatOptionDialog options => options.CloseButton.Location == (state == "过滤" ? new Point(193, 5) : new Point(191, 7)),
                        _ => false
                    };
                    Check(ok, $"按状态读取 {width} {panel.GetType().Name} {state}");
                });
                if (width == 1024)
                {
                    Put("MainDialog", "[标准/InventoryButton]\n位置=1800,0\n[标准/SkillButton]\n位置=900,72");
                    using var bad = new MainDialog();
                    Check(Snapshot(bad).SequenceEqual(expected[0]), "按钮跑出窗口时整份状态还原");
                    Put("MainDialog", "[标准/InventoryButton]\n大小=abc\n位置=888,70\n[旧状态/技能]\n位置=3,2");
                    using var valid = new MainDialog();
                    Check(valid.InventoryButton.Location == new Point(888, 70), "坏行不影响好行");
                    Put("MainDialog", "[标准/InventoryButton]\n位置=901,60\n大小=2048,30");
                    using var huge = new MainDialog();
                    Check(Snapshot(huge).SequenceEqual(expected[0]), "尺寸超出时按钮和它的标签一起还原");
                    var log = File.ReadAllText("Error.txt");
                    Check(log.Contains(Path.Combine(path, "MainDialog.txt") + "｜第 2 行") && log.Contains("旧状态") &&
                        log.Contains("滚动槽") && log.Contains("第 3 行｜「标准」「InventoryButton」比窗口大"),
                        "配置错误记录文件、行号和原因");
                }
            }
            CheckFeatureSwitches();
            Console.WriteLine("关闭排行、内挂、外观和寄售后，按键与点击仅提示一次，寄售仍能取回");
            Console.WriteLine($"主界面四档分辨率通过，逐控件比对 {checkedControls} 项");
        }
        finally
        {
            Client.Program.Form?.Dispose();
            foreach (var lib in new[] { Libraries.Prguse, Libraries.Prguse2, Libraries.Title }) lib.Dispose();
            Directory.SetCurrentDirectory(previous);
        }
    }
}
