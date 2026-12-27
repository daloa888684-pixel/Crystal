using System.Drawing.Drawing2D;

namespace Server
{
    /// <summary>背包排列选择：每种一张小示意图，点一下选中（claude/bag-layouts）。</summary>
    internal sealed class BagLayoutPicker : Panel
    {
        public const string PlayerChoiceCaption = "允许玩家在背包上自己换（玩家点背包顶上的「换」字，只影响他自己）";

        private new const float Scale = 0.22F;
        private readonly RadioButton[] _choices = new RadioButton[BagLayouts.Count];
        private readonly ToolTip _hints = new();

        public BagLayoutPicker()
        {
            for (int i = 0; i < _choices.Length; i++)
            {
                var kind = (BagLayoutKind)i;
                _choices[i] = new RadioButton
                {
                    Name = "BagLayout" + i,
                    Text = BagLayouts.Caption(kind),
                    AccessibleName = BagLayouts.Caption(kind),
                    Appearance = Appearance.Button,
                    FlatStyle = FlatStyle.Flat,
                    Size = new Size(146, 128),
                    TextAlign = ContentAlignment.BottomCenter,
                    ImageAlign = ContentAlignment.TopCenter,
                    Image = Sketch(kind),
                };
                _choices[i].FlatAppearance.BorderColor = Color.Silver;
                _choices[i].FlatAppearance.CheckedBackColor = Color.FromArgb(255, 236, 190);
                Controls.Add(_choices[i]);
            }
            _hints.SetToolTip(_choices[(int)BagLayoutKind.Patch],
                $"位置写在客户端「布局\\{BagLayouts.File}.txt」里，用「{BagLayouts.PatchState}/」开头的段。没有这个文件时玩家看到两页。");
            _choices[0].Checked = true;
            Arrange();
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            Arrange();
        }

        /// <summary>按宽度换行，高度跟着行数走，下面不留空白。</summary>
        private void Arrange()
        {
            if (_choices[^1] == null) return;
            int stepX = _choices[0].Width + 6, stepY = _choices[0].Height + 6;
            int columns = Math.Max(1, (Width + 6) / stepX);
            for (int i = 0; i < _choices.Length; i++)
                _choices[i].Location = new Point(i % columns * stepX, i / columns * stepY);
            Height = (_choices.Length + columns - 1) / columns * stepY;
        }

        public BagLayoutKind Selected
        {
            get => (BagLayoutKind)Math.Max(0, Array.FindIndex(_choices, choice => choice.Checked));
            set => _choices[(int)value].Checked = true;
        }

        /// <summary>按真实比例缩小画，尺寸和客户端用的是同一份。</summary>
        private static Bitmap Sketch(BagLayoutKind kind)
        {
            var picture = new Bitmap(140, 92);
            using var g = Graphics.FromImage(picture);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (kind == BagLayoutKind.TwoPages) Bag(new Point(26, 4), BagLayouts.Shape(kind), dim: true);
            if (kind == BagLayoutKind.Patch)
            {
                using var dash = new Pen(Color.FromArgb(150, 110, 60), 2) { DashStyle = DashStyle.Dash };
                g.DrawRectangle(dash, 27, 10, 86, 70);
                using var font = new Font(Control.DefaultFont.FontFamily, 10F, FontStyle.Bold);
                TextRenderer.DrawText(g, "布局文件", font, new Rectangle(27, 10, 86, 70), Color.FromArgb(120, 80, 30),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return picture;
            }

            var shape = BagLayouts.Shape(kind);
            Bag(kind == BagLayoutKind.TwoPages ? new Point(42, 28) : new Point((int)(picture.Width - shape.Size.Width * Scale) / 2,
                (int)(picture.Height - shape.Size.Height * Scale) / 2), shape, false);
            return picture;

            void Bag(Point at, BagShape bag, bool dim)
            {
                using var back = new SolidBrush(dim ? Color.FromArgb(120, 105, 85) : Color.FromArgb(58, 46, 34));
                using var edge = new Pen(Color.FromArgb(190, 150, 80));
                using var cell = new SolidBrush(dim ? Color.FromArgb(150, 135, 112) : Color.FromArgb(132, 108, 74));
                using var tab = new SolidBrush(Color.FromArgb(160, 50, 40));
                g.FillRectangle(back, at.X, at.Y, bag.Size.Width * Scale, bag.Size.Height * Scale);
                g.DrawRectangle(edge, at.X, at.Y, bag.Size.Width * Scale, bag.Size.Height * Scale);
                g.FillRectangle(tab, at.X + 2, at.Y + 2, 15, 5);
                for (int i = 0; i < bag.Columns * bag.Rows; i++)
                {
                    var spot = bag.Cell(i);
                    g.FillRectangle(cell, at.X + spot.X * Scale, at.Y + spot.Y * Scale,
                        BagShape.StepX * Scale - 1.5F, BagShape.StepY * Scale - 1.5F);
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                foreach (var choice in _choices) choice.Image?.Dispose();
                _hints.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
