// SPDX-License-Identifier: GPL-3.0-only
namespace StatTool.Tests;

/// <summary>像用户在 Excel 里那样改表格：按表头和第一列找到格子，改完另存一份。</summary>
public sealed class Book(string path)
{
    private readonly Dictionary<string, List<Dictionary<int, string>>> _pages = Xlsx.Read(path);

    private int Column(string page, string title) => _pages[page][0].First(c => c.Value == title).Key;
    private Dictionary<int, string> Row(string page, string key) => _pages[page].Skip(1).First(r => r.GetValueOrDefault(0) == key);

    public void Set(string page, string key, string title, string value) => Row(page, key)[Column(page, title)] = value;
    public void Remove(string page, string key) => _pages[page].Remove(Row(page, key));

    /// <summary>抄一行放到最下面，再改几格。</summary>
    public void Add(string page, string like, params (string Title, string Value)[] cells)
    {
        var row = new Dictionary<int, string>(Row(page, like));
        foreach (var (title, value) in cells) row[_pages[page][0].First(c => c.Value == title).Key] = value;
        _pages[page].Add(row);
    }

    /// <summary>随便挑格子改成别的合法的值，返回改了几格。</summary>
    public int Shake(Random random, int wanted)
    {
        var done = new HashSet<(string, int, int)>();
        string[] flags = ["是 BOSS", "不死系", "能诱惑", "能挖矿", "能觉醒", "开局就有", "按等级变", "自动显形"], small = ["要求多少", "重量", "亮度", "看多远", "耗蓝", "距离"];
        for (int tries = 0; done.Count < wanted && tries < wanted * 50; tries++)
        {
            string page = new[] { "物品", "怪物", "技能", "升级经验" }[random.Next(4)];
            int line = random.Next(1, _pages[page].Count), column = _pages[page][0].Keys.ElementAt(random.Next(1, _pages[page][0].Count));
            string title = _pages[page][0][column], old = _pages[page][line].GetValueOrDefault(column) ?? "", value;
            if (page == "怪物" && title.EndsWith("上限")) continue; // 随便改容易比下限还小，那样会被拦下来，另外测
            if (title is Tables.Inner or Tables.Shown || !done.Add((page, line, column))) continue;
            if (flags.Contains(title)) value = old == "是" ? "否" : "是";
            else if (title == "类型") value = old == "药水" ? "卷轴" : "药水";
            else if (title == "品质") value = old == "神话" ? "稀有" : "神话";
            else if (title == "职业") value = old == "战士、道士" ? "全职业" : "战士、道士";
            else if (title is "绑定") value = old == "死亡不掉、英雄不能用" ? "无" : "死亡不掉、英雄不能用";
            else if (title is "说明文字" or "爆率文件") value = "随便写的 " + random.Next();
            else if (title is "伤害倍数" or "每级加倍数") value = (random.Next(1, 900) / 100.0).ToString(System.Globalization.CultureInfo.InvariantCulture);
            else if (small.Contains(title)) value = random.Next(1, 256).ToString();
            else if (title is "攻击上限" or "防御上限" or "生命" or "幸运" or "吸血%" or "切割" or "价格" or "经验" || page == "升级经验") value = random.Next(1, 60000).ToString();
            else { done.Remove((page, line, column)); continue; }
            if (value == old) { done.Remove((page, line, column)); continue; }
            _pages[page][line][column] = value;
        }
        return done.Count;
    }

    public string Save(string name) { string to = Path.Combine(Path.GetDirectoryName(path)!, name); SaveTo(to); return to; }

    public void SaveTo(string to)
    {
        var sheets = new List<Sheet>();
        foreach (var (name, rows) in _pages)
        {
            var sheet = new Sheet(name);
            foreach (var row in rows) sheet.Rows.Add([.. Enumerable.Range(0, row.Count == 0 ? 1 : row.Keys.Max() + 1).Select(i => (object?)row.GetValueOrDefault(i))]);
            sheets.Add(sheet);
        }
        Xlsx.Write(to, sheets);
    }
}
