using Server;
using S = ServerPackets;

namespace Regression;

internal sealed class ClassicGomBasicProfile() : ClassicGomProfile("Basic")
{
    public override void Scripts()
    {
        base.Scripts();
        string diary = Path.Combine(Settings.EnvirPath, "QuestDiary");
        Directory.CreateDirectory(diary);
        File.WriteAllText(Path.Combine(diary, "qa-old-list.txt"), "; 榜单\n甲\nqarole001\n\n乙\nQaRole002\n");
    }
}

internal static partial class Scenarios
{
    [Scenario(310, "老 GOM 判断、魔法、文字、时间和变量命令")]
    public static async Task<string> ClassicGomBasic(string root, string evidence, CancellationToken token)
    {
        string report = Path.Combine(evidence, "老GOM基础命令"), errors;
        await using var lab = new Lab(root, report);
        await lab.Start(Lab.FirstPort, token, "classic-gom-Basic");
        using (var first = await Join(1, Lab.FirstPort, true, token))
        using (var second = await Join(2, Lab.FirstPort, true, token))
        {
            await ClassicGomPage(first, "@NoPet", token, "没有宝宝");
            await ClassicGomPage(first, "@Pet", token, "最高五级");
            await Place(first, 22, 20, token);
            await ClassicGomPage(first, "@Near", token, "在圈里");
            await Place(first, 23, 20, token);
            await ClassicGomPage(first, "@Far", token, "在圈外");
            await ClassicGomPage(first, "@List", token, "前两名 1", "没有名单 9999999");
            await ClassicGomPage(second, "@List", token, "不是前两名 3", "没有名单 9999999");
            await ClassicGomPage(first, "@Luck", token, "幸运三");
            string[] mana = (await ClassicGomPage(first, "@Mana", token))[0].Split(':');
            int whole = int.Parse(mana[7]);
            Check.That(whole > 5 && mana.Take(7).SequenceEqual(["5", "2", "0", $"{whole}", $"{whole}", $"{whole - whole / 2}", $"{whole / 2}"]) &&
                mana[8] == mana[9], "加减魔法结果 " + string.Join(':', mana));
            await ClassicGomPage(second, "@Text", token, "5:5", "9999999:9999999", "甲:乙::丁::旧:4", "一:二", "甲:A9:丙 丁::A9:");
            await ClassicGomPage(second, "@Time", token, "0天0小时48分0秒:48分0秒:0天0小时0分0秒:0秒:1天1小时1分1秒",
                "2022/11/29 14:59:27:2022-11-29-14-59-27", "365:365:0:86401:-86400:3:-60:0");
            await ClassicGomPage(second, "@Sum", token, "19:10:0:0:3:[]:乙:[]:0");
            await ClassicGomPage(first, "@Bad", token, "都没放行");
            await ClassicGomPage(first, "@Bag", token, "有空位");
            await ClassicGomPage(first, "@Fill", token, "塞完");
            await ClassicGomPage(first, "@Bag", token, "满了");
        }
        await lab.Stop();
        errors = ClassicGomFixture.VerifyErrors(report, "ClassicGomBasic.txt");
        await lab.Start(Lab.FirstPort, token, "resume-node");
        using var again = await Join(2, Lab.FirstPort, false, token);
        await ClassicGomPage(again, "@Keep", token, "甲:48分0秒:365:9999999");
        using var full = await Join(1, Lab.FirstPort, false, token);
        await ClassicGomPage(full, "@Bag", token, "满了");
        return "宝宝等级、范围、背包、名单位置、幸运、加减魔法、拆文字、时间换算、求和和清变量逐项核对，变量内容叫 A9 不会读到别的变量，" + errors + "，重启后结果还在";
    }

    /// <summary>点一页，按顺序核对它发的 QA-OLD: 消息；不写预期就收一条原样返回。</summary>
    private static async Task<string[]> ClassicGomPage(Bot bot, string page, CancellationToken token, params string[] expected)
    {
        const string prefix = "QA-OLD:";
        await Task.Delay(400, token); // 一下子点太快会被当成刷包断开
        await bot.Select(await OpenGuide(bot, token), page, token);
        var seen = new List<string>();
        for (int i = 0; i < Math.Max(1, expected.Length); i++)
            seen.Add((await bot.Expect<S.Chat>(token, chat => chat.Message.StartsWith(prefix, StringComparison.Ordinal))).Message[prefix.Length..]);
        Check.That(expected.Length == 0 || seen.SequenceEqual(expected), $"{bot.Name} {page} 收到 {string.Join(" / ", seen)}，应为 {string.Join(" / ", expected)}");
        await bot.Ping(token);
        Check.That(!bot.HasBuffered<S.Chat>(chat => chat.Message.StartsWith(prefix, StringComparison.Ordinal)), $"{bot.Name} {page} 多发了消息");
        return seen.ToArray();
    }
}
