// SPDX-License-Identifier: GPL-3.0-only
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1671, "实改名的进度页只允许显示")]
    public static async Task<string> EtRenameProgress(string root, string evidence, CancellationToken token)
    {
        await CheckVariant(true);
        await CheckVariant(false);
        return "重名不进进度、有效改名显示旧进度页、带扣款的进度页整体不跑，钱物一致";

        async Task CheckVariant(bool pure)
        {
            const int port = Lab.FirstPort;
            string name = pure ? "改名显示" : "改名扣款保护";
            await using var lab = new Lab(root, Path.Combine(evidence, name));
            await StartWithScripts(lab, "main", token, node =>
            {
                WriteNpc(node, "RegressionGuide", """
                    [@Main]
                    #SAY
                    <查询/@Check> <重名/@Duplicate> <改名/@Rename>

                    [@Check]
                    #ACT
                    QUERYHUMNAMEEXIST 样例新名

                    [@Duplicate]
                    #ACT
                    CHANGEHUMNAME QaRole002

                    [@Rename]
                    #ACT
                    CHANGEHUMNAME 样例新名
                    """);
                string action = pure ? "" : "#ACT\nTAKEGOLD 100\n";
                WriteNpc(node, "00Default", $"""
                    [@ChangeingHumName]
                    {action}#SAY
                    QA-RENAME-PROGRESS
                    <关闭/@exit>

                    [@HumNameExists]
                    #ACT
                    LOCALMESSAGE "QA-RENAME-DUPLICATE" System
                    """);
            });
            using var player = await Join(1, port, true, token);
            using var other = await Join(2, port, true, token);
            uint gold = player.Gold, credit = player.Credit;
            var bag = player.Bag.Keys.Order().ToArray();
            await Select("@Check");
            await player.Ping(token);
            Check.That(!player.HasBuffered<S.NPCResponse>(IsProgress), "查名被当成实际改名");
            await Select("@Duplicate");
            await player.Expect<S.Chat>(token, chat => chat.Message == "QA-RENAME-DUPLICATE");
            Check.That(!player.HasBuffered<S.NPCResponse>(IsProgress), "重名也显示了改名进度");
            await Select("@Rename");
            if (pure) await player.Expect<S.NPCResponse>(token, IsProgress);
            await player.Expect<S.Chat>(token, chat => chat.Message.Contains("改名成功") && chat.Message.Contains("样例新名"));
            await player.Ping(token);
            Check.That(!player.HasBuffered<S.NPCResponse>(IsProgress),
                pure ? "进度页被外层改名按钮重发" : "有扣款的进度页仍然显示");
            Check.That(player.Gold == gold && player.Credit == credit &&
                bag.SequenceEqual(player.Bag.Keys.Order()), "进度页改变了角色钱物");

            async Task Select(string page)
            {
                await Task.Delay(400, token);
                await player.Select(await OpenGuide(player, token), page, token);
            }
        }

        static bool IsProgress(S.NPCResponse packet) => packet.Page.Any(line => line.Contains("QA-RENAME-PROGRESS"));
    }
}
