using S = ServerPackets;
using K = ServerPackets.ScriptNoticeKind;
using System.Drawing;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(243, "八种公告、旧端提示、延时跳转和消息选择")]
    public static async Task<string> NoticesAndButtons(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "公告与延时"));
        await lab.Start(port, token, "notice-pages");
        using (var a = await Join(1, port, true, token, scriptNotices: true))
        using (var b = await Join(2, port, true, token, scriptNotices: true))
        {
            Bot[] bots = [a, b];
            await Page(a, "@Range", "RANGE");
            var center = await Msg(a, K.Center, "个人 倒数%d");
            Check.That(center.ForeArgb == Color.FromArgb(0x22,0x55,0x88).ToArgb() &&
                center.BackArgb == Color.FromArgb(0x11,0x22,0x33).ToArgb() && center.Seconds == 7 &&
                center.Placement == 1 && center.ScreenY == 70 && center.Countdown, "中心颜色或坐标、秒数");
            foreach (var bot in bots)
            {
                var horizontal = await Msg(bot, K.Horizontal, "横向 全图");
                Check.That(horizontal.LeftToRight && horizontal.Id == 115 && horizontal.Seconds == 8 &&
                    horizontal.Placement == 2 && horizontal.ScreenY == 80 && Color.FromArgb(horizontal.BackArgb).A == 156,
                    "横向公告参数");
                var multi = await Msg(bot, K.MultiLine, "第一行\n第二行");
                Check.That(multi.Id == 116 && multi.Placement == 3 && multi.ScreenY == 90 &&
                    multi.Seconds == 9 && Color.FromArgb(multi.BackArgb).A == 96, "多行背景或分行");
            }
            await Clear(a, 115); await Clear(a, 0);
            await NoExtra(bots);
            await Page(a, "@Move", "MOVE");
            foreach (var bot in bots)
            {
                var msg = await Msg(bot, K.Horizontal, "全服 由右向左");
                Check.That(msg.Repetitions == 2 && !msg.LeftToRight && msg.ScreenY == 120, "普通滚动方向或次数");
            }
            var vert = await Msg(a, K.Vertical, "本人 竖排");
            var mouse = await Msg(a, K.Floating, "鼠标 浮字");
            var position = await Msg(a, K.Floating, "屏幕 浮字");
            Check.That(vert.ScreenY == 121 && vert.Repetitions == 3 && mouse.AtCursor &&
                mouse.ScreenX == -64 && mouse.ScreenY == 96 && !position.AtCursor &&
                position.ScreenX == 4096 && position.ScreenY == -4096,"滚动与鼠标或屏幕浮字坐标");
            await NoExtra(bots);
            await Page(a, "@Top", "TOP");
            foreach (var bot in bots)
            {
                var top = await Msg(bot, K.TopChat, "发起人=" + a.Name);
                Check.That(top.Seconds == 6, "顶部时间");
                await bot.Expect<S.Chat>(token, p => p.Message == "QA-GLOBAL:全服公告" && p.Type == ChatType.Hint);
            }
            var hidden = await Msg(a, K.TopChat, "匿名=");
            Check.That(hidden.Seconds == 1, "隐名公告");
            await NoExtra(bots);
            await Page(a, "@Invalid", "BAD-END");
            await NoExtra(bots);
            await Page(b, "@Cancel", "CANCEL");
            var cancel = await Msg(b, K.Delay, "取消倒数%d");
            Check.That(cancel.Countdown && cancel.Id < 0 && cancel.Seconds == 1, "延时私有编号");
            await Clear(b, 0);
            await Page(a, "@Later", "LATER");
            foreach (var bot in bots) await Msg(bot, K.Center, "重置前%d");
            await Clear(a, 0);
            await Msg(a, K.Center, "重置后%d");
            var delayed = await Msg(a, K.Delay, "单独倒数%d");
            Check.That(delayed.Seconds == 2 && delayed.Countdown && delayed.Id < 0, "延时绑定");
            await Reply(a, "AFTER"); await Reply(a, "AFTER-DELAY");
            await NoExtra(bots);
            foreach (var bot in bots)
            {
                var npc = await OpenGuide(bot, token);
                await bot.Select(npc, "@Choose", token);
                var speech = await bot.Expect<S.NPCResponse>(token, p => p.Page.Contains("领取提示"));
                Check.That(speech.Page.Contains("确认继续") && speech.Page.Any(s =>
                    s.Contains("<确定/@Okay>", StringComparison.OrdinalIgnoreCase) &&
                    s.Contains("<取消/@No>", StringComparison.OrdinalIgnoreCase)), "选择页文字或跳转缺失");
                await Task.Delay(180, token);
                await bot.Select(npc, bot == a ? "@Okay" : "@No", token);
                await Reply(bot, bot == a ? "OK" : "NO");
            }
            await NoExtra(bots);
        }
        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using var modern = await Join(1, port, false, token, scriptNotices: true);
        using var legacy = await Join(2, port, false, token);
        await Page(legacy, "@Legacy", "LEGACY");
        await Msg(modern, K.Center, "旧提示%d");
        foreach (var word in new[]{"旧提示3","旧倒数1"})
            await legacy.Expect<S.Chat>(token, p => p.Message == word && p.Type == ChatType.Hint);
        await Reply(legacy, "AFTER-DELAY");
        await NoExtra([modern, legacy]);
        return "个人、全服、当图和空行会，颜色、编号、透明度、换行、姓名与坐标，非法参数无投递，取消和重置只影响本人，双端确认与取消，重启旧端按普通提示回调";

        async Task<S.ScriptNotice> Msg(Bot bot, K kind, string text)
        {
            var msg = await bot.Expect<S.ScriptNotice>(token);
            Check.That(msg.Kind == kind && msg.Text == text,
                $"{bot.Name} 预期 {kind} {text}，实收 {msg.Kind} {msg.Text}");
            return msg;
        }
        async Task Clear(Bot bot, int id)
        {
            var msg = await Msg(bot, K.Clear, "");
            Check.That(msg.Id == id, "清除编号错误");
        }
        async Task Reply(Bot bot, string text)
        {
            var msg = await bot.Expect<S.Chat>(token, p => p.Message.StartsWith("QA-NOTICE:", StringComparison.Ordinal));
            Check.That(msg.Message == "QA-NOTICE:" + text, $"{bot.Name} 应收到 {text}，实收 {msg.Message}");
        }
        async Task Page(Bot bot, string key, string code)
        {
            await Task.Delay(190, token);
            await bot.Select(await OpenGuide(bot, token), key, token);
            await Reply(bot, code);
        }
        async Task NoExtra(Bot[] bots)
        {
            foreach (var bot in bots)
            {
                await bot.Ping(token);
                Check.That(!bot.HasBuffered<S.ScriptNotice>(p => true) &&
                    !bot.HasBuffered<S.Chat>(p => p.Message.StartsWith("QA-NOTICE:", StringComparison.Ordinal) ||
                        p.Message.StartsWith("QA-GLOBAL:", StringComparison.Ordinal)), bot.Name + " 多发或泄漏公告、执行已取消跳转");
            }
        }
    }
}
