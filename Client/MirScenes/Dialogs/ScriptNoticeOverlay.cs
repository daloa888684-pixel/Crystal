using Client.MirControls;
using S = ServerPackets;

namespace Client.MirScenes.Dialogs
{
    internal sealed class ScriptNoticeOverlay : MirControl
    {
        private sealed record Active(S.ScriptNotice Packet, MirLabel Label, long Started, Point Origin);
        private readonly List<Active> _active = new();

        internal ScriptNoticeOverlay()
        {
            NotControl = true;
        }

        internal void Receive(S.ScriptNotice packet)
        {
            if (packet.Kind == S.ScriptNoticeKind.Clear)
            {
                RemoveWhere(item => packet.Id == 0 ? item.Packet.Countdown : item.Packet.Id == packet.Id);
                return;
            }

            if (!Enum.IsDefined(packet.Kind) || string.IsNullOrWhiteSpace(packet.Text) ||
                packet.Text.Length > 250 || packet.Seconds is < 1 or > 86400)
                return;

            if (packet.Id != 0) RemoveWhere(item => item.Packet.Id == packet.Id);
            if (packet.Kind is S.ScriptNoticeKind.Center or S.ScriptNoticeKind.TopChat)
                RemoveWhere(item => item.Packet.Kind == packet.Kind);
            if (_active.Count >= 16) RemoveAt(0);

            bool large = packet.Kind == S.ScriptNoticeKind.Center;
            var label = new MirLabel
            {
                Parent = this,
                AutoSize = false,
                NotControl = true,
                DrawFormat = TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak,
                OutLine = true,
                OutLineColour = Color.Black,
                Font = new Font(Settings.FontName, large ? 18F : 13F, FontStyle.Bold),
                BackColour = Color.FromArgb(packet.BackArgb),
                ForeColour = Color.FromArgb(packet.ForeArgb),
            };
            _active.Add(new Active(packet, label, CMain.Time, CMain.MPoint));
            Tick();
        }

        internal void Tick()
        {
            for (int i = _active.Count - 1; i >= 0; i--)
            {
                var item = _active[i];
                S.ScriptNotice notice = item.Packet;
                long elapsed = CMain.Time - item.Started;
                long duration = notice.Seconds * 1000L;
                int runs = Math.Max(1, (int)notice.Repetitions);
                if (elapsed >= duration * runs)
                {
                    RemoveAt(i);
                    continue;
                }

                int seconds = Math.Max(0, notice.Seconds - (int)(elapsed / 1000));
                string text = notice.Countdown
                    ? notice.Text.Replace("%d", seconds.ToString(), StringComparison.Ordinal)
                    : notice.Text;
                if (notice.Countdown && text == notice.Text)
                    text = $"{text}  {seconds} 秒";

                MirLabel label = item.Label;
                if (label.Text != text)
                {
                    label.Text = text;
                    int width = Math.Max(160, Settings.ScreenWidth - 90);
                    var measured = TextRenderer.MeasureText(text, label.Font, new Size(width, 0), label.DrawFormat);
                    label.Size = new Size(Math.Min(measured.Width + 6, width), measured.Height + 4);
                }

                double phase = (elapsed % duration) / (double)duration;
                Point location = Place(item, phase);
                label.Location = location;
            }
        }

        private static Point Place(Active item, double phase)
        {
            S.ScriptNotice notice = item.Packet;
            int width = Settings.ScreenWidth, height = Settings.ScreenHeight;
            int textWidth = item.Label.Size.Width, textHeight = item.Label.Size.Height;
            int center = (width - textWidth) / 2;
            int top = 55;
            int y = notice.ScreenY > 0 ? Math.Min(notice.ScreenY, height - 40) : top;

            return notice.Kind switch
            {
                S.ScriptNoticeKind.Horizontal => new Point(notice.LeftToRight
                    ? (int)((width + textWidth) * phase - textWidth)
                    : (int)(width - (width + textWidth) * phase), y),
                S.ScriptNoticeKind.Vertical => new Point(center, y + 65 - (int)(phase * 150)),
                S.ScriptNoticeKind.TopChat => new Point(center, Math.Clamp((GameScene.Scene?.ChatDialog?.Location.Y ?? height - 100) - textHeight - 8, 0, height - 20)),
                S.ScriptNoticeKind.Floating => new Point(
                    Math.Clamp((notice.AtCursor ? item.Origin.X : center) + notice.ScreenX, 0, Math.Max(0, width - textWidth)),
                    Math.Clamp((notice.AtCursor ? item.Origin.Y : height / 2) + notice.ScreenY - (int)(phase * 100), 0, Math.Max(0, height - textHeight))),
                S.ScriptNoticeKind.Delay => new Point(center, height / 7),
                S.ScriptNoticeKind.MultiLine => notice.Placement switch
                {
                    1 => new Point(16, y),
                    2 => new Point(width - textWidth - 16, y),
                    3 => new Point(16, height - textHeight - y),
                    4 => new Point(width - textWidth - 16, height - textHeight - y),
                    _ => new Point(center, notice.ScreenY > 0 ? y : height / 3)
                },
                _ => new Point(notice.Placement == 1 ? 16 : notice.Placement == 2 ? width - textWidth - 16 : center,
                    notice.ScreenY > 0 ? y : (height - textHeight) / 2)
            };
        }

        private void RemoveWhere(Predicate<Active> condition)
        {
            for (int i = _active.Count - 1; i >= 0; i--)
                if (condition(_active[i])) RemoveAt(i);
        }

        private void RemoveAt(int index)
        {
            MirLabel label = _active[index].Label;
            _active.RemoveAt(index);
            label.Dispose();
        }

        protected override void Dispose(bool disposing)
        {
            _active.Clear();
            base.Dispose(disposing);
        }
    }
}
