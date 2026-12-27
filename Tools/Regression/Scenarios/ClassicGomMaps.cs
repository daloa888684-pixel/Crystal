using System.Drawing;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using S = ServerPackets;

namespace Regression;

internal sealed class ClassicGomMapsProfile() : ClassicGomProfile("Maps")
{
    public override void World(Envir world)
    {
        foreach (var (name, ai) in new[] { ("QaSiege", (byte)0), ("QaStray", (byte)0), ("QaGuard", (byte)6) })
        {
            var monster = new MonsterInfo { Index = ++world.MonsterIndex, Name = name, Image = Monster.Hen, AI = ai,
                Level = 2, MoveSpeed = 300, AttackSpeed = 300, ViewRange = 7 };
            monster.Stats[Stat.HP] = 100;
            monster.Stats[Stat.MinDC] = monster.Stats[Stat.MaxDC] = 5;
            world.MonsterInfoList.Add(monster);
        }
        world.MapInfoList.Add(new MapInfo { Index = 2, FileName = "regression-locked", Title = "验收禁传", NoTeleport = true });
        world.MapIndex = 2;
        world.NPCInfoList.Add(new NPCInfo { Index = ++world.NPCIndex, MapIndex = 2, FileName = "RegressionGuide", Name = Fixture.Guide, Location = new Point(20, 18) });
        File.WriteAllText(Path.Combine(Settings.ConfigPath, "SafeZoneRewards.json"), """{"regression":{"Seconds":1,"Experience":3,"Points":0}}""");
    }

    /// <summary>x = 50 竖一道墙，y 从 45 到 75 过不去，只能绕。</summary>
    public override void Scripts()
    {
        base.Scripts();
        string path = Path.Combine(Settings.MapPath, "regression.map");
        byte[] map = File.ReadAllBytes(path);
        int height = BitConverter.ToInt16(map, 2);
        for (int y = 45; y <= 75; y++) map[52 + (50 * height + y) * 12 + 1] = 0x80;
        File.WriteAllBytes(path, map);
        File.WriteAllBytes(Path.Combine(Settings.MapPath, "regression-locked.map"), map);
    }
}

internal static partial class Scenarios
{
    [Scenario(311, "老 GOM 怪物攻城、记忆传送和在线泡经验")]
    public static async Task<string> ClassicGomMaps(string root, string evidence, CancellationToken token)
    {
        string report = Path.Combine(evidence, "老GOM地图命令"), errors;
        await using var lab = new Lab(root, report);
        await lab.Start(Lab.FirstPort, token, "classic-gom-Maps");
        using (var first = await Join(1, Lab.FirstPort, true, token))
        {
            // 开服脚本里没有玩家，也能设集合点和刷怪。
            Check.That((await Look(first))[2] == 2, "开服脚本没有刷出攻城怪");
            await ClassicGomPage(first, "@Clear", token, "清了");

            await ClassicGomPage(first, "@Siege", token, "出发");
            await ClassicGomPage(first, "@Stray", token, "散怪");
            int[] seen = await Look(first);
            Check.That(seen[0] == 0 && seen[2] == 4, "攻城怪刷出数量不对 " + string.Join(':', seen));
            for (int i = 0; i < 60 && seen[0] < 4; i++)
            {
                await Task.Delay(700, token);
                await first.Ping(token);
                seen = await Look(first);
            }
            Check.That(seen is [4, 0, 4, 0], "绕过墙走到集合点的攻城怪、留在原地的、总数、守卫旁边的散怪：" + string.Join(':', seen));
            await Task.Delay(3000, token);
            await first.Ping(token);
            Check.That((await Look(first))[0] == 4, "到了集合点又走开");
            await ClassicGomPage(first, "@Clear", token, "清了");

            await Place(first, 30, 31, token);
            string title = first.MapTitle;
            await ClassicGomPage(first, "@Tag", token, $"{title}:30:31:[]");
            await Place(first, 18, 20, token);
            await Told(first, "@Empty", "第 3 个位置还没有记录。");
            Check.That(first.Location == new Point(18, 20), "没记录的位置也传送了");
            await ClassicGomPage(first, "@Go", token, "到了");
            await first.Until(() => first.Location == new Point(30, 31), token);

            // 禁止传送的图：记不了，也传不出来，后面的动作停下。
            await ClassicGomPage(first, "@Locked", token, "进去了");
            await first.Until(() => first.MapTitle == "验收禁传", token);
            await Told(first, "@Tag", "这里不能记录位置。");
            await Told(first, "@Go", "这里不能传送。");
            Check.That(first.MapTitle == "验收禁传", "从禁止传送的地图里传走了");
            await ClassicGomPage(first, "@Unlock", token, "出来了");
            await first.Until(() => first.MapTitle == title, token);
        }
        using (var second = await Join(2, Lab.FirstPort, true, token))
        {
            // 出生在安全区。配置每秒 3 点，脚本每秒 7 点，不能两份都给。
            await Place(second, 15, 15, token);
            await Rewards(second, 3);
            await ClassicGomPage(second, "@Exp", token, "泡点");
            await Rewards(second, 7);
            await Place(second, 22, 20, token);
            await Rewards(second, null);
            await ClassicGomPage(second, "@Anywhere", token, "到处");
            await Rewards(second, 5);
            await Place(second, 15, 15, token);
            await Rewards(second, 5);
            await ClassicGomPage(second, "@Stop", token, "停了");
            await Rewards(second, 3);
            await ClassicGomPage(second, "@Anywhere", token, "到处");
            await ClassicGomPage(second, "@Bad", token, "报完");
        }
        await lab.Stop();
        errors = ClassicGomFixture.VerifyErrors(report, "ClassicGomMaps.txt");
        await lab.Start(Lab.FirstPort, token, "resume-node");
        using var again = await Join(1, Lab.FirstPort, false, token);
        await Place(again, 18, 20, token);
        await ClassicGomPage(again, "@Tagged", token, $"{again.MapTitle}:30:31");
        await ClassicGomPage(again, "@Go", token, "到了");
        await again.Until(() => again.Location == new Point(30, 31), token);
        using var resting = await Join(2, Lab.FirstPort, false, token);
        await Place(resting, 22, 20, token);
        await Rewards(resting, null);
        return "开服脚本能刷攻城怪；四只绕过整道墙到齐、不跑回去，守卫只打旁边的散怪；记忆传送重启后还在；脚本泡点和安全区泡点只给一份，下线失效；" + errors;

        async Task Told(Bot bot, string page, string text)
        {
            await Task.Delay(400, token);
            await bot.Select(await OpenGuide(bot, token), page, token);
            await bot.Expect<S.Chat>(token, chat => chat.Message == text);
            await bot.Ping(token);
            Check.That(!bot.HasBuffered<S.Chat>(chat => chat.Message.StartsWith("QA-OLD:")), page + " 没做成，后面的动作还是跑了");
        }

        async Task<int[]> Look(Bot bot) => (await ClassicGomPage(bot, "@Look", token))[0].Split(':').Select(int.Parse).ToArray();

        // 先丢掉切换那一刻的一份，再看后面三秒。
        async Task Rewards(Bot bot, uint? each)
        {
            await Task.Delay(1500, token);
            await bot.Ping(token);
            while (bot.HasBuffered<S.GainExperience>(_ => true)) await bot.Expect<S.GainExperience>(token);
            await Task.Delay(3300, token);
            await bot.Ping(token);
            var got = new List<uint>();
            while (bot.HasBuffered<S.GainExperience>(_ => true)) got.Add((await bot.Expect<S.GainExperience>(token)).Amount);
            Check.That(each == null ? got.Count == 0 : got.Count is >= 2 and <= 4 && got.All(value => value == each),
                $"{bot.Name} 三秒泡到 {string.Join(',', got)}，应每次 {each?.ToString() ?? "没有"}");
        }
    }
}
