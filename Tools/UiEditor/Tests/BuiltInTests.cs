// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing;
using PatchConverter;
using UiEditor;

internal static class BuiltInTests
{
    private static void Check(bool ok, string what)
    {
        if (!ok) throw new Exception("不对：" + what);
    }

    public static void Run(string root, Action<string, Action> test)
    {
        test("自带窗口：编号留空不串图，同一原图按用途分别映射", () =>
        {
            var list = BuiltInPictures.All;
            Check(list.Count == 173 && list.Select(x => x.Number).Distinct().Count() == 173, "编号重复或漏号");
            Check(list.All(p => BuiltInPictures.Find(p.Group, p.Library.ToLowerInvariant(), p.Index) == p), "反查");
            Check(list.All(p => p.Number != 30004), "没有灰图就留号");
            Check(BuiltInPictures.Find(PictureGroup.Bag, "Prguse2", 360)?.Number == 31017, "背包关闭");
            Check(BuiltInPictures.Find(PictureGroup.Chat, "Prguse2", 360)?.Number == 34073, "聊天关闭");
            Check(BuiltInPictures.Find(PictureGroup.MiniMap, "Prguse", 2095)?.Number == 35604, "光照顺序");
            foreach (var layout in new[] { BagLayoutKind.Tall, BagLayoutKind.Square, BagLayoutKind.Wide })
                Check(BuiltInPictures.Find(PictureGroup.Bag, "单页", (int)layout)?.Size == BagLayouts.Shape(layout).Size, "单页尺寸");
        });
        test("自带窗口：按编号核对整张 PNG，区分缺图、尺寸不对和坏图", () =>
        {
            string input = Path.Combine(root, "按编号放图");
            Directory.CreateDirectory(input);
            string PathOf(int id) => Path.Combine(input, $"{id}.png");
            void Png(int id, int width, int height) =>
                TestImages.SavePng(PathOf(id), TestImages.Draw(id, width, height), width, height);
            Png(30000, 1024, 150);
            File.WriteAllBytes(PathOf(30001), [1, 2]);
            Png(30003, 20, 20);
            Png(30004, 20, 20);
            TestImages.SaveBmp(PathOf(31017), TestImages.Draw(1, 24, 21), 24, 21, 32);
            var first = new BuiltInPictures(input);
            Check(first.Problems.Count == 172 && first.Get(30003)?.Width == 20 && first.Get(30004) == null, "只收对号的图");
            Check(first.Problems[30000].Contains("1024×150") && first.Problems[30000].Contains("1024×152"), "透明边");
            Check(first.Problems[30002] == "缺图" && first.Get(30001) == null && first.Get(31017) == null, "缺图、坏图和假后缀");
            foreach (var item in BuiltInPictures.All) Png(item.Number, item.Size.Width, item.Size.Height);
            var all = new BuiltInPictures(input);
            Check(all.Problems.Count == 0 && BuiltInPictures.All.All(p => all.Get(p.Number) != null), "全部补齐");
        });
        var screen = new Size(1024, 768);
        BuiltInDocument Open(string key, string? folder = null) => new(BuiltInPanel.All.Single(p => p.Key == key), folder);
        static void Refuses(Action attempt, string reason)
        {
            try { attempt(); }
            catch (UserException error) when (error.Message.Contains(reason)) { return; }
            throw new Exception("不对：应该提示" + reason);
        }

        test("自带窗口：六个窗口十六种状态分别写入，客户端读得回，不写没动的项", () =>
        {
            string folder = Path.Combine(root, "布局");
            int count = 0;
            foreach (var panel in BuiltInPanel.All)
            {
                var document = new BuiltInDocument(panel);
                Check(!document.IsDirty, "空白文档");
                foreach (string state in panel.States)
                {
                    document.Select(state);
                    var parts = document.Parts;
                    Check(parts.Select(p => p.Key).Distinct().Count() == parts.Count, "重名");
                    foreach (var part in parts.Where(p => p.HasPicture))
                        foreach (int number in part.Images)
                            Check(BuiltInPictures.Find(panel.Group, part.Library, number) != null, $"缺编号 {panel.Key}/{state}/{part.Key}/{number}");
                    var button = parts.First(p => p.Visible && p.Button && p.Movable);
                    var location = button.Bounds.Location + new Size(1, 0);
                    document.Edit(button.Key, location);
                    string path = document.Save(folder, screen);
                    var layout = LayoutFile.Load(path, (line, why) => throw new Exception($"{line} {why}"));
                    var section = layout.Find($"{state}/{button.Key}");
                    Check(section.Location == location && section.Size == null && section.Images == null, panel.Key);
                    Check(!document.IsDirty && !File.ReadAllText(path).Contains("/窗口]"), "不固定底图与原大小");
                    var copy = new BuiltInDocument(panel, folder);
                    copy.Select(state);
                    Check(copy.Part(button.Key).Bounds.Location == location, "重开 " + state);
                    count++;
                }
            }
            Check(count == 16, "窗口状态总数");
        });
        test("自带窗口：一拖一次撤销，普通、悬停、按下、禁用图号不串状态", () =>
        {
            var d = Open("MainDialog");
            d.Edit("InventoryButton", new(920, 70), new(22, 24), "Prguse,1900,1901,1902,1903");
            Check(d.Part("InventoryButton").PictureIndex(3) == 1903, "禁用图");
            d.Undo();
            Check(!d.IsDirty && !d.Text.Contains("InventoryButton"), "撤销整次操作");
            d.Redo();
            d.Select("宽屏");
            Check(d.Part("InventoryButton").Bounds.X == 928 && d.Part("窗口").PictureIndex(0) == 2, "宽屏独立");
            d.Select("标准");
            Check(d.Part("InventoryButton").Bounds == new Rectangle(920, 70, 22, 24), "切回标准");
            d.Edit("InventoryButton", image: "Prguse,1906");
            Check(d.Part("InventoryButton").PictureIndex(1) == 1904, "未填的态保留原图");
            d.Reset("InventoryButton");
            Check(!d.IsDirty && !d.Text.Contains("[标准/"), "恢复时移除空段");
        });
        test("自带窗口：换图按非透明范围更新大小，空白图按原画布，写死的大小照旧", () =>
        {
            var image = new Image32 { Width = 7, Height = 6, Pixels = new byte[7 * 6 * 4] };
            Check(BuiltInPictures.VisibleSize(image) == new Size(7, 6), "全透明");
            image.Pixels[(7 + 2) * 4 + 3] = 1;
            image.Pixels[(7 * 3 + 5) * 4 + 3] = 255;
            var size = BuiltInPictures.VisibleSize(image);
            Check(size == new Size(4, 3), "可见区");
            var d = new BuiltInDocument(BuiltInPanel.All[0], imageSize: _ => size);
            d.Edit("InventoryButton", new(928, 76), new(20, 20), "Prguse,2004");
            Check(d.Part("InventoryButton").Bounds.Size == size && !d.Text.Contains("大小"), "换图自动大小");
            d.Edit("InventoryButton", size: new(25, 16));
            d.Edit("InventoryButton", image: "Prguse,2005");
            Check(d.Part("InventoryButton").Bounds.Size == new Size(25, 16), "固定大小");
        });
        test("自带窗口：代码锁、图号锁、错误值均不留半次改动", () =>
        {
            var d = Open("MiniMapDialog");
            Refuses(() => Open("MainDialog").Edit("HealthOrb", size: new(12, 12)), "程序绘制");
            Refuses(() => d.Edit("LightSetting", new(4, 2), image: "Prguse,2091"), "切换");
            Refuses(() => d.Edit("MailButton", image: "并没有这个图库,2"), "图库");
            Refuses(() => d.Edit("MailButton", image: "Prguse,7\n[别的段]"), "换行");
            Refuses(() => d.Edit("MailButton", image: "Prguse,-1"), "图");
            Refuses(() => d.Edit("MailButton", new(5000, 7)), "位置");
            Check(!d.IsDirty && !d.CanUndo, "未写入");
            d.Edit("LightSetting", new(103, 130));
            Check(!d.Text.Contains("图="), "灯光随时切换，位置能改");
            d.Edit("MailButton", new(1000, 130));
            d.Select("收起");
            Refuses(() => d.Validate(screen), "邮件");
            d.Undo();
            d.Validate(screen);
            Refuses(() => Open("MainDialog").Edit("窗口", new(7, 2)), "窗口位置");
            Refuses(() => Open("ChatDialog").Edit("PositionBar", new(4, 2)), "滚动");
        });
        test("自带窗口：背包整组排、逐格改、两页切换、任务格和自带页数", () =>
        {
            var d = Open(BagLayouts.File);
            d.ArrangeCells(new(10, 36), 8, new(37, 33));
            Check(d.Part("Grid[0]").Bounds == d.Part("Grid[40]").Bounds && !d.Part("Grid[40]").Visible, "分页");
            d.Select("两页", true);
            d.Edit("Grid[40]", new(11, 35));
            Check(d.Part("Grid[0]").Bounds.X == 10 && d.Part("Grid[40]").Bounds.X == 11 && d.Part("Grid[40]").Visible, "单格覆盖");
            d.Select("自带");
            Check(d.Part("Grid[79]").Bounds.Y == 334, "默认 8×10");
            d.SetPages(true);
            Check(d.Paged && d.Part("Grid[79]").Bounds.Y == 169, "自带两页");
            d.Select("单页16x5");
            Check(d.Part("Grid[79]").Bounds.Location == new Point(564, 169), "横排最后一格");
            d.Select("任务");
            Check(d.Parts.Count(p => p.IsCell) == 40, "任务格数量");
            d.ArrangeCells(new(9, 37), 8, new(37, 33));
            d.Validate(screen);
            d.Edit("QuestGrid[39]", new(800, 20));
            Refuses(() => d.Validate(screen), "第 40 格");
        });
        test("自带窗口：保留注释和其他段，改前有备份，外部修改不能被覆盖", () =>
        {
            string folder = Directory.CreateDirectory(Path.Combine(root, "旧布局")).FullName;
            string path = Path.Combine(folder, "MainDialog.txt");
            var original = "; 顶行\n[标准/MenuButton]\n  位置 ＝ 960，32  ；手写\n[宽屏/LevelLabel]\n位置=4,112\n";
            File.WriteAllText(path, original);
            var d = Open("MainDialog", folder);
            d.Edit("MenuButton", new(965, 33));
            d.Save(folder, screen);
            Check(File.ReadAllText(path) == original.Replace("960，32", "965,33"), "逐行改值");
            string copy = Directory.GetFiles(Path.Combine(folder, "布局备份"), "*.txt").Single();
            Check(File.ReadAllText(copy) == original && File.Exists(copy + ".tsv"), "有原文件和清单");
            File.AppendAllText(path, "; 别人刚改过");
            Refuses(() => d.Save(folder, screen), "其他程序");
            File.WriteAllText(path, "[标准/MenuButton]\n位置=错误");
            Refuses(() => Open("MainDialog", folder), "第 2 行");
            Refuses(() => Open("MainDialog").Save(folder, screen), "已存在");
        });
        test("自带窗口：核对外部清单父子关系，不用旧尺寸覆盖最新默认值", () =>
        {
            string path = Path.Combine(root, "窗口数据.json");
            File.WriteAllText(path, """
                {"窗口":[{"类":"MainDialog","控件":[{"id":1,"控件":"（窗口本身）"},
                {"id":2,"父id":1,"控件":"InventoryButton","类型":"按钮","X":12,"Y":4,"宽":20,"高":19}]}]}
                """);
            var entry = PanelReference.Read(path).Find("MainDialog", "InventoryButton");
            Check(entry?.Parent == "窗口" && entry.Bounds.X == 12 && Open("MainDialog").Part("InventoryButton").Bounds.X == 928, "清单只读");
        });
    }
}
