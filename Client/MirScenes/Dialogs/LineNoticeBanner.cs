using Client.MirControls;
using S = ServerPackets;

namespace Client.MirScenes.Dialogs
{
    internal sealed class LineNoticeBanner : MirLabel
    {
        private readonly Queue<S.LineNotice> _pending = new();
        private long _shownAt;

        internal LineNoticeBanner()
        {
            Visible = false;
            NotControl = true;
            Font = new Font(Settings.FontName, 14F, FontStyle.Bold);
            OutLineColour = Color.Black;
            DrawFormat = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
        }

        internal void Enqueue(S.LineNotice notice)
        {
            if (string.IsNullOrWhiteSpace(notice.Text) || Visible && Text == notice.Text ||
                _pending.Any(waiting => waiting.Text == notice.Text)) return;

            if (_pending.Count >= 20) _pending.Dequeue();
            _pending.Enqueue(notice);
            if (!Visible) ShowNext();
        }

        internal void Process()
        {
            if (!Visible) return;

            int x = Settings.ScreenWidth - 12 - (int)((CMain.Time - _shownAt) * 145 / 1000);
            if (x < -Size.Width)
            {
                ShowNext();
                return;
            }

            Location = new Point(x, Math.Max(40, Settings.ScreenHeight / 10));
        }

        private void ShowNext()
        {
            if (!_pending.TryDequeue(out S.LineNotice notice))
            {
                Visible = false;
                return;
            }

            Text = notice.Text;
            ForeColour = Color.FromArgb(notice.Argb);
            Size = TextRenderer.MeasureText(Text, Font);
            _shownAt = CMain.Time;
            Location = new Point(Settings.ScreenWidth - 12, Math.Max(40, Settings.ScreenHeight / 10));
            Visible = true;
        }
    }
}
