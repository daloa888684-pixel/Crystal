using System.Globalization;
using Server.MirObjects;

namespace Server.MirEnvir;

/// <summary>按模板着色，不写进单件属性。物品重新编号后不能把颜色串给另一件。</summary>
internal static class ItemNameColors
{
    private static volatile Dictionary<int, int> _colors = new();

    public static int Resolve(UserItem item, int instance) =>
        instance != 0 ? instance : item?.Info == null ? 0 : _colors.GetValueOrDefault(item.Info.Index);

    internal static void Load(Envir world)
    {
        string path = Path.Combine(Settings.ConfigPath, "ItemNameColors.txt");
        var selected = new Dictionary<int, int>();
        int line = 0;
        try
        {
            if (File.Exists(path))
                foreach (string raw in File.ReadLines(path))
                {
                    line++;
                    string text = raw.Trim();
                    if (text.Length == 0 || text.StartsWith(';') || text.StartsWith('#')) continue;
                    var fields = text.Split('\t', StringSplitOptions.TrimEntries);
                    if (fields.Length != 3 || !int.TryParse(fields[0], NumberStyles.None, CultureInfo.InvariantCulture, out int id))
                        Error("按编号、物品名、调色板编号写三列，用制表符隔开");
                    else if (world.GetItemInfo(id) is not { } info || info.Name != fields[1])
                        Error($"物品编号 {id} 和名称「{fields[1]}」没有同时对上");
                    else if (!byte.TryParse(fields[2], NumberStyles.None, CultureInfo.InvariantCulture, out byte index) ||
                             index == 0 || NpcLayout.ParseColour(fields[2]) is not { } color)
                        Error("颜色编号必须为 1 到 255 的整数");
                    else if (!selected.TryAdd(id, color.ToArgb()))
                        Error($"物品 {id}「{info.Name}」重复指定颜色，只用第一次设置");
                }
            _colors = selected;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _colors = new();
            Error("读取失败，使用默认颜色。" + ex.Message);
        }

        void Error(string why) => MessageQueue.Instance.Enqueue($"物品名字颜色：{path} 第 {line} 行，{why}");
    }
}
