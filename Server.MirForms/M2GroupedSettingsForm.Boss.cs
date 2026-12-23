namespace Server;

internal sealed partial class M2GroupedSettingsForm
{
    private void AddBossSettingsPages()
    {
        const string notice = "BossNotice.ini";
        const string timer = "BossTimer.ini";
        const string general = "General";
        const string query = "Query";
        const string format = "Format";

        IniPage("刷新公告", notice, Reload,
            ("公告开关",
            [
                Flag("开启 BOSS 公告", general, "Enabled", true),
                Flag("公告刷新", general, "SpawnNotice", true),
                Flag("公告击杀结果", general, "KillNotice", true),
                Flag("公告显示地图名", general, "ShowMap", true),
                Flag("公告显示坐标", general, "ShowCoords", true)
            ]),
            ("提示条件",
            [
                TextValue("提前提醒分钟（0 关闭）", general, "Countdown", "5,1",
                    value => !string.IsNullOrWhiteSpace(value) && value.Split([',', '，', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                        .All(part => int.TryParse(part, out int minutes) && minutes >= 0)),
                Number("开服静默时间（秒）", general, "StartupQuiet", 120, 0, int.MaxValue),
                Number("自动识别等级（0 关闭）", general, "AutoMinLevel", 0, 0, int.MaxValue)
            ]),
            ("聊天查询",
            [
                Number("最大返回条数", query, "MaxLines", 30, 1, int.MaxValue),
                Flag("查询显示坐标", query, "ShowCoords", true)
            ]));

        IniPage("倒计时查询", timer, Reload,
            ("查询入口",
            [
                Flag("开启 BOSS 倒计时", general, "Enabled", true),
                Choose("@BOSS 显示方式", query, "AtBossMode", "Window",
                    ("窗口", "Window"), ("聊天文字", "Chat"), ("窗口与文字", "Both")),
                TextValue("窗口标题", query, "Title", "BOSS 刷新时间", CompatibleIniText),
                Number("窗口最多条数", query, "MaxRows", 100, 1, 500),
                Number("刷新间隔（秒）", query, "RefreshCooldown", 2, 0, int.MaxValue)
            ]),
            ("窗口和脚本",
            [
                Flag("显示上次击杀者", query, "ShowKiller", true),
                Flag("显示上次击杀时间", query, "ShowKillTime", true),
                Flag("允许脚本查询 BOSS", "Script", "Enabled", true)
            ]));

        IniPage("公告文案", notice, Reload,
            ("消息内容",
            [
                TextValue("刷新公告", format, "Spawn", "【BOSS】{boss} 已在 {where} 刷新，勇士们快去挑战！", CompatibleIniText),
                TextValue("提前提醒", format, "Countdown", "【BOSS】{boss} 将在 {minutes} 分钟后于 {where} 刷新！", CompatibleIniText),
                TextValue("击杀公告", format, "Kill", "【BOSS】{boss} 被 {killer} 击杀于 {where}！", CompatibleIniText),
                TextValue("隐藏地点时显示", format, "HiddenPlace", "神秘之地", CompatibleIniText)
            ]),
            ("消息颜色",
            [
                Choose("刷新公告频道", format, "SpawnColour", "Announcement", Channels()),
                Choose("倒计时频道", format, "CountdownColour", "System2", Channels()),
                Choose("击杀公告频道", format, "KillColour", "Announcement", Channels())
            ]));

        var files = Page("名单与原文件", "首领名单与公告、倒计时使用同一份 BossList.txt。");
        M2OptionLayout.ArrangePage(files,
            [M2OptionLayout.Group("高级编辑入口",
                (null, Open("编辑 BOSS 名单", () => new M2FeatureFileForm("BossList.txt"))),
                (null, Open("编辑公告配置", () => new M2FeatureFileForm(notice))),
                (null, Open("编辑倒计时配置", () => new M2FeatureFileForm(timer))))]);
    }

    private static (string, string)[] Channels() =>
    [
        ("公告", "Announcement"), ("系统（红色）", "System"), ("系统（暗红色）", "System2"),
        ("提示（绿色）", "Hint"), ("喊话（黄色）", "Shout"), ("喊话（绿底）", "Shout2"),
        ("喊话（紫底）", "Shout3")
    ];

    private static bool CompatibleIniText(string value) => !string.IsNullOrWhiteSpace(value) && !value.Contains('=');
}
