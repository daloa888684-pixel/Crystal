using Client.MirControls;

namespace Client.MirScenes.Dialogs
{
    internal static class NpcRichNotice
    {
        internal static bool Applies(ChatType type, string text) =>
            (type is ChatType.Hint or ChatType.System or ChatType.System2 or ChatType.Announcement) &&
            NpcAdvancedLayout.HasRichText(text) && !RegexFunctions.ChatItemLinks.IsMatch(text);

        internal static List<MirLabel> Create(MirControl parent, string text, Font font, Point origin,
            int maxWidth, Color fore, Color back, bool centered = false)
        {
            int width = 0;
            var result = new List<MirLabel>();
            foreach (var span in NpcAdvancedLayout.RichSpans(text))
            {
                if (span.Text.Length == 0 || width >= maxWidth) continue;
                var style = font.Style | (span.Underline ? FontStyle.Underline : FontStyle.Regular);
                var spanFont = new Font(font, style);
                var size = TextRenderer.MeasureText(span.Text, spanFont, Size.Empty,
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                var label = new MirLabel
                {
                    Parent = parent, Font = spanFont, Text = span.Text,
                    Location = new Point(origin.X + width, origin.Y),
                    Size = new Size(Math.Min(size.Width, maxWidth - width), size.Height),
                    BackColour = span.Outline ? Color.Transparent : NpcLayout.ParseColour(span.Background) ?? back,
                    ForeColour = NpcLayout.ParseColour(span.Foreground) ?? fore,
                    OutLine = span.Outline, OutLineColour = Color.Black,
                    DrawFormat = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis,
                    NotControl = span.Link == null,
                };
                if (span.Link != null)
                    label.Click += (_, _) => GameScene.Scene?.NPCDialog?.OpenNoticeLink(span.Link);
                width += label.Size.Width;
                result.Add(label);
            }

            if (centered)
            {
                int margin = (maxWidth - width) / 2;
                foreach (MirLabel label in result)
                    label.Location = label.Location.Add(new Point(margin, 0));
            }

            return result;
        }
    }
}
