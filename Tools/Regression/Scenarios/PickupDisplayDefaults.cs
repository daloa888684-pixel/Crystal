using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(150, "内挂控制二整页读取元宝、经验和音量设置")]
    public static async Task<string> PickupDisplayDefaults(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "包裹与提示"));
        await lab.Start(Lab.FirstPort, token);
        await VerifyBoth(enabled: false, create: true, x: 12, y: 96);

        await lab.Stop();
        string path = Path.Combine(lab.NodeDirectory(Lab.FirstPort), "Configs", "PickupSystem.ini");
        var ini = new InIReader(path);
        ini.WriteBatch(() =>
        {
            ini.Write("Display", "ShowCreditOverlay", true);
            ini.Write("Display", "CreditOverlayX", 275);
            ini.Write("Display", "CreditOverlayY", 163);
            ini.Write("Display", "ExperienceInChat", true);
            ini.Write("Display", "LockVolumeControls", true);
        });

        await lab.Start(Lab.FirstPort, token, "resume-node");
        await VerifyBoth(enabled: true, create: false, x: 275, y: 163);

        return "双端验证旧配置关闭、默认坐标和保存重启后三项开关与元宝显示坐标";

        async Task VerifyBoth(bool enabled, bool create, int x, int y)
        {
            using var first = await Join(1, Lab.FirstPort, create, token);
            using var second = await Join(2, Lab.FirstPort, create, token);
            foreach (var bot in new[] { first, second })
            {
                var settings = await bot.Expect<S.ExtraEquipInfo>(token);
                var display = settings.Display;
                Check.That(display.ShowCreditOverlay == enabled && display.CreditOverlayX == x && display.CreditOverlayY == y &&
                    display.ExperienceInChat == enabled && display.LockVolumeControls == enabled,
                    "内挂控制二显示选项读回不符");
                Check.That(display.AllowMiniMapPath && display.ShowCombatPower, "旧的显示或地图选项被改写");
            }
        }
    }
}
