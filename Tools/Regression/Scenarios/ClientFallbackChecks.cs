using Client.MirObjects;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1505, "客户端缺动作和缓存")]
    public static Task<string> VerifyClientFallback(string root, string evidence, CancellationToken token)
    {
        var reports = new List<string>();
        var full = new Dictionary<MirAction, string> { [MirAction.Standing] = "站", [MirAction.Attack1] = "打", [MirAction.Die] = null };
        Check.That(FrameFallback.Pick(full, MirAction.Attack1, "甲", reports.Add) == "打" && reports.Count == 0, "有的动作不该换");
        Check.That(FrameFallback.Pick(full, MirAction.Attack2, "甲", reports.Add) == "打", "缺第二种攻击，应当用第一种");
        Check.That(FrameFallback.Pick(full, MirAction.Attack2, "甲", reports.Add) == "打" && reports.Count == 1, "同一个缺的动作只记一次");
        Check.That(FrameFallback.Pick(full, MirAction.Walking, "甲", reports.Add) == "站" &&
                   FrameFallback.Pick(full, MirAction.Die, "甲", reports.Add) == "站" && reports.Count == 3, "缺走路或倒下，应当先站着");
        var odd = new Dictionary<MirAction, string> { [MirAction.Harvest] = "挖" };
        Check.That(FrameFallback.Pick(odd, MirAction.Standing, "乙", reports.Add) == "挖", "连站立都没有时，应当用剩下的那个");
        Check.That(FrameFallback.Pick(new Dictionary<MirAction, string>(), MirAction.Standing, "丙", reports.Add) == null &&
                   FrameFallback.Pick<string>(null, MirAction.Standing, "丙", null) == null, "一个动作都没有，应当不画");
        var sets = new List<int> { 1, 2, 3 };
        Check.That(FrameFallback.At(sets, 1) == 2 && FrameFallback.At(sets, 7) == 3 && FrameFallback.At(sets, -1) == 1, "超出份数时没有夹住");

        var released = new List<string>();
        var cache = new TimedCache<int, string>(30000, released.Add);
        cache.Set(1, 0, "常用");
        cache.Set(2, 0, "用过一次");
        for (long now = 0; now <= 60000; now += 1000) Check.That(cache.TryGet(1, now, out string kept) && kept == "常用", "一直在用的被放掉了");
        Check.That(cache.Count == 1 && released.SequenceEqual(["用过一次"]), "没人用的没有放掉");
        cache.Clear();
        Check.That(cache.Count == 0 && released.Count == 2 && !cache.TryGet(1, 60000, out _), "清空以后还留着");
        return Task.FromResult("缺动作按攻击、站立、剩下的依次代替，同一处只记一次；没人用的名字 30 秒后放掉，在用的留着");
    }
}
