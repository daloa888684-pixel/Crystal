using Client.MirControls;
using S = ServerPackets;

namespace Client.MirScenes
{
    public sealed partial class GameScene
    {
        private readonly MirLabel[] _pickupLabels = new MirLabel[3];
        private readonly long[] _pickupEnds = new long[3];

        private void ShowPickup(int row, S.PickupNotice option, string message)
        {
            if (option?.Enabled != true || string.IsNullOrWhiteSpace(message)) return;
            var label = _pickupLabels[row] ??= new MirLabel
            {
                Parent = this, AutoSize = true, OutLine = true, NotControl = true
            };
            label.ForeColour = Color.FromArgb(NpcLayout.Palette[option.Foreground]);
            label.BackColour = Color.FromArgb(NpcLayout.Palette[option.Background]);
            label.Text = message;
            int edge = Math.Max(0, Settings.ScreenWidth - label.Size.Width);
            int x = option.FromRight ? edge - option.X : option.X;
            label.Location = new Point(Math.Clamp(x, 0, edge),
                Math.Clamp(option.Y, 0, Math.Max(0, Settings.ScreenHeight - label.Size.Height)));
            label.Visible = true;
            _pickupEnds[row] = CMain.Time + 3000;
        }

        private void TickPickup(bool reset = false)
        {
            for (int i = 0; i < _pickupLabels.Length; ++i)
                if ((reset || _pickupEnds[i] <= CMain.Time) && _pickupLabels[i] != null)
                    _pickupLabels[i].Visible = false;
        }
    }
}
