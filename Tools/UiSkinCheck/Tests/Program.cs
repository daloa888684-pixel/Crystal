using System.Diagnostics;
using System.Drawing.Imaging;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

// 用交付的程序从头到尾查一次，样图只在本次临时目录里生成。
if (args.Length != 1) throw new ArgumentException("参数为界面体检.exe 的路径");
string tool = Path.GetFullPath(args[0]);
string root = Directory.CreateTempSubdirectory("界面体检-").FullName;
string skin = Path.Combine(root, "客户端", "界面", "我的界面");
string folder = Path.Combine(skin, "图");
var ids = InterfaceImageIds.All.OrderBy(x => x.Number).ToArray();
int passed = 0;

void Check(bool ok, string title)
{
    if (!ok) throw new InvalidOperationException(title);
    passed++;
}

void Save(string name, Size size)
{
    using var image = new Bitmap(size.Width, size.Height);
    image.SetPixel(0, 0, Color.Gold);
    image.Save(Path.Combine(folder, name), ImageFormat.Png);
}

string[] Snapshot() => Directory.GetFiles(skin, "*", SearchOption.AllDirectories)
    .Order().Select(p => $"{p}|{File.GetLastWriteTimeUtc(p).Ticks}|{Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p)))}").ToArray();

string Run()
{
    string[]? before = Directory.Exists(skin) ? Snapshot() : null;
    var info = new ProcessStartInfo(tool)
    {
        UseShellExecute = false, CreateNoWindow = true,
        ArgumentList = { "--只生成", root }
    };
    using var child = Process.Start(info)!;
    Check(child.WaitForExit(60000) && child.ExitCode == 0, "双击入口生成本机网页");
    Check(before == null ? !Directory.Exists(skin) : before.SequenceEqual(Snapshot()), "没有改动、挪走或添加任何素材");
    string html = File.ReadAllText(Path.Combine(root, "界面体检.html"));
    Check(html.Contains("default-src 'none'") && !html.Contains("src=\"http"), "不加载网络内容");
    return html;
}

int Count(string page, string kind) => Regex.Matches(page, $"<article data-kind=\"{kind}\"").Count;
string Card(string page, string name)
{
    int pos = page.IndexOf($"data-name=\"{name}\"", StringComparison.Ordinal);
    Check(pos >= 0, name);
    int start = page.LastIndexOf("<article ", pos, StringComparison.Ordinal);
    return page[start..page.IndexOf("</article>", pos, StringComparison.Ordinal)];
}

try
{
    Check(File.Exists(tool), "未找到独立的界面体检入口");
    Check(Count(Run(), "missing") == ids.Length, "没有界面文件夹也能按表列出全部缺图");

    Directory.CreateDirectory(folder);
    foreach (var id in ids.Where((_, i) => i % 2 == 0))
        Save(id.Number + ".png", id.Canvas);
    string half = Run();
    Check(Count(half, "ok") == (ids.Length + 1) / 2 && Count(half, "missing") == ids.Length / 2,
        "隔张放一半，另一半按自带图显示");
    Check(Count(half, "size") + Count(half, "unused") == 0, "正确画布不误报");
    Check(Card(half, "30000.png").Contains("data:image/png;base64,"), "看得到缩略图");
    Check(Card(half, "30001.png").Contains("20×20") && half.Contains(@"客户端\界面\我的界面\图"), "缺图有文件名、画布和去处");
    Check(!half.Contains("30004.png"), "空号不算缺图");

    Save("30004.png", new(20, 20));
    Save("99999.png", new(12, 12));
    Save("030001.png", new(20, 20));
    Save("说明 & 编号.png", new(48, 8));
    Save(Path.Combine(skin, "30003.png"), new(20, 20));
    string spare = Run();
    Check(Count(spare, "unused") == 5 && Count(spare, "missing") == ids.Length / 2, "放错号、错名和错目录分别提醒");
    Check(Card(spare, "30004.png").Contains("data:image/png;base64,"), "空号仍可看小图");
    Check(spare.Contains("说明 &amp; 编号.png") && !spare.Contains("说明 & 编号.png"), "文件名按文字显示");

    Save("30001.PNG", new(40, 40));
    Save("30003.png", new(20, 19));
    string sizes = Run();
    string big = Card(sizes, "30001.PNG");
    Check(Count(sizes, "size") == 2 && Count(sizes, "missing") == ids.Length / 2 - 2, "大小写扩展名、不同画布");
    Check(big.Contains("40×40") && big.Contains("20×20") && big.Contains("差很多") && big.Contains("data:image/png;base64,"),
        "放大一倍列出实际、应有画布和预览");
    Check(!Card(sizes, "30003.png").Contains("差很多"), "差一个像素也提示，和大幅偏差分开");

    string bad = Path.Combine(folder, "30002.png");
    File.WriteAllBytes(bad, File.ReadAllBytes(bad)[..^1]);
    using (var bmp = new Bitmap(20, 20)) bmp.Save(Path.Combine(folder, "30005.png"), ImageFormat.Bmp);
    File.WriteAllText(Path.Combine(folder, "30006.png"), "无效");
    string broken = Run();
    Check(Card(broken, "30002.png").Contains("结尾") && Card(broken, "30005.png").Contains("PNG") &&
          Card(broken, "30006.png").Contains("用不上"), "截断、扩展名不符和坏图不影响其他项");
    Check(Count(broken, "ok") + Count(broken, "size") + Count(broken, "missing") + Count(broken, "unused") == ids.Length + 5,
        "每个编号和每张多放的图各列一次");
    Console.WriteLine($"通过 {passed} 项，共 {ids.Length} 个编号，放一半、错号、放大一倍和坏图均已核对。");
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine(ex.Message);
    return 1;
}
finally
{
    var directory = new DirectoryInfo(root);
    if (directory.Parent?.FullName == Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath())) &&
        directory.Name.StartsWith("界面体检-", StringComparison.Ordinal) && directory.LinkTarget == null)
        directory.Delete(recursive: true);
}
