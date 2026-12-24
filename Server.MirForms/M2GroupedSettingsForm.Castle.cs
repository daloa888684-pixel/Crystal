using Server.Database;
using Server.MirDatabase;
using Server.MirEnvir;

namespace Server;

internal sealed partial class M2GroupedSettingsForm
{
    private void AddCastlePage()
    {
        var page = Page("城堡参数", "在原攻城设置中编辑城堡地图、开战周期与城防。");
        var castle = new ComboBox { Name = "CastleSelection", DropDownStyle = ComboBoxStyle.DropDownList };
        DatabaseEditorText.Format<ConquestInfo>(castle, value => value.Name);
        var map = CastleValue("CastleMaps");
        var area = CastleValue("CastleArea");
        var hours = CastleValue("CastleHours");
        var mode = CastleValue("CastleMode");
        var gateCost = CastleValue("CastleGateCost");
        var wallCost = CastleValue("CastleWallCost");
        var archerCost = CastleValue("CastleArcherCost");

        string MapName(int index)
        {
            var info = SMain.EditEnvir.MapInfoList.Find(mapInfo => mapInfo.Index == index);
            return info == null ? $"地图编号 {index}" : DatabaseEditorText.Map(info);
        }

        void ShowCastle()
        {
            if (castle.SelectedItem is not ConquestInfo selected)
            {
                map.Text = area.Text = hours.Text = mode.Text = gateCost.Text = wallCost.Text = archerCost.Text = "暂无城堡";
                return;
            }
            map.Text = $"{MapName(selected.MapIndex)} / {MapName(selected.PalaceIndex)}";
            area.Text = selected.FullMap ? "整张地图" : $"中心 {selected.Location.X}, {selected.Location.Y} · 范围 {selected.Size}";
            var days = new[]
            {
                (selected.Monday, "一"), (selected.Tuesday, "二"), (selected.Wednesday, "三"),
                (selected.Thursday, "四"), (selected.Friday, "五"), (selected.Saturday, "六"), (selected.Sunday, "日")
            };
            string scheduled = string.Join("、", days.Where(day => day.Item1).Select(day => "周" + day.Item2));
            string time = $"{selected.StartHour:00}:00 · {selected.WarLength} 分钟";
            hours.Text = scheduled.Length == 0 ? time : scheduled + " " + time;
            mode.Text = $"{ConquestInfoForm.WarTypeTitle(selected.Type)} / {ConquestInfoForm.WarModeTitle(selected.Game)}";
            gateCost.Text = CastleRepairCost(selected.ConquestGates.Select(gate => (long)gate.RepairCost));
            wallCost.Text = CastleRepairCost(selected.ConquestWalls.Select(wall => (long)wall.RepairCost));
            archerCost.Text = CastleRepairCost(selected.ConquestGuards.Select(guard => (long)guard.RepairCost));
        }

        void RefreshCastles()
        {
            int? previous = (castle.SelectedItem as ConquestInfo)?.Index;
            var castles = SMain.EditEnvir.ConquestInfoList.ToArray();
            castle.Items.Clear();
            castle.Items.AddRange(castles.Cast<object>().ToArray());
            if (castle.Items.Count > 0)
                castle.SelectedIndex = Math.Max(0, Array.FindIndex(castles, item => item.Index == previous));
            ShowCastle();
        }

        var conquestSettings = new Button { Name = "CastleSettings", Text = "打开攻城配置", AutoSize = true };
        conquestSettings.Click += (_, _) =>
        {
            using var form = new ConquestInfoForm();
            form.ShowDialog(this);
            RefreshCastles();
        };
        var guildSettings = Open("打开行会规则", () => new GuildInfoForm());
        M2OptionLayout.ArrangePage(page,
            [M2OptionLayout.Group("城堡与地图", ("城堡", castle), ("主地图 / 皇宫", map), ("攻城区域", area))],
            [
                M2OptionLayout.Group("开战安排", ("开始时间和时长", hours), ("开战类型 / 模式", mode)),
                M2OptionLayout.Group("城防维护", ("城门修复", gateCost), ("城墙修复", wallCost), ("卫兵修复", archerCost))
            ],
            [M2OptionLayout.Group("配置入口", (null, conquestSettings), (null, guildSettings)),
             UnavailableGroup("金币上限", "城内资金上限", "一日收入上限")]);
        castle.SelectedIndexChanged += (_, _) => ShowCastle();
        page.Enter += (_, _) => RefreshCastles();
    }

    private static Label CastleValue(string name) => new() { Name = name, AutoSize = true };
    private static string CastleRepairCost(IEnumerable<long> costs)
    {
        var values = costs.Distinct().Order().ToArray();
        return values.Length == 0 ? "未配置" : string.Join("、", values.Select(cost => $"{cost:N0} 金币"));
    }
}
