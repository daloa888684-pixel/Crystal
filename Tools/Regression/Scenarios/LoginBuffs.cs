using Server.MirDatabase;
using Server.MirEnvir;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal sealed class LoginBuffProfile : FixtureProfile
{
    public override string Name => "login-buffs";
    public override void World(Envir world)
    {
        world.BuffInfoList.AddRange(BuffInfo.Load());
        for (int i = 1; i <= 2; i++)
        {
            var role = Role(world, i, i == 1, 20);
            role.Buffs.Add(new Buff(BuffType.MagicBooster) { ExpireTime = 120000, Values = [] });
            role.Buffs.Add(new Buff(BuffType.Haste) { ExpireTime = 90000, Values = [] });
        }
        world.SaveAccounts();
    }
}

internal static partial class Scenarios
{
    [Scenario(1510, "进场和重开保留角色状态及附近特效")]
    public static async Task<string> LoginBuffs(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        var rows = new List<string>();
        var early = new List<string>();
        await using var lab = new Lab(root, Path.Combine(evidence, "进场状态"));
        for (int run = 0; run < 2; run++)
        {
            await lab.Start(port, token, run == 0 ? "login-buffs" : "resume-node");
            using var first = new Bot();
            using var second = new Bot();
            await Enter(first, 1, run);
            await Enter(second, 2, run);
            CheckNearby(await second.Expect<S.ObjectPlayer>(token, p => p.ObjectID == first.ObjectId));
            CheckNearby(await first.Expect<S.ObjectPlayer>(token, p => p.ObjectID == second.ObjectId));
            await lab.Stop();
        }
        Check.That(early.Count == 0, "角色资料尚未到达就收到了 " + string.Join("、", early));
        return "两种账号各进场两次，先有角色资料，再收到状态，剩余时间和旁边角色特效均已核对";

        static void CheckNearby(S.ObjectPlayer other)
        {
            Check.That(other.Buffs.Contains(BuffType.MagicBooster) && !other.Buffs.Contains(BuffType.Haste), "旁边角色的可见状态不符");
        }

        async Task Enter(Bot bot, int index, int run)
        {
            await bot.Open(port, token);
            await bot.Send(new C.Login { AccountID = $"QaAccount{index:D3}", Password = Lab.Password }, token);
            var login = await bot.Expect<S.LoginSuccess>(token);
            await bot.Send(new C.StartGame { CharacterIndex = login.Characters.Single().Index }, token);
            await bot.Expect<S.StartGame>(token, packet => packet.Result == 4);
            await bot.Ping(token);
            bool user = false;
            var buffs = new List<ClientBuff>();
            while (bot.HasBuffered<Packet>(p => p is S.AddBuff or S.UserInformation))
            {
                var next = await bot.Expect<Packet>(token, p => p is S.AddBuff or S.UserInformation);
                if (next is S.UserInformation info)
                {
                    rows.Add($"{run}/{index} 角色资料 {info.ObjectID}");
                    user = true;
                }
                else if (next is S.AddBuff add)
                {
                    var buff = add.Buff;
                    rows.Add($"{run}/{index} 状态 {buff.ObjectID} {buff.Type} 剩余 {buff.ExpireTime}");
                    if (!user) early.Add($"{run}/{index} {buff.Type}");
                    buffs.Add(buff);
                }
            }
            File.WriteAllLines(Path.Combine(evidence, "状态顺序.txt"), rows);
            Check.That(user && bot.ObjectId > 0, "没有角色资料");
            Check.That(buffs.All(b => b.ObjectID != 0), "状态缺少对象编号");
            var mine = buffs.Where(b => b.ObjectID == bot.ObjectId).ToList();
            Check.That(mine.Single(b => b.Type == BuffType.MagicBooster).ExpireTime is > 90000 and <= 120000 &&
                mine.Single(b => b.Type == BuffType.Haste).ExpireTime is > 60000 and <= 90000, "状态或剩余时间不符");
            Check.That(mine.Any(b => b.Type == BuffType.GameMaster && b.Infinite) == (index == 1), "常驻状态不符");
        }
    }
}
