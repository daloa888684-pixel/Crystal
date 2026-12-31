using System.Runtime.CompilerServices;
using Client;
using Client.MirControls;
using Client.MirGraphics;
using Client.MirScenes;
using Client.MirScenes.Dialogs;
using S = ServerPackets;

internal static class WindowPositionChecks
{
    private static int _count;
    private static void Check(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException(reason);
        _count++;
    }

    private static void Drag(MirControl window, Point at, Action moving = null)
    {
        var e = new MouseEventArgs(MouseButtons.Left, 1, 4, 4, 0);
        CMain.MPoint = window.Location + new Size(4, 4);
        window.OnMouseDown(e);
        CMain.MPoint = at + new Size(4, 4);
        window.OnMouseMove(e);
        moving?.Invoke();
        window.OnMouseUp(e);
    }

    private static GameScene Open(MirControl host, uint id = 17, string name = "测试甲", bool observer = false)
    {
        var scene = GameScene.Scene = (GameScene)RuntimeHelpers.GetUninitializedObject(typeof(GameScene));
        // 背包的删除光标挂在场景上，和其余测试控件一起交给临时宿主释放。
        typeof(MirControl).GetProperty(nameof(MirControl.Controls))!.SetValue(scene, host.Controls);
        scene.MainDialog = new MainDialog { Parent = host };
        scene.OptionDialog = new OptionDialog { Parent = host };
        scene.NPCDialog = new NPCDialog { Parent = host, Visible = false };
        scene.InventoryDialog = new InventoryDialog { Parent = host };
        scene.InventoryDialog.RefreshInventory();
        scene.SkillBarDialogs =
        [
            new SkillBarDialog { Parent = host, BarIndex = 0 },
            new SkillBarDialog { Parent = host, BarIndex = 1 }
        ];
        scene.BindWindowPositions(new S.UserInformation { Name = name, RealId = id, Observer = observer });
        return scene;
    }

    private static void ClickReset(GameScene scene)
    {
        var options = scene.OptionDialog;
        var button = options.Controls.OfType<MirLabel>().Single(c => c.Text == "窗口恢复原位");
        var bounds = new Rectangle(button.Location, button.Size);
        var caption = TextRenderer.MeasureText(button.Text, button.Font, Size.Empty, TextFormatFlags.SingleLine);
        Check(caption.Width <= bounds.Width && caption.Height <= bounds.Height, "设置按钮文字显示不全");
        Check(new Rectangle(Point.Empty, options.Size).Contains(bounds) &&
            !options.Controls.Any(c => c != button && bounds.IntersectsWith(new Rectangle(c.Location, c.Size))),
            "恢复原位按钮跑出设置或盖住原控件");
        CMain.MPoint = button.DisplayLocation + new Size(button.Size.Width / 2, button.Size.Height / 2);
        var click = new MouseEventArgs(MouseButtons.Left, 1, CMain.MPoint.X, CMain.MPoint.Y, 0);
        options.OnMouseMove(click);
        Check(MirControl.MouseControl == button, "恢复原位按钮点不到");
        MirControl.MouseControl.OnMouseClick(click);
    }

    public static void Run(string root)
    {
        string previous = Directory.GetCurrentDirectory();
        try
        {
            PanelLayoutChecks.Prepare(root);
            void Screen(int w, int h)
            {
                Settings.ScreenWidth = Settings.Resolution = w;
                Settings.ScreenHeight = h;
            }
            Screen(1920, 1080);
            Settings.IPAddress = "sample.invalid";
            Settings.Port = 7101;
            Settings.UseLayoutFiles = false;
            Settings.SkillbarLocation = new int[,] { { 8, 9 }, { 230, 9 } };
            string file = WindowPositions.FileName;
            var wanted = new Point(1350, 650);
            var bag = new Point(1090, 510);
            var home = new Point(830, 363);
            MirControl Root() => new() { Size = new Size(Settings.ScreenWidth, Settings.ScreenHeight) };
            using (var first = Root())
            {
                var scene = Open(first);
                var dialog = scene.OptionDialog;
                var skill = scene.SkillBarDialogs;
                Check(dialog.Size == new Size(259, 354) && dialog.Location == home && skill[0].Size == new Size(216, 28) &&
                    scene.InventoryDialog.Size == new Size(316, 236), "测试窗口未使用预期尺寸");
                Check(skill[0].Location == new Point(8, 9) && skill[1].Location == new Point(230, 9), "没有沿用旧技能栏坐标");
                Drag(dialog, dialog.Location);
                Check(!File.Exists(file), "只点了一下就保存");
                Drag(dialog, wanted, () => Check(!File.Exists(file), "拖动过程中写了文件"));
                Check(dialog.Location == wanted && File.Exists(file), "设置窗口没有跟随鼠标并记下位置");
                Drag(skill[0], new Point(390, 100));
                Drag(skill[1], new Point(700, 200));
                Check(Settings.SkillbarLocation[0, 0] == 8 && Settings.SkillbarLocation[1, 0] == 230, "修改了所有角色的旧坐标");
                scene.OpenPlayerBag();
                Drag(scene.InventoryDialog, bag);
                string saved = File.ReadAllText(file);
                scene.InventoryDialog.Hide();
                scene.InventoryDialog.PlaceBeside(dialog, 8);
                scene.InventoryDialog.AutoSize = false;
                scene.InventoryDialog.Size = new Size(380, 265);
                scene.InventoryDialog.AutoSize = true;
                scene.InventoryDialog.Show();
                Check(scene.InventoryDialog.Location == new Point(dialog.Size.Width + 5, 8), "背包没有给并排窗口让位");
                scene.InventoryDialog.Hide();
                scene.OpenPlayerBag();
                Check(scene.InventoryDialog.Location == bag && saved == File.ReadAllText(file), "临时让位改了背包偏好");
                scene.MainDialog.Movable = true;
                Drag(scene.MainDialog, new Point(25, 25));
                Check(saved == File.ReadAllText(file) && !saved.Contains("测试甲") && !saved.Contains(Settings.IPAddress),
                    "写入底栏、角色名或地址");
            }
            using (var next = Root())
            {
                var scene = Open(next, name: "改名后");
                Check(scene.OptionDialog.Location == wanted, $"同一角色重新登录，应在 {wanted}，实际 {scene.OptionDialog.Location}");
                Check(scene.SkillBarDialogs[0].Location == new Point(390, 100) && scene.SkillBarDialogs[1].Location == new Point(700, 200),
                    "两条技能栏位置相互覆盖");
                var dialog = scene.OptionDialog;
                dialog.Hide();
                dialog.Location = Point.Empty;
                dialog.Show();
                Check(dialog.Location == wanted, "同次登录重新打开位置不符");
                string saved = File.ReadAllText(file);
                dialog.AutoSize = false;
                dialog.Size = new Size(660, 480);
                Check(dialog.Location == new Point(1260, 600), "换大图后超出屏幕");
                dialog.AutoSize = true;
                Check(dialog.Location == wanted, "换回原图后丢失位置");
                foreach (var (w, h) in new[] { (1024, 768), (1280, 800), (1366, 768), (1920, 1080) })
                {
                    Screen(w, h);
                    scene.SavedWindows.CheckScreen();
                    Check(dialog.Location == new Point(Math.Min(wanted.X, w - 259), Math.Min(wanted.Y, h - 354)),
                        $"切换到 {w}×{h} 后越界或丢失原位");
                }
                Check(saved == File.ReadAllText(file), "自动修正覆盖了玩家手动设置");
            }
            const string movable = "<Panel|width=440|height=220|pos=center|move=1>";
            using (var host = Root())
            {
                var npc = Open(host, 77).NPCDialog;
                npc.NewText([movable]);
                npc.Visible = true;
                Check(npc.Movable && npc.Location == new Point(740, 430), "没有用对话指定的初始位置");
                Drag(npc, new Point(1211, 548));
                npc.NewText(["<Panel|width=440|height=220|pos=center|move=0>"]);
                Check(!npc.Movable && npc.Location == new Point(740, 430), "同一居中位置切换为不可拖后仍带着拖动位置");
                npc.NewText(["<Panel|width=440|height=220|pos=30,40|move=0>"]);
                Check(!npc.Movable && npc.Location == new Point(30, 40), "固定窗口被拖动记录挪走");
            }
            using (var host = Root())
            {
                var scene = Open(host, 77);
                var npc = scene.NPCDialog;
                npc.NewText([movable]);
                npc.Visible = true;
                Check(npc.Location == new Point(1211, 548), "可拖对话重登未恢复");
                npc.NewText(["<Panel|width=500|height=260|pos=center|move=1>"]);
                Check(npc.Location == new Point(1211, 548), "翻页后没有保留拖放位置");
                ClickReset(scene);
                Check(npc.Location == new Point(710, 410), "恢复原位没有采用当前页的居中设置");
            }
            var second = new Point(100, 120);
            using (var host = Root())
            {
                var scene = Open(host, 18);
                Check(scene.OptionDialog.Location == home, "同名不同角色串位置");
                Drag(scene.OptionDialog, second);
                scene.BindWindowPositions(new S.UserInformation { RealId = 17, Name = "测试甲" });
                Check(scene.OptionDialog.Location == wanted, "不退出客户端切号没有切换位置");
                string saved = File.ReadAllText(file);
                scene.BindWindowPositions(new S.UserInformation { RealId = 17, Name = "测试甲", Observer = true });
                Check(scene.OptionDialog.Location == home, "旁观沿用了上个角色位置");
                Drag(scene.OptionDialog, new Point(88, 91));
                ClickReset(scene);
                Check(saved == File.ReadAllText(file), "旁观写入了被观察者的位置");
                Drag(scene.OptionDialog, new Point(555, 333));
                scene.BindWindowPositions(new S.UserInformation { RealId = 19, Name = "另一角色" });
                Check(scene.OptionDialog.Location == home, "旁观时的坐标带到了下个角色");
            }
            using (var host = Root())
            {
                Settings.Port++;
                var scene = Open(host);
                Check(scene.OptionDialog.Location == home, "同编号不同区服串位置");
                Settings.Port--;
                Drag(scene.OptionDialog, second);
                scene.BindWindowPositions(new S.UserInformation { RealId = 17, Name = "测试甲" });
                Check(scene.OptionDialog.Location == wanted, "切服后写入了另一服的位置");
                Settings.UseTestConfig = true;
                scene.BindWindowPositions(new S.UserInformation { RealId = 17, Name = "测试甲" });
                Check(scene.OptionDialog.Location == home, "两套配置串位置");
                Settings.UseTestConfig = false;
            }

            Screen(1024, 768);
            using (var host = Root())
            {
                var scene = Open(host);
                Check(scene.OptionDialog.Location == new Point(765, 414), "小屏重登位置不符");
                ClickReset(scene);
                Check(scene.OptionDialog.Location == new Point(382, 207) && scene.InventoryDialog.Location == Point.Empty,
                    "没有按当前分辨率还原可见和隐藏窗口");
                Check(scene.SkillBarDialogs[0].Location == new Point(8, 9) && scene.SkillBarDialogs[1].Location == new Point(230, 9),
                    "恢复时遗漏技能栏");
            }
            Screen(1920, 1080);
            using (var host = Root())
            {
                var scene = Open(host);
                Check(scene.OptionDialog.Location == home && scene.InventoryDialog.Location == Point.Empty, "还原后重登仍旧套用旧坐标");
                scene.BindWindowPositions(new S.UserInformation { Name = "同名", RealId = 18 });
                Check(scene.OptionDialog.Location == second, "还原改动了另一角色");
            }
            using (var hostA = Root())
            using (var hostB = Root())
            {
                var first = Open(hostA, 91);
                var other = Open(hostB, 92);
                Drag(first.OptionDialog, new Point(71, 73));
                Drag(other.OptionDialog, new Point(81, 83));
                first.BindWindowPositions(new S.UserInformation { RealId = 92 });
                other.BindWindowPositions(new S.UserInformation { RealId = 91 });
                Check(first.OptionDialog.Location == new Point(81, 83) && other.OptionDialog.Location == new Point(71, 73),
                    "同时登录两名角色时，先写的坐标被后写的覆盖");
            }
            using (var host = Root())
            {
                var scene = Open(host, 0, "旧甲");
                Drag(scene.OptionDialog, second);
                scene.BindWindowPositions(new S.UserInformation { Name = "旧乙" });
                Check(scene.OptionDialog.Location == home, "无角色编号时同服不同名串位置");
                scene.BindWindowPositions(new S.UserInformation { Name = "旧甲" });
                Check(scene.OptionDialog.Location == second, "无角色编号时没能按名字恢复");
            }
            string[] lines = File.ReadAllLines(file);
            int index = Array.IndexOf(lines, "OptionDialog=71,73");
            Check(index >= 0, "没有保存坐标");
            var prior = InIReader.Diagnostic;
            var errors = new List<string>();
            try
            {
                InIReader.Diagnostic = errors.Add;
                foreach (string bad in new[] { "一,二", "9", "-1,30", "999999,22", "2147483648,6" })
                {
                    lines[index] = "OptionDialog=" + bad;
                    File.WriteAllLines(file, lines);
                    errors.Clear();
                    using var host = Root();
                    var scene = Open(host, 91);
                    Check(scene.OptionDialog.Location == home && errors.Count == 1 &&
                        errors[0].Contains($"WindowPositions.ini｜第 {index + 1} 行") && errors[0].Contains("OptionDialog"),
                        $"坏坐标未按原位显示或未报文件和行号，{bad}，{string.Join("，", errors)}");
                    Check(File.ReadAllLines(file).SequenceEqual(lines), "未拖动时改写坏文件");
                }
            }
            finally { InIReader.Diagnostic = prior; }
            Console.WriteLine($"角色窗口位置通过 {_count} 项");
        }
        finally
        {
            GameScene.Scene = null;
            Client.Program.Form?.Dispose();
            foreach (var lib in new[] { Libraries.Prguse, Libraries.Prguse2, Libraries.Title }) lib.Dispose();
            Directory.SetCurrentDirectory(previous);
        }
    }
}
