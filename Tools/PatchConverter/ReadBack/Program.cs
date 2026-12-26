using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using LibraryEditor;
using PatchConverter;

// 转一套自画的图，再用 LibraryEditor 自己的 MLibraryV2 读回来核对。
// 图片一半由工具测试代码写，一半由 Windows 自己存 PNG，免得“自己写的自己读”看不出错。
Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new System.Text.UTF8Encoding(false)) { AutoFlush = true });
string dir = args.FirstOrDefault() ?? Path.Combine(Path.GetTempPath(), "patch-readback-" + Guid.NewGuid().ToString("N"));
Samples.Create(dir);
string export = Path.Combine(dir, "导出的图");
for (int n = 6; n < 12; n++) SaveByWindows(Path.Combine(export, "Prguse", $"{n:000000}.png"), TestImages.Draw(n, 33, 21), 33, 21);

int bad = 0;
void Check(bool ok, string what)
{
    if (!ok) bad++;
    Console.WriteLine((ok ? "通过  " : "失败  ") + what);
}

var options = new ConvertOptions();
Converter.Convert(Scanner.Scan(export, options), Path.Combine(dir, "新库"), options);
var fresh = new MLibraryV2(Path.Combine(dir, "新库", "Prguse.Lib"));
Check(fresh.Count == 121 && fresh.Images.Count == 121, "新库：一共 121 个编号");
foreach (int n in new[] { 0, 1, 5, 40, 41, 120 }) CheckImage(fresh, n, n, 24 + n % 30, 20 + n % 17, -n, n * 2);
for (int n = 6; n < 12; n++) CheckImage(fresh, n, n, 33, 21, 0, 0);
Check(Enumerable.Range(0, 121).Where(i => i is not (0 or 1 or (>= 5 and < 12) or 40 or 41 or 120)).All(i => fresh.Images[i] is { Width: 0, Height: 0, Image: null }), "新库：没有图的编号都是空号");

string oldPath = Path.Combine(dir, "旧库", "Hum.Lib");
var before = new MLibraryV2(oldPath);
options.Mode = ConvertMode.Merge;
Converter.Convert(Scanner.Scan(export, options), Path.Combine(dir, "旧库"), options);
var after = new MLibraryV2(oldPath);
CheckImage(after, 2, 52, 30, 30, -7, 8);
CheckImage(after, 3, 53, 30, 30, 3, -3);
CheckImage(after, 12, 62, 30, 30, 9, -10);
Check(Enumerable.Range(0, 10).Where(i => i is not (2 or 3)).All(i => SameImage(before.Images[i], after.Images[i])), "合并：没给的编号和原来一样（含第二层遮罩和影子坐标）");
Check(after.Frames.Count == before.Frames.Count && before.Frames.Count == 2, "合并：动作帧还在");

// 让编辑器再存一次，工具还能打开，说明两边写法一致
after.FileName = Path.Combine(dir, "编辑器另存.Lib");
after.Save();
using (var again = new LibFile(after.FileName)) Check(again.Count == 13 && again.GetEntry(11).IsEmpty && again.GetEntry(5).HasMask, "编辑器另存后，工具能再读");

Console.WriteLine(bad == 0 ? "全部通过" : $"有 {bad} 项不对");
return bad == 0 ? 0 : 1;

void CheckImage(MLibraryV2 library, int index, int seed, int w, int h, int x, int y)
{
    var image = library.Images[index];
    bool ok = image.Width == w && image.Height == h && image.X == x && image.Y == y && image.Image != null && Pixels(image.Image).AsSpan().SequenceEqual(TestImages.Draw(seed, w, h));
    Check(ok, $"编号 {index}：宽高 {image.Width}×{image.Height}，坐标 {image.X},{image.Y}，像素和透明度");
}

static bool SameImage(MLibraryV2.MImage a, MLibraryV2.MImage b) =>
    (a.Width, a.Height, a.X, a.Y, a.ShadowX, a.ShadowY, a.Shadow, a.HasMask, a.MaskWidth, a.MaskHeight) == (b.Width, b.Height, b.X, b.Y, b.ShadowX, b.ShadowY, b.Shadow, b.HasMask, b.MaskWidth, b.MaskHeight)
    && a.FBytes.AsSpan().SequenceEqual(b.FBytes) && (a.MaskFBytes ?? []).AsSpan().SequenceEqual(b.MaskFBytes ?? []);

static byte[] Pixels(Bitmap bitmap)
{
    var data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
    var pixels = new byte[bitmap.Width * bitmap.Height * 4];
    Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
    bitmap.UnlockBits(data);
    return pixels;
}

static void SaveByWindows(string path, byte[] pixels, int w, int h)
{
    using var bitmap = new Bitmap(w, h, PixelFormat.Format32bppArgb);
    var data = bitmap.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
    Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
    bitmap.UnlockBits(data);
    bitmap.Save(path, ImageFormat.Png);
}
