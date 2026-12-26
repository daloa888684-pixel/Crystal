using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(232, "主界面按钮三层、计时到期和实际回调")]
    public static async Task<string> MainButtonScript(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "主界面按钮"));
        await lab.Start(port, token, "main-button-test");
        using (var a = await Join(1, port, true, token))
        using (var b = await Join(2, port, true, token))
        {
            await Default(a);
            await Default(b);
            await Action(a, "@Global", "GLOBAL");
            await Global(a);
            await Global(b);
            await Action(a, "@Individual", "LOCAL");
            var personal = await Button(a, false, "个人入口", "42");
            Check.That(!personal.Flash && personal.HideOnEnd && Year(personal), "个人覆盖或一年上限");
            await Action(a, "@Bad", "BAD");
            var after = await Button(a, false, "个人入口", "43");
            await Action(a, "@Hide", "HIDE");
            await Empty(a);
            await Action(a, "@Show", "SHOW");
            var stillActive = await Button(a, false, "个人入口", "43");
            Check.That(Year(stillActive) && stillActive.HideOnEnd && stillActive.Seconds <= after.Seconds,
                "未到期时重新显示不能取消、改写或延长倒计时");
            await Action(a, "@Cancel", "CANCEL");
            var cleared = await Button(a, false, "个人入口", "");
            Check.That(cleared.Seconds == -1 && !cleared.HideOnEnd, "0 未取消");
            await Action(a, "@Hide", "HIDE");
            await Empty(a);
            await Action(a, "@Check", "HIDDEN");
            await Click(a);
            await Empty(a);
            await NoClick(a);
            await Action(b, "@Check", "VISIBLE");
            await Click(b);
            await Reply(b, "CLICK");
            await Action(a, "@Show", "SHOW");
            await Button(a, false, "个人入口", "");
            await Action(a, "@Short", "SHORT");
            var timer = await Button(a, false, "个人入口", "");
            Check.That(timer.HideOnEnd && timer.Seconds == 1, "没有一秒倒计时");
            await Task.Delay(1250, token);
            await Action(a, "@Check", "HIDDEN");
            await Click(a);
            await Empty(a);
            await NoClick(a);
            string result = await Page(a, "@Reveal");
            Check.That(!after.Flash && after.HideOnEnd && Year(after) && result == "OPEN",
                $"非法参数后计时 {after.Seconds}、闪烁 {after.Flash}、隐藏 {after.HideOnEnd}，到期再次显示 {result}");
            var shown = await Button(a, false, "个人入口", "");
            Check.That(!shown.Flash && shown.Seconds == -1 && !shown.HideOnEnd, "到期状态未回收");
            await Task.Delay(450, token);
            await Click(a);
            await Click(a);
            await Reply(a, "CLICK");
            await NoClick(a);
            await Action(a, "@LocalReset", "CLEAR");
            await Global(a);
            await b.Ping(token);
            Check.That(!b.HasBuffered<S.MainButtonList>(_ => true), "个人操作改变了其他角色按钮");
            await Action(a, "@Reset", "DEFAULT");
            await Default(a);
            await Default(b);
            await Action(a, "@Individual", "LOCAL");
            await Button(a, false, "个人入口", "42");
        }
        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using var x = await Join(1, port, false, token);
        using var y = await Join(2, port, false, token);
        await Default(x);
        await Default(y);
        return "实际点击、重复点击、隐藏拒绝、过期再显示、异常值保留、一年上限与 0 取消，个人和全服分别重置，重启按原始配置";

        static bool Year(MainButtonInfo info) => info.Seconds > 31535970 && info.Seconds <= 31536000;
        async Task<MainButtonInfo> Button(Bot bot, bool second, string text, string badge)
        {
            var list = await bot.Expect<S.MainButtonList>(token);
            Check.That(list.Enabled && list.Buttons.Count == (second ? 2 : 1) &&
                list.Buttons.Any(x => x.Name == "活动") == second, "主按钮数或活动按钮不符");
            var item = list.Buttons.Single(x => x.Name == "入口");
            Check.That(item.Text == text && item.Badge == badge, $"按钮文字 {item.Text} 和角标 {item.Badge}，预期 {text} {badge}");
            return item;
        }
        async Task Default(Bot bot)
        {
            var item = await Button(bot, false, "默认入口", "");
            Check.That(!item.Flash && item.Seconds == -1 && !item.HideOnEnd, "原始设置失效");
        }
        async Task Global(Bot bot)
        {
            var item = await Button(bot, true, "公共 入口", "*");
            Check.That(item.Flash && item.Seconds == -1 && !item.HideOnEnd, "全服角标或计时不符");
        }
        async Task Empty(Bot bot) => Check.That((await bot.Expect<S.MainButtonList>(token)).Buttons.Count == 0, "隐藏未生效");
        async Task Click(Bot bot) => await bot.Send(new C.MainButtonClick { Name = "入口" }, token);
        async Task<string> Read(Bot bot) =>
            (await bot.Expect<S.Chat>(token, x => x.Message.StartsWith("QA-MAIN:", StringComparison.Ordinal))).Message["QA-MAIN:".Length..];
        async Task Reply(Bot bot, string expected) => Check.That(await Read(bot) == expected, "回调错误 " + expected);
        async Task NoClick(Bot bot)
        {
            await Task.Delay(230, token);
            await bot.Ping(token);
            Check.That(!bot.HasBuffered<S.Chat>(x => x.Message == "QA-MAIN:CLICK"), "隐藏或连击触发多次");
        }
        async Task<string> Page(Bot bot, string page)
        {
            await Task.Delay(220, token);
            await bot.Select(await OpenGuide(bot, token), page, token);
            return await Read(bot);
        }
        async Task Action(Bot bot, string page, string expected)
        {
            string got = await Page(bot, page);
            Check.That(got == expected, $"{page} 期望 {expected}，读回 {got}");
        }
    }
}
