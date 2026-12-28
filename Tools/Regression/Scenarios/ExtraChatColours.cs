using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(212, "文字颜色整页、国家、两种卷轴和祝福")]
    public static async Task<string> ExtraChatColours(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "五种聊天配色"));
        await lab.Start(port, token, "chat-extra-style");
        using (var actor = await Ready(1, true))
        using (var gm = await Ready(2))
        {
            await gm.Chat($"/{actor.Name} QA-default", token);
            await Verify(actor, "QA-default", ChatType.WhisperIn, 0);
            await Verify(gm, "QA-default", ChatType.WhisperOut, 0);
            await Act(actor, "@None", "QA-NO-COUNTRY");
            await actor.Chat("@国家聊天 未加入", token);
            await actor.Expect<S.Chat>(token, m => m.Message.Contains("请先加入国家", StringComparison.Ordinal));
            await Act(actor, "@Join", "QA-JOIN:青山");
            await Act(gm, "@Other", "QA-OTHER:白水");
            await Act(gm, "@Bad", "QA-BAD:白水");
            await Act(gm, "@Check", "QA-NOT-A");
            await Act(actor, "@One", "QA-MEMBERS-1");
            await actor.Chat("@国家聊天 同国测试", token);
            await Verify(actor, "[青山] QaRole001：同国测试", ChatType.Group, 0);
            await gm.Ping(token);
            Check.That(!gm.HasBuffered<S.Chat>(m => m.Message.Contains("同国测试", StringComparison.Ordinal)), "他国收到消息");
            await Act(gm, "@Join", "QA-JOIN:青山");
            await Act(actor, "@Both", "QA-MEMBERS-2");
            await Bless(actor, "顺利开服");
            foreach (var bot in new[] { actor, gm }) await Verify(bot, "[祝福] QaRole001：顺利开服", ChatType.Announcement, 0);
        }

        await lab.RequestConfiguration(port, "chat-extra-save", "QA-CHAT-EXTRA-SAVED", token);
        var saved = File.ReadAllLines(Path.Combine(lab.NodeDirectory(port), "Configs", "Setup.ini"));
        string[] keys = ["GmWhisper", "MapHorn", "ServerHorn", "Nation", "Blessing"];
        for (int i = 1; i <= keys.Length; i++)
        {
            string key = keys[i - 1];
            Check.That(saved.Contains($"{key}Text=#A00{i}{i}{i}") && saved.Contains($"{key}Background=#B00{i}{i}{i}") &&
                saved.Contains($"{key}Tuning=默认值待调"), "整页保存或无效值回滚失败 " + key);
        }
        await lab.Stop();
        int exitCode = lab.ExitCode(port);
        Check.That(exitCode == 0, $"保存聊天配色后隔离服未正常退出，退出码 {exitCode}");
        await lab.Start(port, token, "resume-node");
        using (var actor = await Ready(1))
        {
            await Act(actor, "@Check", "QA-A:青山:2");
            await Act(actor, "@Both", "QA-MEMBERS-2");
            using var gm = await Ready(2);
            await Act(gm, "@Check", "QA-A:青山:2");
            await gm.Chat($"/{actor.Name} QA-GM", token);
            await Verify(actor, "QA-GM", ChatType.WhisperIn, 1);
            await Verify(gm, "QA-GM", ChatType.WhisperOut, 1);
            await actor.Chat($"/{gm.Name} QA-private", token);
            await Verify(actor, "QA-private", ChatType.WhisperOut, 0);
            await Verify(gm, "QA-private", ChatType.WhisperIn, 0);
            await gm.Chat("@国家聊天 青山相见", token);
            foreach (var bot in new[] { actor, gm }) await Verify(bot, "[青山] QaRole002：青山相见", ChatType.Group, 4);
            await Bless(gm, "恭喜两位");
            foreach (var bot in new[] { actor, gm }) await Verify(bot, "[祝福] QaRole002：恭喜两位", ChatType.Announcement, 5);
            await Bless(gm, " ");
            await gm.Expect<S.Chat>(token, m => m.Message.Contains("单行祝福语", StringComparison.Ordinal));
            await Act(actor, "@Leave", "QA-LEAVE:0");
            await Act(actor, "@None", "QA-NO-COUNTRY");
            await Act(gm, "@One", "QA-MEMBERS-1");
            await gm.Chat("@国家聊天 退国后", token);
            await Verify(gm, "退国后", ChatType.Group, 4);
            await actor.Ping(token);
            Check.That(!actor.HasBuffered<S.Chat>(m => m.Message.Contains("退国后", StringComparison.Ordinal) ||
                m.Message.StartsWith("[祝福]", StringComparison.Ordinal)), "退国后收到国家消息或空白祝福语被广播");
            await Act(actor, "@Scrolls", "QA-HORNS");
            await Act(gm, "@Scrolls", "QA-HORNS");
            await gm.Chat("@MAPMOVE regression-route 22 22", token);
            await gm.Until(() => gm.MapFile == "regression-route", token);
            await UseScroll(actor, 50);
            await actor.Chat("!QA-map", token);
            await Verify(actor, "QA-map", ChatType.Shout2, 2);
            await gm.Ping(token);
            Check.That(!gm.HasBuffered<S.Chat>(m => m.Message.Contains("QA-map", StringComparison.Ordinal)), "传音筒跨图");
            await UseScroll(gm, 51);
            await gm.Chat("!QA-server", token);
            foreach (var bot in new[] { actor, gm }) await Verify(bot, "QA-server", ChatType.Shout3, 3);
        }

        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using var old = await Ready(1, styled: false);
        using var sender = await Ready(2);
        await Act(old, "@None", "QA-NO-COUNTRY");
        await sender.Chat($"/{old.Name} QA-legacy", token);
        await Verify(sender, "QA-legacy", ChatType.WhisperOut, 1);
        await Verify(old, "QA-legacy", ChatType.WhisperIn, 0);
        return "五组十色保存、非法值整页拒绝、重启和旧端，双向私聊分流、卷轴范围、同国收发及退国、离线计数、NPC 祝福输入通过";

        async Task<Bot> Ready(int index, bool create = false, bool styled = true)
        {
            var bot = await Join(index, port, create, token);
            await bot.Send(new C.GomMessagesReady { SupportsStyledChat = styled }, token);
            await bot.Ping(token);
            return bot;
        }

        async Task Verify(Bot bot, string text, ChatType type, int code)
        {
            var chat = await bot.Expect<S.Chat>(token, p => p.Message.Contains(text, StringComparison.Ordinal));
            Check.That(chat.Type == type && (code == 0 ? !chat.HasStyle :
                chat.ForegroundArgb == unchecked((int)0xFFA00000) + code * 0x111 &&
                chat.BackgroundArgb == unchecked((int)0xFFB00000) + code * 0x111),
                $"{bot.Name} 频道或配色不符 {chat.Type} {chat.Message} {chat.ForegroundArgb:X8} {chat.BackgroundArgb:X8}");
        }

        async Task Act(Bot bot, string page, string expected) =>
            await ScriptMessage(bot, await OpenGuide(bot, token), page, expected, token);

        async Task Bless(Bot bot, string text)
        {
            await bot.Select(await OpenGuide(bot, token), "@@SendMsg", token);
            var request = await bot.Expect<S.NPCRequestInput>(token);
            await bot.Send(new C.NPCConfirmInput { NPCID = request.NPCID, PageName = request.PageName, Value = text }, token);
        }

        async Task UseScroll(Bot bot, int index)
        {
            ulong id = bot.Bag.Values.Single(i => i.ItemIndex == index).UniqueID;
            await bot.Use(id, token);
            await bot.Expect<S.UseItem>(token, p => p.UniqueID == id && p.Success);
        }
    }
}
