
using Client;
using Client.MirGraphics;
using Client.MirObjects;

internal static class ExportedLayerChecks
{
    internal static void Run(string game)
    {
        string root = Directory.GetCurrentDirectory(), saved = Settings.P_Client;
        var armour = Libraries.CArmours;
        var weapon = Libraries.CWeapons;
        var hair = Libraries.CHair;
        try
        {
            Settings.P_Client = game + Path.DirectorySeparatorChar;
            Directory.SetCurrentDirectory(game);
            string version = VersionProfile.Versions(game).Single();
            VersionProfile.Save(game, new ResourceChoice(true, "", version));
            Settings.LoadResources();
            if (Settings.ResourceProfile == null || Settings.ResourceProfile.Original != null)
                throw new Exception("只导图的补丁必须能单独启用。");

            using var fallback = new MLibrary(Path.Combine(game, "Data", "plain"));
            Libraries.CArmours = [fallback];
            Libraries.CWeapons = [fallback];
            Libraries.CHair = [fallback];
            var player = new PlayerObject
            {
                Class = MirClass.Warrior, Gender = MirGender.Male, Armour = 20002, Weapon = 20001,
                CurrentAction = MirAction.Standing
            };
            player.SetLibraries();
            Pixel(player.BodyLibrary, 0, 9, 13, 31);
            Pixel(player.WeaponLibrary1, 0, 11, 15, 63);
            Pixel(Libraries.Items, 20030, 14, 14, 111);
            var actor = Settings.Originals.Monster(20020);
            Pixel(actor.Library, actor.Picture(actor.Start, MirDirection.Up), 13, 19, 95);
            var map = new MapReader(Path.Combine(Settings.MapPath, "3.map"));
            var cell = map.MapCells[2, 2];
            if (cell.BackIndex != 100 || cell.BackImage != 8) throw new Exception("地砖编号没有走当前版本地图。");
            using var tiles = new MLibrary(Path.Combine(Settings.DataPath, "Map", "ShandaMir2", "Tiles"));
            Pixel(tiles, cell.BackImage - 1, 96, 64, 127);
            Console.WriteLine("客户端读到了两件穿戴、物品图标、怪物、地砖的尺寸、原偏移和色块。");
        }
        finally
        {
            Settings.P_Client = saved;
            Directory.SetCurrentDirectory(root);
            Settings.LoadResources();
            Libraries.CArmours = armour;
            Libraries.CWeapons = weapon;
            Libraries.CHair = hair;
        }

        static void Pixel(MLibrary lib, int index, int width, int height, byte marker)
        {
            if (lib.Resolve(index, true, out var data) == null || lib.GetSize(index) != new Size(width, height) ||
                lib.GetOffSet(index) != new Point(-2, 3) || data.Pixels[0] != marker)
                throw new Exception($"客户端未读到图号 {index} 应有的色块和坐标。");
        }
    }
}
