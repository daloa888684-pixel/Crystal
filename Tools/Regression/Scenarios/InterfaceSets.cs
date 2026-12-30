using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1611, "登录时选择整套界面，保留角色名单、物品格和旧端读法")]
    public static async Task<string> InterfaceSets(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        CheckWire();
        string report = Path.Combine(evidence, "整套界面");
        await using var lab = new Lab(root, report);
        await lab.Start(port, token);
        string[] original;
        using (var first = await Join(1, port, true, token))
        {
            original = Contents(first);
            Check.That(first.Bag.Count > 0, "验收角色背包应有物品");
        }
        await lab.Stop();
        string path = Path.Combine(lab.NodeDirectory(port), "Configs", "Setup.ini");
        var baseline = File.ReadAllLines(path).Where(line => !line.StartsWith("InterfaceSkin=")).ToList();
        int section = baseline.IndexOf("[Client]");
        Check.That(section >= 0, "缺少客户端设置段");
        foreach (string? choice in new string?[] { "青石", "木纹", "青石", "自带", null, "../错", "NUL.txt" })
        {
            var lines = baseline.ToList();
            if (choice != null) lines.Insert(section + 1, "InterfaceSkin=" + choice);
            File.WriteAllLines(path, lines);
            await lab.Start(port, token, "resume-node");
            using (var bot = new Bot())
            {
                await bot.Open(port, token);
                await bot.Send(new C.Login { AccountID = "QaAccount001", Password = Lab.Password }, token);
                var login = await bot.Expect<S.LoginSuccess>(token);
                var character = login.Characters.Single();
                string? wanted = choice is "../错" or "NUL.txt" ? "自带" : choice;
                Check.That(character.Name == "QaRole001" && ReadTail(login) == wanted, $"角色名单末尾的界面选择应为 {wanted ?? "未指定"}");
                await bot.Send(new C.StartGame { CharacterIndex = character.Index }, token);
                await bot.Expect<S.UserInformation>(token);
                await bot.Until(() => bot.MapTitle.Length != 0, token);
                Check.That(Contents(bot).SequenceEqual(original), "切换时背包格数、物品标识、数量或位置改变");
            }
            await lab.Stop();
            if (choice is "../错" or "NUL.txt")
            {
                string[] log = File.ReadAllLines(Path.Combine(report, $"server-{port}-reopen.log"));
                Check.That(log.Count(line => line.Contains($"Setup.ini｜第 {section + 2} 行") &&
                    line.Contains("InterfaceSkin") && line.Contains("文件夹名")) == 1, "配置错误应标明文件、实际行号和原因");
            }
        }
        return "两套来回切、自带、未指定与非法名字均可登录，旧端角色列表和背包逐格一致";

        static string[] Contents(Bot bot) =>
            bot.InitialInventory.Select(item => item == null ? "-" : $"{item.UniqueID}/{item.ItemIndex}/{item.Count}").ToArray();

        static void CheckWire()
        {
            bool wasServer = Packet.IsServer;
            try
            {
                Packet.IsServer = false;
                var packet = new S.LoginSuccess();
                byte[] legacy = packet.GetPacketBytes().ToArray();
                Check.That(legacy.Length == 8 && Read(legacy).InterfaceSkin == null, "没有选择时沿用旧格式");
                packet.InterfaceSkin = new string('图', 255);
                byte[] wire = packet.GetPacketBytes().ToArray();
                Check.That(Read(wire).InterfaceSkin == packet.InterfaceSkin, "中文文件夹名来回一致");
                byte[] damaged = wire[..^1];
                BitConverter.TryWriteBytes(damaged, (ushort)damaged.Length);
                Check.That(Read(damaged).InterfaceSkin == string.Empty, "套名不完整仍能读完角色名单");
            }
            finally { Packet.IsServer = wasServer; }

            static S.LoginSuccess Read(byte[] bytes)
            {
                var login = (S.LoginSuccess)Packet.ReadServerFrame(bytes, 0, bytes.Length);
                Check.That(login.Characters.Count == 0, "空角色名单保留");
                return login;
            }
        }

        static string? ReadTail(S.LoginSuccess login)
        {
            byte[] bytes = login.GetPacketBytes().ToArray();
            using var reader = new BinaryReader(new MemoryStream(bytes, 4, bytes.Length - 4));
            Check.That(reader.ReadInt32() == 1 && new SelectInfo(reader).Name == "QaRole001", "旧端读取角色名单不一致");
            return reader.BaseStream.Position < reader.BaseStream.Length ? reader.ReadString() : null;
        }
    }
}
