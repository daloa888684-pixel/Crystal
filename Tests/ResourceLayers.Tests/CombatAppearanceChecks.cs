using Client;
using Client.MirGraphics;
using Client.MirObjects;
using SlimDX.Direct3D9;
using S = ServerPackets;

internal static class CombatAppearanceChecks
{
    private static int _passed;
    private static void Check(bool ok, string label)
    {
        if (!ok) throw new InvalidOperationException(label);
        _passed++;
    }

    private static string Skin(string root) => Path.Combine(root, "界面", "测试");
    private static string FileAt(string root, int number) => Path.Combine(Skin(root), "图", number + ".png");
    internal static void WriteSample(string root)
    {
        Directory.CreateDirectory(Path.Combine(Skin(root), "图"));
        foreach (var id in InterfaceImageIds.All.Where(id => id.Number is >= 50000 and < 51000))
        {
            using var image = new Bitmap(id.Canvas.Width, id.Canvas.Height);
            using var graphics = Graphics.FromImage(image);
            switch (id.Number)
            {
                case 50100: case 50110: graphics.Clear(Color.Blue); break;
                case 50101: case 50111: graphics.Clear(Color.Lime); break;
                case 50102: case 50112:
                    graphics.Clear(Color.Transparent);
                    graphics.FillRectangle(Brushes.Yellow, 0, 0, id.Canvas.Width, 1);
                    break;
                default: graphics.Clear(Color.FromArgb(255, id.Number % 10 + 1, id.Number / 10 % 10 + 1, 80)); break;
            }
            image.Save(FileAt(root, id.Number), System.Drawing.Imaging.ImageFormat.Png);
        }
    }

    internal static void Select(string root, string name = "测试", Action<string> report = null)
    {
        string ini = Path.Combine(root, "外观.ini");
        File.WriteAllText(ini, "[Layout]\nSkin=" + name);
        InterfaceImages.Configure(new InIReader(ini), root, report ?? (message => throw new Exception(message)));
    }

    public static void Run(string root)
    {
        var ids = InterfaceImageIds.All.Where(id => id.Number is >= 50000 and < 51000).ToDictionary(id => id.Number);
        Check(ids.Count == 56, "缺少五组飘血数字和两套血条图号");
        Select(root, "");
        Check(InterfaceImages.Current == null && CombatAppearance.TitleHeight == 14, "未选界面沿用原高度");
        Check(CombatAppearance.NameColour(Color.White, true) == Color.White, "未选界面沿用原名色");
        WriteSample(root);
        Select(root);
        var skin = InterfaceImages.Current.Combat;
        foreach (var kind in Enum.GetValues<CombatNumber>())
        {
            for (int i = 0; i < 10; i++)
            {
                var id = CombatImages.Digit(kind, i);
                Check(id.Number == 50000 + (int)kind * 10 + i && ids[id.Number].Canvas == new Size(12, 18), "数字编号和画布");
            }
            using var number = skin.CreateNumber(kind, -1023456789);
            var pixels = number.Compose();
            Check(pixels.Length == 10 * 12 * 18 * 4, "一串数字只拼一张图");
            for (int i = 0; i < 10; i++)
                Check(pixels[i * 48 + 2] == "1023456789"[i] - '0' + 1 && pixels[i * 48 + 1] == (int)kind + 1, "数字顺序和组号");
        }
        using (var number = skin.CreateNumber(CombatNumber.Cut, int.MinValue))
            Check(number.Compose().Length == 10 * 12 * 18 * 4, "最小整数取绝对值");
        File.Delete(FileAt(root, 50019));
        File.WriteAllText(FileAt(root, 50023), "损坏");
        var messages = new List<string>();
        Select(root, report: messages.Add);
        skin = InterfaceImages.Current.Combat;
        Check(skin.CreateNumber(CombatNumber.Critical, 1) == null, "未用到的 9 缺图也必须整组回退");
        Check(skin.CreateNumber(CombatNumber.Cut, 4) == null && skin.CreateNumber(CombatNumber.Cut, 3) == null &&
            messages.Count == 1 && messages[0].Contains("50023"), "坏图整组回退且只报告一次");
        Check(skin.CreateNumber(CombatNumber.Normal, 1) != null, "另一组仍能用");
        Directory.Move(Path.Combine(Skin(root), "图"), Path.Combine(Skin(root), "对照"));
        string layouts = Directory.CreateDirectory(Path.Combine(Skin(root), "布局")).FullName;
        string path = Path.Combine(layouts, "战斗显示.txt");
        File.WriteAllText(path, "[战斗]\n玩家名字颜色=#2484F0\n怪物名字颜色=#F0A135\n称号高度=32\n");
        Select(root);
        Check(CombatAppearance.NameColour(Color.White, true).ToArgb() == unchecked((int)0xFF2484F0), "普通玩家名字");
        Check(CombatAppearance.NameColour(Color.White, false).ToArgb() == unchecked((int)0xFFF0A135), "怪物名字");
        Check(CombatAppearance.NameColour(Color.Red, true) == Color.Red && CombatAppearance.TitleHeight == 32, "保留红名，称号高度按套名");
        File.WriteAllText(path, "; 说明\n[战斗]\n玩家名字颜色=坏色\n称号高度=121\n");
        messages.Clear();
        Select(root, report: messages.Add);
        Check(messages.Count == 2 && messages[0].Contains("战斗显示.txt｜第 3 行") && messages[1].Contains("第 4 行"), "原文件和行号");
        Check(CombatAppearance.TitleHeight == 14 && CombatAppearance.NameColour(Color.White, true) == Color.White, "换套后旧值不残留");
        Select(root, "");
        foreach (var style in new[] { CombatNumber.Normal, CombatNumber.Critical, CombatNumber.Cut })
        {
            var hit = new S.DamageIndicator { ObjectID = 888, Type = DamageType.Hit, Damage = -123, Number = style };
            var first = hit.GetPacketBytes().ToArray();
            Check(first.Length == (style == CombatNumber.Normal ? 13 : 14), "普通伤害字段长度不变");
            byte[] pair = [..first, ..new S.KeepAlive().GetPacketBytes()];
            var read = (S.DamageIndicator)Packet.ReadServerFrame(pair, 0, first.Length);
            Check(read.Number == style && read.Type == DamageType.Hit && read.Damage == -123 && read.ObjectID == 888, "数字样式与下一帧分开");
        }
        Console.WriteLine($"战斗外观通过 {_passed} 项");
    }

    public static void DrawBars(Device device, Sprite sprite)
    {
        MapObject.User = new UserObject { Name = "自己" };
        var monster = new MonsterObject(2) { Name = "样本", HealthTime = long.MaxValue, PercentHealth = 50 };
        var origin = new Point(300 + MapCellSize.HalfWidth, 200);
        device.Clear(ClearFlags.Target, Color.Black, 1F, 0);
        device.BeginScene();
        sprite.Begin(SpriteFlags.AlphaBlend);
        monster.DisplayRectangle = new Rectangle(300, 264, 48, 32);
        monster.DrawHealth();
        monster.DisplayRectangle.Y = 372;
        monster.ScriptLargeHealthBar = true;
        monster.DrawHealth();
        monster.DisplayRectangle.Y = 472;
        monster.Dead = true;
        monster.DrawHealth();
        sprite.End();
        device.EndScene();
        using var back = device.GetBackBuffer(0, 0);
        using var contents = Surface.ToStream(back, ImageFileFormat.Png);
        using var image = new Bitmap(contents);
        void Sample(int x, int y, Color expected)
        {
            Color actual = image.GetPixel(x, y);
            if (actual.ToArgb() != expected.ToArgb()) throw new InvalidOperationException(
                $"血条 ({x},{y}) 应为 {expected}，读到 {actual}");
        }
        Sample(origin.X - 16, 200, Color.Yellow);
        Sample(origin.X - 1, 202, Color.Lime);
        Sample(origin.X, 202, Color.Blue);
        Sample(origin.X - 52, 300, Color.Yellow);
        Sample(origin.X + 2, 304, Color.Lime);
        Sample(origin.X + 3, 304, Color.Blue);
        Sample(origin.X, 400, Color.Black);
        Console.WriteLine("两种血条的底、半血边界、边框及死亡隐藏 7 点通过");
    }
}
