using S = ServerPackets;
using Server;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(231, "环境设置在线广播、分类日志和 NPC 价格共用")]
    public static async Task<string> ConsoleDisplay(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "环境页开关和广播"));
        await lab.Start(port, token, "console-page");
        string file = Path.Combine(lab.NodeDirectory(port), "Configs", "GoodsSystem.ini");
        var fallback = new M2ConsoleOptions();
        Check.That(fallback.Interval == 300 && !fallback.Gm && !fallback.Speed && !fallback.Login && !fallback.Errors,
            "默认广播或分类开关改变");
        using (var a = await Join(1, port, true, token))
        using (var b = await Join(2, port, false, token))
        {
            await a.Ping(token);
            await b.Ping(token);
            Check.That(!a.HasBuffered<S.Chat>(Scaled) && !b.HasBuffered<S.Chat>(Scaled), "原区收到倍率广播");
        }
        await lab.Stop();
        Write(true);
        await lab.Start(port, token, "resume-node");
        using (var a = await Join(1, port, false, token))
        using (var b = await Join(2, port, false, token))
        {
            var first = await a.Expect<S.Chat>(token, x => Scaled(x) && x.Message.Contains("折算 6）"));
            await b.Expect<S.Chat>(token, x => x.Message == first.Message && x.Type == ChatType.Hint);
            await b.Chat("@MAKE 验收木剑", token);
            var made = await b.Expect<S.GainedItem>(token, p => p.Item.ItemIndex == Fixture.Sword);
            Check.That(made.Item.GMMade, "测试 GM 制造未成功");
            await lab.RequestConfiguration(port, "console-on", "QA-CONSOLE-ON", token);
            b.Dispose();
            await a.Expect<S.Chat>(token, x => Scaled(x) && x.Message.Contains("折算 3）"));
        }
        await lab.Stop();
        Write(false);
        await lab.Start(port, token, "resume-node");
        using (var a = await Join(1, port, false, token))
        using (var b = await Join(2, port, false, token))
        {
            await b.Chat("@MAKE 验收木剑", token);
            await b.Expect<S.GainedItem>(token, p => p.Item.ItemIndex == Fixture.Sword);
            await lab.RequestConfiguration(port, "console-off", "QA-CONSOLE-OFF", token);
            await Task.Delay(1600, token);
            await a.Ping(token);
            await b.Ping(token);
            Check.That(!a.HasBuffered<S.Chat>(Scaled) && !b.HasBuffered<S.Chat>(Scaled), "关闭后收到消息");
        }
        return "旧服 300 秒，双开实收 2 人与折算 6，单人折算 3。GM 制造实物及分类、三类受控事件、脱敏、关闭、买卖 175/80 两次重启读回";
        static bool Scaled(S.Chat line) => line.Type == ChatType.Hint && line.Message.Contains("×3 折算 ");
        void Write(bool enabled)
        {
            var ini = new InIReader(file);
            ini.WriteBatch(() =>
            {
                ini.Write("OnlineNotice", "Mode", enabled ? 1 : 2);
                ini.Write("OnlineNotice", "Seconds", 1);
                ini.Write("OnlineNotice", "Factor", 3);
                foreach (var key in new[] { "ShowGm", "ShowSpeed", "ShowLogin", "ShowErrors" })
                    ini.Write("Console", key, enabled);
                ini.Write("Goods", "BuyPercent", 175);
                ini.Write("Goods", "SellPercent", 80);
            });
        }
    }
}
