using S = ServerPackets;
using K = ServerPackets.ScriptVisualKind;
using System.Drawing;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(236, "角色、屏幕和地图特效范围、清除、着色及残影")]
    public static async Task<string> ScriptVisualFlow(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "脚本特效"));
        await lab.Start(port, token, "visual-rules");
        using var a = await Join(1, port, true, token, scriptVisuals: true);
        using var b = await Join(2, port, true, token, scriptVisuals: true);
        Bot[] both = [a,b];
        await Page("@Actor","ACTOR");
        foreach (var bot in both)
        {
            var actor = await Get(bot, K.ActorEffect);
            Check.That(actor.ObjectId == a.ObjectId && actor.Location == new Point(-7, 9) && actor.Style == 3
                && actor.Library == 3 && actor.FirstFrame == 160 && actor.Frames == 15 && actor.Repeat == 2 && actor.Interval == 100,
                bot.Name + " 身体特效参数错误");
            await bot.Expect<S.ScriptRunTrail>(token, p => p.ObjectId == a.ObjectId && p.Enabled
                && p.RemainingMilliseconds is > 0 and <= 30000);
        }
        await Page("@Screen", "SCREEN");
        var screen = await Get(a, K.ScreenEffect);
        Check.That(screen.Location == new Point(380,160) && screen.FirstFrame == 162 && screen.Style == 1, "个人屏幕特效错误");
        foreach (var bot in both)
            Check.That((await Get(bot, K.ScreenEffect)).FirstFrame == 170, bot.Name + " 全服特效错误");
        await Page("@Map", "MAP");
        foreach (var bot in both)
        {
            var map = await Get(bot, K.MapEffect);
            Check.That(map.EffectId == 51 && map.Colour == 4 && map.Location == new Point(18,16) && map.Repeat == -1,
                bot.Name + " 地图特效参数错误");
        }
        var mine = await Get(a, K.MapEffect);
        Check.That(mine.EffectId == 52 && mine.FirstFrame == 168 && mine.Repeat == 3, "本人地图特效错误");
        var pos = a.Location;
        await Page("@Shake", "SHAKE");
        Check.That((await Get(a,K.Shake)).Repeat == 3, "个人震动错误");
        foreach (var bot in both)
            for (int i = 0; i < 4; i++)
            {
                var shake = await Get(bot,K.Shake);
                Check.That(shake.Value == new[] {2,3,2,1}[i] && shake.Repeat == i + 4, bot.Name + " 震动范围或参数错误");
            }
        Check.That(a.Location == pos, "震动改变实际坐标");
        await Page("@Clear", "CLEAR");
        foreach (var bot in both)
        {
            Check.That((await Get(bot, K.ClearActorEffects)).ObjectId == a.ObjectId, "清除身体特效目标错误");
            var group = await Get(bot, K.ClearMapEffects);
            var single = await Get(bot, K.ClearMapEffects);
            Check.That(group.Value == 1 && group.EffectId == 51 && single.Value == 0 && single.EffectId == 52, "地图删除范围错误");
        }
        await Get(a,K.ClearScreenEffects);
        Check.That(!b.HasBuffered<S.ScriptVisual>(_ => true), "个人显示或清除发给旁观者");
        await Page("@Colour", "COLOUR");
        foreach (var bot in both)
        {
            var colour = await Get(bot,K.BodyColour);
            Check.That(colour.ObjectId == a.ObjectId && colour.Colour == NpcLayout.Palette[254], "身体颜色不符");
            await Get(bot,K.ClearScreenEffects);
            Check.That((await Get(bot,K.BodyColour)).Colour == 0, "一秒身体颜色到期没有恢复");
        }
        await Page("@Reset","RESET");
        foreach (var bot in both)
        {
            Check.That((await Get(bot,K.BodyColour)).Colour == Color.Red.ToArgb() &&
                (await Get(bot,K.BodyColour)).Colour == 0, "英文颜色或 DEFAULT 恢复错误");
            await bot.Expect<S.ScriptRunTrail>(token, p => p.ObjectId == a.ObjectId && !p.Enabled && p.RemainingMilliseconds == 0);
        }
        await Page("@Invalid","INVALID");
        var leaked = new List<string>();
        foreach (var bot in both)
        {
            foreach (var kind in Enum.GetValues<K>())
                if (bot.HasBuffered<S.ScriptVisual>(p => p.Kind == kind)) leaked.Add(bot.Name + "/" + kind);
            if (bot.HasBuffered<S.ScriptRunTrail>(_ => true)) leaked.Add(bot.Name + "/残影");
        }
        Check.That(leaked.Count == 0, "无效次数、编号、范围或时长仍下发 " + string.Join(",", leaked));
        return "双端区分个人、附近、本图、指定图、全服和单个/整组清除，一秒颜色到期，残影启停，错误参数不触发";
        async Task<S.ScriptVisual> Get(Bot bot, K kind) =>
            await bot.Expect<S.ScriptVisual>(token, p => p.Kind == kind);
        async Task Page(string name,string key)
        {
            await a.Select(await OpenGuide(a,token),name,token);
            await a.Expect<S.Chat>(token,p => p.Message == "QA-VIS:" + key);
            await Task.WhenAll(a.Ping(token), b.Ping(token));
            await Task.Delay(220,token);
        }
    }
}
