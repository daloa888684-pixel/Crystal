using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1401, "删除角色以后的选人界面")]
    public static async Task<string> AccountRoles(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "选人界面"));
        await lab.Start(port, token);

        using (var bot = new Bot())
        {
            await bot.Open(port, token);
            await bot.Send(new C.NewAccount { AccountID = "QaAccount001", Password = Lab.Password, UserName = "Regression",
                SecretQuestion = "Fixture", SecretAnswer = "Fixture", BirthDate = new DateTime(2000, 1, 1),
                EMailAddress = "regression@example.invalid" }, token);
            await bot.Expect<S.NewAccount>(token, reply => reply.Result == 8);
            await bot.Send(new C.Login { AccountID = "QaAccount001", Password = Lab.Password }, token);
            await bot.Expect<S.LoginSuccess>(token);
            int first = await Create("QaRole001"), second = await Create("QaRole002");

            await bot.Send(new C.DeleteCharacter { CharacterIndex = first }, token);
            await bot.Expect<S.DeleteCharacterSuccess>(token, reply => reply.CharacterIndex == first);

            await bot.Send(new C.StartGame { CharacterIndex = first }, token);
            await bot.Ping(token);
            Check.That(bot.HasBuffered<S.StartGame>(reply => reply.Result == 2) && !bot.HasBuffered<S.UserInformation>(_ => true),
                "删除的角色没有被拒绝");
            await bot.Send(new C.DeleteCharacter { CharacterIndex = first }, token);
            await bot.Ping(token);
            Check.That(bot.HasBuffered<S.DeleteCharacter>(reply => reply.Result == 1) &&
                !bot.HasBuffered<S.DeleteCharacterSuccess>(_ => true), "删除的角色又删了一次");

            await bot.Send(new C.StartGame { CharacterIndex = second }, token);
            var entered = await bot.Expect<S.UserInformation>(token);
            Check.That(entered.Name == "QaRole002", "没删的角色进不去");

            async Task<int> Create(string name)
            {
                await bot.Send(new C.NewCharacter { Name = name, Class = MirClass.Warrior }, token);
                return (await bot.Expect<S.NewCharacterSuccess>(token)).CharInfo.Index;
            }
        }

        using var again = new Bot();
        await again.Open(port, token);
        await again.Send(new C.Login { AccountID = "QaAccount001", Password = Lab.Password }, token);
        var login = await again.Expect<S.LoginSuccess>(token);
        Check.That(login.Characters.Single().Name == "QaRole002", "重新登录后的角色列表不符");
        return "删除后不能再进、不能再删，另一个角色照常进图，重新登录只列出没删的";
    }
}
