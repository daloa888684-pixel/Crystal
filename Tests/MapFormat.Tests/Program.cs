using System.Reflection;
using System.Runtime.CompilerServices;
using Client.MirObjects;
using Server.MirEnvir;
using Server.MirDatabase;
using Server.MirForms.VisualMapInfo.Class;

int passed = 0;
void Check(bool ok, string title)
{
    if (!ok) throw new Exception(title);
    passed++;
}

byte[] Grid(short width, short height, int stride, int tail = 0)
{
    var file = new byte[52 + width * height * stride + tail];
    BitConverter.TryWriteBytes(file.AsSpan(), width);
    BitConverter.TryWriteBytes(file.AsSpan(2), height);
    return file;
}

const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Static;
byte TypeOf(object reader, byte[] file) =>
    (byte)reader.GetType().GetMethod("FindType", Hidden)!.Invoke(reader, [file])!;

var server = (Map)RuntimeHelpers.GetUninitializedObject(typeof(Map));
var editor = new ReadMap();
var legacy = Grid(2, 3, 12);
legacy[4] = 15;
legacy[18] = 13;
legacy[19] = 10;
Check(TypeOf(server, legacy) == 0 && TypeOf(editor, legacy) == 0, "旧版地图按实际格子长度读取");

Type client = typeof(CellInfo).Assembly.GetType("Client.MirObjects.MapReader", throwOnError: true)!;
CellInfo[,] ReadClient(string name)
{
    object reader = Activator.CreateInstance(client, [name])!;
    return (CellInfo[,])client.GetField("MapCells")!.GetValue(reader)!;
}

Map ReadServer(string name, bool succeeds)
{
    // 只读测试生成的文件。跳过和世界线程相关的分配，不启动登录或游戏服务。
    var map = (Map)RuntimeHelpers.GetUninitializedObject(typeof(Map));
    map.Info = new MapInfo { FileName = name, Title = name };
    map.Doors = new();
    Check(map.Load() == succeeds, $"服务端加载结果 {name}");
    return map;
}

void ExpectError(Action read, string message)
{
    try { read(); }
    catch (Exception e) when (e.GetBaseException() is InvalidDataException error && error.Message.Contains(message))
    {
        passed++;
        return;
    }
    throw new Exception($"没有给出地图提示 {message}");
}

string previous = Directory.GetCurrentDirectory();
string root = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "map-" + Guid.NewGuid().ToString("N"))).FullName;
try
{
    Directory.SetCurrentDirectory(root);
    Directory.CreateDirectory("Maps");
    foreach (var (stride, number) in new[] { (12, 0), (14, 2), (36, 3) })
    {
        foreach (short width in new short[] { 2, 256 })
        {
            foreach (byte title in new byte[] { 0, 3, 15 })
            {
                var file = Grid(width, 3, stride);
                file[4] = title;
                file[18] = 13;
                file[19] = 10;
                Check(TypeOf(server, file) == number && TypeOf(editor, file) == number, $"每格 {stride} 字节");
                int count = width * 3;
                for (int i = 0; i < count; i++)
                {
                    int pos = 52 + stride * i;
                    BitConverter.TryWriteBytes(file.AsSpan(pos), (ushort)(i == 0 ? 0x8001 : i + 1));
                    file[pos + 2] = 13;
                    file[pos + 4] = 17;
                    file[pos + 6] = 5;
                    file[pos + 7] = 7;
                    file[pos + 8] = 2;
                    file[pos + 9] = 3;
                    file[pos + 10] = 4;
                    file[pos + 11] = 105;
                    if (stride >= 14) { file[pos + 12] = 1; file[pos + 13] = 2; }
                    if (stride == 36) { file[pos + 14] = 8; file[pos + 21] = 4; file[pos + 22] = 9; }
                }
                const string id = "检查";
                string path = Path.Combine("Maps", id + ".map");
                File.WriteAllBytes(path, file);
                CellInfo[,] cells = ReadClient(path);
                var map = ReadServer(id, true);
                var preview = new ReadMap { mapFile = id };
                preview.Load();
                using var bitmap = preview.clippingZone;
                Check(cells.GetLength(0) == width && cells.GetLength(1) == 3 && map.Width == width && map.Height == 3 &&
                    bitmap.Width == width && bitmap.Height == 3, "宽高");
                for (int i = 0; i < count; i++)
                {
                    int x = i / 3, y = i % 3;
                    var cell = cells[x, y];
                    Check(cell.BackImage == (i == 0 ? 0x20000001 : i + 1) && cell.MiddleImage == 13 &&
                        cell.FrontImage == 17, "三层图号与格子次序");
                    Check(cell.BackIndex == (stride == 12 ? 0 : 101) && cell.MiddleIndex == (stride == 12 ? 1 : 112) &&
                        cell.FrontIndex == (stride == 12 ? 6 : 124), "库号");
                    Check(cell.DoorIndex == 5 && cell.DoorOffset == 7 && cell.FrontAnimationFrame == 2 &&
                        cell.FrontAnimationTick == 3 && cell.FishingCell, "门、动画、钓鱼");
                    if (stride >= 14) Check(map.DoorIndex[x, y]?.index == 5, "盛大地图门号");
                    if (stride == 36) Check(cell.TileAnimationImage == 8 && cell.TileAnimationFrames == 4 &&
                        cell.TileAnimationOffset == 9, "地砖动画");
                    Check(map.Cells[x, y].Valid == (i != 0), "服务端挡路");
                    Check(bitmap.GetPixel(x, y).ToArgb() == (i == 0 ? Color.Black : Color.WhiteSmoke).ToArgb(), "M2 预览");
                }
            }
        }
    }

    var doors = Grid(2, 2, 12);
    doors[52 + 6] = 0x85;
    doors[52 + 7] = 7;
    doors[52 + 8] = 2;
    doors[64 + 8] = 4;
    doors[76 + 6] = 0x80;
    doors[88 + 6] = 5;
    string doorFile = Path.Combine("Maps", "门.map");
    File.WriteAllBytes(doorFile, doors);
    var oldMap = ReadServer("门", true);
    Check(oldMap.DoorIndex[0, 0]?.index == 2 && oldMap.DoorIndex[0, 1]?.index == 4,
        "默认保留引擎原有的 12 字节门号读法");
    Check(!Server.Settings.ShandaMapDoors, "默认不开盛大门号");
    Map newMap;
    try
    {
        Server.Settings.ShandaMapDoors = true;
        newMap = ReadServer("门", true);
    }
    finally { Server.Settings.ShandaMapDoors = false; }
    var clientDoor = ReadClient(doorFile)[0, 0];
    Check(newMap.DoorIndex[0, 0]?.index == clientDoor.DoorIndex && clientDoor.DoorIndex == 5 &&
        clientDoor.DoorOffset == 7 && clientDoor.FrontAnimationFrame == 2, "盛大门号与客户端相同");
    Check(newMap.DoorIndex[0, 1] == null && newMap.DoorIndex[1, 0] == null, "纯动画或掩码不是门");
    Check(newMap.DoorIndex[1, 1] == newMap.DoorIndex[0, 0] && newMap.Doors.Count == 1, "多格门共用同一门号");
    Check(File.ReadAllBytes(doorFile).SequenceEqual(doors), "地图文件保持只读");

    foreach (short width in new short[] { 1, 256 })
    {
        var hd = Grid(width, 2, 38);
        foreach (byte title in new byte[] { 0, 15 })
        {
            hd[4] = title;
            ExpectError(() => TypeOf(server, hd), "不支持");
            ExpectError(() => TypeOf(editor, hd), "不支持");
            const string id = "高清";
            string path = Path.Combine("Maps", id + ".map");
            File.WriteAllBytes(path, hd);
            ExpectError(() => ReadClient(path), "38 字节");
            Server.MessageQueue.Instance.MessageLog.Clear();
            var map = ReadServer(id, false);
            Check(map.Cells == null && Server.MessageQueue.Instance.MessageLog.Any(x => x.Contains("不支持")),
                "服务端拒绝高清地图并明确报错");
            Server.MessageQueue.Instance.MessageLog.Clear();
            var preview = new ReadMap { mapFile = id };
            preview.Load();
            Check(preview.clippingZone == null && VisualizerGlobal.ClippingMap == null &&
                Server.MessageQueue.Instance.MessageLog.Any(x => x.Contains(id) && x.Contains("不支持")), "M2 不保留上一张图");
        }
    }

    foreach (var (stride, number) in new[] { (12, 0), (14, 2), (36, 3) })
    {
        byte[] padded = Grid(3, 2, stride, 1);
        padded[4] = 3;
        padded[18] = 13;
        padded[19] = 10;
        Check(TypeOf(server, padded) == number && TypeOf(editor, padded) == number, "带尾部数据的旧地图");
    }
    Check(MapFileFormat.Detect(Grid(2, 2, 20)) == 0, "非标准长度保留原有识别结果");
    ExpectError(() => MapFileFormat.Detect(new byte[3]), "文件头");
    ExpectError(() => MapFileFormat.Detect(new byte[52]), "宽高");
    var incomplete = Grid(1, 1, 12);
    BitConverter.TryWriteBytes(incomplete.AsSpan(), short.MaxValue);
    BitConverter.TryWriteBytes(incomplete.AsSpan(2), short.MaxValue);
    ExpectError(() => MapFileFormat.Detect(incomplete), "不完整");

    // 使用真实的 Windows 预览窗和工具栏事件，不启动 M2 服务，也不显示错误消息框。
    Exception failure = null;
    var thread = new Thread(() =>
    {
        try
        {
            foreach (string name in new[] { "检查", "高清" })
            {
                VisualizerGlobal.MapInfo = new MapInfo { FileName = name, Title = name };
                using var window = new Server.MirForms.VisualMapInfo.VForm();
                _ = window.Handle;
                var t = window.GetType();
                object[] parameters = [null];
                bool loaded = (bool)t.GetMethod("InitializeMap", Hidden)!.Invoke(window, parameters)!;
                if (name == "高清")
                {
                    Check(!loaded && parameters[0] is string info && info.Contains(name) && info.Contains("不支持"),
                        "预览窗口说明不支持的格式和文件名");
                    continue;
                }
                Check(loaded && VisualizerGlobal.ClippingMap is { Width: 256, Height: 3 }, "预览窗口载入有效地图");
                var select = (ToolStripButton)t.GetField("SelectButton", Hidden)!.GetValue(window)!;
                select.PerformClick();
                Check(select.Checked, "预览选择按钮");
                VisualizerGlobal.ClippingMap.Dispose();
                VisualizerGlobal.ClippingMap = null;
            }
        }
        catch (Exception e) { failure = e; }
    });
    thread.SetApartmentState(ApartmentState.STA);
    thread.Start();
    thread.Join();
    if (failure != null) throw new Exception("M2 窗口检查", failure);
}
finally
{
    Directory.SetCurrentDirectory(previous);
    Directory.Delete(root, recursive: true);
}
Console.WriteLine($"三端地图格式检查通过 {passed} 项");