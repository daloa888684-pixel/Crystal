using Client.MirControls;
using Client.MirGraphics;
using Client.MirNetwork;
using Client.MirSounds;
using C = ClientPackets;
using S = ServerPackets;

namespace Client.MirScenes.Dialogs
{
    /// <summary>
    /// BOSS 刷新时间界面（claude/boss-timer）。
    /// 打开方式：聊天框输入 @BOSS（服务端 BossTimer.ini 的 AtBossMode=Window/Both）或 @BOSS窗口，或 NPC 脚本 OPENBOSSTIMER。
    /// 服务端给的是“还剩几秒”，界面自己每秒往下数；有 BOSS 数到 0 或每过一分钟自动向服务端要一次新列表。
    /// 界面全部用程序画（不依赖素材图），以后有美术图可以换背景。
    /// </summary>
    public sealed class BossTimerDialog : MirControl
    {
        private const int DialogWidth = 560, DialogHeight = 400;
        private const int RowsPerPage = 14, RowHeight = 20, ListTop = 52;
        private static readonly int[] ColumnX = { 12, 150, 330, 430 };
        private static readonly int[] ColumnW = { 136, 178, 98, 120 };

        private readonly MirLabel TitleLabel, PageLabel, EmptyLabel;
        private readonly MirButton CloseButton;
        private readonly MirLabel PrevButton, NextButton, RefreshButton;
        private readonly MirLabel[] Headers = new MirLabel[4];
        private readonly MirLabel[,] Cells = new MirLabel[RowsPerPage, 4];

        private List<BossTimerRow> _rows = new List<BossTimerRow>();
        private long _receivedTime, _lastSecond = -1, _nextAutoRequest, _nextManualRequest;
        private int _page;
        private bool _zeroRequested;

        public BossTimerDialog()
        {
            Size = new Size(DialogWidth, DialogHeight);
            BackColour = Color.FromArgb(235, 20, 18, 16);
            Border = true;
            BorderColour = Color.FromArgb(255, 150, 120, 70);
            DrawControlTexture = true;
            Movable = true;
            Sort = true;
            Location = new Point((Settings.ScreenWidth - DialogWidth) / 2, (Settings.ScreenHeight - DialogHeight) / 2);

            TitleLabel = new MirLabel
            {
                Parent = this,
                Location = new Point(0, 6),
                Size = new Size(DialogWidth, 20),
                DrawFormat = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter,
                ForeColour = Color.Gold,
                Font = new Font(Settings.FontName, 10F, FontStyle.Bold),
                Text = "BOSS 刷新时间",
                NotControl = true,
            };

            CloseButton = new MirButton
            {
                HoverIndex = 361,
                Index = 360,
                PressedIndex = 362,
                Library = Libraries.Prguse2,
                Location = new Point(DialogWidth - 26, 4),
                Parent = this,
                Sound = SoundList.ButtonA,
            };
            CloseButton.Click += (o, e) => Hide();

            string[] headerText = { "BOSS", "地点", "状态", "上次击杀" };
            for (int c = 0; c < 4; c++)
            {
                Headers[c] = new MirLabel
                {
                    Parent = this,
                    Location = new Point(ColumnX[c], 30),
                    Size = new Size(ColumnW[c], 18),
                    ForeColour = Color.FromArgb(255, 230, 200, 140),
                    Font = new Font(Settings.FontName, 9F, FontStyle.Bold),
                    DrawFormat = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis,
                    Text = headerText[c],
                    NotControl = true,
                };
            }

            for (int r = 0; r < RowsPerPage; r++)
                for (int c = 0; c < 4; c++)
                {
                    Cells[r, c] = new MirLabel
                    {
                        Parent = this,
                        Location = new Point(ColumnX[c], ListTop + r * RowHeight),
                        Size = new Size(ColumnW[c], RowHeight),
                        ForeColour = Color.White,
                        DrawFormat = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis,
                        NotControl = true,
                    };
                }

            EmptyLabel = new MirLabel
            {
                Parent = this,
                Location = new Point(0, ListTop + 40),
                Size = new Size(DialogWidth, 40),
                DrawFormat = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak,
                ForeColour = Color.DarkGray,
                Text = "还没有 BOSS（服务端 Configs\\BossList.txt 里加 BOSS 名单）。",
                NotControl = true,
                Visible = false,
            };

            int footerY = DialogHeight - 36;
            PrevButton = MakeButton("上一页", new Point(16, footerY), 70);
            PrevButton.Click += (o, e) => ChangePage(-1);

            PageLabel = new MirLabel
            {
                Parent = this,
                Location = new Point(90, footerY),
                Size = new Size(70, 24),
                DrawFormat = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter,
                ForeColour = Color.White,
                NotControl = true,
            };

            NextButton = MakeButton("下一页", new Point(164, footerY), 70);
            NextButton.Click += (o, e) => ChangePage(1);

            RefreshButton = MakeButton("刷  新", new Point(DialogWidth - 96, footerY), 80);
            RefreshButton.Click += (o, e) =>
            {
                if (CMain.Time < _nextManualRequest) return;
                _nextManualRequest = CMain.Time + 2000;
                Request();
            };

            BeforeDraw += (o, e) => Tick();
            MouseWheel += (o, e) => ChangePage(e.Delta > 0 ? -1 : 1);

            RefreshRows();
        }

        private MirLabel MakeButton(string text, Point location, int width)
        {
            MirLabel button = new MirLabel
            {
                Parent = this,
                Location = location,
                Size = new Size(width, 24),
                DrawFormat = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter,
                BackColour = Color.FromArgb(255, 70, 50, 25),
                Border = true,
                BorderColour = Color.FromArgb(255, 200, 160, 90),
                ForeColour = Color.Gold,
                Text = text,
                Sound = SoundList.ButtonA,
            };
            button.MouseEnter += (o, e) => button.BackColour = Color.FromArgb(255, 110, 80, 35);
            button.MouseLeave += (o, e) => button.BackColour = Color.FromArgb(255, 70, 50, 25);
            return button;
        }

        private int PageCount => Math.Max(1, (_rows.Count + RowsPerPage - 1) / RowsPerPage);

        private void ChangePage(int delta)
        {
            int page = Math.Clamp(_page + delta, 0, PageCount - 1);
            if (page == _page) return;
            _page = page;
            RefreshRows();
        }

        private void Request()
        {
            _nextAutoRequest = CMain.Time + 60000;
            Network.Enqueue(new C.BossTimerRequest());
        }

        //收到封包到现在过了几秒，用来本地倒数
        private long Elapsed => Math.Max(0, (CMain.Time - _receivedTime) / 1000);

        private void Tick()
        {
            if (!Visible) return;

            long second = CMain.Time / 1000;
            if (second == _lastSecond) return;
            _lastSecond = second;

            RefreshRows();

            //有 BOSS 数到 0（多等 3 秒让服务端刷出来）或者一分钟没更新，就要一次新列表
            bool due = CMain.Time >= _nextAutoRequest;
            if (!due && !_zeroRequested)
                foreach (BossTimerRow row in _rows)
                    if (row.Alive == 0 && row.RemainSeconds - Elapsed <= -3)
                    {
                        due = true;
                        _zeroRequested = true; //这一份列表只因为数到 0 要一次，服务端还没刷出来就等一分钟后的自动刷新
                        break;
                    }

            if (due) Request();
        }

        private static string FormatRemain(long seconds)
        {
            if (seconds >= 3600) return $"{seconds / 3600}时{seconds % 3600 / 60:00}分{seconds % 60:00}秒";
            if (seconds >= 60) return $"{seconds / 60}分{seconds % 60:00}秒";
            return $"{seconds}秒";
        }

        private void RefreshRows()
        {
            _page = Math.Clamp(_page, 0, PageCount - 1);
            EmptyLabel.Visible = _rows.Count == 0;
            PageLabel.Text = $"{_page + 1}/{PageCount}";

            long elapsed = Elapsed;

            for (int r = 0; r < RowsPerPage; r++)
            {
                int index = _page * RowsPerPage + r;
                BossTimerRow row = index < _rows.Count ? _rows[index] : null;

                if (row == null)
                {
                    for (int c = 0; c < 4; c++) Cells[r, c].Text = string.Empty;
                    continue;
                }

                string state;
                Color stateColour;
                if (row.Alive > 0)
                {
                    state = row.Alive > 1 ? $"已刷新 x{row.Alive}" : "已刷新";
                    stateColour = Color.Lime;
                }
                else
                {
                    long remain = row.RemainSeconds - elapsed;
                    if (remain > 0)
                    {
                        state = FormatRemain(remain);
                        stateColour = remain <= 60 ? Color.OrangeRed : remain <= 300 ? Color.Yellow : Color.White;
                    }
                    else
                    {
                        state = "即将刷新";
                        stateColour = Color.OrangeRed;
                    }
                }

                string last = row.LastDeath;
                if (row.Killer.Length > 0) last = last.Length > 0 ? $"{last} {row.Killer}" : row.Killer;
                if (last.Length == 0) last = "-";

                Cells[r, 0].Text = row.Name;
                Cells[r, 0].ForeColour = Color.Gold;
                Cells[r, 1].Text = row.Where;
                Cells[r, 2].Text = state;
                Cells[r, 2].ForeColour = stateColour;
                Cells[r, 3].Text = last;
                Cells[r, 3].ForeColour = Color.Silver;
            }
        }

        //服务端下发列表
        public void ReceiveList(S.BossTimerList p)
        {
            _rows = p.Rows ?? new List<BossTimerRow>();
            _receivedTime = CMain.Time;
            _nextAutoRequest = CMain.Time + 60000;
            _lastSecond = -1;
            _zeroRequested = false;
            if (!string.IsNullOrEmpty(p.Title)) TitleLabel.Text = p.Title;

            RefreshRows();
            if (p.Open && !Visible) Show();
        }

        public override void Show()
        {
            if (Visible) return;
            base.Show();
            _page = 0;
            RefreshRows();
        }
    }
}
