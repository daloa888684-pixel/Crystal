using Client.MirSounds;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1506, "客户端声卡重试")]
    public static Task<string> VerifyClientSoundRetry(string root, string evidence, CancellationToken token)
    {
        var retry = new SoundRetry();
        Check.That(retry.Ready(0), "一开始就该能试");
        long now = 1000;
        var waits = new List<long>();
        for (int i = 0; i < 6; i++)
        {
            retry.Failed(now);
            long from = now;
            while (!retry.Ready(now)) now += 1000;
            waits.Add(now - from);
        }
        Check.That(waits.SequenceEqual([5000L, 10000, 20000, 40000, 60000, 60000]), $"重试间隔不对：{string.Join(",", waits)}");
        retry.Worked();
        Check.That(retry.Ready(now), "声卡好了以后还在等");
        retry.Failed(now);
        Check.That(!retry.Ready(now + 4999) && retry.Ready(now + 5000), "再坏一次应当从 5 秒重新算");
        Check.That(retry.ReportOnce("甲") && !retry.ReportOnce("甲") && retry.ReportOnce("乙"), "同一件事应当只记一次");
        return Task.FromResult("声卡停了 5 秒后再试，一直不行拉长到 1 分钟，好了重新算，日志不重复");
    }
}
