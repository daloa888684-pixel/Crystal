using Server;
using Server.MirEnvir;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1208, "功能配置读不懂时报出行号")]
    public static Task<string> FeatureConfigReports(string root, string evidence, CancellationToken token) =>
        SettingsProbe.Check(root, evidence, "FeatureReports", 19, token);

    private static void Settings_FeatureReports(Envir world, int port, Action<string, Func<bool>> track)
    {
        string[] Messages(Action load)
        {
            var queue = MessageQueue.Instance.MessageLog;
            queue.Clear();
            load();
            return queue.Where(row => row.Contains("配置报错｜")).ToArray();
        }
        void Feature(string file, Action load, params (string Section, string Key)[] broken)
        {
            string path = Path.Combine("Configs", file);
            if (File.Exists(path)) File.Delete(path);
            track(file + " 自带的默认配置不报错", () => Messages(load).Length == 0 && File.Exists(path));
            var rows = File.ReadAllLines(path).ToList();
            var expected = new List<(int Line, string Key)>();
            foreach (var (section, key) in broken)
            {
                rows.Add($"[{section}]");
                rows.Add($"{key}=看不懂");
                expected.Add((rows.Count, key));
            }
            File.WriteAllLines(path, rows);
            track(file + " 写错的项报出行号", () =>
            {
                string[] found = Messages(load);
                return found.Length == expected.Count && expected.All(item => found.Count(row =>
                    row.Contains($"{file}｜第 {item.Line} 行｜") && row.Contains(item.Key + "｜") && !row.Contains("看不懂")) == 1);
            });
        }
        Feature("PKRules.ini", PKRules.Load, ("LevelProtection", "MinimumLevel"));
        Feature("Strengthen.ini", StrengthenSystem.Load, ("Strengthen", "Enabled"), ("Strengthen", "MaxLevel"));
        Feature("CombatPower.ini", CombatPowerSystem.Load, ("CombatPower", "Enabled"));
        Feature("NewStats.ini", NewStatSystem.Load, ("总开关", "Enabled"));
        Feature("ExtraEquip.ini", ExtraEquipConfig.Load, ("ExtraEquip", "Enabled"), ("Slot1", "Enabled"));
        Feature("BagSlots.ini", BagSlotConfig.Load, ("BagSlots", "Enabled"), ("BagSlots", "Columns"));
        Feature("MainButtons.ini", MainButtons.Load, ("MainButtons", "Enabled"));
        Feature("GomAdminRates.ini", GomAdminRates.Load, ("General", "Enabled"), ("General", "MaxRate"));
        Feature("CustomBuffs.ini", PlayerAttrSystem.Load, ("设置", "开启"), ("设置", "来源上限"));
        track("读不懂的项用默认值", () => PlayerAttrSystem.Enabled && PlayerAttrSystem.MaxSourceCount == 200 && GomAdminRates.Enabled && GomAdminRates.MaxRate == 10000);
    }
}
