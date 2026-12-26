using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(247, "NPC 人物资料、装备十四格、连续变量和战力条件")]
    public static async Task<string> NpcRoleTokens(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "NPC角色资料"));
        await lab.Start(port, token, "npc-role-tokens");
        var errors = new List<string>();
        using (var a = await Join(1, port, false, token))
        using (var b = await Join(2, port, false, token))
        {
            await AssertRole(a, true);
            await AssertRole(b, false);
        }
        Check.That(errors.Count == 0, string.Join("；", errors));
        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using var first = await Join(1, port, false, token);
        using var second = await Join(2, port, false, token);
        await Gear(first, true);
        await Gear(second, false);
        Check.That(errors.Count == 0, string.Join("；", errors));
        return "双职业、单项与多项相邻变量、真实 NPC 对话及脚本消息，14 格穿戴和全部空位、待领邮件、位置和战力边界，重启读回";

        async Task AssertRole(Bot bot, bool full)
        {
            string job = full ? "Warrior" : "Wizard";
            int id = full ? 1 : 2;
            Check.That(bot.Gold == 100 + id && bot.Credit == 11 * id && bot.MapFile == "regression", "测试角色初始值不符");
            var power = await bot.Expect<S.CombatPowerInfo>(token, p => p.Kind == 0);
            Check.That(power.Show && power.Value == 123 && power.Name == bot.Name, "客户端战力与基准不符");
            await Page(bot, "@One");
            await Read(bot, "ONE:" + bot.Name);
            await Read(bot, "ONE-N:" + Fixture.Guide);
            await Read(bot, full ? "ONE-W:验收战刀" : "ONE-W:无武器");
            await Page(bot, "@Many");
            await Read(bot, $"N:{bot.Name}:{Fixture.Guide}:{job}:白名:{(full ? 1 : 0)}");
            await Read(bot, $"M:{bot.MapFile}:{bot.Location.X}:{bot.Location.Y}:{bot.Gold}:{bot.Credit}:123");
            string hp = await Packet(bot);
            var fields = hp.Split(':');
            if (fields.Length != 5 || fields[0] != "H" || !int.TryParse(fields[1], out int maxHp) || maxHp < 1 ||
                !int.TryParse(fields[2], out int maxMp) || maxMp < 1 || fields[3] != fields[1] || fields[4] != fields[2])
                errors.Add($"生命、魔法与独立 STAT 取值不符 {hp}");
            await Read(bot, $"X:{bot.Name}{job}:<$QA_UNKNOWN>");
            await Gear(bot, full);
            await Page(bot, "@Place"); await Read(bot, "HERE");
            await Page(bot, "@Power"); await Read(bot, "POWER");
            await Page(bot, "@Bad"); await Read(bot, "NOMAP"); await Read(bot, "NORANGE");
            await Page(bot, "@Extreme"); await Read(bot, "BOUND"); await Read(bot, "OVER");
            await Page(bot, "@Bag"); await Read(bot, "FREE"); await Read(bot, "LIMIT");
            await Page(bot, "@Mixed");
            var reply = await bot.Expect<S.NPCResponse>(token, p => p.Page.Any(x => x.StartsWith("资料", StringComparison.Ordinal)));
            if (!reply.Page.Contains($"资料{bot.Name}·{job}·{Fixture.Guide}。")) errors.Add(string.Join("/", reply.Page));
        }

        async Task Gear(Bot bot, bool full)
        {
            for (int i = 0; i < 14; i++)
                Check.That(full ? bot.InitialEquipment[i]?.ItemIndex == 51 + i : bot.InitialEquipment[i] == null,
                    $"{bot.Name} 装备格 {i} 与验收库不同");
            await Page(bot, "@Gear");
            await Read(bot, full ? "G:验收战刀|验收布甲|验收头盔|验收火把|验收项链|验收左镯|验收右镯" : "G:无武器|无护甲|无头盔|无火把|无项链|无手镯|无手镯");
            await Read(bot, full ? "J:验收左戒|验收右戒|验收灵符|验收腰带|验收布靴|验收宝石|验收坐骑" : "J:无戒指|无戒指|无护符|无腰带|无靴子|无宝石|无骑乘");
            await Read(bot, full ? "L:3000 (3000)" : "L:无骑乘");
        }

        async Task Page(Bot bot, string page)
        {
            await bot.Select(await OpenGuide(bot, token), page, token);
            await Task.Delay(220, token);
        }
        async Task<string> Packet(Bot bot) => (await bot.Expect<S.Chat>(token, p =>
            p.Message.StartsWith("QA-ID:", StringComparison.Ordinal))).Message[6..];
        async Task Read(Bot bot, string want)
        {
            string got = await Packet(bot);
            if (got != want) errors.Add($"{bot.Name} 要 {want}，实际 {got}");
        }
    }
}
