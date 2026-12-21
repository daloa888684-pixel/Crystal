using Client.MirControls;
using Client.MirGraphics;
using S = ServerPackets;

namespace Client.MirScenes.Dialogs
{
    internal sealed class CurrencyBoard : MirControl
    {
        private readonly InventoryDialog _inventory;
        private readonly MirLabel[] _labels = new MirLabel[S.CurrencyDisplay.Count];
        private S.CurrencyDisplayEntry[] _entries = Array.Empty<S.CurrencyDisplayEntry>();

        public CurrencyBoard(InventoryDialog inventory)
        {
            _inventory = inventory;
            Size = new Size(312, 0);
            BackColour = Color.FromArgb(255, 26, 21, 16);
            Border = true;
            BorderColour = Color.FromArgb(144, 112, 62);
            DrawControlTexture = true;
            Sort = false;
            Visible = false;

            for (int i = 0; i < _labels.Length; i++)
            {
                _labels[i] = new MirLabel
                {
                    Parent = this,
                    Size = new Size(145, 20),
                    AutoSize = false,
                    ForeColour = Color.Wheat,
                    DrawFormat = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis,
                    Visible = false
                };
            }

            _inventory.LocationChanged += PositionChanged;
            _inventory.VisibleChanged += PositionChanged;
            _inventory.SizeChanged += PositionChanged;
            AfterDraw += DrawIcons;
        }

        public void UpdateCurrencies(S.CurrencyDisplayEntry[] entries)
        {
            _entries = entries;
            int height = 0;
            for (int i = 0; i < _labels.Length; i++)
            {
                MirLabel label = _labels[i];
                bool shown = i < entries.Length && entries[i].Visible;
                label.Visible = shown;
                if (!shown) continue;

                S.CurrencyDisplayEntry entry = entries[i];
                label.Location = new Point(entry.Position.X + (entry.Icon < 0 ? 0 : 18), entry.Position.Y);
                label.Size = new Size(entry.Icon < 0 ? 145 : 127, 20);
                label.Text = $"{entry.Name} {entry.Balance:#,0}";
                label.Hint = label.Text;
                height = Math.Max(height, entry.Position.Y + 23);
            }
            Size = new Size(312, height);
            PositionChanged(this, EventArgs.Empty);
            Redraw();
        }

        private void PositionChanged(object sender, EventArgs args)
        {
            Visible = _inventory.Visible && Size.Height > 0;
            if (!Visible) return;

            int x = Math.Clamp(_inventory.Location.X, 0, Math.Max(0, Settings.ScreenWidth - Size.Width));
            int y = _inventory.Location.Y + _inventory.Size.Height;
            if (y + Size.Height > Settings.ScreenHeight)
            {
                int inventoryY = Math.Max(0, Settings.ScreenHeight - _inventory.Size.Height - Size.Height);
                if (_inventory.Location.Y != inventoryY)
                    _inventory.Location = new Point(_inventory.Location.X, inventoryY);
                y = inventoryY + _inventory.Size.Height;
            }
            Location = new Point(x, y);
            BringToFront();
        }

        private void DrawIcons(object sender, EventArgs args)
        {
            foreach (var entry in _entries)
            {
                if (!entry.Visible || entry.Icon < 0) continue;
                Libraries.Prguse.Draw(entry.Icon, new Point(DisplayLocation.X + entry.Position.X,
                    DisplayLocation.Y + entry.Position.Y + 2), new Size(16, 16), Color.White);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _inventory.LocationChanged -= PositionChanged;
                _inventory.VisibleChanged -= PositionChanged;
                _inventory.SizeChanged -= PositionChanged;
            }
            base.Dispose(disposing);
        }
    }
}
