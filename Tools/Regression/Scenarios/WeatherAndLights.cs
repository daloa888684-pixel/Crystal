using S = ServerPackets;
using Server.MirEnvir;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(244, "天气整页、逐时昼夜、禁止免蜡和临时天气")]
    public static async Task<string> WeatherAndLights(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "天气与照明"));
        await lab.Start(port, token, "weather-cycle");
        string iniPath = Path.Combine(lab.NodeDirectory(port), "Configs", WeatherCycle.FileName);
        var legacy = WeatherCycle.Read((_, _, fallback) => fallback);
        var clock = new DateTime(2026, 8, 1, 0, 0, 0, DateTimeKind.Utc);
        for (int h = 0; h < 24; ++h)
        {
            var expected = (h % 12) switch { 3 => LightSetting.Dawn, >= 4 and <= 7 => LightSetting.Day,
                8 => LightSetting.Evening, _ => LightSetting.Night };
            Check.That(legacy.At(clock.AddHours(h)) == expected, "旧区昼夜循环 " + h);
        }
        using (var a = await Join(1, port, true, token, mapWeather: true))
        using (var b = await Join(2, port, true, token))
        {
            await Map(a, LightSetting.Day); await Map(b, LightSetting.Day);
            await Page(a, "@Yellow", "YELLOW");
            await Weather(a, WeatherSetting.YellowEmber);
            await b.Ping(token);
            Check.That(!b.HasBuffered<S.ScriptMapWeather>(_ => true), "旧端收到不识别的天气封包");
        }
        await lab.Stop();
        Save(true);
        await lab.Start(port, token, "resume-node");
        using (var a = await Join(1, port, false, token, mapWeather: true))
        using (var b = await Join(2, port, false, token, mapWeather: true))
        {
            Bot[] both = [a, b];
            foreach (var who in both)
            {
                await Map(who, LightSetting.Normal);
                await who.Expect<S.TimeOfDay>(token, x => x.Lights == LightSetting.Night);
            }
            await Page(a, "@Night", "N:Night"); await Page(b, "@False", "D:Night");
            await Page(a, "@Snow", "SNOW");
            foreach (var who in both)
            {
                await Weather(who, WeatherSetting.Snow);
                await Weather(who, WeatherSetting.Rain);
            }
            await Page(b, "@Purple", "PURPLE");
            foreach (var who in both) await Weather(who, WeatherSetting.PurpleLeaves);
            await Page(a, "@Bad", "BAD");
            foreach (var who in both)
            {
                await who.Ping(token);
                Check.That(!who.HasBuffered<S.ScriptMapWeather>(_ => true), "越界天气生效或超长秒数溢出");
            }
            await Page(a, "@Off", "OFF");
            foreach (var who in both) await Weather(who, WeatherSetting.None);
        }
        await lab.Stop();
        Save(false);
        await lab.Start(port, token, "resume-node");
        using var one = await Join(1, port, false, token);
        using var two = await Join(2, port, false, token, mapWeather: true);
        await Map(one, LightSetting.Day); await Map(two, LightSetting.Day);
        foreach (var who in new[] {one,two})
            await who.Expect<S.TimeOfDay>(token, p => p.Lights == LightSetting.Night);
        return "旧循环 24 小时，固定白昼图按开关跟随黑夜或保留。MAPLIGHT 正反，雪后恢复降雨、黄点、紫叶、清除、非法值、旧版和两次重启原图不变";

        void Save(bool forbid)
        {
            var ini = new InIReader(iniPath);
            ini.WriteBatch(() =>
            {
                ini.Write("Cycle", "UseSchedule", true);
                ini.Write("Cycle", "ForbidAlwaysDay", forbid);
                for (int i=0; i<24; ++i) ini.Write("Hours", WeatherCycle.Key(i), "黑夜");
            });
        }
        async Task Page(Bot bot, string key, string code)
        {
            await Task.Delay(200, token);
            await bot.Select(await OpenGuide(bot, token), key, token);
            var msg = await bot.Expect<S.Chat>(token, p => p.Message.StartsWith("QA-LIGHT:", StringComparison.Ordinal));
            Check.That(msg.Message == "QA-LIGHT:" + code, key + " " + msg.Message);
        }
        async Task Map(Bot bot, LightSetting lights)
        {
            var packet = await bot.Expect<S.MapInformation>(token);
            Check.That(packet.Lights == lights && packet.WeatherParticles == WeatherSetting.Rain, "固定地图亮度或天气不符");
        }
        async Task Weather(Bot bot, WeatherSetting expected)
        {
            var packet = await bot.Expect<S.ScriptMapWeather>(token);
            Check.That(packet.MapIndex == 1 && packet.Weather == expected, $"应收 {expected} 实收 {packet.Weather}");
        }
    }
}
