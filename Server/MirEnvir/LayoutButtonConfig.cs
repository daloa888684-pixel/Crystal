using System.Text;

namespace Server.MirEnvir;

/// <summary>
/// 界面布局文件里加的预留按钮（claude/gom-ui-parity）。按钮画在哪、什么样是客户端的事，
/// 这里只管哪些位置点了算数，以及触发 QFunction / 默认脚本的哪一页。页名和 GOM 一样，买来的脚本不用改。
/// </summary>
internal static class LayoutButtonConfig
{
    private const string Section = "LayoutButtons";
    public static string IniPath => Path.Combine(Settings.ConfigPath, "LayoutButtons.ini");

    private static readonly (GomPanel Panel, string Key, string Name, string Page, int Most)[] Panels =
    [
        (GomPanel.BottomLeft, "BottomLeft", "底栏左边", "ButtonCustomLeftClick", 5),
        (GomPanel.BottomRight, "BottomRight", "底栏右边", "ButtonCustomClick", 5),
        (GomPanel.Bag, "Bag", "背包", "ItemBagButtonClick", 5),
        (GomPanel.Character, "Character", "自己的人物框", "StateWindowsButtonClick", 3),
        (GomPanel.Inspect, "Inspect", "查看别人的人物框", "UserStateButtonClick", 3),
        (GomPanel.MiniMap, "MiniMap", "小地图", "MinMapCustomButtonClick", 14),
    ];

    private static Dictionary<GomPanel, int> _open = new();
    private static bool _reported;

    /// <summary>默认脚本要认的页名。</summary>
    public static IEnumerable<string> PageNames => Panels.SelectMany(p => Enumerable.Range(1, p.Most).Select(i => PageName(p.Panel, i)));

    /// <summary>GOM 的底栏第一个按钮不带数字，其余从 2 数起；别的窗口从 1 数起。</summary>
    public static string PageName(GomPanel panel, int slot)
    {
        var row = Panels.FirstOrDefault(p => p.Panel == panel);
        if (row.Page == null || slot < 1 || slot > row.Most) return null;
        return panel is GomPanel.BottomLeft or GomPanel.BottomRight && slot == 1 ? row.Page : row.Page + slot;
    }

    public static bool IsOpen(GomPanel panel, int slot)
    {
        if (_open.TryGetValue(panel, out int count) && slot >= 1 && slot <= count) return true;
        if (!_reported && PageName(panel, slot) != null)
        {
            _reported = true;
            MessageQueue.Instance.Enqueue($"有人点了界面上的预留按钮，但这里没放开。要用就把 {IniPath} 里的 Enabled 改成 True，再看这一组的数量。");
        }
        return false;
    }

    public static void Load()
    {
        var open = new Dictionary<GomPanel, int>();
        try
        {
            if (!File.Exists(IniPath)) File.WriteAllText(IniPath, Default(), new UTF8Encoding(false));
            var ini = new InIReader(IniPath);
            if (ini.ReadBoolean(Section, "Enabled", false))
                foreach (var (panel, key, _, _, most) in Panels)
                {
                    int count = ini.ReadInt32(Section, key, Usual(panel, most));
                    if (count < 0 || count > most)
                    {
                        count = Usual(panel, most);
                        ConfigReport.Bad(IniPath, Section, key, $"需要填 0 到 {most} 的整数", count);
                    }
                    open[panel] = count;
                }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            MessageQueue.Instance.Enqueue($"配置报错｜{IniPath}｜读不出来，预留按钮先全部关着：{error.Message}");
        }
        _open = open;
        _reported = false;
    }

    private static int Usual(GomPanel panel, int most) => panel == GomPanel.Bag ? 0 : most;

    private static string Default()
    {
        var text = new StringBuilder("; 界面布局文件里加的预留按钮，点了触发 QFunction 或默认脚本里对应的页\r\n" +
            "; Enabled 改成 True 才算数。数字是这一组放开几个，0 是整组不放\r\n" +
            $"[{Section}]\r\nEnabled=False\r\n");
        foreach (var (panel, key, name, _, most) in Panels)
            text.Append($"; {name}，页名 [@{PageName(panel, 1)}] 到 [@{PageName(panel, most)}]，最多 {most} 个" +
                (panel == GomPanel.Bag ? "。默认 0：有的老脚本只给够条件的人显示背包按钮，放开以后谁都能点，脚本里要自己查条件" : "") +
                $"\r\n{key}={Usual(panel, most)}\r\n");
        return text.ToString();
    }
}
