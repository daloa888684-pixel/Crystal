using Client;
using Client.MirSounds;
using Client.MirObjects;

static class MapSourceChecks
{
    private static string WriteMap(string root, string name, int stride, byte image, byte objects = 4)
    {
        string folder = Directory.CreateDirectory(Path.Combine(root, "Map")).FullName;
        string file = Path.Combine(folder, name + ".map");
        var bytes = new byte[52 + stride * 4];
        bytes[0] = bytes[2] = 2;
        bytes[4] = 15; // 故意让旧的标题特征与格子长度不一致。
        for (int offset = 52; offset < bytes.Length; offset += stride)
        {
            bytes[offset] = image;
            bytes[offset + 1] = 0x80;
            bytes[offset + 4] = 17;
            bytes[offset + 6] = 0x85;
            bytes[offset + 7] = 7;
            bytes[offset + 8] = 2;
            bytes[offset + 9] = 3;
            bytes[offset + 10] = objects;
            bytes[offset + 11] = 105;
            if (stride >= 14)
            {
                bytes[offset + 12] = 1;
                bytes[offset + 13] = 2;
            }
            if (stride == 36)
            {
                bytes[offset + 14] = 8;
                bytes[offset + 21] = 4;
                bytes[offset + 22] = 9;
            }
        }
        File.WriteAllBytes(file, bytes);
        return file;
    }

    private static CellInfo Read(string name) =>
        new MapReader(Path.Combine(Settings.MapPath, name + ".map")).MapCells[1, 1];

    public static void Run(VersionProfile profile, Action<bool, string> check)
    {
        string game = profile.Game, original = profile.Original, patch = profile.Patch;
        WriteMap(game, "同名", 12, 206);
        string source = WriteMap(original, "同名", 12, 201);
        var before = File.ReadAllBytes(source);
        File.SetAttributes(source, FileAttributes.ReadOnly);
        try
        {
            var cell = Read("同名");
            check(cell.BackImage == 0x200000c9 && cell.BackIndex == 100 && cell.MiddleIndex == 110 &&
                cell.FrontIndex == 124, "原版优先，12 字节旧图三层换库并保留挡路位");
            WriteMap(patch, "同名", 12, 206);
            cell = Read("同名");
            check(cell.BackImage == 0x200000ce && cell.FrontImage == 17 && cell.BackIndex == 100 &&
                cell.MiddleIndex == 110 && cell.FrontIndex == 124, "切图重选，版本地图优先");
            check(cell.DoorIndex == 5 && cell.DoorOffset == 7 && cell.FrontAnimationFrame == 2 &&
                cell.FrontAnimationTick == 3 && cell.FishingCell, "旧图门、动画及钓鱼字段不变");
            WriteMap(game, "自带", 12, 206);
            var fallback = Read("自带");
            check(fallback.BackIndex == 0 && fallback.MiddleIndex == 1 && fallback.FrontIndex == 6,
                "开关打开但外部没有同名地图时沿用引擎原库号");
            check(PlayerObject.StepSound(cell) == SoundList.WalkLawnL &&
                PlayerObject.StepSound(fallback) == SoundList.WalkGroundL, "同一张地砖依照来源选择草地或普通脚步声");
            check(PlayerObject.StepSound(new CellInfo { FrontIndex = 200 }) < 0, "其他格式仍不播放 Mir2 声音");
            foreach (int stride in new[] { 14, 36 })
            {
                WriteMap(original, "新版", stride, 9);
                var modern = Read("新版");
                check(modern.BackIndex == 101 && modern.MiddleIndex == 112 && modern.FrontIndex == 124,
                    $"{stride} 字节地图不会重复换库");
                check(modern.DoorIndex == 5 && modern.FrontAnimationFrame == 2, "新版门和物件动画不变");
                if (stride == 36) check(modern.TileAnimationImage == 8 && modern.TileAnimationFrames == 4 &&
                    modern.TileAnimationOffset == 9, "地砖动画不变");
            }
            WriteMap(patch, "分卷", 12, 1, 30);
            check(Read("分卷").FrontIndex == 150, "最后一个物件分卷");
            WriteMap(patch, "分卷", 12, 1, 255);
            check(Read("分卷").FrontIndex == -1, "未知分卷不串入其他地图的物件库");
            check(profile.ExternalMap(Path.Combine(Settings.MapPath, @"..\同名.map")) == null &&
                profile.ExternalMap(Path.Combine(patch, "Map", "同名.map")) == null &&
                profile.ExternalMap(Path.Combine(Settings.MapPath, "同名.Lib")) == null, "外部地图只接受普通地图相对路径");

            string server = Path.Combine(game, "离线对照");
            string folder = Directory.CreateDirectory(Path.Combine(server, "Map")).FullName;
            string[] args = ["--compare-maps", game, folder];
            var log = new List<string>();
            check(MapComparison.Run(args, log.Add) == 2, "空目录不能报比对成功");
            WriteMap(server, "同名", 12, 201);
            check(MapComparison.Run(args, log.Add) == 1 && log.Any(line => line.Contains("地图不同") &&
                line.Contains(patch)), "比对使用实际选中的补丁，能发现等长但内容不同的地图");
            WriteMap(server, "同名", 12, 206);
            WriteMap(server, "新版", 36, 9);
            WriteMap(server, "自带", 12, 206);
            check(MapComparison.Run(args, log.Add) == 0 && log.Last().Contains("相同 3 张"), "三种来源一致");
            WriteMap(server, "只在服务端", 12, 8);
            check(MapComparison.Run(args, log.Add) == 1 && log.Any(line => line.Contains("只在服务端.map")), "缺少地图报出名称");
            check(before.SequenceEqual(File.ReadAllBytes(source)), "读取未改写原版地图");
        }
        finally { File.SetAttributes(source, FileAttributes.Normal); }
    }

    public static void CheckEngine(Action<bool, string> check)
    {
        var cell = Read("同名");
        check(cell.BackImage == 0x200000ce && cell.BackIndex == 0 && cell.MiddleIndex == 1 && cell.FrontIndex == 6,
            "未选盛大地图或未启用时仍用引擎文件和旧库号");
    }
}