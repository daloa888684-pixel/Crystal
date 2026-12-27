using System.Runtime.CompilerServices;
using Server;
using Server.MirEnvir;
using Server.MirObjects;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1201, "掉落留地时间的范围检查")]
    public static Task<string> GroundItemDuration(string root, string evidence, CancellationToken token) =>
        SettingsProbe.Check(root, evidence, "GroundItems", 13, token);

    private static void Settings_GroundItems(Envir world, int port, Action<string, Func<bool>> track)
    {
        var dropper = (ItemObject)RuntimeHelpers.GetUninitializedObject(typeof(ItemObject));
        UserItem Item() => TestItem();
        long Stay(ItemObject item) => item.ExpireTime - Envir.Main.Time;

        foreach (int minutes in new[] { 1, 30, 43200, 525600 })
        {
            long wanted = minutes * 60_000L;
            Settings.ItemTimeOut = minutes;
            Settings.PlayerDiedItemTimeOut = minutes;
            track($"物品留地 {minutes} 分钟", () => Stay(new ItemObject(dropper, Item())) == wanted &&
                Stay(new ItemObject(dropper, Item(), System.Drawing.Point.Empty)) == wanted);
            track($"金币留地 {minutes} 分钟", () => Stay(new ItemObject(dropper, 5u)) == wanted &&
                Stay(new ItemObject(dropper, 5u, System.Drawing.Point.Empty)) == wanted);
            track($"死亡掉落留地 {minutes} 分钟", () => Stay(new ItemObject(dropper, Item(), true)) == wanted);
        }

        Settings.ItemTimeOut = 30;
        Settings.PlayerDiedItemTimeOut = 120;
        string[] reports = SettingsProbe.Reload("Game", ("ItemTimeOut", "0"), ("PlayerDiedItemTimeOut", "-7"));
        track("无效配置回到默认值并报行号", () => Settings.ItemTimeOut == 30 && Settings.PlayerDiedItemTimeOut == 120 &&
            reports.Count(row => row.Contains("ItemTimeOut") && row.Contains("第 ")) == 2);
    }
}
