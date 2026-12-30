using System.Runtime.CompilerServices;
using Client;
using Client.MirControls;
using Client.MirGraphics;
using Client.MirObjects;
using Client.MirScenes;
using S = ServerPackets;
using static SampleLibrary;

static class ItemMapChecks
{
    public static void Run(string root)
    {
        int count = 0;
        void Check(bool ok, string title)
        {
            if (!ok) throw new Exception(title);
            count++;
        }
        void Image(MLibrary lib, int id, int width, int mark, int shift)
        {
            Check(lib.GetSize(id) == new Size(width, 2) && lib.GetOffSet(id) == new Point(-shift, shift),
                $"图号 {id} 的尺寸和偏移");
            Check(lib.Resolve(id, true, out var data) != null && data.Pixels[0] == mark && data.Pixels[3] == 255,
                $"图号 {id} 的颜色");
            Check(lib.VisiblePixel(id, Point.Empty, true) && !lib.VisiblePixel(id, new Point(0, 1), true) &&
                lib.GetTrueSize(id) == new Size(1, 1), $"图号 {id} 的命中与可见范围");
        }
        T Receive<T>(T source) where T : Packet
        {
            var value = Packet.ReceivePacket(source.GetPacketBytes().ToArray(), out var rest);
            Check(value is T && rest.Length == 0, typeof(T).Name);
            return (T)value;
        }

        string saved = Settings.P_Client, working = Directory.GetCurrentDirectory();
        string game = Directory.CreateDirectory(Path.Combine(root, "物品地图")).FullName;
        string original = Path.Combine(root, "图标原版");
        string data = Path.Combine(original, "Data");
        string patch = Path.Combine(game, "补丁", "icons");
        (string name, MLibrary library)[] icons = [
            ("Items", Libraries.Items), ("StateItem", Libraries.StateItems),
            ("DNItems", Libraries.FloorItems), ("MMap", Libraries.MiniMap)];
        var oldScene = GameScene.Scene;
        var oldUser = GameScene.User;
        var storage = GameScene.Storage;
        var effects = MapControl.Effects;
        bool server = Packet.IsServer;
        try
        {
            Settings.P_Client = game + Path.DirectorySeparatorChar;
            Directory.SetCurrentDirectory(game);
            for (int i = 0; i < icons.Length; i++)
            {
                var (name, library) = icons[i];
                library.Dispose();
                Wzl(data, name, 0, 15, 16, 20015, 45535);
                Lib(patch, @"Data\" + name, 17, new() { [16] = Record(6 + i, 2, (byte)(72 + i)) });
                Lib(game, @"Data\" + name, 20018, new()
                {
                    [15] = Record(3, 2, 31), [19999] = Record(5, 2, 32),
                    [20015] = Record(7, 2, 33), [20017] = Record(9, 2, 34)
                });
            }
            // 未设置目录的首次启动仍用引擎图号，不能因安装目录恰好有补丁就启用。
            Settings.LoadResources();
            Check(Settings.Originals == null, "未设置目录不打开盛大库");
            foreach (var (_, library) in icons)
            {
                Image(library, 15, 3, 31, 31);
                Image(library, 20015, 7, 33, 33);
                library.Dispose();
            }
            var choice = new ResourceChoice(true, original, "icons");
            VersionProfile.Save(game, choice);
            Settings.LoadResources();
            for (int i = 0; i < icons.Length; i++)
            {
                var (name, library) = icons[i];
                Image(library, 15, 3, 31, 31);
                Image(library, 16, 6 + i, 72 + i, 72 + i);
                Image(library, 19999, 5, 32, 32);
                Image(library, 20000, 4, 0, 40);
                Image(library, 20015, 4, 15, 40);
                Image(library, 20016, 6 + i, 72 + i, 72 + i);
                Image(library, 40015, 4, 20015 & 255, 40);
                Image(library, 65535, 4, 45535 & 255, 40);
                Check(library.GetSize(20017).IsEmpty, name + " 缺图不串到引擎的同号图");
                Check(library.GetSize(-1).IsEmpty && library.GetSize(65536).IsEmpty, name + " 越界");
            }

            // 复用真实格子和客户端物品、地图消息，检查绘制前交给图库的编号和像素。
            Packet.IsServer = false;
            GameScene.User = new UserObject();
            var item = new UserItem(new ItemInfo { Image = 20016, Type = ItemType.Armour });
            GameScene.Storage = [item];
            GameScene.User.Inventory[0] = GameScene.User.Trade[0] = GameScene.User.Equipment[0] = item;
            foreach (var kind in new[] { MirGridType.Inventory, MirGridType.Storage, MirGridType.Trade, MirGridType.Equipment })
            {
                using var cell = new MirItemCell { GridType = kind, ItemSlot = 0 };
                Check(cell.Item == item && cell.Library == Libraries.Items, $"{kind} 读取自己的物品格");
                if (kind == MirGridType.Equipment) Image(Libraries.StateItems, cell.Item.Image, 7, 73, 73);
                else Image(cell.Library, cell.Item.Image, 6, 72, 72);
            }
            using (var shop = new GameShopCell { Item = new GameShopItem { Info = item.Info } })
                Image(Libraries.Items, shop.Item.Info.Image, 6, 72, 72);

            GameScene.Scene = (GameScene)RuntimeHelpers.GetUninitializedObject(typeof(GameScene));
            GameScene.Scene.MapControl = (MapControl)RuntimeHelpers.GetUninitializedObject(typeof(MapControl));
            GC.SuppressFinalize(GameScene.Scene);
            GC.SuppressFinalize(GameScene.Scene.MapControl);
            var map = GameScene.Scene.MapControl;
            map.M2CellInfo = new CellInfo[,] { { new CellInfo() } };
            var floor = new ItemObject(31);
            floor.Load(Receive(new S.ObjectItem { ObjectID = 31, Image = 20016 }));
            Check(floor.Size == new Size(1, 1) && floor.BodyLibrary == Libraries.FloorItems, "掉落物裁剪");
            Image(floor.BodyLibrary, floor.DrawFrame, 8, 74, 74);
            MapControl.Effects = [];
            ItemFlyEffect.Spawn(Receive(new S.ItemFly { Image = 65535, Duration = 500 }));
            var fly = MapControl.Effects.OfType<ItemFlyEffect>().Single();
            Image(fly.Library, fly.BaseIndex, 4, 45535 & 255, 40);
            Check(ItemFlyEffect.GoldImage(1000) == 116, "金币仍用原来图号");

            var message = Receive(new S.MapInformation { MiniMap = 20016, BigMap = 65535 });
            map.MiniMap = message.MiniMap;
            Image(Libraries.MiniMap, map.MiniMap, 9, 75, 75);
            Image(Libraries.MiniMap, message.BigMap, 4, 45535 & 255, 40);

            foreach (var (_, library) in icons) library.Dispose();
            VersionProfile.Save(game, choice with { Enabled = false });
            Settings.LoadResources();
            foreach (var (_, library) in icons)
            {
                Image(library, 15, 3, 31, 31);
                Image(library, 20015, 7, 33, 33);
                Image(library, 20017, 9, 34, 34);
                Check(library.GetSize(16).IsEmpty, "关闭后不查补丁或原版");
            }
            Console.WriteLine($"物品、拾取和地图取图检查通过 {count} 项");
        }
        finally
        {
            Packet.IsServer = server;
            MapControl.Effects = effects;
            GameScene.Storage = storage;
            GameScene.User = oldUser;
            GameScene.Scene = oldScene;
            foreach (var (_, library) in icons) library.Dispose();
            Settings.P_Client = saved;
            Directory.SetCurrentDirectory(working);
            Settings.LoadResources();
        }
    }
}