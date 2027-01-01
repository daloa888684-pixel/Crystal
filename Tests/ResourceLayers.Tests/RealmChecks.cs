using System.Reflection;
using Client;
using Client.MirGraphics;
using S = ServerPackets;

internal static class RealmChecks
{
    internal static void Run(string game, string oldShared)
    {
        Directory.CreateDirectory(game);
        string source = Directory.GetCurrentDirectory();
        Settings.P_Client = game;
        Directory.SetCurrentDirectory(game);
        string list = Path.Combine(game, RealmEntry.FileName);
        File.WriteAllLines(list, ["色块区|127.0.0.47|17761|gom-test|色块界面", "自带区|127.0.0.47|17762"]);
        string patch = Path.Combine(game, ResourcePaths.Patches, "gom-test");
        SampleLibrary.Lib(Path.Combine(game, "Data"), "Items", 1, new() { [0] = SampleLibrary.Record(2, 2, 23) });
        SampleLibrary.Lib(Path.Combine(patch, "Data"), "Items", 1, new() { [0] = SampleLibrary.Record(2, 2, 91) });
        File.WriteAllText(Path.Combine(patch, VersionProfile.VersionFile), "[版本]\n名称=色块区\n地图=引擎\n格子=48x32");
        Directory.CreateDirectory(Path.Combine(game, "界面", "色块界面", "图"));

        Packet.IsServer = false;
        RealmEntry[] realms = RealmSelection.Read(game, msg => throw new InvalidDataException(msg));
        using var picker = RealmSelection.Picker(realms);
        using var lib = new MLibrary(Path.Combine(game, "Data", "Items"));
        byte[] current = new S.Connected { ResourceVersion = "gom-test" }.GetPacketBytes().ToArray();
        byte[] old = new S.Connected().GetPacketBytes().ToArray();
        var legacy = Assembly.LoadFile(oldShared);
        var packet = legacy.GetType("Packet", throwOnError: true);
        packet?.GetField("IsServer")?.SetValue(null, false);
        var greeting = packet?.GetMethod("ReadServerFrame")?.Invoke(null, [current, 0, current.Length]);
        Require(greeting?.GetType().Name == "Connected" &&
            Equals(greeting.GetType().GetField("SupportsGomMessages")?.GetValue(greeting), true), "旧客户端读新版服务端的入场消息失败");
        Require(Read(old).ResourceVersion.Length == 0, "新版客户端应兼容旧入场消息");

        try
        {
            CheckRealm(0, current, 91, true, "");
            CheckRealm(1, old, 23, false, "");
            CheckRealm(0, current, 91, true, "");
            CheckRealm(0, new S.Connected { ResourceVersion = "wrong-patch" }.GetPacketBytes().ToArray(), 23, false, "wrong-patch");
            CheckRealm(1, new S.Connected { ResourceVersion = "for-this-realm" }.GetPacketBytes().ToArray(), 23, false, "for-this-realm");
            // A server announcement for an uninstalled patch falls back to built-in images.
            picker.Items[0] = realms[0] with { Version = "missing-patch" };
            CheckRealm(0, new S.Connected { ResourceVersion = "missing-patch" }.GetPacketBytes().ToArray(), 23, false, "missing-patch");
            Console.WriteLine("通过 客户端正常选区读图 91→23→91、界面套装、版本不符和缺图时回退、旧新入场封包双向兼容。");
        }
        finally { Directory.SetCurrentDirectory(source); }

        void CheckRealm(int selected, byte[] announcement, byte colour, bool skin, string warning)
        {
            picker.SelectedIndex = selected;
            Settings.Realm = (RealmEntry)picker.SelectedItem;
            Require(Settings.Realm.Port == 17761 + selected, "选择区时未读取区自己的端口。");
            Settings.LoadResources();
            Settings.ConfirmRealmVersion(Read(announcement).ResourceVersion);
            Require(lib.Resolve(0, true, out var data) != null && data.Pixels[0] == colour && (InterfaceImages.Current != null) == skin,
                "当前区读到的色块或界面套不对。");
            Require(warning.Length == 0 ? Settings.RealmResourceNotice.Length == 0 :
                Settings.RealmResourceNotice.Contains(warning) && Settings.RealmResourceNotice.Contains("自带图"),
                "缺补丁或区版本不符时应提示并允许用自带图。");
        }

        static S.Connected Read(byte[] bytes) => (S.Connected)Packet.ReadServerFrame(bytes, 0, bytes.Length);
        static void Require(bool pass, string problem)
        {
            if (!pass) throw new InvalidOperationException(problem);
        }
    }
}