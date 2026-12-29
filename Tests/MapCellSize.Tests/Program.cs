using Client.MirControls;
using Client.MirObjects;
using Client.MirScenes;

// 每种尺寸各启动一次，使用内存里的格子和无纹理的标签。
Directory.SetCurrentDirectory(AppContext.BaseDirectory);
var (width, height) = args.Contains("-mapcell=60x40") ? (60, 40) : (48, 32);
int passed = 0;
void Equal<T>(string step, T expected, T actual)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
        throw new InvalidOperationException($"{step} 应为 {expected}，实际为 {actual}");
    passed++;
}

Equal("格子宽度", width, MapControl.CellWidth);
Equal("格子高度", height, MapControl.CellHeight);
using var map = new MapControl();
var origin = new Point(50, 80);
var user = MapControl.User = new UserObject { CurrentLocation = origin, Movement = origin };
int cx = map.Size.Width / 2 / width, cy = map.Size.Height / 2 / height - 1;
Equal("屏幕中心", new Point(cx, cy), new Point(MapControl.OffSetX, MapControl.OffSetY));
var rnd = new Random(128);
using var floor = new Bitmap(map.Size.Width, map.Size.Height);
using (var graphics = Graphics.FromImage(floor))
{
    for (int y = 0; y * height < floor.Height; y++)
    for (int x = 0; x * width < floor.Width; x++)
    {
        var tile = new Point(origin.X + x - cx, origin.Y + y - cy);
        var p = MapControl.ToMouseLocation(tile);
        Equal("地砖位置", new Point(x * width, y * height), p);
        Equal("夜间灯光位置", new Point(x * width, (y + 1) * height), MapControl.ToMapLightLocation(tile));
        using var brush = new SolidBrush(Color.FromArgb(tile.X, tile.Y, 0));
        graphics.FillRectangle(brush, p.X, p.Y, width, height);
        foreach (var corner in new[] { p, p + new Size(width - 1, height - 1) })
        {
            MapControl.MouseLocation = corner;
            Equal("格子边界", tile, MapControl.MapLocation);
        }
    }
}
for (int i = 0; i < 4096; i++)
{
    var p = MapControl.MouseLocation = new Point(rnd.Next(floor.Width), rnd.Next(floor.Height));
    Color pixel = floor.GetPixel(p.X, p.Y);
    Equal("随机落点", new Point(pixel.R, pixel.G), MapControl.MapLocation);
}

for (int i = 0; i < 8; i++)
{
    var direction = (MirDirection)i;
    foreach (int distance in new[] { 1, 4 })
    {
        Point target = Functions.PointMove(origin, direction, distance);
        MapControl.MouseLocation = MapControl.ToMouseLocation(target) + new Size(width / 2, height / 2);
        Equal("近处与远处方向", direction, MapControl.MouseDirection());
    }
}
user.OffSetMove = new Point(-width / 2, height / 2);
Equal("移动中的灯光", new Point(cx * width - width / 2, cy * height + height + height / 2),
    MapControl.ToMapLightLocation(origin));
Equal("移动半格", new Point(cx * width - width / 2, cy * height + height / 2), MapControl.ToMouseLocation(origin));

user.Frame = new Frame(0, 4, 0, 100);
user.FrameIndex = 1;
foreach (var (motion, steps) in new[] { (MirAction.Walking, 1), (MirAction.Running, 2), (MirAction.MountRunning, 3) })
{
    user.CurrentAction = motion;
    for (int i = 0; i < 8; i++)
    {
        user.Direction = (MirDirection)i;
        user.Process();
        Point delta = Functions.PointMove(Point.Empty, user.Direction, -steps);
        Equal("移动起点", new Point(origin.X + delta.X, origin.Y + delta.Y), user.Movement);
        Equal("半程偏移", new Point(delta.X * width / 2, delta.Y * height / 2), user.OffSetMove);
    }
}

var actor = new LabelObject { DisplayRectangle = new Rectangle(101, 200, width, height), ChatTime = long.MaxValue };
Equal("血条和蓝条", 101 + (width == 48 ? 8 : 14), actor.BarLeft);
Equal("首领血条", 101 - (width == 48 ? 28 : 22), actor.BossBarLeft);
foreach (int pixels in new[] { 15, 47, 49, 51, 63, 124 })
{
    using var name = actor.NameLabel = new MirLabel { Visible = false, Size = new Size(pixels, 12) };
    using var chat = actor.ChatLabel = new MirLabel { Visible = false, Size = new Size(pixels, 12) };
    actor.DrawName();
    actor.DrawChat();
    Equal("名字", 101 + (width + 2 - pixels) / 2, actor.NameLabel.Location.X);
    Equal("说话", 101 + (width - pixels) / 2, actor.ChatLabel.Location.X);
}
using var label = new MirLabel { Visible = false };
var damage = new Damage("123", 1000, Color.White) { DamageLabel = label };
damage.Draw(actor.DisplayRectangle.Location);
Equal("飘字", 101 + width / 2 - 18, damage.DamageLabel.Location.X);
Console.WriteLine($"{width}x{height} 通过 {passed} 项");

sealed class LabelObject() : DecoObject(1)
{
    public int BarLeft => HealthBarLeft;
    public int BossBarLeft => LargeHealthBarLeft;
    public override void CreateLabel() { }
}
