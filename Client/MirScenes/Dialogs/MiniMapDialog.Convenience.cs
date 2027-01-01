using Client.MirControls;
using Client.MirGraphics;
using Client.MirObjects;
using SlimDX;

namespace Client.MirScenes.Dialogs;

public sealed partial class MiniMapDialog
{
    /// <summary>地图画在窗口里的哪一块。布局文件写了「地图区」就按文件，点地图走路用的也是这一块。</summary>
    private static Rectangle MapArea => LayoutStore.Area(nameof(MiniMapDialog), "展开", "地图区", new Rectangle(3, 22, 120, 108));

    private void MiniMapPathClick(object sender, EventArgs args)
    {
        var scene = GameScene.Scene;
        if (args is not MouseEventArgs { Button: MouseButtons.Left } input || Index != 2090 ||
            scene?.DisplayOptions.AllowMiniMapPath != true ||
            scene.MapControl is not { MiniMap: > 0 } map || MapObject.User == null)
            return;
        Point local = input.Location - (Size)DisplayLocation;
        var area = MapArea;
        if (!area.Contains(local) || map.Width <= 0 || map.Height <= 0) return;
        Size dimensions = Libraries.MiniMap.GetSize(map.MiniMap);
        if (dimensions.Width == 0 || dimensions.Height == 0) return;
        float scaleX = (float)dimensions.Width / map.Width;
        float scaleY = (float)dimensions.Height / map.Height;
        Point player = MapObject.User.CurrentLocation;
        int offsetX = Math.Clamp((int)(player.X * scaleX) - area.Width / 2, 0, Math.Max(0, dimensions.Width - area.Width));
        int offsetY = Math.Clamp((int)(player.Y * scaleY) - area.Height / 2, 0, Math.Max(0, dimensions.Height - area.Height));
        int x = (int)((offsetX + local.X - area.X) / scaleX);
        int y = (int)((offsetY + local.Y - area.Y) / scaleY);
        scene.TryConveniencePath(new Point(x, y));
    }

    private static void DrawConvenienceRoute(MapControl map, Rectangle view, Point origin, float scaleX, float scaleY)
    {
        if (!map.AutoPath || map.CurrentPath == null || DXManager.RadarTexture == null) return;
        foreach (var node in map.CurrentPath)
        {
            int x = (int)(node.Location.X * scaleX) - view.X;
            int y = (int)(node.Location.Y * scaleY) - view.Y;
            if (x < 0 || x >= view.Width || y < 0 || y >= view.Height) continue;
            DXManager.Draw(DXManager.RadarTexture, new Rectangle(0, 0, 2, 2),
                new Vector3(origin.X + x, origin.Y + y, 0), Color.Aqua);
        }
    }
}
