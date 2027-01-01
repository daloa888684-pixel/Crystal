using Server.MirEnvir;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1619, "建角职业名单与已有角色重选")]
    public static async Task<string> CreationRules(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        const string account = "QaClasses01", original = "QaMage01", created = "QaSword01";
        CheckCreationOptions(evidence);
        await using var lab = new Lab(root, Path.Combine(evidence, "建角职业"));
        await lab.Start(port, token);
        using (var old = new Bot())
        {
            await old.Open(port, token);
            Check.That(old.AllowedClasses == CreationClasses.All, "默认开放全部职业");
            await old.Enter(account, Lab.Password, original, true, token, MirClass.Wizard);
        }
        await lab.Stop();
        var setup = new InIReader(Path.Combine(lab.NodeDirectory(port), "Configs", "Setup.ini"));
        setup.Write("Permission", "CreationClasses", "战士");
        await lab.Start(port, token, "resume-node");

        using (var chooser = new Bot())
        {
            await chooser.Open(port, token);
            Check.That(chooser.AllowedClasses == CreationClasses.Warrior, "连接时未收到开放职业");
            await chooser.Enter(account, Lab.Password, original, false, token);
            await chooser.Send(new C.LogOut(), token);
            var selection = await chooser.Expect<S.LogOutSuccess>(token);
            Check.That(selection.AllowedClasses == CreationClasses.Warrior, "小退未刷新职业名单");
            Check.That(selection.Characters.Single() is { Name: original, Class: MirClass.Wizard }, "原法师在重选时缺失");
            foreach (var role in new[] { MirClass.Wizard, MirClass.Taoist, MirClass.Assassin, MirClass.Archer, (MirClass)32, (MirClass)255 })
            {
                await chooser.Send(new C.NewCharacter { Name = created, Class = role }, token);
                await chooser.Ping(token);
                Check.That(!chooser.HasBuffered<S.NewCharacterSuccess>(_ => true) &&
                    chooser.HasBuffered<S.NewCharacter>(p => p.Result == 3), $"未开放的职业 {role} 应返回职业限制");
                await chooser.Expect<S.NewCharacter>(token, p => p.Result == 3);
            }
            await chooser.Send(new C.NewCharacter { Name = created, Class = MirClass.Warrior }, token);
            var info = (await chooser.Expect<S.NewCharacterSuccess>(token)).CharInfo;
            Check.That(info is { Name: created, Class: MirClass.Warrior }, "战士建角结果不符");
            await chooser.Send(new C.StartGame { CharacterIndex = info.Index }, token);
            await chooser.Expect<S.UserInformation>(token, p => p.Name == created);
        }

        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using var verify = new Bot();
        await verify.Open(port, token);
        Check.That(verify.AllowedClasses == CreationClasses.Warrior, "重开后名单不一致");
        await verify.Enter(account, Lab.Password, original, false, token);
        await verify.Send(new C.LogOut(), token);
        var saved = (await verify.Expect<S.LogOutSuccess>(token)).Characters;
        Check.That(saved.Count == 2 && saved.Any(p => p.Name == original && p.Class == MirClass.Wizard) &&
            saved.Any(p => p.Name == created && p.Class == MirClass.Warrior), "重开后人物数量、名字或职业不符");
        return "单职业建角、原职业登录与重选、无效职业、重开后逐人对账均通过";
    }

    private static void CheckCreationOptions(string evidence)
    {
        Directory.CreateDirectory(evidence);
        var previous = InIReader.Diagnostic;
        var errors = new List<string>();
        try
        {
            InIReader.Diagnostic = errors.Add;
            InIReader Sample(string name, string setting)
            {
                string path = Path.Combine(evidence, name + ".ini");
                File.WriteAllText(path, "; 测试\n[Permission]\n" + setting + "\n");
                return new InIReader(path);
            }
            var original = Sample("原开关", "AllowCreateAssassin=False\nAllowCreateArcher=False");
            Check.That(CharacterCreationConfig.Read(original) ==
                (CreationClasses.Warrior | CreationClasses.Wizard | CreationClasses.Taoist), "原有两个职业开关");
            var configured = Sample("混合", "CreationClasses=法师，战士、道士");
            Check.That(CharacterCreationConfig.Read(configured) ==
                (CreationClasses.Warrior | CreationClasses.Wizard | CreationClasses.Taoist), "多项职业");
            CharacterCreationConfig.Write(configured, CreationClasses.Wizard);
            Check.That(configured.ReadExisting("Permission", "CreationClasses") == "法师" &&
                CharacterCreationConfig.Read(configured) == CreationClasses.Wizard, "保存职业名");
            Check.That(CharacterCreationConfig.Read(Sample("关闭", "CreationClasses=无")) == CreationClasses.None &&
                errors.Count == 0, "主动暂停不报错");
            int index = 0;
            foreach (string wrong in new[] { "战士,战士", "未知职业", "", "32", "法师," })
            {
                string name = "错误" + ++index;
                Check.That(CharacterCreationConfig.Read(Sample(name, "CreationClasses=" + wrong)) == CreationClasses.None &&
                    errors.Count == index && errors[^1].Contains(name + ".ini｜第 3 行｜[Permission] CreationClasses"),
                    "名单错误必须暂停并记录原文件及行号");
            }
        }
        finally { InIReader.Diagnostic = previous; }

        void CheckPacket(Packet packet, int size, CreationClasses expected)
        {
            byte[] bytes = packet.GetPacketBytes().ToArray();
            Check.That(bytes.Length == size, "职业字段占用长度");
            byte[] joined = [.. bytes, .. new S.KeepAlive().GetPacketBytes()];
            var decoded = Packet.ReadServerFrame(joined, 0, bytes.Length);
            Check.That(decoded switch
            {
                S.Connected hello => hello.AllowedClasses == expected,
                S.LogOutSuccess back => back.AllowedClasses == expected,
                _ => false
            }, "旧消息与同批下一条边界");
        }
        CheckPacket(new S.Connected(), 6, CreationClasses.All);
        CheckPacket(new S.Connected { SupportsStyledChat = false }, 5, CreationClasses.All);
        CheckPacket(new S.LogOutSuccess(), 8, CreationClasses.All);
        for (int mask = 0; mask < (int)CreationClasses.All; mask++)
        {
            var allow = (CreationClasses)mask;
            CheckPacket(new S.Connected { AllowedClasses = allow, SupportsStyledChat = false }, 7, allow);
            CheckPacket(new S.LogOutSuccess { AllowedClasses = allow }, 9, allow);
        }
    }
}
