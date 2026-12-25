using System.Drawing;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(163, "坐标范围整页保存、出生和回城回读")]
    public static async Task<string> WorldCoordinates(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "坐标范围"));
        await lab.Start(Lab.FirstPort, token, "world-coordinates");
        var centre = new Point(15, 15);
        using (var first = await Join(1, Lab.FirstPort, true, token))
        using (var second = await Join(2, Lab.FirstPort, true, token))
        {
            Check.That(first.Location == centre && second.Location == centre, "旧设置改变了新人出生坐标");
            await Place(first, 17, 15, token);
            await first.Expect<S.Chat>(token, chat => chat.Message == "QA-SAFE-OUT:1:regression:17:15");
            await Place(first, centre.X, centre.Y, token);
            await first.Expect<S.Chat>(token, chat => chat.Message == "QA-SAFE-IN:1:regression:15:15");
            await first.Send(new C.LogOut(), token);
            await first.Expect<S.LogOutSuccess>(token);
            await lab.RequestConfiguration(Lab.FirstPort, "coordinate-rules-save", "QA-COORDINATES-SAVED", token);
            await Place(second, 17, 15, token);
            await second.Expect<S.Chat>(token, chat => chat.Message == "QA-SAFE-OUT:1:regression:17:15");
        }

        await lab.Stop();
        await lab.Start(Lab.FirstPort, token, "resume-node");
        using (var recovered = await Join(1, Lab.FirstPort, false, token))
        using (var newcomer = await Join(3, Lab.FirstPort, true, token))
        {
            var emergency = new Point(21, 21);
            Check.That(recovered.Location == emergency, "失效存档未到配置的应急坐标");
            await Place(recovered, 22, 21, token);
            var scroll = recovered.Bag.Values.Single(item => item.ItemIndex == 33);
            await recovered.Use(scroll.UniqueID, token);
            await recovered.Expect<S.UseItem>(token, packet => packet.UniqueID == scroll.UniqueID && packet.Success);
            await recovered.Until(() => recovered.Location == emergency, token);
            await Place(recovered, 22, 21, token);
            await recovered.Chat("@GAMEMASTER", token);
            await recovered.Expect<S.Chat>(token, packet => packet.Message is "Normal Mode." or "普通模式。");
            uint guide = await OpenGuide(recovered, token);
            await recovered.Select(guide, "@Die", token);
            await recovered.Expect<S.Death>(token);
            await recovered.Send(new C.TownRevive(), token);
            await recovered.Expect<S.Revived>(token);
            await recovered.Until(() => recovered.Location == emergency, token);
            Point spawn = newcomer.Location;
            Check.That(spawn != centre && Math.Abs(spawn.X - centre.X) <= 2 && Math.Abs(spawn.Y - centre.Y) <= 2,
                "新人没有按重启后配置出生在安全区范围");
            await Place(newcomer, 18, 15, token);
            await newcomer.Ping(token);
            Check.That(!newcomer.HasBuffered<S.Chat>(chat => chat.Message.StartsWith("QA-SAFE-OUT:", StringComparison.Ordinal)),
                "安全区边界没有扩到第 3 格");
            await Place(newcomer, 19, 15, token);
            await newcomer.Expect<S.Chat>(token, chat => chat.Message == "QA-SAFE-OUT:1:regression:19:15");
        }

        using (var existing = await Join(2, Lab.FirstPort, false, token))
            Check.That(existing.Location == new Point(17, 15), "有效的旧角色坐标被应急点覆盖");
        return "默认行为及保存后重启生效；双开实测安全区范围、新人散布、失效坐标登录、回城卷与回城复活，正常角色坐标照常读入";
    }
}
