using System.Globalization;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(142, "怪物掉落提示模板、属性链接和脚本条件")]
    public static async Task<string> DropNoticeTemplate(string root, string evidence, CancellationToken token)
    {
        foreach (bool linked in new[] { true, false })
        {
            await using var lab = new Lab(root, Path.Combine(evidence, linked ? "模板属性链接" : "模板纯文字"));
            await lab.Start(Lab.FirstPort, token, linked ? "drop-chat-template" : "drop-chat-template-plain");
            using var player = await Join(1, Lab.FirstPort, true, token);
            using var observer = await Join(2, Lab.FirstPort, true, token);
            await DefeatFixtureChicken(player, token);
            await player.Until(() => player.Drops.Values.Any(drop => drop.Name == "验收药水"), token);
            var drop = player.Drops.Values.Single(drop => drop.Name == "验收药水");
            var initial = await Notice(player);
            var received = await Notice(observer);
            Check.That(initial.Message == received.Message, "观察角色没有收到同一地面掉落提示");

            string friendlyLabel = "验收药水", databaseLabel = "RegressionPotion";
            if (linked)
            {
                var item = await player.Expect<S.NewChatItem>(token, packet => packet.Item.ItemIndex == Fixture.Potion);
                var copy = await observer.Expect<S.NewChatItem>(token, packet => packet.Item.ItemIndex == Fixture.Potion);
                Check.That(item.Item.UniqueID != 0 && item.Item.UniqueID == copy.Item.UniqueID, "属性链接没有指向两端同一件物品");
                friendlyLabel = $"<{friendlyLabel}/{item.Item.UniqueID}>";
                databaseLabel = $"<{databaseLabel}/{item.Item.UniqueID}>";
            }
            else
            {
                Check.That(!player.HasBuffered<S.NewChatItem>(packet => packet.Item.ItemIndex == Fixture.Potion) &&
                    !observer.HasBuffered<S.NewChatItem>(packet => packet.Item.ItemIndex == Fixture.Potion),
                    "关闭链接后仍然发送了属性链接数据");
            }

            string position = FormattableString.Invariant($"{drop.Location.X},{drop.Location.Y}");
            string expected = $"QA-DROP-TEMPLATE 验收药水|RegressionPotion|{friendlyLabel}|{databaseLabel}|验收鸡|{Fixture.Title}|{position}";
            Check.That(initial.Message == expected, $"通知字段或实物坐标不符：{initial.Message}");
            await player.Expect<S.Chat>(token, packet => packet.Message == "QA-DROP-CHECKARG-MATCHED");
            await player.Ping(token);
            Check.That(!player.HasBuffered<S.Chat>(chat => chat.Message == "QA-DROP-CHECKARG-UNEXPECTED"),
                "打怪拦截脚本执行了不匹配分支");

            Task<S.Chat> Notice(Bot bot) => bot.Expect<S.Chat>(token, packet =>
                packet.Type == (linked ? ChatType.Announcement : ChatType.System2) &&
                packet.Message.StartsWith("QA-DROP-TEMPLATE ", StringComparison.Ordinal));
        }

        return "双端逐项核对显示名、库名、两种链接、实物落地坐标、纯文字回退及攻击拦截条件";
    }
}
