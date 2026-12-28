using Server;
using Server.MirDatabase;
using Server.MirEnvir;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1565, "M2 地图编辑与设置范围校验")]
    public static async Task<string> MapEditorChecks(string root, string evidence, CancellationToken token)
    {
        string report = Path.Combine(evidence, "地图窗口");
        await using var lab = new Lab(root, report);
        await lab.Start(Lab.FirstPort, token, "storage-MapEditorChecks");
        return File.ReadAllText(Path.Combine(report, "检查.txt"));
    }

    internal static void RulesMapEditorChecks(Envir world, string report)
    {
        var map = new MapInfo { Index = 52, Title = "新区", FileName = "QaZone" };
        Envir.Edit.MapInfoList.Add(map);
        ExtraMapSafeZones.Save("QaZone|4|5|2");
        try
        {
            ExtraMapSafeZones.Save(";备注\n不存在的地图|5|4|2");
            throw new Exception("缺少地图也写进了文件");
        }
        catch (FormatException error)
        {
            Check.That(error.Message.Contains("第 2 行") && ExtraMapSafeZones.ReadText() == "QaZone|4|5|2", error.Message);
        }
        var empty = new RespawnInfo();
        var valid = new RespawnInfo { MonsterIndex = 5 };
        Check.That(!MapInfo.KeepRespawn(empty, true) && MapInfo.KeepRespawn(valid, true)
            && MapInfo.KeepRespawn(empty, false), "只清除本次新增且没有选怪的刷新点");
        Check.That(Settings.ValidTrustedAddress("127.0.0.1") && !Settings.ValidTrustedAddress("999.999.999.999") &&
            !Settings.ValidTrustedAddress("127.1") && !Settings.ValidTrustedAddress("127.0.0.1abc") &&
            Settings.MinimumResolution == 1, "地址或分辨率边界不一致");
        File.WriteAllText(Path.Combine(report, "检查.txt"), "地图资源键、原行号、刷新点、可信地址和分辨率已核对");
    }
}
