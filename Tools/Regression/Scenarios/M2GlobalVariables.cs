using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(180, "M2 全局变量只读、编辑、冲突及重启回读")]
    public static async Task<string> M2GlobalVariables(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "M2全局变量"));
        const int port = Lab.FirstPort;
        await lab.Start(port, token, "m2-global-variables");
        using (var first = await Join(1, port, true, token))
        using (var second = await Join(2, port, true, token))
        {
            await Reply(first, "@Initial", "QA-M2-VAR-INITIAL");
            await Reply(second, "@Private", "QA-M2-VAR-PRIVATE");
            await Reply(first, "@ReadValues", "QA-M2-VAR:7:原值:11");
            await Reply(second, "@ReadValues", "QA-M2-VAR:7:原值:22");
            await lab.RequestConfiguration(port, "m2-global-variables-save", "QA-M2-GLOBAL-SAVED", token);
            await Reply(first, "@ReadValues", "QA-M2-VAR:9:新说明:11");
            await Reply(second, "@ReadValues", "QA-M2-VAR:9:新说明:22");
        }
        await lab.Stop();

        await lab.Start(port, token, "resume-node");
        using (var first = await Join(1, port, false, token))
        using (var second = await Join(2, port, false, token))
        {
            await lab.RequestConfiguration(port, "m2-global-variables-read", "QA-M2-GLOBAL-RESTARTED", token);
            await Reply(first, "@ReadValues", "QA-M2-VAR:9:新说明:11");
            await Reply(second, "@ReadValues", "QA-M2-VAR:9:新说明:22");
        }
        await lab.Stop();
        var ini = new InIReader(Path.Combine(lab.NodeDirectory(port), "Configs", "ScriptVars.ini"));
        Check.That(!ini.ReadBoolean("Vars", "M2GlobalEditing", true, false), "编辑权限关闭后没有写盘");
        return "两账号读取同一全局值和各自私有值。只读、过期快照、非法数值均拒绝保存，批内无部分修改，合法值写盘及重启读回通过";

        async Task Reply(Bot client, string page, string expected)
        {
            uint npc = await OpenGuide(client, token);
            await client.Select(npc, page, token);
            await client.Expect<S.Chat>(token, packet => packet.Message == expected);
        }
    }
}
