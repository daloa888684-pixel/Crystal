using SlimDX.Direct3D9;

namespace Client.MirGraphics;

// 只缓存本层上一次的分块坐标。移动提示框不用再拆图，换套或设备重置也不会留住旧纹理。
internal sealed class ItemHintAppearance(InterfaceImageId id, NpcGrid grid, bool edgeOnly = false)
{
    private static readonly NpcGrid Edges = new(4, 4, 4, 4);
    internal static readonly ItemHintAppearance Background = new(ItemHintImages.Background, Edges);
    internal static readonly ItemHintAppearance Frame = new(ItemHintImages.Frame, Edges, true);
    internal static readonly ItemHintAppearance Title = new(ItemHintImages.Title, Edges);
    internal static readonly ItemHintAppearance Divider = new(ItemHintImages.Divider, new NpcGrid(4, 0, 4, 0));

    private Size _size;
    private (Rectangle From, Rectangle To)[] _pieces;

    internal bool Draw(Rectangle area, float opacity = 1F)
    {
        if (area.Width < grid.Left + grid.Right || area.Height < Math.Max(1, grid.Top + grid.Bottom))
            return false;
        var texture = InterfaceImages.Current?.Prepare(id);
        if (texture == null) return false;
        if (_size != area.Size)
        {
            _size = area.Size;
            _pieces = grid.Pieces(id.Canvas, _size)
                .Where(p => !edgeOnly || p.From.X != grid.Left || p.From.Y != grid.Top).ToArray();
        }
        // 线性采样会把相邻块的颜色混到边缘。只在绘制本层时按最近像素采样。
        var device = DXManager.Device;
        var sprite = DXManager.Sprite;
        int min = device.GetSamplerState(0, SamplerState.MinFilter);
        int mag = device.GetSamplerState(0, SamplerState.MagFilter);
        var transform = sprite.Transform;
        sprite.Flush();
        try
        {
            device.SetSamplerState(0, SamplerState.MinFilter, TextureFilter.Point);
            device.SetSamplerState(0, SamplerState.MagFilter, TextureFilter.Point);
            foreach (var (source, target) in _pieces)
            {
                var destination = target;
                destination.Offset(area.Location);
                DXManager.DrawStretched(texture.Image, source, destination, opacity);
            }
            sprite.Flush();
        }
        finally
        {
            sprite.Transform = transform;
            device.SetSamplerState(0, SamplerState.MinFilter, min);
            device.SetSamplerState(0, SamplerState.MagFilter, mag);
        }
        return true;
    }
}
