namespace Server;

internal static class M2HintTheme
{
    internal static void Apply(ToolTip tip)
    {
        if (tip.OwnerDraw || Settings.M2HintBackground.Length == 0 ||
            NpcLayout.ParseColour(Settings.M2HintBackground) is not Color background) return;

        double luminance = 0.2126 * Linear(background.R) +
            0.7152 * Linear(background.G) + 0.0722 * Linear(background.B);
        Color text = luminance < 0.179 ? Color.White : Color.Black;
        tip.BackColor = background;
        tip.ForeColor = text;
        tip.OwnerDraw = true;
        tip.Draw += (_, args) =>
        {
            using var fill = new SolidBrush(background);
            args.Graphics.FillRectangle(fill, args.Bounds);
            ControlPaint.DrawBorder(args.Graphics, args.Bounds, SystemColors.WindowFrame, ButtonBorderStyle.Solid);
            TextRenderer.DrawText(args.Graphics, args.ToolTipText, args.Font, Rectangle.Inflate(args.Bounds, -3, -2),
                text, TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak | TextFormatFlags.VerticalCenter);
        };
    }

    private static double Linear(byte channel)
    {
        double sRgb = channel / 255.0;
        return sRgb <= 0.04045 ? sRgb / 12.92 : Math.Pow((sRgb + 0.055) / 1.055, 2.4);
    }
}
