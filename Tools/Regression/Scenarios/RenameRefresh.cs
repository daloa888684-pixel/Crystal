using Server.MirDatabase;
using Server.MirEnvir;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

/// <summary>1 号和 2 号是夫妻，也是师徒。</summary>
internal sealed class RenameRefreshProfile() : ClassicGomProfile("Names")
{
    public override void World(Envir world)
    {
        CharacterInfo one = Role(world, 1, true, 40), two = Role(world, 2, false, 40);
        Role(world, 3, false, 40);
        (one.Married, two.Married) = (two.Index, one.Index);
        (one.Mentor, two.Mentor) = (two.Index, one.Index);
        one.MarriedDate = two.MarriedDate = one.MentorDate = two.MentorDate = DateTime.Now;
        world.SaveAccounts();
    }
}

internal static partial class Scenarios
{
    [Scenario(1509, "在线改名后各处马上是新名字")]
    public static async Task<string> RenameRefresh(string root, string evidence, CancellationToken token)
    {
        const string name = "甲的新名";
        await using var lab = new Lab(root, Path.Combine(evidence, "在线改名"));
        await lab.Start(Lab.FirstPort, token, "classic-gom-Names");
        using var one = await Join(1, Lab.FirstPort, false, token);
        using var two = await Join(2, Lab.FirstPort, false, token);
        using var away = await Join(3, Lab.FirstPort, false, token);

        await one.Chat("@CREATEGUILD QaGuildA", token);
        await one.Expect<S.GuildStatus>(token, packet => packet.GuildName == "QaGuildA");
        foreach (Bot member in new[] { two, away })
        {
            await member.Chat("@ALLOWGUILD", token);
            await member.Ping(token);
            await one.Send(new C.EditGuildMember { Name = member.Name }, token);
            await member.Expect<S.GuildInvite>(token);
            await member.Send(new C.GuildInvite { AcceptInvite = true }, token);
            await member.Expect<S.GuildStatus>(token, packet => packet.GuildName == "QaGuildA");
        }

        await two.Send(new C.AddFriend { Name = one.Name }, token);
        await two.Expect<S.FriendUpdate>(token, packet => packet.Friends.Count == 1);
        await one.Select(await OpenGuide(one, token), "@Pet", token);
        await one.Expect<S.Chat>(token, chat => chat.Message == "QA-OLD:带上了");
        S.ObjectMonster pet = await two.Expect<S.ObjectMonster>(token, packet => packet.Name.EndsWith("(QaRole001)"));
        foreach (Bot bot in new[] { one, two, away }) await bot.Ping(token);

        await one.Select(await OpenGuide(one, token), "@Rename", token);
        await one.Expect<S.Chat>(token, chat => chat.Message == "QA-OLD:改完 " + name);

        foreach (Bot bot in new[] { one, two })
        {
            await bot.Expect<S.ObjectName>(token, packet => packet.ObjectID == one.ObjectId && packet.Name == name);
            await bot.Expect<S.ObjectName>(token, packet => packet.ObjectID == pet.ObjectID && packet.Name.EndsWith($"({name})"));
        }
        foreach (Bot bot in new[] { one, two, away })
        {
            await bot.Expect<S.GuildMemberChange>(token, packet => packet.Status == 5 && packet.Name == name);
            await bot.Send(new C.RequestGuildInfo { Type = 1 }, token);
            var list = await bot.Expect<S.GuildMemberChange>(token, packet => packet.Status == 255);
            Check.That(list.Ranks[0].Members[0].Name == name, "行会名单还是旧名字：" + list.Ranks[0].Members[0].Name);
        }
        await two.Expect<S.FriendUpdate>(token, packet => packet.Friends.Count == 1 && packet.Friends[0].Name == name);
        await two.Expect<S.LoverUpdate>(token, packet => packet.Name == name);
        await two.Expect<S.MentorUpdate>(token, packet => packet.Name == name);

        await two.Chat($"/{name} 在吗", token);
        await one.Expect<S.Chat>(token, chat => chat.Type == ChatType.WhisperIn && chat.Message.Contains("在吗"));
        await one.Chat("/QaRole002 在", token);
        await two.Expect<S.Chat>(token, chat => chat.Type == ChatType.WhisperIn && chat.Message.StartsWith(name));
        return "本人、旁边的人、宝宝、行会名单、好友、配偶、师徒和私聊都马上是新名字，不用重新登录";
    }
}
