using Client.MirControls;
using Client.MirScenes;
using System.Drawing;

namespace Client.MirObjects;

public partial class PlayerObject
{
    private static readonly HeadIconLayout HeadIconPositions = new();
    private (HeadIconCommand Icon, Point Offset)[] _headIcons = [];

    internal void ApplyHeadIcons(HeadIconCommand[] icons)
    {
        _headIcons = HeadIconPositions.Arrange(icons, icon =>
            NpcLayoutAssets.GetLibrary(icon.Library)?.GetSize(icon.Image) ?? Size.Empty, CMain.SaveError);
    }

    internal void DrawHeadIcons()
    {
        if (_headIcons.Length == 0 || !HeadIconLayout.Visible(Hidden, Dead)) return;
        int x = DisplayRectangle.X + MapCellSize.HalfWidth + 1;
        int y = HeadIconLayout.Bottom(DisplayRectangle.Y, RebirthLevel > 0 || TitleIndex > 0,
            RankLines(), GetRebirthNameColour(), static (line, colour) => RankLabel(line, colour).Size.Height);
        if (Race == ObjectType.Player && (RebirthLevel > 0 || TitleIndex > 0))
            y -= MirGraphics.CombatAppearance.TitleHeight - CombatNames.DefaultHeight;
        foreach (var (icon, offset) in _headIcons)
            NpcLayoutAssets.GetLibrary(icon.Library)?.Draw(icon.Image, x + offset.X, y + offset.Y);
    }
}
