using S = ServerPackets;

namespace Regression;

/// <summary>一页脚本：判断成立说 QA-页名-Y，不成立说 QA-页名-N。没有判断就执行动作后说 QA-页名-后缀。</summary>
internal static class OldGomPages
{
    public static string Script(params (string Name, string Check, string Act, string Say)[] pages) =>
        "[@Main]\n#SAY\n" + string.Join("\n", pages.Select(p => $"<{p.Name}/@{p.Name}>")) + "\n\n" +
        string.Concat(pages.Select(p => p.Check.Length > 0
            ? $"[@{p.Name}]\n#IF\n{p.Check}\n#ACT\n{p.Act}\nLOCALMESSAGE \"QA-{p.Name}-Y{p.Say}\" System\n#ELSEACT\nLOCALMESSAGE \"QA-{p.Name}-N{p.Say}\" System\n\n"
            : $"[@{p.Name}]\n#ACT\n{p.Act}\nLOCALMESSAGE \"QA-{p.Name}-{p.Say}\" System\n\n"));

    public static async Task Page(Bot bot, string name, string expected, CancellationToken token)
    {
        await bot.Select(await Scenarios.OldGomGuide(bot, token), "@" + name, token);
        var reply = await bot.Expect<S.Chat>(token, c => c.Message.StartsWith($"QA-{name}-", StringComparison.Ordinal));
        Check.That(reply.Message == $"QA-{name}-{expected}", $"{name} 应为 {expected}，实际 {reply.Message}");
        await Task.Delay(260, token);
    }

    /// <summary>这一页中途停下，最后那句话不该出现。</summary>
    public static async Task Stops(Bot bot, string name, CancellationToken token)
    {
        await bot.Select(await Scenarios.OldGomGuide(bot, token), "@" + name, token);
        await Task.Delay(260, token);
        await bot.Ping(token);
        Check.That(!bot.HasBuffered<S.Chat>(c => c.Message.StartsWith($"QA-{name}-", StringComparison.Ordinal)), $"{name} 应该停在中间，却跑到了最后");
    }

    public static void Logs(string file, params string[] expected)
    {
        string text = File.ReadAllText(file);
        foreach (string line in expected) Check.That(text.Contains(line), "日志里没有：" + line);
    }
}

internal static partial class Scenarios
{
    //重开的区读不到中文对照表时，NPC 用的是数据库里的原名
    internal static async Task<uint> OldGomGuide(Bot bot, CancellationToken token)
    {
        await bot.Until(() => bot.Npcs.Values.Any(npc => npc.Name is Fixture.Guide or "RegressionGuide"), token);
        return await OpenGuide(bot, token, bot.Npcs.Values.First(npc => npc.Name is Fixture.Guide or "RegressionGuide").Name);
    }
}
