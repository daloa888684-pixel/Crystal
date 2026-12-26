using System.Net;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(199, "账号与地址名单、内存表导入和重启")]
    public static async Task<string> IdentityLists(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "账号与地址名单"));
        const int port = Lab.FirstPort;
        const string populated = "VALUES:复核 通过:入册:入册:武器:武器::";
        const string empty = "VALUES:::::::";
        await lab.Start(port, token, "script-identity-lists");
        string diary = Path.Combine(lab.NodeDirectory(port), "Envir", "QuestDiary");
        string scores = Path.Combine(diary, "qa-scores.txt");
        byte[] original = File.ReadAllBytes(scores);
        using (var first = await Login(1, true))
        using (var second = await Login(2, true))
        {
            await Page(first, "@Register", "ADDED");
            await Page(first, "@Register", "ADDED");
            await Page(first, "@Inspect", "A1", "I1", "R1", "P1");
            await Page(second, "@Inspect", "A0", "I0", "R0", "P0");
            await Page(second, "@Register", "ADDED");
            await Page(second, "@Inspect", "A1", "I1", "R0", "P0");
            Lines("qa-accounts.txt", "QaAccount001", "QaAccount002");
            Lines("qa-addresses.txt", "127.0.0.1", "127.0.0.2");

            await Page(first, "@Seed", "SEEDED");
            await Page(second, "@Read", populated, "HAS");
            await Page(second, "@Rank", "RANKED");
            Ranks();
            await Page(first, "@Invalid", "INVALID");
            await Page(second, "@Read", populated, "HAS");
            Ranks();
            Check.That(File.ReadAllBytes(scores).SequenceEqual(original), "排行榜覆盖了来源文件");

            await Page(second, "@Remove", "KEY-REMOVED");
            await Page(first, "@Read", "VALUES::入册:入册:武器:武器::", "NONE");
            await Page(first, "@Reset", "RESET");
            await Page(second, "@Read", empty, "NONE");
            await Page(first, "@Seed", "SEEDED");
            await Page(second, "@Read", populated, "HAS");
        }

        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using var one = await Login(1, false);
        using var two = await Login(2, false);
        await Page(one, "@Read", empty, "NONE");
        await Page(one, "@Inspect", "A1", "I1", "R1", "P1");
        await Page(two, "@Inspect", "A1", "I1", "R0", "P0");
        await Page(one, "@Unregister", "REMOVED");
        await Page(one, "@Unregister", "REMOVED");
        await Page(one, "@Inspect", "A0", "I0", "R1", "P1");
        await Page(two, "@Inspect", "A1", "I1", "R0", "P0");
        Lines("qa-accounts.txt", "QaAccount002");
        Lines("qa-addresses.txt", "127.0.0.2");
        Ranks();
        await Page(two, "@LoadRows", "ROWS:武器:武器:武器:", "MULTI:多列:多列:多列:多列");
        return "两账号分地址实测登记、配对、去重、删除，内存表覆盖、批量导入及重启清空，排行正反排序和错误输入保留原文件。";

        async Task<Bot> Login(int id, bool create)
        {
            var bot = new Bot();
            try
            {
                await bot.Open(port, token, localAddress: IPAddress.Parse($"127.0.0.{id}"));
                await bot.Enter($"QaAccount{id:D3}", Lab.Password, $"QaRole{id:D3}", create, token);
                return bot;
            }
            catch { bot.Dispose(); throw; }
        }

        async Task Page(Bot bot, string route, params string[] expected)
        {
            await bot.Select(await OpenGuide(bot, token), route, token);
            foreach (string value in expected)
            {
                var reply = await bot.Expect<S.Chat>(token, p => p.Message.StartsWith("QA-LIST-", StringComparison.Ordinal));
                Check.That(reply.Message == "QA-LIST-" + value, $"{bot.Name} {route} 实际 {reply.Message}，期望 {value}");
            }
        }

        void Lines(string name, params string[] expected)
        {
            var lines = File.ReadAllLines(Path.Combine(diary, name));
            Check.That(lines.SequenceEqual(expected), $"{name} 读到 {string.Join("/", lines)}，期望 {string.Join("/", expected)}");
        }

        void Ranks()
        {
            Lines("qa-ranked.txt", "Gold 9223372036854775807", "Green 42", "Red 42", "Blue -8");
            Lines("qa-names.txt", "Blue", "Green", "Red");
        }
    }
}
