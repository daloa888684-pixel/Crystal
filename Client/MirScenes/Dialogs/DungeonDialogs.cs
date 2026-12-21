using Client.MirControls;
using Client.MirNetwork;
using Client.MirSounds;
using C = ClientPackets;
using S = ServerPackets;

namespace Client.MirScenes.Dialogs
{
    /// <summary>
    /// 副本倒计时（feature: claude/dungeon）。屏幕上方居中显示：副本名、剩余时间、进度。
    /// 服务端只在进入、杀怪、结算时发一次，剩余秒数客户端自己按本地时间往下走。
    /// 全部用程序画（不依赖素材图）。
    /// </summary>
    public sealed class DungeonTimerControl : MirControl
    {
        private const int ControlWidth = 360, ControlHeight = 44;

        private readonly MirLabel TitleLabel, StatusLabel;
        private string _name = string.Empty;
        private long _endTime;
        private bool _unlimited, _finished;
        private int _lastShown = int.MinValue;

        public DungeonTimerControl()
        {
            Size = new Size(ControlWidth, ControlHeight);
            Location = new Point((Settings.ScreenWidth - ControlWidth) / 2, 60);
            BackColour = Color.FromArgb(150, 0, 0, 0);
            DrawControlTexture = true;
            NotControl = true;

            TitleLabel = new MirLabel
            {
                Parent = this,
                Location = new Point(0, 2),
                Size = new Size(ControlWidth, 20),
                DrawFormat = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter,
                ForeColour = Color.Gold,
                Font = new Font(Settings.FontName, 11F, FontStyle.Bold),
                OutLine = true,
                NotControl = true,
            };

            StatusLabel = new MirLabel
            {
                Parent = this,
                Location = new Point(0, 22),
                Size = new Size(ControlWidth, 20),
                DrawFormat = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter,
                ForeColour = Color.White,
                OutLine = true,
                NotControl = true,
            };
        }

        public void Receive(S.DungeonTimer p)
        {
            if (!p.Show)
            {
                Visible = false;
                return;
            }

            _name = p.Name ?? string.Empty;
            _finished = p.Finished;
            _unlimited = p.SecondsLeft < 0;
            _endTime = CMain.Time + Math.Max(0, p.SecondsLeft) * 1000L;
            StatusLabel.Text = p.Status ?? string.Empty;
            StatusLabel.ForeColour = _finished ? Color.LightGreen : Color.White;
            _lastShown = int.MinValue;
            Visible = true;
            Process();
        }

        public void Process()
        {
            if (!Visible) return;

            int left = _unlimited ? -1 : (int)Math.Max(0, (_endTime - CMain.Time + 999) / 1000);
            if (left == _lastShown) return;
            _lastShown = left;

            string time = left < 0 ? "不限时" : TimeText(left);
            TitleLabel.Text = _finished
                ? string.Format("【{0}】 {1} 后离开", _name, time)
                : string.Format("【{0}】 剩余 {1}", _name, time);
            TitleLabel.ForeColour = !_finished && left >= 0 && left <= 30 ? Color.OrangeRed : Color.Gold;
        }

        public static string TimeText(int seconds)
        {
            seconds = Math.Max(0, seconds);
            return seconds >= 3600
                ? string.Format("{0}:{1:00}:{2:00}", seconds / 3600, seconds / 60 % 60, seconds % 60)
                : string.Format("{0:00}:{1:00}", seconds / 60, seconds % 60);
        }
    }

    /// <summary>
    /// 副本结算面板：结果、评级、用时、击杀，两个按钮“确定”和“离开副本”。
    /// 奖励由服务端脚本发，面板只显示结果。
    /// </summary>
    public sealed class DungeonResultDialog : MirControl
    {
        private const int DialogWidth = 280, DialogHeight = 210;

        private readonly MirLabel TitleLabel, ResultLabel, GradeLabel, InfoLabel, HintLabel;
        private readonly MirLabel OkButton, LeaveButton;
        private long _nextSend;

        public DungeonResultDialog()
        {
            Size = new Size(DialogWidth, DialogHeight);
            BackColour = Color.FromArgb(235, 24, 20, 16);
            Border = true;
            BorderColour = Color.FromArgb(255, 150, 120, 70);
            DrawControlTexture = true;
            Movable = true;
            Sort = true;
            Location = new Point((Settings.ScreenWidth - DialogWidth) / 2, (Settings.ScreenHeight - DialogHeight) / 2 - 60);

            TitleLabel = new MirLabel
            {
                Parent = this,
                Location = new Point(0, 8),
                Size = new Size(DialogWidth, 20),
                DrawFormat = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter,
                ForeColour = Color.Gold,
                Font = new Font(Settings.FontName, 10F, FontStyle.Bold),
                NotControl = true,
            };

            ResultLabel = new MirLabel
            {
                Parent = this,
                Location = new Point(0, 34),
                Size = new Size(DialogWidth, 22),
                DrawFormat = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter,
                Font = new Font(Settings.FontName, 12F, FontStyle.Bold),
                NotControl = true,
            };

            GradeLabel = new MirLabel
            {
                Parent = this,
                Location = new Point(0, 60),
                Size = new Size(DialogWidth, 44),
                DrawFormat = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter,
                Font = new Font(Settings.FontName, 24F, FontStyle.Bold),
                OutLine = true,
                NotControl = true,
            };

            InfoLabel = new MirLabel
            {
                Parent = this,
                Location = new Point(0, 108),
                Size = new Size(DialogWidth, 20),
                DrawFormat = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter,
                ForeColour = Color.White,
                NotControl = true,
            };

            HintLabel = new MirLabel
            {
                Parent = this,
                Location = new Point(10, 132),
                Size = new Size(DialogWidth - 20, 34),
                DrawFormat = TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak,
                ForeColour = Color.DarkGray,
                NotControl = true,
            };

            OkButton = CreateTextButton("确定", new Point(30, 172));
            OkButton.Click += (o, e) => Hide();

            LeaveButton = CreateTextButton("离开副本", new Point(DialogWidth - 130, 172));
            LeaveButton.Click += (o, e) =>
            {
                if (CMain.Time < _nextSend) return;
                _nextSend = CMain.Time + 1000;
                Network.Enqueue(new C.Chat { Message = "@离开副本" });
                Hide();
            };
        }

        private MirLabel CreateTextButton(string text, Point location)
        {
            MirLabel button = new MirLabel
            {
                Parent = this,
                Location = location,
                Size = new Size(100, 24),
                DrawFormat = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter,
                BackColour = Color.FromArgb(255, 70, 50, 25),
                Border = true,
                BorderColour = Color.FromArgb(255, 200, 160, 90),
                ForeColour = Color.White,
                Text = text,
                Sound = SoundList.ButtonA,
            };
            button.MouseEnter += (o, e) => button.BackColour = Color.FromArgb(255, 110, 80, 35);
            button.MouseLeave += (o, e) => button.BackColour = Color.FromArgb(255, 70, 50, 25);
            return button;
        }

        public void Receive(S.DungeonResult p)
        {
            if (!p.ShowPanel) return;

            bool clear = p.Result == 0;
            TitleLabel.Text = string.Format("【{0}】结算", p.Name);
            ResultLabel.Text = ResultName(p.Result);
            ResultLabel.ForeColour = clear ? Color.LightGreen : Color.OrangeRed;

            GradeLabel.Text = string.IsNullOrEmpty(p.Grade) ? "-" : p.Grade;
            GradeLabel.ForeColour = GradeColour(p.Grade, clear);

            InfoLabel.Text = string.Format("用时 {0}    击杀 {1}", DungeonTimerControl.TimeText(p.UsedSeconds), p.Kills);
            HintLabel.Text = p.StaySeconds > 0
                ? string.Format("{0} 秒后自动传出副本，也可以点“离开副本”马上走。", p.StaySeconds)
                : "即将传出副本。";

            Visible = true;
            BringToFront();
        }

        private static string ResultName(byte result)
        {
            switch (result)
            {
                case 0: return "通关成功";
                case 1: return "时间到，挑战失败";
                case 3: return "已放弃";
                default: return "挑战失败";
            }
        }

        private static Color GradeColour(string grade, bool clear)
        {
            if (!clear) return Color.Gray;
            switch ((grade ?? string.Empty).Trim().ToUpperInvariant())
            {
                case "SSS": case "SS": case "S": return Color.Gold;
                case "A": return Color.Violet;
                case "B": return Color.DeepSkyBlue;
                default: return Color.White;
            }
        }
    }
}
