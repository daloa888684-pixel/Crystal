using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(186, "M2 额外地图安全区保存、重启与边界")]
    public static async Task<string> M2ExtraSafeZones(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "M2地图安全区"));
        const int port = Lab.FirstPort;
        await lab.Start(port, token, "m2-extra-safe-zones");
        using (var first = await Join(1, port, true, token))
        using (var second = await Join(2, port, true, token))
        {
            await Place(first, 24, 24, token);
            await Place(second, 32, 24, token);
            await Boundary(first, "OUT", 24, 24);
            await Boundary(second, "OUT", 32, 24);
            await lab.RequestConfiguration(port, "m2-extra-safe-zones-save", "QA-M2-EXTRA-SAFE-SAVED", token);
            await Place(first, 28, 24, token);
            await first.Ping(token);
            Check.That(!first.HasBuffered<S.Chat>(packet => packet.Message.StartsWith("QA-SAFE-IN", StringComparison.Ordinal)),
                "未重启就进入了尚未加载的安全区");
            await Place(first, 24, 24, token);
        }

        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using var one = await Join(1, port, false, token);
        using var two = await Join(2, port, false, token);
        await Place(one, 26, 24, token);
        await Boundary(one, "IN", 26, 24);
        await Place(two, 30, 24, token);
        await Boundary(two, "IN", 30, 24);
        await Place(one, 25, 24, token);
        await Boundary(one, "OUT", 25, 24);
        await Place(two, 31, 24, token);
        await Boundary(two, "OUT", 31, 24);
        await Place(one, 15, 15, token);
        await Boundary(one, "IN", 15, 15);
        await Place(two, 15, 15, token);
        await Boundary(two, "IN", 15, 15);

        return "默认空表、保存及非法配置拒绝，重启后双角色左右边界保护及原出生安全区回读";

        Task<S.Chat> Boundary(Bot client, string direction, int x, int y) => client.Expect<S.Chat>(token,
            packet => packet.Message.StartsWith("QA-SAFE-" + direction + ":", StringComparison.Ordinal) &&
                packet.Message.EndsWith($":regression:{x}:{y}", StringComparison.Ordinal));
    }
}
