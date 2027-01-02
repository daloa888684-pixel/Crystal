// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing;
using System.Text.RegularExpressions;
using Server.MirDatabase;
using Server.MirEnvir;
using S = ServerPackets;

namespace Regression;

internal sealed class CastleApplicantListFixture : FixtureProfile
{
    public override string Name => "castle-applicant-list";

    public override void World(Envir world)
    {
        var map = world.MapInfoList[0];
        world.ConquestIndex++;
        world.ConquestInfoList.Add(new ConquestInfo
        {
            Index = world.ConquestIndex, Name = "样例城堡", MapIndex = map.Index, PalaceIndex = map.Index,
            Location = new Point(16, 15), Size = 10, WarLength = 10, StartHour = (byte)((DateTime.Now.Hour + 3) % 24),
            Monday = true, Tuesday = true, Wednesday = true, Thursday = true, Friday = true, Saturday = true, Sunday = true,
        });
        for (int i = 1; i <= 3; i++) Role(world, i, true, 40);
        world.SaveAccounts();
    }

    public override void Scripts() => GuideScript("""
        [@main]
        #SAY
        <已报名/@Read>
        <城堡常规登记/@Native>
        <脚本登记/@Script>

        [@Read]
        #SAY
        QA-WAR:<$LISTOFWAR>

        [@Native]
        #ACT
        SCHEDULECONQUEST 1
        LOCALMESSAGE "QA-WAR:已登记" System

        [@Script]
        #ACT
        ADDTOCASTLEWARLIST 样例城堡 SELF 3
        LOCALMESSAGE "QA-WAR:已登记" System
        """);
}

internal static partial class Scenarios
{
    [Scenario(1669, "对话显示当前城堡已登记的行会")]
    public static async Task<string> CastleApplicantList(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "攻城申请展示"));
        const int port = Lab.FirstPort;
        await lab.Start(port, token, "castle-applicant-list");
        string saved;
        using (var first = await Join(1, port, false, token))
        using (var second = await Join(2, port, false, token))
        using (var reader = await Join(3, port, false, token))
        {
            Check.That((await Read(reader)).Contains("当前没有待开战的行会"), "空报名显示不符");
            await Form(first, "QaApplyOne");
            await Form(second, "QaApplyTwo");
            await Register(first, "@Native");
            await Register(second, "@Script");
            await Register(first, "@Script");
            uint gold = reader.Gold, credit = reader.Credit;
            var bag = reader.Bag.Keys.Order().ToArray();
            saved = await Read(reader);
            Check.That(Regex.Matches(saved, "QaApplyOne").Count == 1 && Regex.Matches(saved, "QaApplyTwo").Count == 1 &&
                Regex.Matches(saved, @"\d{4}年\d{1,2}月\d{1,2}日").Count == 2,
                "重复登记未去重或两类登记日期没有分开");
            Check.That(saved == await Read(reader) && reader.Gold == gold && reader.Credit == credit &&
                bag.SequenceEqual(reader.Bag.Keys.Order()), "重复查看改变了名单或读者钱物");
        }
        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using var reopened = await Join(3, port, false, token);
        Check.That(saved == await Read(reopened), "停开后城堡登记展示不一致");
        return "空名单、两种实际登记、同会去重和日期、重登一致，反复查看不收钱物";

        async Task Form(Bot bot, string guild)
        {
            await bot.Chat("@CREATEGUILD " + guild, token);
            await bot.Expect<S.GuildStatus>(token, status => status.GuildName == guild);
        }

        async Task Register(Bot bot, string page)
        {
            await Task.Delay(400, token);
            await ScriptMessage(bot, await OpenGuide(bot, token), page, "QA-WAR:已登记", token);
        }

        async Task<string> Read(Bot bot)
        {
            await Task.Delay(400, token);
            await bot.Select(await OpenGuide(bot, token), "@Read", token);
            var response = await bot.Expect<S.NPCResponse>(token, packet =>
                packet.Page.Any(line => line.Contains("QA-WAR:", StringComparison.Ordinal)));
            return string.Join("|", response.Page);
        }
    }
}
