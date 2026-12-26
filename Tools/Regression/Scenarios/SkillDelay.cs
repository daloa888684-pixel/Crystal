using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(240, "技能冷却、等级、修炼及清理脚本")]
    public static async Task<string> SkillDelay(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "技能脚本"));
        await lab.Start(port, token, "skill-delay");
        var errors = new List<string>();
        using (var a = await Join(1, port, true, token, roleClass: MirClass.Wizard))
        using (var b = await Join(2, port, true, token))
        {
            foreach (var bot in new[] { a,b })
            {
                foreach (var (id, spell) in new[] { (57, Spell.FireBall), (58, Spell.Fencing) })
                {
                    await bot.Use(bot.Bag.Values.Single(i => i.ItemIndex == id).UniqueID, token);
                    await bot.Expect<S.NewMagic>(token, p => p.Magic.Spell == spell);
                    await Task.Delay(680, token);
                }
                await Page(bot, "@Read", "R:4:0:4:0");
            }
            await Page(a,"@Reduce","DEC");
            await Delay(a,2300); await Delay(a,300); await Delay(a,1300);
            await Page(a,"@Read","R:2:2:4:0");
            await Page(a,"@Cooldown","CLEAR");
            await Delay(a,0);
            await Delay(a,1300);
            await Page(a,"@Train","TRAIN");
            await Train(a,1,0); await Train(a,1,300); await Train(a,1,299);
            await Delay(a,0);
            await Page(a,"@Wrong","INVALID");
            if (a.HasBuffered<S.MagicDelay>(_=>true) || a.HasBuffered<S.MagicLeveled>(_=>true))
                errors.Add("错误数值或操作符仍触发修改");
            await Page(a,"@Read","R:0:2:4:0");
            await Page(b,"@Read","R:4:0:4:0");
            await Page(b,"@Train","TRAIN");
            await Train(b,1,0); await Train(b,1,300); await Train(b,1,299);
            await Delay(b,1800);
            await Page(b,"@Limits","LIMIT:0");
            await Train(b,3,0); await Train(b,3,1); await Train(b,3,65535);
            await Page(b,"@Max","MAX:0:9223372036854775");
            await Page(b,"@Extra","EXTRA");
            if (b.HasBuffered<S.RemoveMagic>(_=>true)) errors.Add("带多余参数删了技能");
            Check.That(errors.Count == 0, string.Join("；", errors));
            await Page(b,"@Down","DOWN");
            await Train(b,3,65535); await Train(b,2,0); await Train(b,2,77);
            await Page(a,"@Both","BOTH");
            await Delay(a,0);
            await a.Expect<S.MagicDelay>(token, p=>p.Spell==Spell.Fencing && p.Delay==0);
            await Page(a,"@Other","OTHER");
            await a.Expect<S.RemoveMagic>(token, p=>p.PlaceId==1);
            await Page(a,"@Read","R:0:2:0:0");
        }
        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using var one = await Join(1, port, false, token);
        using var two = await Join(2, port, false, token);
        await Page(one,"@Read","R:2:0:0:0");
        await Page(two,"@Read","R:1:0:4:0");
        await Page(two,"@Other","OTHER");
        await two.Expect<S.RemoveMagic>(token,p=>p.PlaceId==0);
        await Page(two,"@Read","R:0:0:4:0");
        await Page(two,"@All","ALL");
        await two.Expect<S.RemoveMagic>(token,p=>p.PlaceId==0);
        await Page(two,"@Read","R:0:0:0:0");
        await Page(one,"@Read","R:2:0:0:0");
        Check.That(errors.Count == 0,string.Join("；",errors));
        return "两职业真实学习，等级、修炼、冷却读回和恢复、重启、外职与全清分开。异常参数未改技能，等级递减超基础延时归零";

        async Task Page(Bot bot, string page, string expected)
        {
            await bot.Select(await OpenGuide(bot,token),page,token);
            var p = await bot.Expect<S.Chat>(token,x=>x.Message.StartsWith("QA-DELAY:", StringComparison.Ordinal));
            if (p.Message != "QA-DELAY:"+expected) errors.Add($"{bot.Name} {page} 要 {expected} 实际 {p.Message}");
            await Task.Delay(250,token);
        }

        async Task Train(Bot bot,int level,int points)
        {
            var p = await bot.Expect<S.MagicLeveled>(token,v=>v.Spell==Spell.FireBall);
            if (p.Level != level || p.Experience != points) errors.Add($"技能要 {level}/{points} 实际 {p.Level}/{p.Experience}");
        }
        async Task Delay(Bot bot,long value)
        {
            var p = await bot.Expect<S.MagicDelay>(token,v=>v.Spell==Spell.FireBall);
            if (p.Delay!=value) errors.Add($"冷却需 {value} 实际 {p.Delay}");
        }
    }
}
