using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(168, "ET 个人商店建店、开收摊和重启读回")]
    public static async Task<string> EtStall(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "ET个人商店"));
        const int port = Lab.FirstPort;
        await lab.Start(port, token, "et-stall");

        using (var owner = await Join(1, port, true, token))
        using (var other = await Join(2, port, true, token))
        {
            await Status(owner, false, false, false);
            await other.Chat("@PERSONALSTALL VIEW", token);
            await Notice(other, "QA-STALL-QUERY-FAIL");

            await Click(owner, "@Create");
            await Notice(owner, "QA-STALL-OK:北门 铁器铺");
            await Status(owner, true, false, true);

            await Click(other, "@Create");
            await Notice(other, "QA-STALL-FAIL:北门 铁器铺");
            await Status(other, false, false, true);

            await Toggle(owner, true);
            await Toggle(owner, false);
            Check.That(owner.Gold == Fixture.StartingGold && other.Gold == Fixture.StartingGold &&
                owner.Bag.Values.Any(item => item.ItemIndex == Fixture.Sword) &&
                other.Bag.Values.Any(item => item.ItemIndex == Fixture.Sword), "建店或开收摊改变了角色资产");
        }

        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using (var other = await Join(2, port, false, token))
        {
            await Click(other, "@Create");
            await Notice(other, "QA-STALL-FAIL:北门 铁器铺");
            await Status(other, false, false, true);
            await other.Chat("@PERSONALSTALL CREATE 南门杂货", token);
            await Notice(other, "QA-STALL-OK:南门杂货");
        }
        using (var owner = await Join(1, port, false, token))
        {
            await Status(owner, true, false, true);
            await Toggle(owner, true);
        }

        return "双账号实测未创建查询、中文店名、重名拒绝、开收摊、原店主离线重启后读回，金币和装备守恒";

        async Task Toggle(Bot player, bool open)
        {
            await player.Chat("@PERSONALSTALL TOGGLE", token);
            await Notice(player, "QA-STALL-TOGGLE");
            await Notice(player, open ? "摊位已开张。" : "已收摊，未售物品可下架取回。");
            await Status(player, true, open, true);
        }

        async Task Status(Bot player, bool created, bool opened, bool nameTaken)
        {
            await Click(player, "@Status");
            await Notice(player, created ? "QA-STALL-CREATED" : "QA-STALL-NOT-CREATED");
            await Notice(player, opened ? "QA-STALL-OPEN" : "QA-STALL-CLOSED");
            await Notice(player, nameTaken ? "QA-STALL-NAME-FOUND" : "QA-STALL-NAME-FREE");
        }

        async Task Click(Bot player, string page)
        {
            uint guide = await OpenGuide(player, token);
            await player.Select(guide, page, token);
        }

        async Task Notice(Bot player, string expected) =>
            await player.Expect<S.Chat>(token, packet => packet.Message == expected);
    }
}
