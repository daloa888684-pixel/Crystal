using Client.MirControls;
using Client.MirGraphics;
using S = ServerPackets;

namespace Client.MirScenes;

public sealed partial class GameScene
{
    private S.ItemTipOptions _tip;
    private MirLabel _pickedSerial;
    private Point _tipAnchor;

    private void ApplyItemTip(S.ItemTipOptions options)
    {
        var next = options?.Resolve();
        if (next == _tip) return;
        _tip = next;
        UpdatePickedSerial();
        if (ItemLabel == null || ItemLabel.IsDisposed || HoverItem == null) return;
        var item = HoverItem;
        var flags = _tooltipFlags;
        DisposeItemLabel();
        CreateItemLabel(item, flags.Inspect, flags.HideDura, flags.HideAdded, flags.ShopDescription);
        PositionItemTip();
    }

    // 一行比半个屏幕还长的说明折成几行。
    private static string TipText(string text)
    {
        using var font = new Font(Settings.FontName, 8F);
        return string.Join("\n", ClientText.Rows(text, Settings.ScreenWidth / 2, row => TextRenderer.MeasureText(CMain.Graphics, row, font).Width));
    }

    // 比屏幕还高的说明，一列放不下就在右边另起一列。
    private void SplitTallTip(MirControl[] outlines)
    {
        int height = Settings.ScreenHeight - 12;
        if (ItemLabel == null || ItemLabel.IsDisposed || ItemLabel.Size.Height <= Settings.ScreenHeight) return;

        foreach (MirControl outline in outlines)
            if (outline != null) outline.Visible = false;

        MirControl[] rows = ItemLabel.Controls.Where(x => !outlines.Contains(x)).ToArray();
        int width = ItemLabel.Size.Width;
        var places = ClientText.Columns(rows.Select(x => (x.Location.Y, x.Location.Y + x.Size.Height)).ToArray(), height);
        int columns = places.Length == 0 ? 1 : places.Max(x => x.Column) + 1;
        if (columns < 2) return;

        // 屏幕不够宽时把列挤近一点，保证每一列的开头都看得到。
        int step = Math.Min(width, (Settings.ScreenWidth - width) / (columns - 1));
        for (int i = 0; i < rows.Length; i++)
            rows[i].Location = new Point(rows[i].Location.X + places[i].Column * step, places[i].Top + 4);
        ItemLabel.Size = new Size(width + step * (columns - 1), Settings.ScreenHeight);
    }

    private void PositionItemTip()
    {
        Point at = _tip?.FollowMouse == false ? _tipAnchor : CMain.MPoint;
        int offset = _tip?.Layout == 1 ? 16 : 28;
        int x = at.X + offset, y = at.Y + offset;
        if (x + ItemLabel.Size.Width > Settings.ScreenWidth)
            x = Math.Max(0, at.X - ItemLabel.Size.Width - 12);
        if (y + ItemLabel.Size.Height > Settings.ScreenHeight)
            y = Settings.ScreenHeight - ItemLabel.Size.Height;
        ItemLabel.Location = new Point(x, Math.Max(0, y));
    }

    private void UpdatePickedSerial()
    {
        UserItem item = _tip?.Serial == true && !PickedUpGold ? SelectedCell?.Item : null;
        if (item == null || item.UniqueID == 0)
        {
            if (_pickedSerial != null) _pickedSerial.Visible = false;
            return;
        }
        _pickedSerial ??= new MirLabel
        {
            Parent = this, AutoSize = true, NotControl = true, OutLine = true,
            ForeColour = Color.Gold, BackColour = Color.Black
        };
        string text = $"序列号 {item.UniqueID}";
        if (_pickedSerial.Text != text) _pickedSerial.Text = text;
        _pickedSerial.Visible = true;
        _pickedSerial.Location = new Point(Math.Clamp(CMain.MPoint.X - _pickedSerial.Size.Width / 2, 0,
            Math.Max(0, Settings.ScreenWidth - _pickedSerial.Size.Width)),
            Math.Max(0, CMain.MPoint.Y - _pickedSerial.Size.Height - 24));
        _pickedSerial.BringToFront();
    }

    private bool ShowItemRequirement(RequiredType kind) =>
        _tip?.Requirements != false || kind is not (RequiredType.MinDC or RequiredType.MaxDC or
            RequiredType.MinMC or RequiredType.MaxMC or RequiredType.MinSC or RequiredType.MaxSC);

    private sealed class TipDivider : MirControl
    {
        protected internal override void DrawControl()
        {
            if (!ItemHintAppearance.Divider.Draw(DisplayRectangle)) base.DrawControl();
        }
    }

    private void StyleItemTip(UserItem item, MirControl[] outlines, bool hideDura)
    {
        if (ItemLabel is CustomTooltipPanel panel) panel.ColumnWidth = ItemLabel.Size.Width;
        // 旧服每段各有一个矩形框。换外框或分隔线时只留一层外框，不用灰边盖住新图。
        if (_tip == null && (ItemLabel.Size.Height > Settings.ScreenHeight ||
            InterfaceImages.Current is not { } skin ||
            skin.Get(ItemHintImages.Frame) == null && skin.Get(ItemHintImages.Divider) == null)) return;

        Color accent = _tip?.Style switch
        {
            1 => Color.Goldenrod,
            2 => Color.Turquoise,
            null => Color.Gray,
            _ => Color.FromArgb(148, 146, 148)
        };
        if (_tip != null)
        {
            ItemLabel.BackColour = Color.FromArgb(NpcLayout.Palette[_tip.Colour]);
            ItemLabel.Opacity = _tip.Alpha / 255f;
            ItemLabel.Border = _tip.Border;
            ItemLabel.BorderColour = item.CurrentDura == 0 && item.MaxDura != 0 ? Color.Red : accent;
        }
        int width = ItemLabel.Size.Width - 8;
        foreach (var outline in outlines)
            if (outline != null) outline.Visible = false;
        if (width <= 0) return;

        void Bar(int x, int y, int w, int h, Color colour)
        {
            if (w < 1 || h < 1) return;
            _ = new MirControl
            {
                Parent = ItemLabel, Location = new Point(x, y), Size = new Size(w, h),
                BackColour = colour, NotControl = true, DrawControlTexture = true
            };
        }

        // 悬浮式在标题区加一条色带。持久度与分隔线分别控制，商店要求隐藏持久时不显示进度。
        if (_tip?.Layout == 1)
            Bar(1, 2, 2, Math.Max(1, (outlines[0]?.Size.Height ?? 5) - 4), accent);
        foreach (var outline in outlines)
        {
            if (outline == null) continue;
            int y = outline.Size.Height - 1;
            if (_tip?.Separators != false && y + 1 < ItemLabel.Size.Height)
                _ = new TipDivider
                {
                    Parent = ItemLabel, Location = new Point(4, y), Size = new Size(width, 1),
                    BackColour = accent, NotControl = true, DrawControlTexture = true
                };
            if (outline == outlines[0] && _tip?.Progress == true && !hideDura && item.MaxDura > 0)
            {
                Bar(4, y - 1, width, 2, Color.DarkSlateGray);
                int filled = (int)Math.Min(width, (long)width * item.CurrentDura / item.MaxDura);
                Bar(4, y - 1, filled, 2, filled * 4 < width ? Color.OrangeRed : Color.LimeGreen);
            }
        }
    }
}
