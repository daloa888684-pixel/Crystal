using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(175, "区服名称配置和脚本重启回读")]
    public static async Task<string> ScriptZoneNameSettings(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "区服名称配置"));
        const int port = Lab.FirstPort;
        const string saved = "旧区 · 双龙";
        const string updated = "新区 · 六合";
        await lab.Start(port, token, "script-zone-name");
        using (var player = await Join(1, port, true, token))
            await Verify(player, "雄哥引擎");

        await lab.Stop();
        string configs = Path.Combine(lab.NodeDirectory(port), "Configs");
        string file = Path.Combine(configs, "ScriptVariableValues.ini");
        File.WriteAllText(file, $"[Script]\nServerName={saved}\n[Other]\nRetain=1\n");

        await lab.Start(port, token, "resume-node");
        using (var player = await Join(1, port, false, token))
        using (var witness = await Join(2, port, true, token))
        {
            await Verify(player, saved);
            await Verify(witness, saved);
            await lab.RequestConfiguration(port, "script-zone-name-save", "QA-SCRIPT-ZONE-NAME-SAVED", token);
            await Task.Delay(TimeSpan.FromMilliseconds(5200), token);
            await Verify(player, updated);
            await Verify(witness, updated);
        }

        await lab.Stop();
        var changed = new InIReader(file);
        Check.That(changed.ReadString("Script", "ServerName", "", false) == updated &&
            changed.ReadString("Other", "Retain", "", false) == "1", "区服名或原有其他配置回读不一致");
        await lab.Start(port, token, "resume-node");
        using (var player = await Join(1, port, false, token))
        using (var witness = await Join(2, port, false, token))
        {
            await Verify(player, updated);
            await Verify(witness, updated);
        }
        return "两个账号核对缺省名称、已部署旧自定义名、在线读回及重启读回，独立配置段保留";

        async Task Verify(Bot client, string name)
        {
            uint npc = await OpenGuide(client, token);
            await client.Select(npc, "@QaZoneTitle", token);
            var packet = await client.Expect<S.Chat>(token, p => p.Message.StartsWith("QA-ZONE-NAME:", StringComparison.Ordinal));
            Check.That(packet.Message == $"QA-ZONE-NAME:{name}", $"区服名应为 {name}，实际 {packet.Message}");
        }
    }
}
