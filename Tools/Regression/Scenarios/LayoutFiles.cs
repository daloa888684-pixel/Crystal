using System.Drawing;
using System.Text;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(320, "窗口布局文件：写坏只丢那一项")]
    public static Task<string> LayoutFiles(string root, string evidence, CancellationToken token)
    {
        var problems = new List<(int Line, string Text)>();
        LayoutFile Read(string text)
        {
            problems.Clear();
            return LayoutFile.Parse(text.Split('\n'), (line, reason) => problems.Add((line, reason)));
        }

        var good = Read("; 说明\n[单页/关闭]   ；全角分号也行\n位置 = 368，3\n大小=随图\n图=Prguse2,360,361,362\n" +
            "[单页/Grid[*]]\n起点=11,40\n每行=10\n间距=38,34\n[单页/窗口]\n大小=402,350\n页数=2");
        Check.That(problems.Count == 0, "正确的布局被报错：" + string.Join("；", problems));
        var close = good.Find("单页/关闭");
        Check.That(close.Location == new Point(368, 3) && close.Size == null && close.Library == "Prguse2" &&
            close.Images.SequenceEqual([360, 361, 362]), "控件坐标或图号读错");
        var cells = good.Find("单页/Grid[*]");
        Check.That(cells.GridCell(0) == new Point(11, 40) && cells.GridCell(9) == new Point(353, 40) &&
            cells.GridCell(79) == new Point(353, 278), "格子排列算错");
        Check.That(good.Find("单页/窗口") is { Pages: 2, Size: { Width: 402, Height: 350 } }, "窗口段读错");
        Check.That(good.Find("没有") == null, "没写的段应为空");

        var bad = Read("乱写\n[甲]\n位置=六,7\n大小=-3,5\n图=Title\n颜色=红\n这一行没等号\n位置=1,1\n[乙\n位置=5,5\n" +
            "[丙]\n起点=9,37\n每行=0\n[丁]\n位置=60,212\n[丁]\n位置=1,1\n[戊]\n位置=99999,1\n图=Title,-1\n页数=3");
        Check.That(problems.Select(p => p.Line).SequenceEqual([1, 3, 4, 5, 6, 7, 8, 9, 13, 16, 19, 20, 21, 12]),
            "报错的行号不对：" + string.Join(",", problems.Select(p => p.Line)));
        Check.That(problems.All(p => p.Text.Any(c => c > 0x4E00)), "报错必须是中文");
        Check.That(bad.Find("甲") is { Location: null, Size: null, Images: null }, "写坏的项应当用内置值");
        Check.That(bad.Find("丙").GridOrigin == null, "格子三项不全时应当用内置值");
        Check.That(bad.Find("丁").Location == new Point(60, 212), "一段写坏影响了别的段");

        Read(string.Join('\n', Enumerable.Repeat("乱写", 500)));
        Check.That(problems.Count == 20, "错误太多时没有收住");

        Directory.CreateDirectory(evidence);
        string path = Path.Combine(evidence, "layout.txt");
        LayoutFile Load() { problems.Clear(); return LayoutFile.Load(path, (line, reason) => problems.Add((line, reason))); }
        File.WriteAllText(path, "[甲]\r\n位置=1,2\r\n", new UTF8Encoding(true));
        Check.That(Load().Find("甲").Location == new Point(1, 2) && problems.Count == 0, "带 BOM 的文件读错");
        File.WriteAllBytes(path, [0xCE, 0xBB, 0xD6, 0xC3, 0x3D, 0x31]);
        Check.That(Load() == null && problems.Single().Text.Contains("UTF-8"), "GBK 文件没有整份退回");
        File.WriteAllText(path, new string(';', LayoutFile.MaximumBytes + 1));
        Check.That(Load() == null && problems.Single().Text.Contains("256KB"), "过大的文件没有退回");
        File.Delete(path);
        Check.That(Load() == null && problems.Count == 1, "读不到文件时没有退回");
        return Task.FromResult("坐标、图号、格子排列读取正确；14 种写错只丢那一项并给出中文原因和行号；编码不对、过大、读不到整份退回");
    }
}
