using System.Drawing.Imaging;
using Client;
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

            Directory.CreateDirectory(folder);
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
            Console.WriteLine($"界面换图 {passed}/{passed}");
        }
        finally
        {
            Read("");
            Settings.P_Client = previous;
            InIReader.Diagnostic = diagnostic;
            Directory.SetCurrentDirectory(working);
        }
    }
}
