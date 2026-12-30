using System.Drawing.Imaging;
using Client;
using Client.MirControls;
using Client.MirGraphics;
using static InterfacePanel;

internal static class InterfaceImageTests
{
    internal static void Run(string root)
    {
        int passed = 0;
        void Check(bool ok, string title)
        {
            if (!ok) throw new InvalidOperationException(title);
            passed++;
        }

        var messages = new List<string>();
        string working = Environment.CurrentDirectory, previous = Settings.P_Client;
        var diagnostic = InIReader.Diagnostic;
        string previousPatch = LayoutStore.PatchDirectory;
        bool previousLayouts = Settings.UseLayoutFiles;
        string home = Directory.CreateDirectory(Path.Combine(root, "测试客户端")).FullName;
        string ini = Path.Combine(home, "Mir2Config.ini");
        string folder = Path.Combine(home, "界面", "青石", "图");
        string FileName(int n) => Path.Combine(folder, n + ".png");
        void Write(string name) => File.WriteAllText(ini, "; 测试\n[Layout]\nSkin=" + name + "\n");
        void Read(string name)
        {
            Write(name);
            InterfaceImages.Configure(new InIReader(ini), home, messages.Add);
        }
        static void Png(string file, int w, int h, Color color)
        {
            using var image = new Bitmap(w, h);
            image.SetPixel(w - 1, h - 1, color);
            image.Save(file, ImageFormat.Png);
        }

        try
        {
            Directory.SetCurrentDirectory(home);
            Settings.P_Client = home + Path.DirectorySeparatorChar;
            InIReader.Diagnostic = messages.Add;
            Write("");
            // 空套名应在拼接路径前返回，连根目录都不用。
            InterfaceImages.Configure(new InIReader(ini), null, messages.Add);
            Check(InterfaceImages.Current == null && !Directory.Exists("界面") && messages.Count == 0, "默认不找图");
            foreach (string bad in new[] { ".", "..", @"..\青石", "青石/图", "青石:图", "NUL", "con.txt", "末尾." })
            {
                messages.Clear();
                Read(bad);
                Check(InterfaceImages.Current == null && messages.Count == 1 &&
                    messages[0].Contains("Mir2Config.ini｜第 3 行") && messages[0].Contains("文件夹名"), "拒绝非法套名");
            }
            messages.Clear();
            Read("不存在");
            Check(InterfaceImages.Current == null && messages.Single().Contains("找不到"), "缺目录退回自带");

            var more = InterfaceImageIds.All.Where(x => x.Number is >= 34000 and < 41000).ToDictionary(x => x.Number);
            Check(more.Count == 649 && new[] { 93, 16, 120, 41, 18, 174, 187 }
                .SequenceEqual(more.Keys.GroupBy(n => n / 1000).OrderBy(g => g.Key).Select(g => g.Count())),
                "聊天、小地图、技能、商店、仓库、登录和选人各自有独立编号");
            Check(!more.ContainsKey(34037) && !more.ContainsKey(34109) && !more.ContainsKey(36006) &&
                !more.ContainsKey(39004) && !more.ContainsKey(40620) && !more.ContainsKey(40780), "保留空号");
            var ids = InterfaceImageIds.All.Where(x => x.Number is >= 30000 and < 34000).ToDictionary(x => x.Number);
            Check(ids.Count == 124 && !ids.ContainsKey(30008) && !ids.ContainsKey(32001), "四窗编号唯一、预留空号");
            Check(InterfaceImageIds.Find(Bag, "Prguse2", 360).Number == 31017 &&
                  InterfaceImageIds.Find(Character, "Prguse2", 360).Number == 32017 &&
                  InterfaceImageIds.Find(Npc, "Prguse2", 360).Number == 33013, "三窗共用原图但分别换图");
            Check(InterfaceImageIds.Find(Npc, "Prguse2", 206).Number == 33010 &&
                  InterfaceImageIds.Find(Npc, "Prguse2", 206, true).Number == 33011, "滑块悬停和按下分开");
            Check(InterfaceImageIds.Find(Npc, "Prguse2", 197).Number == 33001 &&
                  InterfaceImageIds.Find(NpcOptions, "Prguse2", 197).Number == 33029, "两种上翻按钮");
            Check(InterfaceImageIds.Find(Npc, "Title", 539).Number == 33618 &&
                  InterfaceImageIds.Find(Bag, "Prguse", 414).Canvas == new Size(32, 30), "两组逐帧动画");
            Check(InterfaceImageIds.Find(None, "Prguse", 1903) == default &&
                  InterfaceImageIds.Find(Bottom, "Items", 1903) == default &&
                  InterfaceImageIds.Find(Character, "Prguse", 103) == default, "不替换脚本、物品和表外图");
            Check(InterfaceImageIds.SinglePage(BagLayoutKind.Square).Canvas == new Size(386, 335) &&
                  InterfaceImageIds.SinglePage(BagLayoutKind.Patch) == default, "单页按排列匹配，保留自定布局");

            Check(InterfaceImageIds.Find(Chat, "Prguse", 2220).Number == 34601 &&
                  InterfaceImageIds.Find(Chat, "Prguse", 2206).Number == 34611 &&
                  InterfaceImageIds.Find(Chat, "Title", 470).Number == 34079, "聊天背景、旧宽度和选中态");
            Check(InterfaceImageIds.Find(MiniMap, "Prguse", 2095).Number == 35604 &&
                  InterfaceImageIds.Find(MiniMap, "Prguse", 2092).Number == 35606 &&
                  InterfaceImageIds.Find(MiniMap, "MiniMap", 2092) == default, "只换光照图，不替换地图");
            Check(InterfaceImageIds.Find(Shop, "Prguse2", 206).Number == 37018 &&
                  InterfaceImageIds.Find(Shop, "Prguse2", 206, true).Number == 37019 &&
                  InterfaceImageIds.Find(Shop, "Prguse2", 360).Number == 37005 &&
                  InterfaceImageIds.Find(Shop, "Prguse2", 360, slot: 1).Number == 37021, "商店滑块和两个关闭按钮");
            Check(InterfaceImageIds.Find(Storage, "Title", 0).Number == 38601 &&
                  InterfaceImageIds.Find(Storage, "Title", 743).Number == 38001 &&
                  InterfaceImageIds.Find(Storage, "Title", 743, hovered: true).Number == 38002 &&
                  InterfaceImageIds.Find(Storage, "Title", 745, hovered: true).Number == 38006 &&
                  InterfaceImageIds.Find(Storage, "Title", 746, hovered: true).Number == 38007, "仓库标题与两页状态");
            for (int slot = 0; slot < 36; slot++)
                for (int state = 0; state < 3; state++)
                    Check(InterfaceImageIds.Find(Login, "Prguse", 1081 + state, slot: slot).Number == 39037 + 4 * slot + state,
                        "键面按位置选择，留出第四态");
            for (int slot = 0; slot < 16; slot++)
                for (int state = 0; state < 3; state++)
                    Check(InterfaceImageIds.Find(Skills, "Prguse", 1656 + state, slot: slot).Number == 36021 + 4 * slot + state,
                        "两排技能键独立换图");
            for (int slot = 0; slot < 4; slot++)
                Check(InterfaceImageIds.Find(Selection, "Prguse", 44, slot: slot).Number == 40021 + 4 * slot &&
                      InterfaceImageIds.Find(Selection, "Title", 666, slot: slot).Number == 40606, "空位和已有角色分开");
            Check(InterfaceImageIds.Find(Skills, "Prguse2", 1281).Number == 36626 &&
                  InterfaceImageIds.Find(Skills, "Prguse2", 1323).Number == 36660 &&
                  InterfaceImageIds.Find(Skills, "Prguse2", 1282) == default &&
                  InterfaceImageIds.Find(Skills, "MagIcon2", 1290) == default, "冷却帧边界和技能图标");
            Check(InterfaceImageIds.Find(Login, "ChrSel", 0).Number == 39000 &&
                  InterfaceImageIds.Find(Login, "ChrSel", 18).Number == 39618 &&
                  InterfaceImageIds.Find(Selection, "ChrSel", 0) == default &&
                  InterfaceImageIds.Find(Selection, "ChrSel", 600).Canvas == new Size(164, 392) &&
                  InterfaceImageIds.Find(Selection, "ChrSel", 615).Canvas == new Size(168, 391) &&
                  InterfaceImageIds.Find(Selection, "ChrSel", 895).Number == 40748 &&
                  InterfaceImageIds.Find(Selection, "ChrSel", 355).Number == 40796, "登录、选人、叠光逐帧映射");

            Directory.CreateDirectory(folder);
            int[] samples = [34001, 35001, 36021, 37019, 38002, 39179, 40716];
            foreach (int number in samples)
                Png(FileName(number), more[number].Canvas.Width, more[number].Canvas.Height, Color.Teal);
            for (int i = 0; i < 3; i++)
                Png(FileName(30005 + i), 20, 20, Color.FromArgb(128, 10, 30, 70 + i));
            Png(FileName(31000), 316, 236, Color.Gold);
            Png(FileName(33000), 440, 224, Color.Maroon);
            Png(FileName(32000), 263, 380, Color.Red);
            File.WriteAllBytes(FileName(30000), new byte[80]);
            var truncated = File.ReadAllBytes(FileName(33000));
            File.WriteAllBytes(FileName(33601), truncated[..^7]);

            messages.Clear();
            Read("青石");
            var skin = InterfaceImages.Current;
            foreach (int number in samples)
            {
                var frame = skin.Get(more[number]);
                Check(frame?.Texture.Width == more[number].Canvas.Width &&
                    frame.Texture.Height == more[number].Canvas.Height && frame.Pixels[^1] == 255, $"读取 {number}.png");
            }
            Check(skin.Get(more[39178]) == null && skin.Get(more[40715]) == null && messages.Count == 0,
                "键盘和叠光缺单帧时不借旁边的图");
            for (int i = 0; i < 3; i++)
            {
                var id = InterfaceImageIds.Find(Bottom, "Prguse", 1903 + i);
                var frame = skin.Get(id);
                Check(frame != null && frame.Pixels.Take(4).All(b => b == 0) &&
                    frame.Pixels[^4..].SequenceEqual(new byte[] { (byte)(70 + i), 30, 10, 128 }), "背包三态像素和透明边");
            }
            Check(skin.Get(ids[31000]).Texture.Width == 316 && skin.Get(ids[33000]).Texture.Height == 224,
                "背包和 NPC 底图用整张画布");
            Check(skin.Get(ids[31017]) == null && messages.Count == 0, "缺单图静默用原图");
            foreach (int number in new[] { 32000, 30000, 33601 })
            {
                Check(skin.Get(ids[number]) == null && skin.Get(ids[number]) == null &&
                    messages.Count(m => m.Contains(number + ".png")) == 1, "坏图和尺寸错误只记一次");
            }
            Check(messages.Any(m => m.Contains("264×380")), "标出正确尺寸");
            File.Delete(FileName(30005));
            Check(skin.Get(ids[30005]) != null, "只读一次且不占用原文件");
            Read("青石");
            Check(InterfaceImages.Current.Get(ids[30005]) == null, "重选清掉旧缓存");
            Read("");
            Check(InterfaceImages.Current == null, "清空套名立即回原图");
            Write("青石");
            Settings.Load();
            Check(InterfaceImages.Current?.Get(ids[33000]) != null, "客户端从设置文件读取套名");
            string Layout(string root, int x)
            {
                string dir = Directory.CreateDirectory(Path.Combine(root, "布局")).FullName;
                File.WriteAllText(Path.Combine(dir, "InventoryDialog.txt"), $"[单页8x10/CloseButton]\n位置={x},3\n");
                return root;
            }
            int? CloseX() => LayoutStore.Find("InventoryDialog")?.Find("单页8x10/CloseButton")?.Location?.X;
            Layout(Path.Combine(home, "界面", "青石"), 267);
            LayoutStore.PatchDirectory = Layout(Path.Combine(home, "补丁", "版本一"), 260);
            Read("青石");
            messages.Clear();
            string wood = Layout(Path.Combine(home, "界面", "木纹"), 274);
            string second = Directory.CreateDirectory(Path.Combine(wood, "图")).FullName;
            Png(Path.Combine(second, "31000.png"), 316, 236, Color.Navy);
            Png(Path.Combine(second, "30005.png"), 20, 20, Color.Blue);
            int? Colour(int number) => InterfaceImages.Current?.Get(ids[number])?.Pixels[^4];
            Check(CloseX() == 267, "整套界面布局优先于版本布局");
            var preview = InterfaceImages.Current;
            InterfaceImages.SelectForLogin(null);
            Check(InterfaceImages.Current == preview, "旧服登录沿用本地预览，不重读图片");
            string before = File.ReadAllText(ini);
            foreach (var (name, x, blue) in new[] { ("青石", 267, 0), ("木纹", 274, 128), ("青石", 267, 0) })
            {
                InterfaceImages.SelectForLogin(name);
                Check(Colour(31000) == blue && CloseX() == x, $"换成{name}，同号图片和位置跟着换");
                Check(name == "木纹" ? Colour(30005) == 255 && Colour(33000) == null :
                    Colour(30005) == null && Colour(33000) == 0, "不同套的缺图、已读图互不影响");
            }
            Settings.UseLayoutFiles = false;
            Check(CloseX() == null && Colour(31000) == 0, "关闭布局不关图");
            Settings.UseLayoutFiles = true;
            Check(messages.Count == 0, "正常换套和缺单张图不报错");
            InterfaceImages.SelectForLogin("缺少的套");
            Check(InterfaceImages.Current == null && CloseX() == 260 && messages.Single().Contains("缺少的套"),
                "整套缺失只提示一次，布局回到版本补丁");
            InterfaceImages.RestorePreview();
            Check(CloseX() == 267 && Colour(31000) == 0 && File.ReadAllText(ini) == before, "回到登录恢复预览，服务端选择不写进本地");
            InterfaceImages.SelectForLogin("自带");
            Check(InterfaceImages.Current == null && CloseX() == 260 && messages.Count == 1, "指定自带时不沿用预览");
            Layout(Path.Combine(home, "界面", "只改位置"), 282);
            InterfaceImages.SelectForLogin("只改位置");
            Check(CloseX() == 282 && Colour(31000) == null, "只有布局，不需要空图文件夹");
            foreach (var bad in new[] { "青石/图", @"..\青石", @"C:\目录", "Lpt1.txt", "尾点.", "", new string('名', 256) })
            {
                messages.Clear();
                InterfaceImages.SelectForLogin(bad);
                Check(InterfaceImages.Current == null && messages.Single().Contains("文件夹名"), "登录套名不是单个文件夹时用自带");
            }
            Read("");
            messages.Clear();
            InterfaceImages.SelectForLogin(null);
            Check(InterfaceImages.Current == null && messages.Count == 0, "空预览和旧服沿用原画面");
            Console.WriteLine($"界面换图 {passed}/{passed}");
        }
        finally
        {
            Read("");
            LayoutStore.PatchDirectory = previousPatch;
            Settings.UseLayoutFiles = previousLayouts;
            Settings.P_Client = previous;
            InIReader.Diagnostic = diagnostic;
            Directory.SetCurrentDirectory(working);
        }
    }
}
