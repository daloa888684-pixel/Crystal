using Client;
using Client.MirControls;
using Client.MirGraphics;
using Client.MirObjects;
using Client.MirScenes;
using Client.MirScenes.Dialogs;
using static SampleLibrary;

static class PlayerLayerChecks
{
    public static void Run(string root)
    {
        int count = 0;
        void Check(bool ok, string what)
        {
            if (!ok) throw new Exception(what);
            count++;
        }

        string saved = Settings.P_Client, working = Directory.GetCurrentDirectory();
        string game = Directory.CreateDirectory(Path.Combine(root, "穿戴检查")).FullName;
        string original = Path.Combine(root, "外观底图");
        string data = Path.Combine(original, "Data");
        string patch = Path.Combine(game, "补丁", "dress");
        var armours = Libraries.CArmours;
        var weapons = Libraries.CWeapons;
        var hair = Libraries.CHair;
        var oldUser = GameScene.User;
        bool isServer = Packet.IsServer;
        try
        {
            Settings.P_Client = game + Path.DirectorySeparatorChar;
            Directory.SetCurrentDirectory(game);
            // 引擎 0 号衣服在男女两种骑马、钓鱼帧上有明显标记。原图每格有独立颜色。
            int[] points = [0, 32, 416, 632, 808, 840, 1224, 1440, 1615, .. Enumerable.Range(0, 8).Select(d => 448 + 8 * d),
                .. Enumerable.Range(0, 8).Select(d => 1256 + 8 * d)];
            using var plain = new MLibrary(Lib(game, @"Data\plain", 1616, points.ToDictionary(
                i => i, i => Record(13, 4, 33))));
            using var other = new MLibrary(Lib(game, @"Data\other", 1616, points.ToDictionary(
                i => i, i => Record(6, 2, 12))));
            Libraries.CArmours = [plain, other];
            Libraries.CWeapons = [other, other];
            Libraries.CHair = [other];
            int[] both = Enumerable.Range(0, 1200).ToArray();
            Wzl(data, "Hum2", both);
            Wzl(data, "Hair", both);
            Wzl(data, "Weapon2", Enumerable.Range(28800, 1200).ToArray());
            Wzl(data, "Weapon3", 0, 64);
            Wzl(data, "Weapon5", 0, 64);
            Lib(patch, @"Data\Hum2", 65, new() { [64] = Record(8, 2, 23) });
            var choice = new ResourceChoice(true, original, "dress");
            VersionProfile.Save(game, choice);
            Settings.LoadResources();

            var player = new PlayerObject
            {
                Class = MirClass.Warrior, Armour = 20025, Weapon = 20049,
                Gender = MirGender.Male, Hair = 0, CurrentAction = MirAction.Walking
            };
            player.SetLibraries();
            Check(player.BodyLibrary.GetSize(32).Width == 8, "衣服按分卷和留空帧查补丁");
            Check(player.HairLibrary?.GetSize(32).Width == 4, "保留现有发型号并转换动作");
            Check(player.WeaponLibrary1?.GetSize(32).Width == 4 && !player.HasFishingRod, "高编号武器 49 不当鱼竿");
            void Pixel(MLibrary source, int index, int actual, bool patched = false)
            {
                byte mark = patched ? (byte)23 : (byte)actual;
                int delta = patched ? 23 : 40;
                Check(source.Resolve(index, true, out var pixels) != null && pixels.Pixels[0] == mark,
                    $"绘制像素 {index} → {actual}");
                Check(source.GetSize(index) == new Size(patched ? 8 : 4, 2) &&
                    source.GetOffSet(index) == new Point(-delta, delta), $"尺寸和偏移 {index} → {actual}");
                Check(source.VisiblePixel(index, Point.Empty, true) &&
                    !source.VisiblePixel(index, new Point(1, 1), true), $"命中 {index} → {actual}");
            }

            foreach (var gender in new[] { MirGender.Male, MirGender.Female })
            {
                player.Gender = gender;
                int bodyOffset = gender == MirGender.Male ? 0 : 808;
                int weaponOffset = gender == MirGender.Male ? 0 : 416;
                foreach (bool originalBody in new[] { false, true })
                foreach (bool originalWeapon in new[] { false, true })
                {
                    player.Armour = originalBody ? 20025 : 1;
                    player.Weapon = originalWeapon ? 20049 : 0;
                    player.SetLibraries();
                    Check(player.ArmourOffSet == bodyOffset && player.WeaponOffSet == weaponOffset &&
                        player.HairOffSet == bodyOffset, "沿用引擎的男女输入偏移");
                    for (int i = 0; i < 416; i++)
                    {
                        Check(ShandaPlayerFrames.TryMap(0, gender, i, out int target), "普通人形全部 416 帧可换");
                        if (originalBody)
                        {
                            Pixel(player.BodyLibrary, i + bodyOffset, target, target == 64);
                            Pixel(player.HairLibrary, i + bodyOffset, target);
                        }
                        else Check(player.BodyLibrary == other && player.HairLibrary == other, "引擎衣服和头发不随武器变化");
                        if (originalWeapon) Pixel(player.WeaponLibrary1, i + weaponOffset, target + 28800);
                        else Check(player.WeaponLibrary1 == other, "引擎武器不随衣服变化");
                    }
                }
                foreach (int i in new[] { 416, 448, 632 })
                {
                    Check(player.BodyLibrary.GetSize(i + bodyOffset) == new Size(13, 4), "骑马和钓鱼换回 0 号衣服");
                    Check(player.WeaponLibrary1.GetSize(i + weaponOffset).IsEmpty, "超出武器动作范围不借用异性图片");
                    Check(player.HairLibrary.GetSize(i + bodyOffset).Width == 6, "特殊动作换回引擎发型");
                }
            }

            player.Gender = MirGender.Male;
            foreach (int shape in new[] { 20050, 20100 })
            {
                player.Weapon = shape;
                player.SetLibraries();
                Check(!player.HasFishingRod && player.HasClassWeapon && player.WeaponLibrary2 == null, "高编号武器不串鱼竿或副手");
                Pixel(player.WeaponLibrary1, 32, 64);
            }
            player.CurrentAction = MirAction.Harvest;
            player.SetLibraries();
            Check(player.WeaponLibrary1.Mapped, "挖肉动作仍可用原版武器帧");
            player.CurrentAction = MirAction.Walking;
            player.Armour = 32767;
            player.SetLibraries();
            Check(player.BodyLibrary.GetSize(32).Width == 13, "最高外观编号缺图退回 0 号衣服");
            player.Armour = 20025;
            player.SetLibraries();
            var reused = player.BodyLibrary;
            for (int i = 0; i < 1000; i++) player.SetLibraries();
            Check(player.BodyLibrary == reused, "重复切换动作复用同一衣服和原版库");

            GameScene.User = new UserObject();
            GameScene.User.Equipment[(int)EquipmentSlot.Armour] = new UserItem(new ItemInfo
            {
                Type = ItemType.Armour, Shape = 20025
            });
            using var viewer = new GameShopViewer();
            foreach (var gender in new[] { MirGender.Male, MirGender.Female })
            for (int d = 0; d < 8; d++)
            {
                GameScene.User.Gender = gender;
                viewer.Direction = d + 1;
                viewer.ViewerItem = new GameShopItem { Info = new ItemInfo { Type = ItemType.Weapon, Shape = 20049 } };
                viewer.UpdateViewer();
                Check(viewer.WeaponImage.Visible && !viewer.WeaponImage2.Visible &&
                    viewer.WeaponImage.Library.Mapped, "试穿不会使用弓箭库或无关的副手");
                for (int i = 0; i < 6; i++)
                {
                    viewer.WeaponImage.OffSet = viewer.PreviewImage.OffSet = i;
                    int actual = 600 * (int)gender + 64 + d * 8 + i;
                    Pixel(viewer.WeaponImage.Library, viewer.WeaponImage.Index, 28800 + actual);
                    Pixel(viewer.PreviewImage.Library, viewer.PreviewImage.Index, actual, actual == 64);
                }
                viewer.WeaponImage.OffSet = viewer.PreviewImage.OffSet = 0;
                viewer.ViewerItem.Info = new ItemInfo { Type = ItemType.Armour, Shape = 20025, RequiredGender = RequiredGender.None };
                viewer.UpdateViewer();
                int first = 600 * (int)gender + 64 + d * 8;
                Pixel(viewer.PreviewImage.Library, viewer.PreviewImage.Index, first, first == 64);
                viewer.ViewerItem.Info = new ItemInfo { Type = ItemType.Mount, Shape = 0 };
                viewer.UpdateViewer();
                Check(viewer.PreviewImage.Library.GetSize(viewer.PreviewImage.Index).Width == 13, "商城骑马回退到引擎 0 号衣服");
            }

            viewer.ViewerItem.Info = new ItemInfo { Type = ItemType.Weapon, Shape = 0 };
            viewer.UpdateViewer();
            Check(viewer.WeaponImage.Library == other && viewer.WeaponImage.Index == 74,
                "原版衣服试穿引擎武器时保留旧的武器帧");
            Packet.IsServer = true;
            foreach (var market in new[] { MarketPanelType.Market, MarketPanelType.Consign,
                         MarketPanelType.Auction, MarketPanelType.GameShop })
            foreach (bool user in new[] { false, true })
            {
                var query = TrustMerchantDialog.SearchRequest(market, "样例", user);
                Check(Packet.ReceivePacket(query.GetPacketBytes().ToArray(), out var rest) is ClientPackets.MarketSearch packet &&
                    packet.MaxShape == short.MaxValue && packet.MinShape == 0 && packet.Match == "样例" &&
                    packet.MarketType == market && packet.Usermode == user && rest.Length == 0, "搜索保留原有封包，放开上限");
            }

            VersionProfile.Save(game, choice with { Enabled = false });
            Settings.LoadResources();
            player.Armour = 1;
            player.Weapon = 0;
            player.SetLibraries();
            Check(player.BodyLibrary == other && player.HairLibrary == other && player.WeaponLibrary1 == other &&
                player.BodyLibrary.GetSize(32).Width == 6, "关闭后全身沿用引擎原库和原图");
            var legacy = new ClientPackets.MarketSearch { Match = "样例" };
            Check(TrustMerchantDialog.SearchRequest(MarketPanelType.Market, "样例").GetPacketBytes()
                .SequenceEqual(legacy.GetPacketBytes()), "关闭后搜索消息逐字节不变");
            Console.WriteLine($"人物实际分层检查通过 {count} 项");
        }
        finally
        {
            Packet.IsServer = isServer;
            GameScene.User = oldUser;
            Libraries.CArmours = armours;
            Libraries.CWeapons = weapons;
            Libraries.CHair = hair;
            Settings.P_Client = saved;
            Directory.SetCurrentDirectory(working);
            Settings.LoadResources();
        }
    }
}
