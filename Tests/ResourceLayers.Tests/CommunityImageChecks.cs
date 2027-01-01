using System.Drawing.Imaging;
using Client;
using Client.MirControls;
using Client.MirGraphics;
using Client.MirScenes;
using Client.MirScenes.Dialogs;

internal static class CommunityImageChecks
{
    internal static void Run(string root)
    {
        int checks = 0;
        void Check(bool ok, string detail)
        {
            if (!ok) throw new InvalidOperationException(detail);
            checks++;
        }
        var ids = InterfaceImageIds.All.Where(i => i.Number is >= 41000 and < 50000).ToDictionary(i => i.Number);
        Check(ids.Count == 284 && ids.Keys.GroupBy(n => n / 1000).OrderBy(g => g.Key).Select(g => g.Count())
            .SequenceEqual([20, 65, 8, 6, 7, 66, 27, 84, 1]), "九类编号与预留段");
        Check(!ids.ContainsKey(41004) && !ids.ContainsKey(42006) && !ids.ContainsKey(48058), "空出的按钮状态不借用");
        Check(ids[44601].Canvas == new Size(16, 13) && ids[44602].Canvas == new Size(16, 12), "勾选前后高度不同");
        Check(InterfaceImageIds.Find(InterfacePanel.GameShop, "Title", 752).Number == 46034 &&
            InterfaceImageIds.Find(InterfacePanel.Ranking, "Title", 752).Number == 47007, "排行和商城的指上与按下顺序不同");
        Check(InterfaceImageIds.Find(InterfacePanel.Guild, "Prguse2", 206, pressed: true, slot: 1).Number == 42087 &&
            InterfaceImageIds.Find(InterfacePanel.Guild, "Prguse2", 206, pressed: true).Number == 42606,
            "增益滑块和左栏滑块分开");
        Check(InterfaceImageIds.Find(InterfacePanel.Stall, "画布", 0).Number == 49000 &&
            InterfaceImageIds.Find(InterfacePanel.AutoPlay, "画布", 1).Number == 45601, "代码绘制的底图也可换");
        Check(InterfaceImageIds.Find(InterfacePanel.Mail, "Items", 540).Number == 0 &&
            InterfaceImageIds.Find(InterfacePanel.Ranking, "Title", 757).Number == 0 &&
            InterfaceImageIds.Find(InterfacePanel.GameShop, "Title", 766).Number == 0, "道具和未接入职业不使用界面编号");
        LayoutStore.PatchDirectory = Path.Combine(root, "只换图");
        using var bag = GameScene.Scene.InventoryDialog = new InventoryDialog();
        using var guild = new GuildDialog();
        using var shop = new GameShopDialog();
        using var cell = new GameShopCell();
        using var viewer = shop.Viewer;
        int Image(MirImageControl control) => InterfaceImages.ForControl(control).Number;
        Check(Image(guild.StorageGoldRemove) == 42057 && Image(guild.MembersDelete[0]) == 42045,
            "行会金币与删成员原图相同、编号不同");
        guild.NoticeEditButton.Index = 85;
        Check(Image(guild.NoticeEditButton) == 42029 && guild.NoticeEditButton.BaseIndex == 85,
            "公告权限切换仍认编辑图，保留自带图号");
        Check(Image(shop.PreviousButton) == 46049 && Image(cell.quantityDown) == 46065 &&
            Image(viewer.LeftDirection) == 46077, "翻页、数量和转身三个用途");
        using var letter = new MailComposeLetterDialog();
        using var parcel = new MailComposeParcelDialog();
        Check(Image(letter.Controls.OfType<MirButton>().First(b => b.BaseIndex == 607)) == 48045 &&
            Image(parcel.Controls.OfType<MirButton>().First(b => b.BaseIndex == 607)) == 48061, "写信和寄包分开");

        string folder = Directory.CreateDirectory(Path.Combine(root, "界面", "测试", "图")).FullName;
        string config = Path.Combine(root, "界面测试.ini");
        var errors = new List<string>();
        void Read(string skin)
        {
            File.WriteAllText(config, "[Layout]\nSkin=" + skin + "\n");
            InterfaceImages.Configure(new InIReader(config), root, errors.Add);
        }
        try
        {
            Read("测试");
            foreach (var (id, entry) in ids)
            {
                using var image = new Bitmap(entry.Canvas.Width, entry.Canvas.Height);
                image.SetPixel(image.Width - 1, image.Height - 1, Color.FromArgb(160, 10, 20, id % 251));
                image.Save(Path.Combine(folder, id + ".png"), ImageFormat.Png);
                var frame = InterfaceImages.Current.Get(entry);
                Check(frame != null && frame.Texture.Width == image.Width && frame.Texture.Height == image.Height &&
                    frame.Pixels[3] == 0 && frame.Pixels[^1] == 160 && frame.Pixels[^4] == id % 251,
                    $"编号 {id} 的画布或透明像素不符");
            }
            Check(errors.Count == 0, "合规图片不应报错");
        }
        finally { Read(""); }
        Console.WriteLine($"新增界面图 {ids.Count} 张，校验 {checks}/{checks}");
    }
}
