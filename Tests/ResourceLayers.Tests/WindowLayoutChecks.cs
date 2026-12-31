using System.Reflection;
using System.Runtime.CompilerServices;
using Client;
using Client.MirControls;
using Client.MirGraphics;
using Client.MirObjects;
using Client.MirScenes;
using Client.MirScenes.Dialogs;

internal static class WindowLayoutChecks
{
    // 用合成图库提供原控件期望的尺寸，不读取玩家的客户端目录。
    private static void MakeArt(string root)
    {
        static byte[] Block(int w, int h) => SampleLibrary.Record(w, h, 81, fullSize: true);
        var generic = Block(12, 10);
        void Library(string name, int count, params (int Index, int Width, int Height)[] sizes)
        {
            var records = Enumerable.Range(0, count).ToDictionary(i => i, _ => generic);
            foreach (var (index, width, height) in sizes) records[index] = Block(width, height);
            SampleLibrary.Lib(root, Path.Combine("Data", name), count, records);
        }
        Library("Title", 900, (0, 67, 11), (12, 65, 11), (27, 33, 10), (156, 60, 25), (180, 48, 25),
            (287, 76, 25), (290, 48, 25), (293, 48, 25), (312, 80, 25), (336, 80, 25), (500, 60, 19),
            (501, 61, 20), (502, 61, 20), (503, 61, 20), (504, 263, 378), (506, 248, 284), (507, 248, 284),
            (508, 248, 284), (530, 96, 25), (711, 204, 220), (715, 80, 25), (743, 72, 23), (744, 72, 23),
            (745, 72, 23), (746, 72, 23), (836, 438, 47), (837, 438, 32), (838, 437, 43), (839, 437, 40),
            (840, 437, 44), (841, 252, 33));
        Library("Prguse", 2500, (100, 21, 20), (340, 248, 284), (341, 248, 284), (384, 438, 224),
            (385, 438, 224), (392, 174, 146), (396, 13, 14), (398, 13, 14), (586, 388, 346), (710, 377, 144),
            (995, 438, 224), (1000, 242, 334), (1109, 337, 215), (1656, 31, 32), (1657, 31, 32),
            (1658, 31, 32), (2190, 215, 28), (2193, 197, 28), (2247, 13, 28), (2443, 371, 265));
        Library("Prguse2", 1500, (197, 12, 12), (207, 12, 12), (205, 12, 18), (257, 21, 21),
            (351, 174, 147), (360, 21, 21));
        Library("MagIcon", 8, (0, 24, 24));
        Library("MagIcon2", 8, (0, 32, 32));
    }

    internal static void Prepare(string root)
    {
        PanelLayoutChecks.Prepare(root, MakeArt);
        GameScene.User = new UserObject(1)
        {
            Name = "布局样例", Inventory = new UserItem[86], Equipment = new UserItem[BagSlotTable.TotalSlots]
        };
        GameScene.Storage = new UserItem[2 * Globals.StorageGridSize];
    }

    private static void Invoke(object target, string method, params object[] args) =>
        target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(target, args);

    internal static void Visit(Action<string, MirImageControl> record)
    {
        var scene = (GameScene)RuntimeHelpers.GetUninitializedObject(typeof(GameScene));
        GameScene.Scene = scene;
        typeof(MirControl).GetProperty(nameof(MirControl.Controls))!.SetValue(scene, new List<MirControl>());
        typeof(GameScene).GetProperty(nameof(GameScene.DisplayOptions))!.SetValue(scene, new ServerPackets.ClientDisplayOptions());
        scene.Visible = scene.Enabled = true;
        var actor = GameScene.User;
        actor.HasExpandedStorage = false;
        actor.Magics.Clear();
        var spell = new ClientMagic { Spell = Spell.FireBall, Name = "火球术", Key = 1 };
        actor.Magics.Add(spell);
        using var bag = scene.InventoryDialog = new InventoryDialog();
        using var character = scene.CharacterDialog = new CharacterDialog(MirGridType.Equipment, actor);
        foreach (var (page, state) in new[] { (EtDialogId.Equipment, "装备"), (EtDialogId.Attributes, "属性"),
                     (EtDialogId.Status, "状态"), (EtDialogId.Skills, "技能"), (EtDialogId.Equipment, "装备") })
        {
            character.SelectEtPage(page);
            Invoke(character, "RefreshInterface");
            record(state, character);
        }
        for (byte i = 0; i < 2; i++)
        {
            using var bar = new SkillBarDialog { BarIndex = i };
            bar.Update();
            bar.Process();
            record(i == 0 ? "第一条" : "第二条", bar);
        }
        using (var assign = new AssignKeyPanel(spell, 1, Enumerable.Range(1, 16).Select(i => "键" + i).ToArray()))
        {
            Invoke(assign, "AssignKeyPanel_BeforeDraw", assign, EventArgs.Empty);
            record("常规", assign);
        }
        using var npc = scene.NPCDialog = new NPCDialog();
        foreach (int count in new[] { 8, 9, 1 })
        {
            npc.NewText(Enumerable.Range(1, count).Select(i => "第" + i + "行").ToList());
            record(count <= 8 ? "短页" : "长页", npc);
        }
        using (var menu = new BigButtonDialog())
        {
            menu.Show(Enumerable.Range(1, 9).Select(_ => new BigButton { Library = Libraries.Title, Index = 841 }).ToList(), 0);
            record("多页", menu);
        }
        using var craft = scene.CraftDialog = new CraftDialog();
        foreach (var (type, state) in new[] { (PanelType.Buy, "主店"), (PanelType.BuySub, "子店"), (PanelType.Craft, "制作列表") })
        {
            using var shop = new NPCGoodsDialog(type);
            shop.Show();
            record(state, shop);
        }
        craft.Show();
        record("常规", craft);
        using var trade = scene.NPCDropDialog = new NPCDropDialog();
        foreach (var (type, state) in new[] { (PanelType.Sell, "出售"), (PanelType.Repair, "修理"),
                     (PanelType.SpecialRepair, "特修"), (PanelType.Disassemble, "分解"), (PanelType.Sell, "出售") })
        {
            trade.PType = type;
            Invoke(trade, "NPCDropPanel_BeforeDraw", trade, EventArgs.Empty);
            record(state, trade);
        }
        using var storage = scene.StorageDialog = new StorageDialog();
        storage.RefreshStorage1();
        record("第一页", storage);
        storage.RefreshStorage2();
        record("第二页未开", storage);
        actor.HasExpandedStorage = true;
        storage.RefreshStorage2();
        record("第二页", storage);
        storage.RefreshStorage1();
        record("第一页", storage);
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
        Put("CharacterDialog", "[装备/Grid[0]]\n位置=120,7\n[状态/CloseButton]\n位置=233,3\n[技能/Magics[*]]\n起点=6,10\n每行=1\n间距=231,33");
        Put("SkillBarDialog", "[第一条/Cells[*]]\n起点=16,2\n每行=8\n间距=25,25\n[第二条/BindNumberLabel]\n位置=2,1");
        Put("AssignKeyPanel", "[常规/FKeys[0]]\n位置=15,56");
        Put("NPCDialog", "[短页/CloseButton]\n位置=416,3\n[长页/NameLabel]\n位置=34,7");
        Put("BigButtonDialog", "[多页/UpButton]\n位置=401,18");
        Put("NPCGoodsDialog", "[主店/Cells[*]]\n起点=9,33\n每行=1\n间距=206,33\n[子店/BuyButton]\n位置=80,303\n[制作列表/BuyLabel]\n位置=24,8");
        Put("CraftDialog", "[常规/Grid[1]]\n位置=154,44");
        Put("NPCDropDialog", "[出售/HoldButton]\n位置=115,34\n图=Title,293,294,296\n[修理/ConfirmButton]\n位置=118,63\n[分解/InfoLabel]\n位置=43,61");
        Put("StorageDialog", "[第一页/TitleLabel]\n位置=20,9\n[第二页未开/RentButton]\n位置=280,32\n[第二页/Grid[*]]\n起点=10,61\n每行=10\n间距=37,33");
        int checkedStates = 0;
        Visit((state, window) =>
        {
            bool ok = window switch
            {
                CharacterDialog c when state == "装备" => c.Grid[0].Location == new Point(120, 7) && c.Grid[0].ItemSlot == 0,
                CharacterDialog c when state == "属性" => c.Grid[0].Location == new Point(123, 7),
                CharacterDialog c when state == "状态" => c.CloseButton.Location == new Point(233, 3),
                CharacterDialog c => c.Magics[6].Location == new Point(6, 208) && c.CloseButton.Location == new Point(241, 3),
                SkillBarDialog b when state == "第一条" => b.Cells[0].Location == new Point(16, 2) &&
                    b.CoolDowns[0].Location == b.Cells[0].Location && b.KeyNameLabels[0].Location == new Point(14, -1),
                SkillBarDialog b => b.BindNumberLabel.Location == new Point(2, 1),
                AssignKeyPanel p => p.FKeys[0].Location == new Point(15, 56) && p.FKeys[0].BaseIndex == 1658,
                NPCDialog n when state == "短页" => n.CloseButton.Location == new Point(416, 3) && !n.PositionBar.Visible,
                NPCDialog n => n.NameLabel.Location == new Point(34, 7) && n.CloseButton.Location == new Point(413, 3) && n.PositionBar.Visible,
                BigButtonDialog b => b.Controls.OfType<MirButton>().Any(c => c.BaseIndex == 197 && c.Location == new Point(401, 18)),
                NPCGoodsDialog g when state == "主店" => g.Cells[7].Location == new Point(9, 264),
                NPCGoodsDialog g when state == "子店" => g.BuyButton.Location == new Point(80, 303),
                NPCGoodsDialog g => g.BuyLabel.Location == new Point(24, 8),
                CraftDialog c => c.Grid[1].Location == new Point(154, 44),
                NPCDropDialog d when state == "出售" => d.HoldButton.Location == new Point(115, 34) && d.HoldButton.PressedIndex == 296,
                NPCDropDialog d when state == "修理" => d.ConfirmButton.Location == new Point(118, 63) && d.HoldButton.PressedIndex == 295,
                NPCDropDialog d when state == "特修" => d.ConfirmButton.Location == new Point(114, 62),
                NPCDropDialog d => d.InfoLabel.Location == new Point(43, 61) && !d.HoldButton.Visible,
                StorageDialog s when state == "第一页" => s.TitleLabel.Location == new Point(20, 9) && s.Grid[0].Visible && !s.Grid[80].Visible,
                StorageDialog s when state == "第二页未开" => s.RentButton.Location == new Point(280, 32) && !s.Grid.Any(c => c.Visible),
                StorageDialog s => s.Grid[80].Location == new Point(10, 61) && s.Grid[159].Location == new Point(343, 292) &&
                    s.Grid[80].ItemSlot == 80 && !s.Grid[0].Visible && s.Grid[80].Visible,
                _ => false
            };
            Check(ok, $"{window.GetType().Name} {state} 没套用布局或没有撤销上一状态");
            checkedStates++;
            if (window is NPCDropDialog drop)
            {
                string[] snapshot = PanelLayoutChecks.Snapshot(drop);
                Invoke(drop, "NPCDropPanel_BeforeDraw", drop, EventArgs.Empty);
                Check(PanelLayoutChecks.Snapshot(drop).SequenceEqual(snapshot), "重复绘制覆盖了商店布局");
            }
        });
        Check(checkedStates == 25, "遗漏窗口状态");
        using var npc = new NPCDialog();
        npc.NewText(["你好"]);
        npc.NewText(["<Panel|width=320|height=200>", "自定页面"]);
        Check(npc.Size == new Size(320, 200) && npc.CloseButton.Location == new Point(293, 3), "普通布局覆盖了脚本面板");
        npc.NewText(["普通页面"]);
        Check(npc.CloseButton.Location == new Point(416, 3), "离开脚本面板后没有恢复普通布局");
        Check(!File.Exists("Error.txt") || !File.ReadLines("Error.txt").Any(l => l.Contains("配置报错") && l.Contains(folder)),
            "有效的布局不应报错");

        Put("NPCDialog", "[短页/PositionBar]\n位置=3,3\n[短页/NameLabel]\n位置=28,5");
        npc.NewText(["短页"]);
        Check(npc.PositionBar.Location != new Point(3, 3) && !npc.PositionBar.Visible &&
            npc.NameLabel.Location == new Point(28, 5), "滚动条应忽略配置，其他项照常使用");
        using var storage = new StorageDialog();
        Put("StorageDialog", "[第一页/Grid[*]]\n位置=20,40\n[第一页/TitleLabel]\n位置=21,8");
        storage.RefreshStorage1();
        Check(storage.Grid[0].Location == new Point(9, 60) && storage.TitleLabel.Location == new Point(21, 8), "整组不能叠在一个位置");
        Put("StorageDialog", "[第一页/TitleLabel]\n位置=21,8\n[第一页/Grid[*]]\n起点=25,61\n每行=10\n间距=37,33");
        storage.RefreshStorage1();
        Check(storage.Grid[0].Location == new Point(9, 60) && storage.TitleLabel.Location == new Point(18, 8), "末格部分越界应整页还原");
        Put("StorageDialog", "[第一页/Grid[*]]\n起点=10,61\n每行=10\n间距=1,1");
        storage.RefreshStorage1();
        Check(storage.Grid[1].Location == new Point(46, 60), "格子间距过小应还原");
        string log = File.ReadAllText("Error.txt");
        Check(log.Contains(Path.Combine(folder, "NPCDialog.txt") + "｜第 1 行") && log.Contains("滚动滑块") &&
            log.Contains(Path.Combine(folder, "StorageDialog.txt") + "｜第 2 行") && log.Contains("叠在同一位置") &&
            log.Contains("第 4 行｜「第一页」「Grid[9]」超出窗口") && log.Contains("第 4 行｜「第一页」「Grid[0]」所在的一组间距过小"), "错误应指出文件、行号和原因");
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
            Console.WriteLine($"常用窗口四档分辨率通过，逐控件比对 {total} 项，25 次布局切换及错误回退通过");
        }
        finally
        {
            Client.Program.Form?.Dispose();
            foreach (var lib in new[] { Libraries.Prguse, Libraries.Prguse2, Libraries.Title, Libraries.MagIcon, Libraries.MagIcon2 })
                lib.Dispose();
            Directory.SetCurrentDirectory(previous);
        }
    }
}
