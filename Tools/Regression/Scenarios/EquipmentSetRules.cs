using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(149, "套装按件数和属性取最高，祈祷单独到期")]
    public static async Task<string> EquipmentSetRules(string root, string evidence, CancellationToken token)
    {
        foreach (bool highest in new[] { true, false })
        {
            string profile = highest ? "equipment-sets-highest" : "equipment-sets-stacked";
            await using var lab = new Lab(root, Path.Combine(evidence, profile));
            await lab.Start(Lab.FirstPort, token, profile);
            using var equipped = await Join(1, Lab.FirstPort, false, token, customTooltip: true);
            using var observer = await Join(2, Lab.FirstPort, false, token, customTooltip: true);
            var stats = await equipped.Expect<S.CustomItemTooltipInfo>(token, packet =>
                packet.EquipmentSetStats?[Stat.HP] == (highest ? 50 : 80));
            Check.That(stats.EquipmentSetStats[Stat.MP] == 30 && stats.EquipmentSetStats[Stat.MaxDC] == (highest ? 5 : 7),
                "套装件数或祈祷与其他套装的相同属性不符");
            await observer.Expect<S.CustomItemTooltipInfo>(token, packet => packet.EquipmentSetStats?.Count == 0);

            if (highest)
            {
                var expired = await equipped.Expect<S.CustomItemTooltipInfo>(token, packet =>
                    packet.EquipmentSetStats?[Stat.MaxDC] == 2);
                Check.That(expired.EquipmentSetStats[Stat.HP] == 50 && expired.EquipmentSetStats[Stat.MP] == 30,
                    "祈祷结束改变了其他套装属性");

                equipped.Dispose();
                await Task.Delay(500, token);
                using var relog = await Join(1, Lab.FirstPort, false, token, customTooltip: true);
                var state = await relog.Expect<S.CustomItemTooltipInfo>(token, packet =>
                    packet.EquipmentSetStats?[Stat.HP] == 50);
                Check.That(state.EquipmentSetStats[Stat.MaxDC] == 2, "重新登录刷新了已到期的祈祷");
            }
        }

        return "双端核对套装件数、同属性择优、备用叠加设置、祈祷到期和重新登录续读";
    }
}
