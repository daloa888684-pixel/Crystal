using Client.MirControls;
using S = ServerPackets;

namespace Client.MirScenes.Dialogs
{
    internal sealed class LineNoticeBanner : MirLabel
    {
        private readonly Queue<(string Text, int Argb, string Whole)> _pending = new();
        private string _whole;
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
            if (string.IsNullOrWhiteSpace(notice.Text) || Visible && _whole == notice.Text ||
                _pending.Any(waiting => waiting.Whole == notice.Text)) return;

            // 比屏幕宽的整条画不出来，切成几段接着滚。
            var pieces = ClientText.Rows(notice.Text, Settings.ScreenWidth - 60, text => TextRenderer.MeasureText(text, Font).Width);
            while (_pending.Count > 0 && _pending.Count + pieces.Count > 20) _pending.Dequeue();
            foreach (string piece in pieces)
                if (!string.IsNullOrWhiteSpace(piece)) _pending.Enqueue((piece, notice.Argb, notice.Text));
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
            if (!_pending.TryDequeue(out var notice))
            {
                _whole = null;
                Visible = false;
                return;
            }

            _whole = notice.Whole;
            Text = notice.Text;
            ForeColour = Color.FromArgb(notice.Argb);
            Size = TextRenderer.MeasureText(Text, Font);
            _shownAt = CMain.Time;
            Location = new Point(Settings.ScreenWidth - 12, Math.Max(40, Settings.ScreenHeight / 10));
            Visible = true;
        }
    }
}
