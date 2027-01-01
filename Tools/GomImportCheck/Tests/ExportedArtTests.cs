
using System.Diagnostics;
using System.Text;
using GomImportCheck.Import;
using Regression;
using C = ClientPackets;
using S = ServerPackets;

namespace GomImportCheck.Tests;

internal static class ExportedArtTests
{
    private const string Weapon = "潮痕器1", Armour = "潮灰衣";
    public static async Task<int> Run(string work, (string File, string[] Args) self)
    {
        string version = Path.Combine(work, "源样例");
        string itemFile = Path.Combine(version, "Mud2", "DB", "StdItems.csv");
        if (!File.Exists(itemFile) || !File.ReadAllText(itemFile).Contains("潮痕器1", StringComparison.Ordinal))
            throw new InvalidOperationException("此专项使用同目录下新生成的 S79 合成样例。");
        File.AppendAllText(itemFile, "32,潮灰衣,10,2,1,60,4000,0,0,1,3,12,0\r\n", Samples.Utf8);
        string merchants = Path.Combine(version, "Mir200", "Envir", "Merchant.txt");
        File.WriteAllText(merchants, File.ReadAllText(merchants).Replace("28 28 岸信1", "28 28 导图试穿"), Samples.Utf8);
        string script = Path.Combine(version, "Mir200", "Envir", "Market_Def", "岸信1-3.txt");
        File.WriteAllText(script, $"""
            [@main]
            <试穿自己的装备/@Dress>
            [@Dress]
            #ACT
            GIVE {Weapon} 1
            GIVE {Armour} 1
            """, Samples.Utf8);
        string map = Path.Combine(version, "Mir200", "Map", "3.map");
        using (var tiles = new BinaryWriter(File.Open(map, FileMode.Open, FileAccess.Write)))
        {
            tiles.BaseStream.Position = 52 + (2 * 72 + 2) * 12;
            tiles.Write((ushort)8);
            tiles.BaseStream.Position = 52 + (4 * 72 + 2) * 12;
            tiles.Write((ushort)9);
        }

        string art = Path.Combine(work, "色块导图");
        Bitmap("Hum", 2400, 9, 13, 31);
        Bitmap("Weapon", 1200, 11, 15, 63);
        Bitmap("Weapon", 1201, 11, 15, 91, coordinates: false);
        Bitmap("Mon3", 0, 13, 19, 95);
        Bitmap("Items", 30, 14, 14, 111);
        Bitmap("Items", 400, 14, 14, 115);
        Bitmap("StateItem", 30, 14, 14, 117);
        Bitmap("DNItems", 30, 14, 14, 119);
        Bitmap("Tiles", 7, 96, 64, 127);
        Bitmap("Tiles", 8, 10, 10, 131);

        var scan = Scanner.Scan(version, pictures: art);
        string destination = Path.Combine(Path.GetTempPath(), "GomImportCheckTests_" + Guid.NewGuid().ToString("N"), "装备搬入");
        var moved = Importer.RunFresh(scan, destination, _ => { });
        ImportReport.Write(moved);
        Require(moved.TestServer.Length != 0, moved.Checks.Advice);
        var weapon = moved.Items.Single(i => i.Name == Weapon);
        var armour = moved.Items.Single(i => i.Name == Armour);
        Require(weapon.Shape == 20001 && armour.Shape == 20002 && weapon.Image == 20030 &&
            moved.Monsters.Any(m => (int)m.Image == 20020), "成品数据库必须指向导图编号。");
        string report = File.ReadAllText(Path.Combine(moved.Options.Output, ExportedArt.FileName));
        Require(report.Contains("Weapon/1201") && report.Contains("Tiles/8") && !report.Contains("Items/400") &&
            report.Contains("要导哪些图"), "只列已使用图号和错误的尺寸、坐标。");
        string client = Path.Combine(moved.Options.Output, "客户端也要放的图");
        string patch = Directory.EnumerateDirectories(Path.Combine(client, "补丁")).Single();
        Require(File.Exists(Path.Combine(patch, "Map", "3.map")), "缺客户端地砖对应的地图。");
        await Wear(moved.TestServer, weapon.Index, armour.Index, self);
        File.WriteAllText(Path.Combine(work, "客户端补丁位置.txt"), client);
        Console.WriteLine($"两个装备已通过网络协议穿上。客户端补丁在 {client}");
        return 0;

        void Bitmap(string library, int index, int width, int height, byte colour, bool coordinates = true)
        {
            string folder = Directory.CreateDirectory(Path.Combine(art, library)).FullName;
            int stride = (width * 3 + 3) & ~3;
            using var bmp = new BinaryWriter(File.Create(Path.Combine(folder, index + ".bmp")));
            bmp.Write((ushort)0x4D42); bmp.Write(54 + stride * height); bmp.Write(0); bmp.Write(54);
            bmp.Write(40); bmp.Write(width); bmp.Write(height); bmp.Write((ushort)1); bmp.Write((ushort)24);
            bmp.Write(0); bmp.Write(stride * height); bmp.Write(0); bmp.Write(0); bmp.Write(0); bmp.Write(0);
            byte[] row = new byte[stride];
            Array.Fill(row, colour, 0, width * 3);
            for (int y = 0; y < height; y++) bmp.Write(row);
            if (coordinates) File.WriteAllText(Path.Combine(folder, index + ".txt"), "-2\n3\n");
        }
    }

    private static async Task Wear(string server, int weapon, int armour, (string File, string[] Args) self)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var token = limit.Token;
        File.WriteAllText(Path.Combine(server, "Configs", "CrossSiege.ini"), "[CrossSiege]\r\nEnabled=False\r\n");
        var start = new ProcessStartInfo(self.File)
        {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = server,
            RedirectStandardInput = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8
        };
        foreach (string a in self.Args.Append("--试搬穿戴试开")) start.ArgumentList.Add(a);
        using var host = Process.Start(start)!;
        try
        {
            string? ready = await host.StandardOutput.ReadLineAsync(token);
            if (!int.TryParse(ready, out int port) || port is < 1 or > 65535)
                throw new InvalidOperationException("本机试开没有返回端口：" + ready);
            using var bot = new Bot();
            Packet.IsServer = false;
            await LabPorts.Connect(bot, port, token);
            string suffix = Guid.NewGuid().ToString("N")[..8];
            await bot.Enter("Art" + suffix, Guid.NewGuid().ToString("N")[..12], "P" + suffix, true, token);
            await bot.Until(() => bot.Npcs.Values.Any(n => n.Name == "导图试穿"), token);
            uint npc = bot.Npcs.Values.First(n => n.Name == "导图试穿").ObjectID;
            uint gold = bot.Gold;
            await bot.Call(npc, token);
            await bot.Expect<S.NPCResponse>(token, p => p.Page.Any(t => t.Contains("@Dress")));
            await bot.Select(npc, "@Dress", token);
            await Equip(weapon, EquipmentSlot.Weapon);
            await Equip(armour, EquipmentSlot.Armour);
            Require(bot.Gold == gold, "试穿前后金币不应改变。");

            async Task Equip(int item, EquipmentSlot slot)
            {
                var given = await bot.Expect<S.GainedItem>(token, p => p.Item.ItemIndex == item);
                ulong id = given.Item.UniqueID;
                await bot.Send(new C.EquipItem { Grid = MirGridType.Inventory, To = (int)slot, UniqueID = id }, token);
                var reply = await bot.Expect<S.EquipItem>(token, p => p.UniqueID == id);
                Require(reply.Success, $"{slot} 穿戴失败。");
            }
        }
        finally
        {
            host.StandardInput.Close();
            using var shutdown = new CancellationTokenSource(TimeSpan.FromSeconds(25));
            try { await host.WaitForExitAsync(shutdown.Token); }
            catch (OperationCanceledException) { if (!host.HasExited) host.Kill(); await host.WaitForExitAsync(); throw; }
        }
        Require(host.ExitCode == 0, "本机试开进程未正常结束。");
    }

    private static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }
}
