using Client;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1503, "客户端物品锁")]
    public static Task<string> VerifyClientItemLock(string root, string evidence, CancellationToken token)
    {
        var cell = new ItemCellLock();
        Check.That(!cell.On && !cell.Expired(long.MaxValue), "没锁的格子不该到时间");

        cell.Wait(1000);
        Check.That(cell.On && !cell.Expired(5999) && cell.Expired(6000), "等回话的锁应当过 5 秒才到时间");
        cell.Wait(4000);
        Check.That(!cell.Expired(6000) && cell.Expired(9000), "再次锁上应当重新计时");

        cell.Hold();
        Check.That(cell.On && !cell.Expired(long.MaxValue), "放在窗口里的锁不该自己解开");
        cell.Wait(0);
        Check.That(cell.Expired(5000), "从窗口里拿出来再等回话，应当重新计时");

        cell.Release();
        Check.That(!cell.On && !cell.Expired(long.MaxValue), "解开以后还锁着");
        return Task.FromResult("等回话的锁 5 秒到时间，放在窗口里的锁不计时，解开和重新锁上都对");
    }
}
