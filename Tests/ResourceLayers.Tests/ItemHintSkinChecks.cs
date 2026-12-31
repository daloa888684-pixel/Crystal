using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.CompilerServices;
using Client;
using Client.MirControls;
using Client.MirGraphics;
using Client.MirObjects;
using Client.MirScenes;
using SlimDX.Direct3D9;
using S = ServerPackets;

internal static class ItemHintSkinChecks
{
    private static int _passed;
    private static void Check(bool result, string name)
    {
        if (!result) throw new InvalidOperationException(name);
        _passed++;
    }

    private sealed class Subject(ObjectType type) : MapObject
    {
        public override ObjectType Race => type;
        public override bool Blocking => false;
        public override void Draw() { }
        public override void Process() { }
        public override bool MouseOver(Point p) => false;
        public override void DrawBehindEffects(bool enabled) { }
        public override void DrawEffects(bool enabled) { }
    }

    private static void Display(string root, Action<string> select)
    {
        string previous = Environment.CurrentDirectory;
        try
        {
            Environment.CurrentDirectory = root;
            Settings.P_Client = root + Path.DirectorySeparatorChar;
            Settings.ScreenWidth = 1024;
            Settings.ScreenHeight = 768;
            Settings.FullScreen = false;
            Settings.UseMouseCursors = true;
            using var window = Client.Program.Form = new CMain();
            using var graphics = CMain.Graphics;
            using var d3d = new Direct3D();
            var options = new PresentParameters
            {
                BackBufferWidth = 1024, BackBufferHeight = 768, BackBufferFormat = Format.X8R8G8B8,
                SwapEffect = SwapEffect.Discard, PresentationInterval = PresentInterval.Immediate,
                PresentFlags = PresentFlags.LockableBackBuffer, Windowed = true
            };
            var flags = CreateFlags.HardwareVertexProcessing;
            if (MapControl.CellWidth == 60 && (d3d.GetDeviceCaps(0, DeviceType.Hardware).DeviceCaps & DeviceCaps.PureDevice) != 0)
                flags |= CreateFlags.PureDevice;
            Console.WriteLine($"地图格 {MapControl.CellWidth}×{MapControl.CellHeight}，D3D9 {flags}");
            using var device = DXManager.Device = new Device(d3d, 0, DeviceType.Hardware, window.Handle, flags, options);
            using var sprite = DXManager.Sprite = new Sprite(device);
            using var line = DXManager.Line = new Line(device) { Width = 1F };
            using var surface = DXManager.CurrentSurface = device.GetBackBuffer(0, 0);
            using var host = new MirControl();
            var scene = GameScene.Scene = (GameScene)RuntimeHelpers.GetUninitializedObject(typeof(GameScene));
            typeof(MirControl).GetProperty(nameof(MirControl.Controls))!.SetValue(scene, host.Controls);
            scene.Visible = true;
            const BindingFlags fields = BindingFlags.NonPublic | BindingFlags.Instance;
            foreach (string name in new[] { "_itemInstanceDetails", "_customItemTooltips", "_tooltipRequests" })
            {
                var field = typeof(GameScene).GetField(name, fields)!;
                field.SetValue(scene, Activator.CreateInstance(field.FieldType));
            }
            GameScene.User = new UserObject { Name = "验收", Level = 35 };
            void Render(Action paint, Action<Bitmap> read)
            {
                device.Clear(ClearFlags.Target, Color.Black, 1F, 0);
                device.BeginScene();
                sprite.Begin(SpriteFlags.AlphaBlend);
                try { paint(); }
                finally { sprite.End(); device.EndScene(); }
                using var pixels = Surface.ToStream(surface, ImageFileFormat.Png);
                using var bitmap = new Bitmap(pixels);
                read(bitmap);
            }

            static void Pixel(Bitmap image, int x, int y, Color colour)
            {
                var actual = image.GetPixel(x, y);
                Check(actual.ToArgb() == colour.ToArgb(), $"像素 {x},{y} 应为 {colour}，读到 {actual}");
            }

            try
            {
                foreach (var size in new[] { new Size(91, 71), new Size(517, 369), new Size(610, 768) })
                {
                    Rectangle rect = new(19, 0, size.Width, size.Height);
                    Render(() =>
                    {
                        device.SetSamplerState(0, SamplerState.MinFilter, TextureFilter.Point);
                        device.SetSamplerState(0, SamplerState.MagFilter, TextureFilter.Linear);
                        Check(ItemHintAppearance.Background.Draw(rect), "底层");
                        Check(ItemHintAppearance.Frame.Draw(rect), "边层");
                        Check(device.GetSamplerState(0, SamplerState.MinFilter) == (int)TextureFilter.Point &&
                            device.GetSamplerState(0, SamplerState.MagFilter) == (int)TextureFilter.Linear,
                            "没有还原缩小、放大采样方式");
                    }, image =>
                    {
                        Pixel(image, rect.Left, 0, Color.Red);
                        Pixel(image, rect.Left + 3, 3, Color.Red);
                        Pixel(image, rect.Left + 4, 3, Color.Cyan);
                        Pixel(image, rect.Right - 4, 3, Color.Yellow);
                        Pixel(image, rect.Left + 3, rect.Bottom - 4, Color.Lime);
                        Pixel(image, rect.Right - 1, rect.Bottom - 1, Color.Magenta);
                        Pixel(image, rect.Left + 12, 12, Color.Blue);
                        Pixel(image, rect.Right, rect.Bottom - 1, Color.Black);
                    });
                }

                var info = new ItemInfo { Name = "试制武器", Type = ItemType.Weapon, Grade = ItemGrade.Rare, Durability = 1000 };
                info.Stats[Stat.MaxDC] = 18;
                var item = new UserItem(info) { CurrentDura = 900, MaxDura = 1000 };
                void Tip(S.ItemTipOptions options, int lines)
                {
                    scene.DisposeItemLabel();
                    typeof(GameScene).GetField("_tip", fields)!.SetValue(scene, options);
                    scene.CreateItemLabel(item, hideAdded: true, shopDescription: string.Join("\n", Enumerable.Repeat("附加说明", lines)));
                    var panel = scene.ItemLabel;
                    Check(panel.Visible && panel.DisplayLocation == Point.Empty && panel.Size.Width < Settings.ScreenWidth,
                        $"测试框未生效 {panel.Visible} {panel.DisplayRectangle}");
                    var title = panel.Controls.OfType<MirLabel>().First();
                    Check(title.ForeColour == scene.GradeNameColor(info.Grade), "标题品质色");
                    Check(panel.Size.Height <= Settings.ScreenHeight, "提示框超出画面");
                    if (lines > 40) Check(panel.Controls.Max(c => c.Location.X) > 30, "长说明未分栏");
                    Render(panel.Draw, image =>
                    {
                        Pixel(image, 0, 0, options?.Border == false ? Color.Blue : Color.Red);
                        Pixel(image, title.Location.X, title.Location.Y, Color.Gold);
                        var dividers = panel.Controls.Where(c => c.Visible && c.Size.Height == 1).ToArray();
                        Check((dividers.Length > 0) == (options?.Separators != false && lines < 40), "提示框分隔线");
                        foreach (var divider in dividers)
                            Pixel(image, divider.Location.X + 6, divider.Location.Y, Color.Lime);
                    });
                }
                Tip(null, 1);
                Tip(new S.ItemTipOptions(Alpha: 255), 3);
                Tip(new S.ItemTipOptions(Alpha: 255, Border: false, Separators: false), 1);
                Tip(new S.ItemTipOptions(Alpha: 255, Separators: false), 62);
                scene.DisposeItemLabel();

                GameScene.HoverItem = null;
                CMain.Cursors = Enumerable.Repeat(Cursors.Default, 8).ToArray();
                CMain.Cursors[(int)MouseCursor.AttackRed] = Cursors.Cross;
                scene.MapControl = (MapControl)RuntimeHelpers.GetUninitializedObject(typeof(MapControl));
                MirControl.MouseControl = scene.MapControl;
                var update = typeof(GameScene).GetMethod("UpdateMouseCursor", fields)!;
                var skin = InterfaceImages.Current;
                void PointTo(ObjectType? type, Cursor expected)
                {
                    MapObject.MouseObject = type.HasValue ? new Subject(type.Value) : null;
                    update.Invoke(scene, null);
                    Check(ReferenceEquals(window.Cursor, expected), $"系统指针状态 {type}");
                }
                PointTo(null, skin.Pointer(MouseCursor.Default, false));
                PointTo(ObjectType.Item, skin.Pointer(MouseCursor.Default, true));
                PointTo(ObjectType.Monster, skin.Pointer(MouseCursor.Attack, false));
                PointTo(ObjectType.Merchant, skin.Pointer(MouseCursor.NPCTalk, false));
                CMain.Shift = true;
                PointTo(ObjectType.Player, Cursors.Cross);
                CMain.Shift = false;
                GameScene.HoverItem = item;
                PointTo(ObjectType.Monster, skin.Pointer(MouseCursor.Default, false));
                GameScene.HoverItem = null;
                MirControl.MouseControl = host;
                PointTo(ObjectType.Item, skin.Pointer(MouseCursor.Default, false));
                MirControl.MouseControl = null;
                Settings.UseMouseCursors = false;
                PointTo(ObjectType.Merchant, skin.Pointer(MouseCursor.Default, false));
                Settings.UseMouseCursors = true;
                var monster = new Subject(ObjectType.Monster) { DrawLocation = new Point(280, 160) };
                Settings.HighlightTarget = true;
                MapObject.TargetObject = monster;
                Render(monster.DrawWithBodyScale, image => Pixel(image,
                    monster.DrawLocation.X + MapControl.CellWidth / 2, monster.DrawLocation.Y + MapControl.CellHeight, Color.Orange));
                monster.Hidden = true;
                Render(monster.DrawWithBodyScale, image => Pixel(image, 300, 192, Color.Black));
                monster.Hidden = false;
                monster.Dead = true;
                Render(monster.DrawWithBodyScale, image => Pixel(image, 300, 192, Color.Black));
                monster.Dead = false;
                MapObject.TargetObject = null;
                MapObject.MouseObject = monster;
                Render(monster.DrawWithBodyScale, image => Pixel(image, 300, 192, Color.Black));
                var player = new Subject(ObjectType.Player) { DrawLocation = new Point(180, 290) };
                MapObject.TargetObject = player;
                player.ApplyScriptBodyScale(150, 1000);
                player.DrawLocation.Offset(12, -8);
                int left = player.DrawLocation.X + MapControl.CellWidth / 2 - 32;
                int top = player.DrawLocation.Y + MapControl.CellHeight - 20;
                Render(player.DrawWithBodyScale, image =>
                {
                    Pixel(image, left, top, Color.Orange);
                    Pixel(image, left + 63, top + 39, Color.Orange);
                    Pixel(image, left - 1, top, Color.Black);
                    Pixel(image, left + 64, top, Color.Black);
                });
                Settings.HighlightTarget = false;
                Render(player.DrawWithBodyScale, image => Pixel(image, left, top, Color.Black));
                select("");
                Check(ReferenceEquals(window.Cursor, Cursors.Default), "换套前未释放自制鼠标");
            }
            finally
            {
                scene.DisposeItemLabel();
                GameScene.Scene = null;
                GameScene.User = null;
                GameScene.HoverItem = null;
                MapObject.TargetObject = MapObject.MouseObject = null;
                select("");
            }
        }
        finally { Environment.CurrentDirectory = previous; }
    }

    public static void Run(string root)
    {
        var expected = new Dictionary<int, Size>
        {
            [51000] = new(32, 32), [51001] = new(32, 32), [51002] = new(96, 24), [51003] = new(64, 1),
            [51100] = new(32, 32), [51101] = new(32, 32), [51102] = new(32, 32), [51103] = new(32, 32),
            [51200] = new(64, 40)
        };
        var ids = InterfaceImageIds.All.ToDictionary(id => id.Number);
        string path = Directory.CreateDirectory(Path.Combine(root, "界面", "试笔", "图")).FullName;
        string file = Path.Combine(root, "Mir2Config.ini");
        var log = new List<string>();
        void Select(string name)
        {
            File.WriteAllText(file, "[Layout]\nSkin=" + name + "\n");
            InterfaceImages.Configure(new InIReader(file), root, log.Add);
        }
        string Picture(int n) => Path.Combine(path, n + ".png");
        try
        {
            foreach (var (number, size) in expected)
            {
                Check(ids.TryGetValue(number, out var id) && id.Canvas == size, $"图号或画布不对 {number}");
                using var image = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(image))
                {
                    g.Clear(number switch
                    {
                        51000 => Color.Blue, 51001 => Color.Cyan, 51002 => Color.Gold,
                        51003 => Color.Lime, 51200 => Color.Orange, _ => Color.FromArgb(255, 100, 32, number - 51100)
                    });
                    if (number == 51001)
                    {
                        g.FillRectangle(Brushes.Red, 0, 0, 4, 4);
                        g.FillRectangle(Brushes.Yellow, 28, 0, 4, 4);
                        g.FillRectangle(Brushes.Lime, 0, 28, 4, 4);
                        g.FillRectangle(Brushes.Magenta, 28, 28, 4, 4);
                    }
                }
                image.Save(Picture(number), ImageFormat.Png);
            }
            Select("试笔");
            foreach (var id in expected.Keys)
                Check(InterfaceImages.Current.Get(ids[id])?.Pixels[7] == 255, $"换图 {id}");
            var skin = InterfaceImages.Current;
            foreach (var (state, pickup) in new[] { (MouseCursor.Default, false), (MouseCursor.Attack, false),
                         (MouseCursor.NPCTalk, false), (MouseCursor.Default, true) })
            {
                var pointer = skin.Pointer(state, pickup);
                Check(pointer != null, $"未建立鼠标 {state} {pickup} {string.Join(" ", log)}");
                Check(pointer.HotSpot == new Point(1, 1), $"热点 {state} {pointer.HotSpot}");
                Check(ReferenceEquals(pointer, skin.Pointer(state, pickup)), "未复用光标");
            }
            Check(skin.Pointer(MouseCursor.Upgrade, false) == null && skin.Pointer(MouseCursor.TextPrompt, false) == null &&
                skin.Pointer(MouseCursor.AttackRed, false) == null, "保留强化、文本和强攻光标");
            Display(root, Select);
            Check(log.Count == 0, "有效图片不报错");
            foreach (int bad in expected.Keys)
            {
                string picture = Picture(bad);
                var original = File.ReadAllBytes(picture);
                File.Delete(picture);
                void CheckOthers(int errors)
                {
                    log.Clear();
                    Select("试笔");
                    var current = InterfaceImages.Current;
                    Check(current.Get(ids[bad]) == null && current.Get(ids[bad]) == null, $"单图回退 {bad}");
                    Check(expected.Keys.Where(n => n != bad).All(n => current.Get(ids[n]) != null), $"不影响其他图 {bad}");
                    Check(log.Count == errors && log.All(m => m.Contains(bad + ".png")), $"报错位置和次数 {bad}");
                }
                CheckOthers(0);
                File.WriteAllBytes(picture, [0, 1, 2]);
                CheckOthers(1);
                using (var wrong = new Bitmap(17, 19)) wrong.Save(picture, ImageFormat.Png);
                CheckOthers(1);
                File.WriteAllBytes(picture, original);
            }
            using (var blank = new Bitmap(32, 32)) blank.Save(Picture(51100), ImageFormat.Png);
            Select("试笔");
            log.Clear();
            Check(InterfaceImages.Current.Pointer(MouseCursor.Default, false) == null &&
                InterfaceImages.Current.Pointer(MouseCursor.Default, true) != null && log.Count == 1, "全透明指针应单独回退");
        }
        finally { Select(""); }
        Console.WriteLine($"提示框鼠标和选中圈 {_passed} 项通过");
    }
}
