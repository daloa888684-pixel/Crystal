using Microsoft.VisualBasic.PowerPacks;
using Server.MirForms.VisualMapInfo.Class;

namespace Server.MirForms.VisualMapInfo.Control
{
    public partial class MineEntry : UserControl
    {
        public RectangleShape RegionHighlight = new RectangleShape();

        public byte MineIndex;
        public bool RegionHidden = false;

        Point MouseDownLocation;

        public int X, Y;

        public ushort tempRange;

        private Server.MirDatabase.MineZone _source = new();

        public void Edit(Server.MirDatabase.MineZone zone)
        {
            _source = zone;
            MineIndex = zone.Mine;
            X = zone.Location.X;
            Y = zone.Location.Y;
            Range = zone.Size;
        }

        public Server.MirDatabase.MineZone Apply()
        {
            _source.Mine = MineIndex;
            _source.Location = new Point(X, Y);
            _source.Size = Range;
            return _source;
        }
        public ushort Range
        {
            get => (ushort)(tempRange);
            set
            {
                tempRange = 0;

                if (value > 0)
                    tempRange = (ushort)(value);

                RegionHighlight.Size = new Size(
                    tempRange * 2 * VisualizerGlobal.ZoomLevel,
                    tempRange * 2 * VisualizerGlobal.ZoomLevel);

                RegionHighlight.Left = (X - value) * VisualizerGlobal.ZoomLevel;
                RegionHighlight.Top = (Y - value) * VisualizerGlobal.ZoomLevel;

                Details.Text = $"X: {X.ToString()} | Y: {Y.ToString()} | Range: {Range.ToString()}";
            }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var parms = base.CreateParams;
                parms.Style &= ~0x02000000;  // Turn off WS_CLIPCHILDREN
                return parms;
            }
        }

        public MineEntry()
        {
            InitializeComponent();
            UiLocalizer.Apply(this);
            InitializeRegionHighlight();
        }

        private void InitializeRegionHighlight()
        {
            RegionHighlight.Visible = false;
            RegionHighlight.BorderColor = Color.Lime;
            RegionHighlight.FillColor = Color.FromArgb(30, 200, 0, 200);

            RegionHighlight.BorderWidth = 2;
            RegionHighlight.MouseMove += new System.Windows.Forms.MouseEventHandler(this.Region_MouseMove);
            RegionHighlight.MouseDown += new System.Windows.Forms.MouseEventHandler(this.Region_MouseDown);
            RegionHighlight.MouseEnter += new System.EventHandler(this.Region_MouseEnter);
            RegionHighlight.MouseLeave += new System.EventHandler(this.Region_MouseLeave);
            RegionHighlight.MouseClick += new System.Windows.Forms.MouseEventHandler(RegionHighlight_MouseClick);
            RegionHighlight.MouseHover += RegionHighlight_MouseHover;
        }


        #region "Start RegionHighlight Methods"

        private void Region_MouseLeave(object sender, EventArgs e)
        {
            if (RegionHighlight.Visible)
                this.BackColor = Color.White;
            else
                this.BackColor = Color.Silver;

            RegionHighlight.BorderColor = Color.Lime;
            RegionHighlight.FillStyle = FillStyle.Transparent;
        }

        private void Region_MouseEnter(object sender, EventArgs e)
        {
            if (!RegionHighlight.Visible) return;

            this.BackColor = Color.MediumOrchid;

            RegionHighlight.BorderColor = Color.MediumOrchid;
            RegionHighlight.FillStyle = FillStyle.Solid;
            RegionHighlight.Cursor = VisualizerGlobal.Cursor;
        }

        private void Region_MouseDown(object sender, MouseEventArgs e)
        {
            RegionHighlight.BringToFront();

            this.BackColor = Color.Orange;
            RegionHighlight.BorderColor = Color.Orange;

            if (VisualizerGlobal.SelectedTool == VisualizerGlobal.Tool.Select) return;

            MouseDownLocation = e.Location;
        }

        private void Region_MouseMove(object sender, MouseEventArgs e)
        {
            if (VisualizerGlobal.SelectedTool == VisualizerGlobal.Tool.Select) return;
            if (VisualizerGlobal.SelectedTool == VisualizerGlobal.Tool.Add) return;

            if (e.Button == System.Windows.Forms.MouseButtons.Left)
                if (VisualizerGlobal.SelectedTool == VisualizerGlobal.Tool.Move)
                {
                    RegionHighlight.Left = e.X + RegionHighlight.Left - MouseDownLocation.X;
                    RegionHighlight.Top = e.Y + RegionHighlight.Top - MouseDownLocation.Y;

                    X = (RegionHighlight.Left + Range) / VisualizerGlobal.ZoomLevel;
                    Y = (RegionHighlight.Top + Range) / VisualizerGlobal.ZoomLevel;

                    Range = tempRange;
                }
                else if (VisualizerGlobal.SelectedTool == VisualizerGlobal.Tool.Resize)
                    Range = (ushort)Math.Clamp(Range + (MouseDownLocation.X - e.Location.X) / VisualizerGlobal.ZoomLevel, 0, ushort.MaxValue);

            if (e.Button == System.Windows.Forms.MouseButtons.Right)
                if (VisualizerGlobal.SelectedTool == VisualizerGlobal.Tool.Move)
                    Range = (ushort)Math.Clamp(Range + (MouseDownLocation.X - e.Location.X) / VisualizerGlobal.ZoomLevel, 0, ushort.MaxValue);
                else
                    return;
        }

        private void RegionHighlight_MouseClick(object sender, MouseEventArgs e)
        {
            if (VisualizerGlobal.SelectedTool == VisualizerGlobal.Tool.Focus)
            {
                VisualizerGlobal.SelectedFocusType = VisualizerGlobal.FocusType.Mining;
                VisualizerGlobal.FocusMineEntry = this;
                VisualizerGlobal.FocusModeActive = true;
            }

            MineComboBox.Focus();
        }

        private void RegionHighlight_MouseHover(object sender, EventArgs e)
        {
            RegionHighlight.Cursor = VisualizerGlobal.Cursor;
        }

        #endregion "End RegionHighlight Methods"

        public void UpdateForFocus()
        {
            RegionHighlight.Left = X * VisualizerGlobal.ZoomLevel;
            RegionHighlight.Top = Y * VisualizerGlobal.ZoomLevel;
            Range = tempRange;
        }

        public void RemoveEntry()
        {
            RegionHighlight.Dispose();
            this.Dispose();
        }

        public void HideControl()
        {
            RegionHighlight.Visible = false;
        }

        public void ShowControl()
        {
            RegionHighlight.Visible = true;
        }

        public void HideRegion()
        {
            RegionHighlight.Visible = false;
            this.BackColor = Color.Silver;
            RegionHidden = true;
        }

        public void ShowRegion()
        {
            RegionHighlight.Visible = true;
            this.BackColor = Color.White;
            RegionHidden = false;
        }

        private void MineComboBox_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (MineComboBox.SelectedIndex >= 0) MineIndex = Convert.ToByte(MineComboBox.SelectedIndex);
        }

        private void MineEntry_Load(object sender, EventArgs e)
        {
            List<string> mineSetItems = new() { { "Disabled" } };
            Settings.MineSetList.ForEach(x => mineSetItems.Add(x.Name));
            byte mine = MineIndex; // 绑名单时会先选到第一项，把编号冲成 0
            MineComboBox.DataSource = mineSetItems;

            MineComboBox.SelectedIndex = mine < mineSetItems.Count ? mine : -1;
            MineIndex = mine;

            Details.Text = $"X: {X.ToString()} | Y: {Y.ToString()} | Range: {Range.ToString()}";
        }

        private void Details_DoubleClick(object sender, EventArgs e)
        {
            Forms.MiningDetailForm MiningDetail = new Forms.MiningDetailForm();

            MiningDetail.X.Text = X.ToString();
            MiningDetail.Y.Text = Y.ToString();
            MiningDetail.Range.Text = Range.ToString();

            MiningDetail.ShowDialog();

            if (short.TryParse(MiningDetail.X.Text, out short x)) X = x;
            if (short.TryParse(MiningDetail.Y.Text, out short y)) Y = y;
            Range = ushort.TryParse(MiningDetail.Range.Text, out ushort range) ? range : Range;

            MiningDetail.Dispose();
        }
    }
}