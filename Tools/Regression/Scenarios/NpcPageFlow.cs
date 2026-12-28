using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    /// <summary>先按现成的底板开一次，停服后换上本场景自己的脚本再开，不用改共用的底板。</summary>
    private static async Task StartWithScripts(Lab lab, string profile, CancellationToken token, Action<string> prepare)
    {
        await lab.Start(Lab.FirstPort, token, profile);
        await lab.Stop();
        prepare(lab.NodeDirectory(Lab.FirstPort));
        await lab.Start(Lab.FirstPort, token, "resume-node");
    }

    private static void WriteNpc(string node, string name, string script) =>
        File.WriteAllText(Path.Combine(node, "Envir", "NPCs", name + ".txt"), script);

    [Scenario(1001, "NPC 对话连续打开")]
    public static async Task<string> NpcPageFlow(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "对话"));
        await StartWithScripts(lab, "main", token, node =>
        {
            WriteNpc(node, "RegressionGuide", """
                [@Main]
                #SAY
                首页内容
                <页内/@Again>
                <循环/@Loop>
                <出怪/@Mob>
                #IF
                #ACT
                BREAK

                [@Again]
                #SAY
                第二页内容
                #ACT
                BREAK

                [@Loop]
                #ACT
                MOV U71 0
                LOOPGOTO @Turn 4
                LOCALMESSAGE "QA-TURNS:<$STR(U71)>" System
                #SAY
                循环完成

                [@Turn]
                #ACT
                INC U71 1
                BREAK

                [@Mob]
                #ACT
                PARAM1 regression 1
                PARAM2 20
                PARAM3 15
                MONGEN RegressionHen 3
                #SAY
                出怪完成
                """);
            WriteNpc(node, Settings.MonsterNPCFilename, """
                [@_SPAWN(RegressionHen)]
                #ACT
                GLOBALMESSAGE "QA-SPAWN" System
                BREAK
                """);
        });
        using var first = await Join(1, Lab.FirstPort, true, token);
        using var second = await Join(2, Lab.FirstPort, true, token);
        await first.Until(() => first.Npcs.Values.Any(npc => npc.Name == Fixture.Guide), token);
        await second.Until(() => second.Npcs.Values.Any(npc => npc.Name == Fixture.Guide), token);
        uint npc = first.Npcs.Values.Single(x => x.Name == Fixture.Guide).ObjectID;

        // 三次都是同一个人，再两个人轮流。每一次都要看到字。
        foreach (Bot bot in new[] { first, first, first, second, first, second })
        {
            await bot.Call(npc, token);
            await Page(bot, "首页内容");
            await bot.Select(npc, "@Again", token);
            await Page(bot, "第二页内容");
        }

        await first.Call(npc, token);
        await Page(first, "首页内容");
        await first.Select(npc, "@Loop", token);
        var turns = await first.Expect<S.Chat>(token, chat => chat.Message.StartsWith("QA-TURNS:", StringComparison.Ordinal));
        Check.That(turns.Message == "QA-TURNS:4", $"循环 4 次，实际 {turns.Message}");
        await Page(first, "循环完成");

        await first.Call(npc, token);
        await Page(first, "首页内容");
        while (second.HasBuffered<S.Chat>(IsSpawn)) await second.Expect<S.Chat>(token, IsSpawn);
        await first.Select(npc, "@Mob", token);
        await Page(first, "出怪完成");
        for (int i = 0; i < 3; i++) await second.Expect<S.Chat>(token, IsSpawn);
        await first.Ping(token);
        await second.Ping(token);
        return "同一个人连开三次、两个人轮流开，每次都有内容；循环页每圈都跑；连出三只怪，每只的页都跑";

        static bool IsSpawn(S.Chat chat) => chat.Message.Contains("QA-SPAWN", StringComparison.Ordinal);
        async Task Page(Bot bot, string text)
        {
            var page = await bot.Expect<S.NPCResponse>(token);
            Check.That(page.Page.Any(line => line.Contains(text, StringComparison.Ordinal)),
                $"{bot.Name} 应看到「{text}」，实际 {page.Page.Count} 行：{string.Join("/", page.Page)}");
        }
    }

    [Scenario(1002, "整队传送")]
    public static async Task<string> NpcGroupTravel(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "整队"));
        await StartWithScripts(lab, "et-routes", token, node =>
        {
            WriteNpc(node, "RegressionGuide", """
                [@Main]
                #SAY
                首页内容
                <整队/@Team>

                [@Team]
                #ACT
                GROUPTELEPORT regression-route 10 10
                #SAY
                已出发
                """);
            SoloMap(Path.Combine(node, "Server.MirDB"), "regression-route");
        });
        var team = new List<Bot>();
        try
        {
            for (int i = 1; i <= 3; i++) team.Add(await Join(i, Lab.FirstPort, true, token));
            foreach (Bot bot in team) await bot.Send(new C.SwitchGroup { AllowGroup = true }, token);
            foreach (Bot bot in team.Skip(1))
            {
                await bot.Expect<S.SwitchGroup>(token, reply => reply.AllowGroup);
                await Task.Delay(TimeSpan.FromSeconds(3), token); // 邀请有间隔
                await team[0].Send(new C.AddMember { Name = bot.Name }, token);
                await bot.Expect<S.GroupInvite>(token, invite => invite.Name == team[0].Name);
                await bot.Send(new C.GroupInvite { AcceptInvite = true }, token);
                await team[0].Expect<S.AddMember>(token, member => member.Name == bot.Name);
            }
            uint npc = await OpenGuide(team[0], token);
            await team[0].Select(npc, "@Team", token);
            foreach (Bot bot in team)
                await bot.Expect<S.MapChanged>(token, map => map.FileName == "regression-route");
            await team[0].Expect<S.NPCResponse>(token, page => page.Page.Any(line => line.Contains("已出发")));
            foreach (Bot bot in team) await bot.Ping(token);
        }
        finally { foreach (Bot bot in team) bot.Dispose(); }
        return "三个人一起到了目的地，队长的对话照常往下走，三个人都还在线";
    }

    /// <summary>把世界库里的一张图改成单人图。这个开关占一个字节，改完长度不变。</summary>
    private static void SoloMap(string file, string name)
    {
        Envir.LoadVersion = Envir.Version;
        Envir.LoadCustomVersion = Envir.CustomVersion;
        byte[] data = File.ReadAllBytes(file);
        byte[] mark = [(byte)name.Length, .. System.Text.Encoding.UTF8.GetBytes(name)];
        int start = data.AsSpan().IndexOf(mark) - 4;
        Check.That(start >= 0, $"世界库里没有地图 {name}");
        using var source = new MemoryStream(data);
        source.Position = start;
        var map = new MapInfo(new BinaryReader(source));
        int length = (int)source.Position - start;
        map.NoGroup = true;
        using var changed = new MemoryStream();
        map.Save(new BinaryWriter(changed));
        Check.That(map.FileName == name && changed.Length == length, $"地图 {name} 改完长度变了");
        changed.ToArray().CopyTo(data, start);
        File.WriteAllBytes(file, data);
    }
}
