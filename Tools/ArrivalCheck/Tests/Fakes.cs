using System.Buffers.Binary;
using System.Text;
using GomImportCheck.Tests;

namespace ArrivalCheck.Tests;

/// <summary>自己造的假版本。图库、程序都是假的，只有名字和文件头像。</summary>
internal static class Fakes
{
    /// <summary>故意写得独一无二，报告里只要出现就是漏了。</summary>
    public const string Secret1 = "Qm7样@@zz91", Secret2 = "tk#Ui!5520", Secret3 = "hide-me-8831";

    public static byte[] Resource(string name)
    {
        using var stream = typeof(Fakes).Assembly.GetManifestResourceStream(name)!;
        var data = new byte[stream.Length];
        stream.ReadExactly(data);
        return data;
    }

    public static void Put(string root, string path, byte[] data)
    {
        string full = Path.Combine(root, path.Replace('\\', '/').Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, data);
    }
    public static void Put(string root, string path, string text) => Put(root, path, Samples.Gbk.GetBytes(text.Replace("\r\n", "\n").Replace("\n", "\r\n")));

    public static byte[] Map(int width, int height, int cell = 12, int tail = 0)
    {
        var data = new byte[52 + width * height * cell + tail];
        BinaryPrimitives.WriteInt16LittleEndian(data, (short)width);
        BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(2), (short)height);
        return data;
    }

    public static byte[] Noise(int length, int seed) { var data = new byte[length]; new Random(seed).NextBytes(data); return data; }

    /// <summary>索引文件：第 44 字节是位置数，后面每个位置 4 字节。</summary>
    public static byte[] Index(int count) { var data = new byte[48 + count * 4]; BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(44), count); return data; }

    /// <summary>只有文件头和属性文字的假程序，运行不了。</summary>
    public static byte[] Program(bool is64, string product)
    {
        var data = new byte[0x400];
        (data[0], data[1]) = ((byte)'M', (byte)'Z');
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(0x3C), 0x80);
        (data[0x80], data[0x81]) = ((byte)'P', (byte)'E');
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(0x84), (ushort)(is64 ? 0x8664 : 0x14C));
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(0x86), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(0x94), 0xE0);
        int section = 0x80 + 24 + 0xE0;
        Encoding.ASCII.GetBytes(".rsrc").CopyTo(data, section);
        byte[] words = Encoding.Unicode.GetBytes("VS_VERSION_INFO\0\0CompanyName\0\0样例公司\0ProductName\0\0" + product + "\0FileDescription\0\0\0");
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(section + 16), words.Length);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(section + 20), data.Length);
        return [.. data, .. words];
    }

    private static void Server(string folder)
    {
        Samples.Create(folder);
        foreach (string locked in new[] { "Market_Def/加密店-3.txt", "Npc_def/加密人-3.txt" }) File.Delete(Path.Combine(folder, "Mir200", "Envir", locked));
        foreach (string map in new[] { "0", "3", "D001", "N0" }) Put(folder, $"Mir200/Map/{map}.map", Map(40, 30, map == "3" ? 14 : 12));
    }

    /// <summary>第一份：齐全的，新 GOM。</summary>
    public static string Complete(string root)
    {
        Server(Path.Combine(root, "服务端"));
        Put(root, "服务端/Mir200/M2Server.exe", Program(true, "GameOfMir"));
        foreach (string pak in new[] { "NewopUI", "ui_n", "Prguse", "Hum90", "Mon77", "Items1" }) Put(root, $"补丁/Resources/Data/{pak}.pak", Noise(5000, pak.Length));
        Put(root, "补丁/Data/Weapon5.wzl", Noise(3000, 3));
        Put(root, "补丁/Data/Weapon5.wzx", Index(120));
        Put(root, "补丁/Map/新图.map", Map(20, 20));
        const string launcher = "登录器配置器";
        Put(root, launcher + "/GameOfMir登录器生成器.exe", Program(false, "GameOfMir登录器"));
        Put(root, launcher + "/pak.txt", $"""
            Resources\Data\ui_n.pak|{Secret1}
            Resources\Data\Prguse.pak|{Secret2}
            Resources\Data\Hum90.pak|{Secret1}
            Resources\Data\Mon77.pak|{Secret1}
            Resources\Data\Items1.pak|{Secret2}
            """);
        const string ui = launcher + "/登录器参数/样例账号/样例登录器/游戏界面UI/";
        Put(root, ui + "Mir.db", Resource("界面.db"));
        Put(root, ui + "StateWin.db", [.. Noise(200, 9), .. "BagDlg Left Top Width ImageIndex"u8.ToArray(), .. Noise(200, 10)]);
        Put(root, ui + "MirConfigDlg.db", "[内挂窗口]\nLeft=120\nTop=80\nWidth=300\nImageIndex=1520\n[关闭按钮]\nLeft=280\nTop=4\nImageIndex=1530\nPassword=" + Secret3 + "\n");
        return root;
    }

    /// <summary>第二份：和第一份一样，就是没有 pak.txt。</summary>
    public static string NoSecrets(string root)
    {
        Complete(root);
        File.Delete(Path.Combine(root, "登录器配置器", "pak.txt"));
        return root;
    }

    /// <summary>第三份：主要的脚本加了密。</summary>
    public static string Locked(string root)
    {
        Complete(root);
        foreach (string name in new[] { "Market_Def/QFunction-0.txt", "MapQuest_def/QManage.txt", "Market_Def/样例店-3.txt" }) Put(root, "服务端/Mir200/Envir/" + name, Noise(3000, name.Length));
        return root;
    }

    /// <summary>第四份：GEE 一系的，东西乱放，有旧备份，有没解开的压缩包，文件名里写着密码。</summary>
    public static string Messy(string root)
    {
        string temp = root + "_造";
        Server(temp);
        string deep = Path.Combine(root, "某某版本", "新建文件夹", "新建文件夹 (2)");
        Directory.CreateDirectory(deep);
        Directory.Move(Path.Combine(temp, "Mir200", "Envir"), Path.Combine(deep, "脚本"));
        Directory.Move(Path.Combine(temp, "Mir200", "Map"), Path.Combine(root, "地图都在这"));
        Directory.Delete(temp, true);
        Put(root, "某某版本/GEEM2.DB", Resource("整套.db"));
        Put(root, "备份/Envir/MapInfo.txt", "[0 旧的 0]\n");
        Put(root, "备份/Envir/Market_Def/旧-0.txt", "[@main]\n旧的\n");
        Put(root, "某某版本/补丁/NewopUI.pak", Noise(900, 1));
        Put(root, "某某版本/补丁/自定义/ui_common.PAK", Noise(900, 2));
        Put(root, "某某版本/补丁/自定义/怪物.pak", Noise(900, 3));
        Put(root, "某某版本/补丁/自定义/Hum3.wzl", Noise(900, 4));
        Put(root, "杂物/MakeGameLogin.exe", Program(false, "样例登录器配置"));
        Put(root, "杂物/mir.ui", "TPF0"u8.ToArray().Concat(Encoding.ASCII.GetBytes("\u0005TForm Left Top Width Height ImageIndex")).ToArray());
        Put(root, "杂物/GUI_Config.ini", $"[Setup]\nImageLibrary=D:\\客户端\\NewopUI.pak|{Secret2}\nResourcesDir=样例\nPakPassword={Secret3}\n[背包]\nLeft=500\nTop=120\n");
        Put(root, "杂物/Pak.txt", $"D:\\客户端\\补丁\\NewopUI.pak|{Secret2}\nD:\\客户端\\补丁\\ui_common.pak|{Secret1}\nD:\\客户端\\补丁\\技能特效.pak|{Secret1}\nD:\\客户端\\补丁\\怪物.pak|\n");
        Put(root, $"解压密码{Secret3}.txt", "谢谢惠顾");
        Put(root, "更多补丁.rar", Noise(2 * 1024 * 1024, 5));
        return root;
    }
}
