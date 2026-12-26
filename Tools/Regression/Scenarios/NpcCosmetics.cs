using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(248, "NPC 称号、时装、翅膀的授权、切换和收回")]
    public static async Task<string> NpcCosmetics(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "NPC称号时装"));
        await lab.Start(port, token, "npc-cosmetics");
        var errors = new List<string>();
        using (var a = await Join(1, port, true, token))
        using (var b = await Join(2, port, true, token))
        {
            await Page(b, "@Empty", "NO-T", "NO-F", "NO-W");
            await Page(b, "@Read", "R:.");
            await Page(a, "@Grant", "G:边城卫士");
            await Page(a, "@Check", "OWNED");
            await Panel(a, 6, 1);
            await Page(a, "@Wear", "W:守城校尉");
            await b.Expect<S.ObjectExtraUpdate>(token, p => p.ObjectID == a.ObjectId && p.TitleIndex == 12 && p.TitleName == "守城校尉");
            await Panel(a, 6, 2);
            await Page(a, "@Invalid", "INVALID");
            await Page(a, "@Read", "R:守城校尉.");
            await Panel(a, 6, 2);
            await Panel(b, 0, 0);
        }
        Check.That(errors.Count == 0, string.Join("；", errors));
        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using var one = await Join(1, port, false, token);
        using var two = await Join(2, port, false, token);
        await Page(one, "@Check", "OWNED");
        await Panel(one, 6, 2);
        await Page(one, "@Off", "OFF:.");
        await Panel(one, 6, 0);
        await Page(one, "@Wear", "W:守城校尉");
        await Page(one, "@Remove", "REMOVED:.");
        await Page(one, "@Empty", "NO-T", "NO-F", "NO-W");
        await Panel(one, 0, 0);
        await Panel(two, 0, 0);
        Check.That(errors.Count == 0, string.Join("；", errors));
        return "按中文或编号发放和收回，重复发放不重复加成，旁观者收到称号。三类外观选中、属性及重启一致，非法输入不卸下，明确 0 才主动卸下";

        async Task Page(Bot bot, string key, params string[] expected)
        {
            await bot.Select(await OpenGuide(bot, token), key, token);
            foreach (var want in expected)
            {
                var packet = await bot.Expect<S.Chat>(token, p => p.Message.StartsWith("QA-LOOK:", StringComparison.Ordinal));
                if (packet.Message != "QA-LOOK:" + want) errors.Add($"{bot.Name} {key} 要 {want} 实际 {packet.Message}");
            }
            await Task.Delay(270,token);
        }

        async Task Panel(Bot bot, int count, int active)
        {
            await bot.Chat("@称号", token);
            var panel = await bot.Expect<S.UserExtraInfo>(token, p => p.OpenDialog);
            var worn = panel.Entries.Where(e => e.Active).OrderBy(e => e.Kind).Select(e => (int)e.Index).ToArray();
            int[] want = active == 0 ? [] : [10 + active, 20 + active, 30 + active];
            if (panel.Entries.Count != count || panel.Entries.Select(e => (e.Kind,e.Index)).Distinct().Count() != count ||
                !worn.SequenceEqual(want) || panel.ExtraStats[Stat.HP] != (active == 1 ? 17 : active == 2 ? 31 : 0) ||
                panel.FashionArmour != (active == 0 ? -1 : 1 + active * 2) ||
                panel.FashionWeapon != (active == 0 ? -1 : 2 + active * 2) || panel.FashionWing != active)
                errors.Add($"应有 {count} 组 {active}，实际 {panel.Entries.Count} 激活 {string.Join("/",worn)} 生命加成 {panel.ExtraStats[Stat.HP]} 衣武翅 {panel.FashionArmour}/{panel.FashionWeapon}/{panel.FashionWing}");
            await Task.Delay(510,token);
        }
    }
}
