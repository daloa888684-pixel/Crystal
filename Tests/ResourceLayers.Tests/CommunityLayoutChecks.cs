using System.Reflection;
using System.Runtime.CompilerServices;
using Client;
using Client.MirControls;
using Client.MirGraphics;
using Client.MirObjects;
using Client.MirScenes;
using Client.MirScenes.Dialogs;

internal static class CommunityLayoutChecks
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
        Library("Prguse", 2500,
            (0, 800, 150), (114, 26, 25), (115, 26, 25), (116, 26, 25), (117, 26, 25), (118, 26, 25),
            (119, 26, 25), (120, 232, 249), (180, 590, 432), (361, 16, 15), (362, 16, 15), (363, 16, 15),
            (389, 204, 152), (390, 204, 152), (520, 26, 25), (521, 26, 25), (522, 26, 25), (523, 26, 25),
            (524, 26, 25), (525, 26, 25), (540, 24, 16), (541, 23, 22), (545, 296, 38), (550, 9, 9),
            (551, 7, 9), (552, 11, 11), (554, 26, 25), (555, 26, 25), (556, 26, 25), (557, 26, 25),
            (558, 26, 25), (559, 26, 25), (560, 26, 25), (561, 26, 25), (562, 26, 25), (563, 26, 25),
            (564, 26, 25), (565, 26, 25), (569, 26, 25), (570, 26, 25), (571, 26, 25), (572, 26, 25),
            (573, 26, 25), (574, 26, 25), (917, 14, 14), (918, 14, 14), (1346, 12, 12), (1347, 12, 11),
            (1850, 186, 102), (1851, 289, 308), (1852, 242, 8), (1853, 216, 327), (2015, 7, 14), (2016, 7, 14),
            (2017, 7, 14), (2021, 9, 6), (2022, 9, 6), (2023, 9, 6), (2024, 9, 6), (2025, 9, 6),
            (2026, 9, 6), (2086, 13, 13), (2087, 12, 11));
        Library("Prguse2", 1500,
            (197, 12, 12), (198, 12, 12), (199, 12, 12), (203, 18, 18), (204, 18, 18), (205, 12, 18),
            (206, 12, 18), (207, 12, 12), (208, 12, 12), (209, 12, 12), (240, 16, 16), (241, 16, 16),
            (242, 16, 16), (243, 16, 16), (244, 16, 16), (245, 16, 16), (257, 21, 21), (258, 21, 21),
            (259, 21, 21), (360, 21, 21), (361, 21, 21), (362, 21, 21), (423, 260, 22), (424, 260, 22));
        Library("Title", 900,
            (5, 51, 11), (7, 24, 13), (25, 45, 11), (26, 83, 11), (90, 40, 25), (91, 40, 25),
            (92, 40, 25), (93, 68, 21), (94, 68, 21), (95, 68, 21), (96, 68, 21), (99, 68, 21),
            (100, 68, 21), (101, 68, 21), (102, 68, 21), (103, 68, 21), (104, 68, 21), (105, 68, 21),
            (106, 68, 21), (130, 60, 25), (131, 60, 25), (132, 60, 25), (133, 60, 25), (134, 60, 25),
            (135, 60, 25), (136, 60, 25), (137, 60, 25), (138, 60, 25), (193, 68, 25), (194, 68, 25),
            (195, 68, 25), (196, 313, 235), (356, 24, 21), (357, 24, 21), (358, 24, 22), (520, 48, 25),
            (521, 48, 25), (522, 48, 25), (540, 68, 25), (541, 68, 25), (542, 68, 25), (607, 76, 25),
            (608, 76, 25), (609, 76, 25), (670, 310, 444), (671, 233, 298), (672, 233, 298), (674, 233, 383),
            (675, 233, 383), (676, 144, 33), (680, 72, 25), (681, 72, 25), (682, 72, 25), (686, 72, 25),
            (687, 72, 25), (688, 72, 25), (728, 324, 441), (749, 694, 475), (750, 125, 146), (751, 26, 20),
            (752, 26, 20), (753, 26, 20), (754, 21, 20), (755, 21, 20), (756, 20, 19), (757, 21, 20),
            (758, 21, 20), (759, 20, 19), (760, 21, 20), (761, 21, 20), (762, 20, 19), (763, 21, 20),
            (764, 21, 20), (765, 20, 19), (766, 21, 20), (767, 21, 20), (768, 20, 19), (769, 101, 332),
            (770, 68, 21), (771, 68, 21), (772, 68, 21), (773, 68, 21), (774, 68, 21), (775, 68, 21),
            (776, 68, 21), (777, 68, 21), (778, 40, 17), (779, 40, 17), (780, 40, 16), (781, 40, 17),
            (782, 40, 17), (783, 40, 16), (785, 258, 306));
        Library("Items", 32, (0, 16, 16), (1, 24, 24));
        Library("GuildSkill", 8, (0, 24, 24));
    }

    internal static void Prepare(string root)
    {
        PanelLayoutChecks.Prepare(root, MakeArt);
        GameScene.User = new UserObject(1)
        {
            Name = "布局样例", GuildName = "测试行会", Inventory = new UserItem[86], Equipment = new UserItem[BagSlotTable.TotalSlots]
        };
        GameScene.Storage = new UserItem[2 * Globals.StorageGridSize];
    }

    private static void Invoke(object target, string method, params object[] args) =>
        target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(target, args);

    internal static void Visit(Action<string, MirControl> record)
    {
        var scene = (GameScene)RuntimeHelpers.GetUninitializedObject(typeof(GameScene));
        GameScene.Scene = scene;
        typeof(MirControl).GetProperty(nameof(MirControl.Controls))!.SetValue(scene, new List<MirControl>());
        typeof(GameScene).GetProperty(nameof(GameScene.DisplayOptions))!.SetValue(scene, new ServerPackets.ClientDisplayOptions());
        scene.Visible = scene.Enabled = true;
        var actor = GameScene.User;
        using var bag = scene.InventoryDialog = new InventoryDialog();
        using var group = scene.GroupDialog = new GroupDialog();
        GroupDialog.GroupList.Clear();
        foreach (bool grouped in new[] { false, true })
        {
            GroupDialog.AllowGroup = grouped;
            if (grouped) GroupDialog.GroupList.Add(actor.Name);
            Invoke(group, "GroupPanel_BeforeDraw", group, EventArgs.Empty);
            record("常规", group);
        }
        GroupDialog.GroupList.Clear();

        using var guild = scene.GuildDialog = new GuildDialog();
        guild.MaxExperience = 100;
        for (byte r = 0; r < 2; r++)
        {
            guild.RightDialog(r);
            for (byte l = 0; l < 4; l++)
            {
                guild.LeftDialog(l);
                guild.RefreshInterface();
                record(new[] { "公告", "成员", "仓库", "职位" }[l] + (r == 0 ? "状态" : "增益"), guild);
            }
        }

        using var guest = scene.GuestTradeDialog = new GuestTradeDialog { GuestName = "对方" };
        using var trade = scene.TradeDialog = new TradeDialog();
        trade.RefreshInterface();
        foreach (bool locked in new[] { false, true, false })
        {
            trade.ChangeLockState(locked);
            record(locked ? "已锁定" : "未锁定", trade);
        }
        record("常规", guest);
        using var recycle = scene.RecycleDialog = new RecycleDialog();
        record("常规", recycle);

        using var auto = scene.AutoPlayDialog = new AutoPlayDialog();
        foreach (bool classic in new[] { false, true, false })
        {
            typeof(AutoPlay).GetProperty(nameof(AutoPlay.Panel))!.SetValue(null,
                new ServerPackets.AutoPlayPanelOptions(true, classic, classic, 0, 0, 0, false, false, false));
            auto.RefreshState();
            for (int tab = 0; tab < 3; tab++)
            {
                Invoke(auto, "SwitchTab", tab);
                record((classic ? "侧栏" : "普通") + new[] { "保护", "挂机", "战法道" }[tab], auto);
            }
        }

        using var shop = scene.GameShopDialog = new GameShopDialog();
        for (int i = 0; i < 9; i++)
            GameScene.GameShopInfoList.Add(new GameShopItem
            {
                Info = new ItemInfo { Index = i + 1, Name = "样品" + i, Type = i == 1 ? ItemType.Weapon : ItemType.Potion },
                Class = "All", Category = "Potion", CanBuyGold = true, GoldPrice = 10,
                TopItem = i == 1, Deal = i == 2, Date = i == 0 ? CMain.Now : CMain.Now.AddDays(-12)
            });
        shop.GetCategories();
        foreach (var cell in shop.Grid) cell.UpdateText();
        record("全部", shop);
        record("普通", shop.Grid[0]);
        record("可预览", shop.Grid[1]);
        shop.StartIndex = 8;
        shop.UpdateShop();
        record("全部", shop);
        foreach (var (filter, title) in new[] { ("TopItems", "热门"), ("DealItems", "优惠"), ("NewItems", "新品") })
        {
            shop.SectionFilter = filter;
            shop.ResetTabs();
            shop.GetCategories();
            record(title, shop);
        }
        shop.SectionFilter = "Show All";
        shop.ResetTabs();
        GameScene.GameShopInfoList.Clear();
        shop.UpdateShop();
        record("全部", shop);
        using var viewer = shop.Viewer;
        viewer.Visible = true;
        record("常规", viewer);
        using var rank = scene.RankingDialog = new RankingDialog();
        for (byte i = 0; i < 4; i++)
        {
            rank.SelectRank(i);
            rank.UpdateRanks();
            record(new[] { "全部", "战士", "法师", "道士" }[i], rank);
        }

        var letter = new ClientMail { MailID = 1, SenderName = "样例", Message = "普通信件", Opened = true, Collected = true };
        var parcel = new ClientMail { MailID = 2, SenderName = "样例", Message = "包裹", Gold = 10, Locked = true };
        actor.Mail.Clear();
        actor.Mail.AddRange([letter, parcel]);
        using var list = scene.MailListDialog = new MailListDialog();
        list.UpdateInterface();
        record("常规", list);
        actor.Mail.Clear();
        list.UpdateInterface();
        record("常规", list);
        using var write = scene.MailComposeLetterDialog = new MailComposeLetterDialog();
        record("常规", write);
        using var send = scene.MailComposeParcelDialog = new MailComposeParcelDialog();
        foreach (bool stamp in new[] { false, true, false })
        {
            send.Stamped = stamp;
            Invoke(send, "UpdateParcel");
            record(stamp ? "已贴邮票" : "未贴邮票", send);
        }
        using var read = scene.MailReadLetterDialog = new MailReadLetterDialog();
        read.ReadMail(letter);
        record("常规", read);
        using var receive = scene.MailReadParcelDialog = new MailReadParcelDialog();
        receive.ReadMail(parcel);
        record("常规", receive);
        using var stall = new EtQuickDialog(scene, true);
        record("摆摊", stall);
    }

    private static void Check(bool ok, string detail)
    {
        if (!ok) throw new InvalidOperationException(detail);
    }

    private static T Field<T>(MirControl control, string name) =>
        (T)control.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.GetValue(control)!;

    private static void CheckOverrides(string root)
    {
        LayoutStore.PatchDirectory = Path.Combine(root, "改位置");
        string folder = Directory.CreateDirectory(Path.Combine(LayoutStore.PatchDirectory, LayoutStore.DirectoryName)).FullName;
        void Put(string name, string text) => File.WriteAllText(Path.Combine(folder, name + ".txt"), text);
        Put("GroupDialog", "[常规/CloseButton]\n位置=201,4\n[常规/SwitchButton]\n图=Title,193");
        Put("GuildDialog", "[成员状态/CloseButton]\n位置=560,3\n[仓库增益/StorageGoldAdd]\n位置=159,314\n[公告状态/NoticePositionBar]\n位置=0,0");
        Put("TradeDialog", "[未锁定/Grid[*]]\n起点=11,40\n每行=5\n间距=37,33\n[已锁定/ConfirmButton]\n位置=136,121");
        Put("GuestTradeDialog", "[常规/GuestGrid[9]]\n位置=159,73");
        Put("RecycleDialog", "[常规/GradeBoxes[2]]\n位置=217,35\n[常规/SaveButton]\n位置=34,262");
        Put("AutoPlayDialog", "[普通保护/TabButtons[1]]\n位置=83,31\n[侧栏挂机/Pages[1]]\n位置=87,43\n[侧栏挂机/TabButtons[3]]\n位置=1,1");
        Put("GameShopDialog", "[全部/Grid[*]]\n起点=153,116\n每行=4\n间距=132,160\n[热门/CloseButton]\n位置=669,6");
        Put("GameShopCell", "[普通/BuyItem]\n位置=43,123\n[可预览/BuyItem]\n位置=76,123");
        Put("GameShopViewer", "[常规/CloseButton]\n位置=229,9");
        Put("RankingDialog", "[战士/Rows[*]]\n起点=33,99\n每行=1\n间距=270,15\n[法师/CloseButton]\n位置=298,4");
        Put("MailListDialog", "[常规/Rows[*]]\n起点=11,56\n每行=1\n间距=290,33\n[常规/Rows[9]]\n位置=11,353");
        Put("MailComposeLetterDialog", "[常规/SendButton]\n位置=31,266");
        Put("MailComposeParcelDialog", "[已贴邮票/SendButton]\n位置=31,351\n[已贴邮票/ItemCover]\n位置=1,1");
        Put("MailReadLetterDialog", "[常规/CancelButton]\n位置=155,264");
        Put("MailReadParcelDialog", "[常规/CollectButton]\n位置=31,351\n[常规/Cells[*]]\n起点=28,311\n每行=5\n间距=36,32");
        Put("EtQuickDialog", "[摆摊/Commands[1]]\n位置=198,74\n[摆摊/CloseButton]\n位置=331,11");
        var visited = new HashSet<string>();
        Visit((state, panel) =>
        {
            visited.Add(panel.GetType().Name);
            if (panel is GameShopCell item) item.UpdateText();
            bool ok = panel switch
            {
                GroupDialog g => g.CloseButton.Location == new Point(201, 4) && g.SwitchButton.Library == Libraries.Prguse,
                GuildDialog g when state == "成员状态" => g.CloseButton.Location == new Point(560, 3),
                GuildDialog g when state == "仓库增益" => g.StorageGoldAdd.Location == new Point(159, 314),
                GuildDialog g => g.CloseButton.Location == new Point(565, 4) && g.NoticePositionBar.Location.X == 337,
                TradeDialog t when state == "已锁定" => t.ConfirmButton.Location == new Point(136, 121) &&
                    t.ConfirmButton.BaseIndex == 521 && t.Grid[2].Location == new Point(47, 39),
                TradeDialog t => t.Grid[2].Location == new Point(48, 40) && t.Grid[1].Location == new Point(11, 73) &&
                    t.Grid[2].ItemSlot == 2 && t.ConfirmButton.BaseIndex == 520,
                GuestTradeDialog t => t.GuestGrid[9].Location == new Point(159, 73) && t.GuestGrid[9].ItemSlot == 9,
                RecycleDialog r => Field<MirCheckBox[]>(r, "GradeBoxes")[2].Location == new Point(217, 35) &&
                    Field<MirLabel>(r, "SaveButton").Location == new Point(34, 262),
                AutoPlayDialog a when state == "侧栏挂机" => Field<MirControl[]>(a, "Pages")[1].Location == new Point(87, 43)
                    && !Field<MirControl[]>(a, "Pages")[1].Enabled && Field<MirButton[]>(a, "TabButtons")[3].Location == new Point(8, 140),
                AutoPlayDialog a when state == "普通保护" => Field<MirButton[]>(a, "TabButtons")[1].Location == new Point(83, 31),
                AutoPlayDialog a => Field<MirControl[]>(a, "Pages")[1].Location == (state.StartsWith("侧栏") ? new Point(86, 42) : new Point(8, 58)),
                GameShopDialog s when state == "全部" => s.Grid[0].IsDisposed || s.Grid[0].Location == new Point(153, 116),
                GameShopDialog s => s.CloseButton.Location == (state == "热门" ? new Point(669, 6) : new Point(671, 4)),
                GameShopCell c => c.BuyItem.Location == new Point(state == "可预览" ? 76 : 43, 123),
                GameShopViewer v => v.CloseButton.Location == new Point(229, 9),
                RankingDialog r => r.Rows[19].Location == new Point(state == "战士" ? 33 : 32, state == "战士" ? 384 : 383) &&
                    r.CloseButton.Location == (state == "法师" ? new Point(298, 4) : new Point(300, 3)),
                MailListDialog m => m.Rows[0] == null || m.Rows[1].Location == new Point(11, 89),
                MailComposeLetterDialog m => Field<MirButton>(m, "SendButton").Location == new Point(31, 266),
                MailComposeParcelDialog m => Field<MirButton>(m, "SendButton").Location == (m.Stamped ? new Point(31, 351) : new Point(30, 350)) &&
                    Field<MirImageControl>(m, "ItemCover").Visible != m.Stamped && m.Cells[4].Enabled == m.Stamped,
                MailReadLetterDialog m => Field<MirButton>(m, "CancelButton").Location == new Point(155, 264),
                MailReadParcelDialog m => Field<MirButton>(m, "CollectButton").Location == new Point(31, 351),
                EtQuickDialog e => Field<MirLabel[]>(e, "Commands")[1].Location == new Point(198, 74),
                _ => false
            };
            Check(ok, $"自定义布局或切换后还原失败 {panel.GetType().Name} {state}");
        });
        Check(visited.Count == 16, "每个窗口都要实际改位置");
        using var whisper = new EtQuickDialog(GameScene.Scene, false);
        Check(Field<MirLabel>(whisper, "CloseButton").Location == new Point(334, 12), "同类私聊窗不读取摆摊布局");
        Put("TradeDialog", "[未锁定/Grid[1]]\n位置=10,39");
        using var trade = new TradeDialog();
        Check(trade.Grid[1].Location == new Point(10, 72), "两格重叠时恢复交易格");
        Put("EtQuickDialog", "[摆摊/Commands[0]]\n位置=381,60");
        using var stall = new EtQuickDialog(GameScene.Scene, true);
        Check(Field<MirLabel[]>(stall, "Commands")[0].Location == new Point(16, 73), "命令按钮越界应恢复");
        Put("TradeDialog", "[未锁定/Grid[0]]\n位置=135,120\n大小=48,25\n[已锁定/GoldLabel]\n位置=135,120");
        trade.ChangeLockState(false);
        Check(trade.Grid[0].Location == new Point(10, 39) && trade.Grid[0].Size == new Size(36, 32),
            "物品格不能遮住确认");
        trade.ChangeLockState(true);
        Check(trade.GoldLabel.Location == new Point(35, 123) && trade.ConfirmButton.BaseIndex == 521,
            "金额不能遮住锁定确认");
        trade.ChangeLockState(false);
        Put("GuildDialog", "[仓库状态/StoragePage]\n大小=64,48\n[仓库增益/StoragePage]\n位置=300,60");
        using var guild = GameScene.Scene.GuildDialog = new GuildDialog();
        guild.LeftDialog(2);
        Check(guild.StoragePage.Size == new Size(352, 372), "仓库页不能截断滚动格");
        guild.RightDialog(1);
        Check(guild.StoragePage.Location == new Point(0, 60), "仓库页必须完整放进窗口");
        Put("GameShopDialog", "[全部/Grid[0]]\n大小=30,30");
        using var shop = GameScene.Scene.GameShopDialog = new GameShopDialog();
        using var preview = shop.Viewer;
        GameScene.GameShopInfoList.Add(new GameShopItem { Info = new ItemInfo { Name = "商品", Type = ItemType.Potion }, Class = "All" });
        shop.GetCategories();
        Check(shop.Grid[0].Size == new Size(125, 146), "商品格缩小到无法购买时应恢复");
        Put("AutoPlayDialog", "[普通挂机/窗口]\n大小=500,600\n[普通挂机/CloseButton]\n位置=472,4");
        using var auto = new AutoPlayDialog { Location = new Point(Settings.ScreenWidth - 340, Settings.ScreenHeight - 440) };
        Invoke(auto, "SwitchTab", 1);
        Check(auto.Size == new Size(500, 600) && auto.Location == new Point(Settings.ScreenWidth - 500, Settings.ScreenHeight - 600),
            "切换内挂页后用新尺寸限制屏幕范围");
        auto.RefreshState();
        Check(auto.Location.X + auto.Size.Width <= Settings.ScreenWidth && auto.Location.Y + auto.Size.Height <= Settings.ScreenHeight,
            "重读面板后保持关闭按钮可见");
        string log = File.ReadAllText("Error.txt");
        Check(log.Contains(Path.Combine(folder, "TradeDialog.txt") + "｜第 2 行") && log.Contains("重叠") &&
            log.Contains(Path.Combine(folder, "EtQuickDialog.txt") + "｜第 2 行") && log.Contains("超出窗口") &&
            log.Contains("ConfirmButton") && log.Contains("行会仓库页至少需要") && log.Contains("商品格至少需要") &&
            log.Contains("滚动滑块") && log.Contains("邮票遮罩") && log.Contains("这个职业页") &&
            !log.Contains("没有「Rows") && !log.Contains("没有「Grid") && !log.Contains("没有「Cells"),
            "错误应写文件、行号和原因，空页和末页不能误报");
    }

    // 搬别的版本的整套界面（尺寸=随图）：藏窗口时里面摆错不闪退；跟东西和钱有关的按钮重叠照样退回自带
    private static void CheckMovedSkin(string root)
    {
        string skin = Path.Combine(root, "界面", "随图"), folder = Directory.CreateDirectory(Path.Combine(skin, "布局")).FullName;
        File.WriteAllText(Path.Combine(skin, "图号对照.txt"), "尺寸=随图\n");
        LayoutStore.PatchDirectory = Path.Combine(root, "藏窗口");
        string plain = Directory.CreateDirectory(Path.Combine(LayoutStore.PatchDirectory, LayoutStore.DirectoryName)).FullName;
        static void Put(string where, string name, string text) => File.WriteAllText(Path.Combine(where, name + ".txt"), text);

        const string hide = "[常规/窗口]\n显示=否\n";
        foreach (bool moved in new[] { false, true })
        {
            InterfaceImages.SelectForLogin(moved ? "随图" : "自带");
            Check((InterfaceImages.Current?.AnySize == true) == moved, "随图套没选上");
            string where = moved ? folder : plain;
            foreach (string wrong in new[] { "[常规/SendButton]\n位置=900,900\n", "大小=3000,3000\n", "[常规/SendButton]\n位置=900,900\n[常规/CancelButton]\n大小=800,800\n" })
            {
                Put(where, "MailComposeLetterDialog", hide + wrong);
                using var write = GameScene.Scene.MailComposeLetterDialog = new MailComposeLetterDialog();
                for (int i = 0; i < 2; i++)
                {
                    write.Visible = true;
                    Check(!write.Visible, "藏掉的写信窗口又露出来了");
                    write.Visible = false;
                }
                // 改成只有摆错、不藏：照规矩报错，窗口要看得见
                Put(where, "MailComposeLetterDialog", "[常规/窗口]\n" + (wrong[0] == '[' ? "" : wrong) + (wrong[0] == '[' ? wrong : "") + "; 改过");
                write.Visible = true;
                LayoutStore.Reapply(write);
                Check(write.Visible && write.Size.Width < 3000, "去掉隐藏后写信窗口要打得开");
                write.Visible = false;
                Put(where, "MailComposeLetterDialog", hide + wrong + "; 再藏");
                write.Visible = true;
                LayoutStore.Reapply(write);
                Check(!write.Visible, "边改边看时也能藏");
            }
        }

        // 交易、回收：叠住就退回自带。别的窗口摆到外面仍然照摆
        Put(folder, "TradeDialog", "[未锁定/Grid[1]]\n位置=10,39\n[未锁定/CloseButton]\n位置=100,2");
        using var trade = new TradeDialog();
        Check(trade.Grid[1].Location == new Point(10, 72) && trade.Grid[0].Location == new Point(10, 39), "随图时交易格重叠也要退回自带");
        Put(folder, "TradeDialog", "[未锁定/Grid[0]]\n位置=135,120\n大小=48,25");
        trade.ChangeLockState(false);
        Check(trade.Grid[0].Location == new Point(10, 39) && trade.Grid[0].Size == new Size(36, 32), "随图时物品格不能遮住确认");
        using (var first = new RecycleDialog())
        {
            var (save, recycle) = (Field<MirControl>(first, "SaveButton"), Field<MirControl>(first, "RecycleButton"));
            var own = (save.Location, recycle.Location);
            Check(!new Rectangle(save.Location, save.Size).IntersectsWith(new Rectangle(recycle.Location, recycle.Size)), "自带的回收按钮不重叠");
            Put(folder, "RecycleDialog", $"[常规/SaveButton]\n位置={recycle.Location.X + 5},{recycle.Location.Y}");
            using var covered = new RecycleDialog();
            Check((Field<MirControl>(covered, "SaveButton").Location, Field<MirControl>(covered, "RecycleButton").Location) == own, "随图时保存盖住回收要退回自带");
        }
        Put(folder, "GroupDialog", "[常规/CloseButton]\n位置=900,4");
        using var group = new GroupDialog();
        Check(Field<MirControl>(group, "CloseButton").Location == new Point(900, 4), "随图时别的窗口摆到外面仍照摆");
        InterfaceImages.SelectForLogin("自带");
        InterfaceImages.RestorePreview();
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
            CheckMovedSkin(root);
            CommunityImageChecks.Run(root);
            Console.WriteLine($"九类窗口四档分辨率通过，逐控件比对 {total} 项，16 个窗口换位、切换及错误回退通过");
        }
        finally
        {
            Client.Program.Form?.Dispose();
            foreach (var lib in new[] { Libraries.Prguse, Libraries.Prguse2, Libraries.Title, Libraries.Items, Libraries.GuildSkill })
                lib.Dispose();
            Directory.SetCurrentDirectory(previous);
        }
    }
}
