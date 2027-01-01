using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using Client;
using Client.MirControls;
using Client.MirGraphics;
using Client.MirScenes;
using Client.MirScenes.Dialogs;

/// <summary>把别的版本整套界面按原号、原尺寸放进来：图库、藏控件、停靠、另外加的部件。图全是程序画的色块。</summary>
internal static class VersionInterfaceChecks
{
    private static int _passed;

    private static void Check(bool ok, string title)
    {
        if (!ok) throw new InvalidDataException(title);
        _passed++;
    }

    private static void Picture(string folder, string name, int width, int height, Color colour, ImageFormat format = null)
    {
        Directory.CreateDirectory(folder);
        using var image = new Bitmap(width, height, format == null ? PixelFormat.Format32bppArgb : PixelFormat.Format24bppRgb);
        using (var canvas = Graphics.FromImage(image)) canvas.Clear(colour);
        image.Save(Path.Combine(folder, name), format ?? ImageFormat.Png);
    }

    public static void Run(string root)
    {
        // 中文报错在没有控制台代码页的机器上也看得懂
        Console.SetOut(new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true });
        Console.SetError(new StreamWriter(Console.OpenStandardError()) { AutoFlush = true });
        string previous = Directory.GetCurrentDirectory();
        try
        {
            PanelLayoutChecks.Prepare(root);
            Settings.UseLayoutFiles = true;
            string skin = Path.Combine(root, "界面", "搬来的"), art = Path.Combine(skin, "图库"), layout = Path.Combine(skin, "布局");
            Directory.CreateDirectory(layout);
            Picture(Path.Combine(art, "ui_n"), "000336.png", 368, 330, Color.Maroon);
            Picture(Path.Combine(art, "ui_n"), "7.bmp", 30, 20, Color.Black, ImageFormat.Bmp);
            Picture(Path.Combine(art, "ui_n"), "8.png", 30, 20, Color.Black);
            Picture(Path.Combine(art, "ui_n"), "9.png", 300, 2, Color.Gold);
            Picture(Path.Combine(art, "黑底"), "8.png", 30, 20, Color.Black);
            File.WriteAllText(Path.Combine(art, "ui_n", "坏图.txt"), "不是图");
            File.WriteAllBytes(Path.Combine(art, "ui_n", "10.png"), new byte[40]);
            Directory.CreateDirectory(Path.Combine(art, "ui_n", "Placements"));
            File.WriteAllText(Path.Combine(art, "ui_n", "Placements", "8.txt"), "-12\r\n34\r\n");
            // 和引擎自带图库同名，套装里的要先用
            Picture(Path.Combine(art, "Prguse"), "100.png", 77, 33, Color.Navy);
            File.WriteAllText(Path.Combine(skin, "图号对照.txt"), "尺寸=随图\n黑底透明=黑底\n31000=ui_n,336\n31017-31019=ui_n,7\n");

            Folder(art);
            Docking();
            Slicing();
            Window(root, layout);
            Console.WriteLine($"别的版本整套界面检查通过 {_passed} 项");
        }
        finally
        {
            InterfaceImages.RestorePreview();
            LayoutStore.PatchDirectory = null;
            Client.Program.Form?.Dispose();
            foreach (var library in new[] { Libraries.Prguse, Libraries.Prguse2, Libraries.Title }) library.Dispose();
            Directory.SetCurrentDirectory(previous);
        }
    }

    private static void Folder(string art)
    {
        var log = new List<string>();
        using var pictures = new VersionPictures(art, ImageNumbers.Parse(["尺寸=随图", "黑底透明=黑底"], (_, _) => { }), log.Add);
        var ui = pictures.Find("UI_N");
        Check(ui != null && ui == pictures.Find("ui_n") && pictures.Find("没有的") == null, "图库按名字找，不分大小写");
        Check(ui.GetSize(336) == new Size(368, 330) && ui.GetTrueSize(336) == new Size(368, 330), "原号原尺寸，前面补零也认");
        Check(ui.GetOffSet(8) == new Point(-12, 34) && ui.GetOffSet(336) == Point.Empty, "导出工具给的偏移");
        ui.Resolve(7, true, out var bitmap);
        ui.Resolve(8, true, out var plain);
        pictures.Find("黑底").Resolve(8, true, out var listed);
        Check(bitmap.Pixels[3] == 0 && plain.Pixels[3] == 255 && listed.Pixels[3] == 0, "BMP 和点了名的图库去黑底，别的 PNG 保留");
        Check(ui.GetSize(10).IsEmpty && ui.GetSize(10).IsEmpty && log.Count == 1, $"坏图只报一次，当没有 {ui.GetSize(10)} {string.Join("/", log)}");
        Check(ui.GetSize(11).IsEmpty && log.Count == 1, "没有的号不报错");
    }

    private static void Docking()
    {
        var window = new Size(200, 100);
        var screen = new Size(1920, 1080);
        var places = Enumerable.Range(1, 9).Select(i => LayoutPieces.DockPoint((LayoutDock)i, Point.Empty, window, screen)).ToArray();
        Check(places.SequenceEqual(new[] { 0, 490, 980 }.SelectMany(y => new[] { 0, 860, 1720 }.Select(x => new Point(x, y)))), "九个停靠位");
        Check(LayoutPieces.DockPoint(LayoutDock.BottomRight, new Point(-10, -20), window, new Size(1024, 768)) == new Point(814, 648), "停靠加偏移");
        Check(LayoutPieces.DockPoint(LayoutDock.TopLeft, new Point(-9999, 9999), window, screen) == new Point(-180, 1060), "不会整个跑出屏幕");
    }

    private static void Slicing()
    {
        var whole = new Rectangle(10, 20, 100, 50);
        Check(LayoutGauge.Slice(whole, '下', 0.5) == (new Rectangle(10, 45, 100, 25), new Point(0, 25)), "血球从下往上涨");
        Check(LayoutGauge.Slice(whole, '左', 0.3) == (new Rectangle(10, 20, 30, 50), Point.Empty), "经验条从左往右涨");
        Check(LayoutGauge.Slice(whole, '右', 0.3) == (new Rectangle(80, 20, 30, 50), new Point(70, 0)), "从右往左涨");
        Check(LayoutGauge.Slice(whole, '上', 2) == (whole, Point.Empty), "超过满值按满画");
        Check(LayoutGauge.Slice(whole, '下', 0).Source.Height == 0 && LayoutGauge.Slice(whole, '下', 0.0001).Source.Height == 1 &&
            LayoutGauge.Slice(whole, '下', double.NaN).Source.Height == 0, "空血不画，残血留一线");
    }

    private static void Window(string root, string layout)
    {
        void Put(string name, string text) => File.WriteAllText(Path.Combine(layout, name + ".txt"), text);
        string state = BagLayouts.State(BagLayoutKind.TwoPages);
        string bagFile = $"[{state}/CloseButton]\n位置=336,6\n[{state}/WeightBar]\n显示=否\n[{state}/GoldLabel]\n颜色=#123456\n" +
            $"[{state}/Grid[*]]\n起点=22,40\n每行=8\n间距=41,41\n" +
            "[所有状态/+条]\n类型=血条\n数值=背包\n起头=左\n图=ui_n,9\n位置=1,2\n层=底\n[所有状态/+同名]\n类型=图\n图=Prguse,100\n位置=3,4\n" +
            "[所有状态/+字]\n类型=文字\n文字=没有的{空格}\n位置=5,6\n[所有状态/+缺图]\n类型=图\n[所有状态/+钮]\n类型=按钮\n图=ui_n,7,-1,-1,-1\n触发=背包,2\n大小=50,40\n";
        Put(BagLayouts.File, bagFile);
        Put("MiniMapDialog", "[展开/地图区]\n位置=8,30\n大小=99,88\n层=顶\n[所有状态/窗口]\n停靠=右上\n偏移=-10,10\n");
        Put("ChatNoticeDialog", "[常规/窗口]\n显示=否\n");

        Dictionary<string, (Point, Size, bool, Color)> Look(InventoryDialog bag) => new()
        {
            ["窗口"] = (bag.Location, bag.Size, bag.Visible, default), ["关"] = (bag.CloseButton.Location, bag.CloseButton.Size, bag.CloseButton.Visible, default),
            ["重"] = (bag.WeightBar.Location, bag.WeightBar.Size, bag.WeightBar.Visible, default), ["钱"] = (bag.GoldLabel.Location, default, bag.GoldLabel.Visible, bag.GoldLabel.ForeColour),
            ["格"] = (bag.Grid[9].Location, bag.Grid[9].Size, true, default)
        };
        InterfaceImages.SelectForLogin("自带");
        Dictionary<string, (Point, Size, bool, Color)> before;
        int children;
        using (var bag = new InventoryDialog())
        {
            bag.SetLayout(BagLayoutKind.TwoPages, false);
            bag.Show();
            before = Look(bag);
            children = bag.Controls.Count;
        }

        InterfaceImages.SelectForLogin("搬来的");
        using (var bag = new InventoryDialog())
        {
            bag.SetLayout(BagLayoutKind.TwoPages, false);
            bag.Show();
            Check(bag.Size == new Size(368, 330), $"背包窗口跟着别人的底图变大 {bag.Size}");
            Check(bag.CloseButton.Location == new Point(336, 6) && bag.CloseButton.Size == new Size(30, 20), "关闭按钮跟着图变大");
            Check(!bag.WeightBar.Visible && bag.GoldLabel.ForeColour == Color.FromArgb(255, 0x12, 0x34, 0x56), "藏负重条、换金币颜色");
            bag.WeightBar.Visible = true;
            Check(!bag.WeightBar.Visible, "程序再打开也还是藏着");
            Check(bag.Grid[9].Location == new Point(22 + 41, 40 + 41), $"格子按文件排 {bag.Grid[9].Location}");
            var added = bag.Controls.Where(c => c is LayoutGauge or LayoutAnimation or LayoutText || c is MirButton { BaseIndex: 7 }).ToArray();
            Check(bag.Controls[0] is LayoutGauge && added.OfType<LayoutAnimation>().Single().Size == new Size(77, 33), "垫底的在最下面；同名图库先用套装里的");
            Check(added.OfType<LayoutText>().Single().Text == "没有的{空格}", "不认识的空原样留着");
            Check(added.OfType<MirButton>().Single().Size == new Size(50, 40), "按钮点击范围可以另给");
            Check(File.Exists("Error.txt") && File.ReadAllText("Error.txt").Contains("缺图"), "缺图的部件说明原因");
            var gauge = bag.Controls[0];
            bag.SetLayout(BagLayoutKind.TwoPages, false);
            Check(bag.Controls[0] == gauge && bag.Controls.Count(c => c is LayoutText) == 1, "重排时不重复加、不重头放");
        }

        // 搬来的底图比自带的小，自带控件落在外面：只提示，不把整个窗口退回去
        Put(BagLayouts.File, $"[{state}/CloseButton]\n位置=336,6\n[{state}/QuestButton]\n位置=900,6\n");
        using (var bag = new InventoryDialog())
        {
            bag.SetLayout(BagLayoutKind.TwoPages, false);
            Check(bag.CloseButton.Location == new Point(336, 6) && bag.QuestButton.Location == new Point(900, 6), $"背包按钮在外面也照摆 {bag.CloseButton.Location} {bag.QuestButton.Location}");

            // 边改边看：存盘后马上按新的摆，删掉的段也回到自带位置
            Settings.WatchLayoutFiles = true;
            LayoutStore.Watch();
            Put(BagLayouts.File, $"[{state}/CloseButton]\n位置=300,20\n显示=否\n");
            Thread.Sleep(600);
            LayoutPieces.Process();
            Settings.WatchLayoutFiles = false;
            Check(bag.CloseButton.Location == new Point(300, 20) && !bag.CloseButton.Visible && bag.QuestButton.Location.X < 300, $"存盘后马上重摆 {bag.CloseButton.Location} {bag.QuestButton.Location}");
        }
        Put(BagLayouts.File, bagFile);

        // 换回自带，什么都不留下
        InterfaceImages.SelectForLogin("自带");
        using (var bag = new InventoryDialog())
        {
            bag.SetLayout(BagLayoutKind.TwoPages, false);
            bag.Show();
            var after = Look(bag);
            Check(bag.Controls.Count == children && before.All(row => row.Value.Equals(after[row.Key])),
                "换回自带后和原来不一样：" + string.Join("；", before.Where(row => !row.Value.Equals(after[row.Key])).Select(row => $"{row.Key} {row.Value} {after[row.Key]}")));
        }

        // 小地图：地图画在哪、盖不盖在边框上、停在屏幕哪个角
        var fallback = new Rectangle(1, 2, 3, 4);
        Check(LayoutStore.Area("MiniMapDialog", "展开", "地图区", fallback) == fallback && !LayoutStore.AreaOnTop("MiniMapDialog", "展开", "地图区"), "没写就用原来的地方");
        LayoutStore.Forget();
        InterfaceImages.SelectForLogin("搬来的");
        Check(LayoutStore.Area("MiniMapDialog", "展开", "地图区", fallback) == new Rectangle(8, 30, 99, 88) && LayoutStore.AreaOnTop("MiniMapDialog", "展开", "地图区"), "地图区按文件");
        var scene = (GameScene)RuntimeHelpers.GetUninitializedObject(typeof(GameScene));
        GameScene.Scene = scene;
        typeof(MirControl).GetProperty(nameof(MirControl.Controls))!.SetValue(scene, new List<MirControl>());
        foreach (var (width, height) in new[] { (1024, 768), (1920, 1080) })
        {
            Settings.ScreenWidth = Settings.Resolution = width;
            Settings.ScreenHeight = height;
            using var map = scene.MiniMapDialog = new MiniMapDialog();
            LayoutPieces.Process();
            Check(map.Location == new Point(width - map.Size.Width - 10, 10), $"{width} 小地图停靠 {map.Location}");
        }

        Put("MiniMapDialog", "[展开/MailButton]\n位置=900,900\n[展开/BigMapButton]\n位置=7,8\n");
        using (var map = scene.MiniMapDialog = new MiniMapDialog())
            Check(map.MailButton.Location == new Point(900, 900) && map.BigMapButton.Location == new Point(7, 8) &&
                File.ReadAllText("Error.txt").Contains("照样摆上了"), "一个按钮在外面，别的照样按文件，不把整个窗口退回去");

        // 窗口外面的按钮看得见就点得到；比屏幕大的底图不用；换成比自带高的底栏，多出来那截也点得到
        Picture(Path.Combine(Path.GetDirectoryName(layout)!, "图库", "ui_n"), "20.png", 1024, 300, Color.Gray);
        Picture(Path.Combine(Path.GetDirectoryName(layout)!, "图库", "ui_n"), "21.png", 3000, 100, Color.Gray);
        string numbers = Path.Combine(Path.GetDirectoryName(layout)!, "图号对照.txt"), kept = File.ReadAllText(numbers);
        File.WriteAllText(numbers, kept + "30601=ui_n,20\n35000=ui_n,21\n");
        InterfaceImages.SelectForLogin("自带");
        InterfaceImages.SelectForLogin("搬来的");
        using (var map = scene.MiniMapDialog = new MiniMapDialog())
        {
            map.Location = new Point(100, 100);
            Check(map.Size == new Size(126, 154) && File.ReadAllText("Error.txt").Contains("还大，用自带图"), $"比屏幕大的图不用 {map.Size}");
            Check(map.IsMouseOver(new Point(1002, 1002)) && !map.IsMouseOver(new Point(900, 900)), "窗口外面的按钮点得到，旁边空地不算");
        }
        using (var bar = new MainDialog())
            Check(bar.Size == new Size(1024, 300) && bar.IsMouseOver(new Point(bar.Location.X + 500, bar.Location.Y + 250)), $"底栏多出来那截点得到 {bar.Size}");
        File.WriteAllText(numbers, kept);
        InterfaceImages.SelectForLogin("自带");
        InterfaceImages.SelectForLogin("搬来的");

        // 没有布局文件时，对话滑块和原来一个像素不差
        using (var talk = scene.NPCDialog = new NPCDialog())
        {
            foreach (int count in new[] { 9, 20, 60 })
            {
                talk.NewText(Enumerable.Range(1, count).Select(i => "第" + i + "行").ToList());
                int pages = count - talk.MaximumLines;
                for (int index = 0; index <= pages; index++)
                {
                    Check(talk.PositionBar.Location == new Point(417, Math.Clamp(48 + index * (108 / pages), 47, 155)), $"{count} 行第 {index} 格滑块 {talk.PositionBar.Location}");
                    talk.DownButton.InvokeMouseClick(null);
                }
            }
        }

        // 对话：脚本自定面板的行数听脚本的；搬来的花边不留在自定面板上
        LayoutStore.Forget();
        Put("NPCDialog", "[所有状态/正文区]\n位置=10,40\n大小=300,54\n[所有状态/+花边]\n类型=图\n图=ui_n,7\n");
        using (var talk = scene.NPCDialog = new NPCDialog())
        {
            talk.NewText(Enumerable.Range(1, 12).Select(i => "第" + i + "行").ToList());
            Check(talk.MaximumLines == 3 && talk.Controls.OfType<LayoutAnimation>().Count() == 1, $"正文区 54 高是三行 {talk.MaximumLines}");
            talk.NewText(new[] { "<Panel|width=400|height=404>" }.Concat(Enumerable.Range(1, 15).Select(i => "第" + i + "行")).ToList());
            Check(talk.MaximumLines == 20 && !talk.Controls.OfType<LayoutAnimation>().Any(), $"自定面板 404 高是二十行 {talk.MaximumLines}");
            talk.NewText(["一行"]);
            Check(talk.MaximumLines == 3 && talk.Controls.OfType<LayoutAnimation>().Count() == 1, "回到普通页又照文件");
        }

        scene.Visible = true;
        Panels(scene);
        scene.Visible = false;

        // 一行里面的图标、名字、价格单独摆；写错的说出能写哪些
        Put("NPCGoodsDialog", "[所有状态/Cells[*].NameLabel]\n位置=60,3\n颜色=#00FF00\n[所有状态/Cells[*].PriceLabel]\n位置=150,8\n[所有状态/Cells[2].PriceLabel]\n显示=否\n" +
            "[所有状态/Cells[*].物品图]\n位置=5,2\n[所有状态/Cells[*].名字]\n位置=1,1\n");
        using (var shop = scene.NPCGoodsDialog = new NPCGoodsDialog(PanelType.Buy))
        {
            void Same(string title) => Check(shop.Cells.All(c => c.NameLabel.Location == new Point(60, 3) && c.NameLabel.ForeColour.ToArgb() == Color.Lime.ToArgb() &&
                c.PriceLabel.Location == new Point(150, 8) && c.IconLocation == new Point(5, 2)) && shop.Cells[1].PriceLabel.Visible == shop.Cells[1].Visible && !shop.Cells[2].PriceLabel.Visible, title);
            LayoutStore.Restore(shop);
            LayoutStore.Apply(shop, "NPCGoodsDialog", "主店", 0);
            Same("货物行里的名字、价格、物品图单独摆");
            Check(File.ReadAllText("Error.txt").Contains("能写的有 NameLabel、PriceLabel、CountLabel、NewIcon、物品图"), "写错名字时列出能写的");
            Put("NPCGoodsDialog", "[所有状态/Cells[*].物品图]\n显示=否\n");
            LayoutStore.Reapply(shop);
            Check(shop.Cells.All(c => c.IconHidden && c.IconLocation == Point.Empty && c.NameLabel.Location == new Point(44, 0) && c.PriceLabel.Location == new Point(44, 14)), "去掉就回到自带的位置");
        }
        Put("CharacterDialog", "[技能/Magics[*].SkillButton]\n位置=3,1\n[技能/Magics[*].LevelImage]\n显示=否\n[技能/Magics[*].NameLabel]\n位置=44,2\n[装备/Grid[0].NameLabel]\n位置=1,1\n");
        using (var me = new CharacterDialog(MirGridType.Equipment, GameScene.User))
        {
            LayoutStore.Restore(me);
            me.AutoSize = false;
            me.Size = new Size(264, 380);
            LayoutStore.Apply(me, "CharacterDialog", "技能", 0);
            Check(me.Magics.All(m => m.SkillButton.Location == new Point(3, 1) && m.CoolDown.Location == new Point(3, 1) && m.LevelImage.LayoutHidden && m.NameLabel.Location == new Point(44, 2)), "技能图标和冷却一起挪，等级图能藏");
            LayoutStore.Restore(me);
            Check(me.Magics.All(m => m.SkillButton.Location == new Point(36, 0) && m.CoolDown.Location == new Point(36, 0) && !m.LevelImage.LayoutHidden), "技能行还原");
        }

        // 常驻按钮：套装里有这张图就用套装的，不另画框；没有就照旧
        using (var bar = new MainButtonBar())
        {
            bar.Receive(new ServerPackets.MainButtonList { Enabled = true, Buttons =
            [
                new MainButtonInfo { Name = "活动", Library = "ui_n", Index = 7, HoverIndex = -1, PressIndex = -1 },
                new MainButtonInfo { Name = "签到", Library = "没有的库", Index = 7, Text = "签到" }
            ] });
            var shown = bar.Controls.ToArray();
            Check(shown[0] is MirButton { Border: false } own && own.Library == InterfaceImages.Current.Pictures.Find("ui_n") && own.Size == own.Library.GetSize(7) && shown[1] is MirLabel { Border: true }, "常驻按钮用搬来的图");
        }

        // 确认框：换底图、挪按钮、重新居中，没有的按钮不报错
        Put("MirMessageBox", "[所有状态/窗口]\n图=ui_n,336\n[是否/YesButton]\n位置=40,280\n[所有状态/CancelButton]\n位置=1,1\n[所有状态/Label]\n颜色=#FF0000\n");
        long logged = new FileInfo("Error.txt").Length;
        var active = MirScene.ActiveScene;
        MirScene.ActiveScene = scene;
        try
        {
            using var ask = new MirMessageBox("要回收吗？", MirMessageBoxButtons.YesNo);
            ask.Show();
            Check(ask.Size == new Size(368, 330) && ask.Location == new Point((1920 - 368) / 2, (1080 - 330) / 2) &&
                ask.YesButton.Location == new Point(40, 280) && ask.NoButton.Location == new Point(360, 157) &&
                ask.Label.ForeColour.ToArgb() == Color.Red.ToArgb() && new FileInfo("Error.txt").Length == logged, $"确认框按文件摆 {ask.Size} {ask.Location}");
        }
        finally { MirScene.ActiveScene = active; }

        // 没有单独列出状态的窗口统一用「常规」，能藏整个窗口
        Settings.ScreenWidth = Settings.Resolution = 1024;
        Settings.ScreenHeight = 768;
        // 同一个文件可以给某个分辨率另写一份
        Put("MiniMapDialog@1920", "[所有状态/窗口]\n停靠=左下\n");
        Settings.ScreenWidth = Settings.Resolution = 1920;
        Settings.ScreenHeight = 1080;
        using (var map = scene.MiniMapDialog = new MiniMapDialog())
        {
            LayoutPieces.Process();
            Check(map.Location == new Point(0, 1080 - map.Size.Height), $"1920 单独一份 {map.Location}");
        }
        LayoutStore.Forget();
    }

    /// <summary>脚本面板：和普通对话同一个类，各挂各的，不吃对话框的布局文件，空白处让给地图。</summary>
    private static void Panels(GameScene scene)
    {
        ServerPackets.ScriptPanel Frame(string name, int instance, params string[] lines) => new()
        { Name = name, Instance = instance, Open = true, Library = "ui_n", Image = 336, X = 700, Y = 20, TextX = 30, TextY = 40, Movable = true, Lines = [.. lines] };
        NPCDialog Find(string name) => scene.Controls.OfType<NPCDialog>().FirstOrDefault(p => p.PanelName == name);

        using var talk = scene.NPCDialog = new NPCDialog { Parent = scene, Visible = false };
        talk.NewText(["普通对话"]);
        int chrome = scene.Controls.Count;
        scene.ReceiveScriptPanel(Frame("一", 1, "第一行", "<看看/@看看>", "<Button|x=400|y=5|text=领|link=@领>"));
        var one = Find("一");
        Check(one is { Visible: true, Movable: true } && one.Size == new Size(368, 330) && one.Location == new Point(700, 20) &&
            one.Library == InterfaceImages.Current.Pictures.Find("ui_n") && one.Index == 336 && one.TextLabel[0].Location == new Point(30, 40), "底图用套装图库的原图，字按偏移摆");
        Check(!one.CloseButton.Visible && !one.HelpButton.Visible && !one.NameLabel.Visible && !one.UpButton.Visible && !one.Controls.OfType<LayoutAnimation>().Any(), "没有对话框的按钮，也不吃对话框的布局文件");
        Check(one.IsMouseOver(new Point(1060, 300)) && one.IsMouseOver(new Point(1105, 30)) && !one.IsMouseOver(new Point(1105, 300)), "按钮摆在底图外面也点得到");

        var bare = Frame("二", 2, "<Button|x=10|y=10|text=活动|link=@甲>", "<Button|x=200|y=10|text=充值|link=@乙>");
        bare.Image = -1;
        bare.Y = 400;
        scene.ReceiveScriptPanel(bare);
        var two = Find("二");
        Check(two.IsMouseOver(new Point(715, 415)) && !two.IsMouseOver(new Point(850, 415)) && two.Size.Width >= 200, $"没有底图的面板，按钮中间让给地图 {two.Size}");
        Check(scene.Controls.IndexOf(one) < scene.Controls.IndexOf(two), "先来的在下面");

        // 原地换内容：拖走的不拉回来，写了重摆的才拉
        one.Location = new Point(300, 300);
        scene.ReceiveScriptPanel(Frame("一", 1, "换了"));
        Check(Find("一") == one && one.Location == new Point(300, 300) && one.TextLabel[0].Text == "换了" && !one.Controls.OfType<NpcLayoutBoxButton>().Any(), "只换内容，位置留着，旧按钮没有剩");
        Check(talk.TextLabel[0].Text == "普通对话" && !talk.Visible && two.Controls.OfType<NpcLayoutBoxButton>().Count() == 2, "别的面板和普通对话没动");
        var reset = Frame("一", 1, "换了");
        reset.Reset = true;
        scene.ReceiveScriptPanel(reset);
        Check(one.Location == new Point(700, 20), "写了重摆就回到脚本的位置");
        one.Hide();
        Check(!one.Visible, "面板自己收起，不去关别的窗口");

        // 搬来的脚本把底写在内容里：小图标多大，面板就多大
        var icon = Frame("图标", 5, "<Panel|width=40|height=24>", "<Button|x=0|y=0|text=领|link=@领>");
        icon.Image = -1;
        scene.ReceiveScriptPanel(icon);
        Check(Find("图标").Size == new Size(40, 24) && !Find("图标").IsMouseOver(new Point(760, 60)), $"小图标的面板不撑大 {Find("图标").Size}");

        var odd = Frame("三", 3, "没有图");
        odd.Library = "没有的图库";
        scene.ReceiveScriptPanel(odd);
        Check(Find("三") is { DrawImage: false, Visible: true } && File.ReadAllText("Error.txt").Contains("没有的图库/336 找不到"), "图找不到只显示字，写进日志");

        // 余额变了只重画写着余额的面板，普通对话不动，拖走的不拉回来
        var money = Frame("钱", 4, "余额 \uE0000\uE001", "<COUNTDOWN|seconds=60|text=剩 %d>");
        money.Reset = true;
        const System.Reflection.BindingFlags Hidden = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var balances = typeof(GameScene).GetField("_currencies", Hidden);
        object before = balances.GetValue(scene);
        balances.SetValue(scene, Array.Empty<ServerPackets.CurrencyDisplayEntry>());
        scene.ReceiveScriptPanel(money);
        var purse = Find("钱");
        purse.Location = new Point(200, 200);
        string empty = purse.TextLabel[0].Text;
        balances.SetValue(scene, new[] { new ServerPackets.CurrencyDisplayEntry("泡点", 0, true, Point.Empty, 77) });
        typeof(GameScene).GetMethod("RefreshPanelCurrency", Hidden).Invoke(scene, null);
        Check(purse.TextLabel[0].Text == "余额 77" && empty != "余额 77" && purse.Location == new Point(200, 200) && talk.TextLabel[0].Text == "普通对话", $"余额变了面板跟着变 {purse.TextLabel[0].Text}");
        balances.SetValue(scene, before);

        foreach (string name in new[] { "一", "二", "三", "钱", "图标", "没开过" }) scene.ReceiveScriptPanel(new ServerPackets.ScriptPanel { Name = name });
        Check(scene.Controls.Count == chrome && one.IsDisposed && two.IsDisposed, $"关掉以后什么都不剩 {scene.Controls.Count - chrome}");

        Check(NPCDialog.Fit(10, 100, 1024, 1920) == 10 && NPCDialog.Fit(462, 100, 1024, 1920) == 910 && NPCDialog.Fit(900, 100, 1024, 1920) == 1796 && NPCDialog.Fit(900, 100, 0, 1920) == 900, "小画面的坐标搬到大画面");
        Check(NPCDialog.Fit(1100, 100, 0, 1024) == 924 && NPCDialog.Fit(-200, 100, 0, 1024) == 0 && NPCDialog.Fit(-20, 100, 0, 1024) == -20, "整个在画面外的拉回来，露一点的照写的摆");
    }
}
