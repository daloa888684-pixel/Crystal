using Client.MirControls;
using Client.MirGraphics;
using Client.MirNetwork;
using Client.MirSounds;
using C = ClientPackets;
using S = ServerPackets;

namespace Client.MirScenes.Dialogs
{
    /// <summary>
    /// 称号 / 时装 / 翅膀 窗口（占位界面：纯色底 + 文字，没有用任何图片资源）。
    /// 打开方式：聊天框输入 @称号（或 @时装、@翅膀）。
    /// 佩戴/卸下只是发送 @称号 编号 / @称号 0 给服务端，规则全在服务端。
    /// 以后换成 GOM 成品 UI 时，只要保留 Entries 数据和发送的命令即可。
    /// </summary>
    public sealed class ExtraLookDialog : MirControl
    {
        private const int RowCount = 8, RowHeight = 30, DialogWidth = 340, DialogHeight = 360;
        private static readonly string[] KindNames = { "称号", "时装", "翅膀" };

        private readonly MirLabel TitleLabel, RebirthLabel, EmptyLabel, PageLabel, CloseLabel, RebirthButton, PrevButton, NextButton;
        private readonly MirLabel[] TabLabels = new MirLabel[3];
        private readonly MirLabel[] NameLabels = new MirLabel[RowCount];
        private readonly MirLabel[] DescLabels = new MirLabel[RowCount];
        private readonly MirLabel[] WearLabels = new MirLabel[RowCount];

        private List<S.ExtraLookEntry> Entries = new List<S.ExtraLookEntry>();
        private byte Kind;
        private int Page;

        private static readonly Color Panel = Color.FromArgb(230, 20, 18, 14),
                                      Line = Color.FromArgb(255, 120, 95, 50),
                                      Gold = Color.FromArgb(255, 220, 180, 90);

        public ExtraLookDialog()
        {
            Size = new Size(DialogWidth, DialogHeight);
            DrawControlTexture = true;
            BackColour = Panel;
            Border = true;
            BorderColour = Line;
            Movable = true;
            Sort = true;
            Location = new Point((Settings.ScreenWidth - DialogWidth) / 2, (Settings.ScreenHeight - DialogHeight) / 2);

            TitleLabel = new MirLabel
            {
                Parent = this,
                Location = new Point(0, 6),
                Size = new Size(DialogWidth, 20),
                DrawFormat = TextFormatFlags.HorizontalCenter,
                ForeColour = Gold,
                Text = "称号 / 时装 / 翅膀",
                NotControl = true,
            };

            CloseLabel = MakeButton("关闭", new Point(DialogWidth - 44, 6));
            CloseLabel.Click += (o, e) => Hide();

            RebirthLabel = new MirLabel
            {
                Parent = this,
                Location = new Point(12, 30),
                Size = new Size(DialogWidth - 90, 18),
                ForeColour = Color.White,
                NotControl = true,
            };

            RebirthButton = MakeButton("转生", new Point(DialogWidth - 60, 30));
            RebirthButton.Click += (o, e) => Network.Enqueue(new C.Chat { Message = "@转生" });

            for (int i = 0; i < TabLabels.Length; i++)
            {
                byte kind = (byte)i;
                TabLabels[i] = MakeButton(KindNames[i], new Point(12 + i * 70, 56));
                TabLabels[i].Click += (o, e) =>
                {
                    if (GameScene.RefuseClosed(TabFeature(kind))) return;
                    Kind = kind;
                    Page = 0;
                    RefreshRows();
                };
            }

            for (int i = 0; i < RowCount; i++)
            {
                int y = 84 + i * RowHeight;
                int row = i;

                NameLabels[i] = new MirLabel { Parent = this, Location = new Point(12, y), Size = new Size(110, 16), NotControl = true };
                DescLabels[i] = new MirLabel { Parent = this, Location = new Point(12, y + 14), Size = new Size(DialogWidth - 80, 14), ForeColour = Color.FromArgb(255, 170, 170, 170), NotControl = true };
                WearLabels[i] = MakeButton("佩戴", new Point(DialogWidth - 60, y + 4));
                WearLabels[i].Click += (o, e) => ToggleRow(row);
            }

            EmptyLabel = new MirLabel
            {
                Parent = this,
                Location = new Point(12, 90),
                Size = new Size(DialogWidth - 24, 40),
                ForeColour = Color.FromArgb(255, 170, 170, 170),
                NotControl = true,
            };

            PrevButton = MakeButton("上一页", new Point(12, DialogHeight - 26));
            PrevButton.Click += (o, e) => { if (Page > 0) { Page--; RefreshRows(); } };
            NextButton = MakeButton("下一页", new Point(DialogWidth - 64, DialogHeight - 26));
            NextButton.Click += (o, e) => { Page++; RefreshRows(); };
            PageLabel = new MirLabel { Parent = this, Location = new Point(0, DialogHeight - 26), Size = new Size(DialogWidth, 16), DrawFormat = TextFormatFlags.HorizontalCenter, ForeColour = Color.White, NotControl = true };
        }

        private MirLabel MakeButton(string text, Point location)
        {
            MirLabel label = new MirLabel
            {
                Parent = this,
                Location = location,
                AutoSize = true,
                Text = "[" + text + "]",
                ForeColour = Gold,
                Sound = SoundList.ButtonA,
            };
            label.MouseEnter += (o, e) => label.ForeColour = Color.White;
            label.MouseLeave += (o, e) => label.ForeColour = Gold;
            return label;
        }

        public void SetInfo(S.UserExtraInfo p)
        {
            Entries = p.Entries ?? new List<S.ExtraLookEntry>();
            RebirthLabel.Text = p.MaxRebirth > 0 ? string.Format("转生：{0} / {1}", p.RebirthLevel, p.MaxRebirth) : GameFeatures.ClosedNotice;
            RebirthButton.Visible = p.MaxRebirth > 0 && p.RebirthLevel < p.MaxRebirth;
            RefreshRows();
        }

        private List<S.ExtraLookEntry> Current()
        {
            return Entries.Where(e => e.Kind == Kind).ToList();
        }

        private void RefreshRows()
        {
            for (int i = 0; i < TabLabels.Length; i++)
                TabLabels[i].Text = i == Kind ? "【" + KindNames[i] + "】" : "[" + KindNames[i] + "]";

            List<S.ExtraLookEntry> list = Current();
            int pages = Math.Max(1, (list.Count + RowCount - 1) / RowCount);
            if (Page >= pages) Page = pages - 1;
            if (Page < 0) Page = 0;

            for (int i = 0; i < RowCount; i++)
            {
                int index = Page * RowCount + i;
                bool show = index < list.Count;
                NameLabels[i].Visible = DescLabels[i].Visible = WearLabels[i].Visible = show;
                if (!show) continue;

                S.ExtraLookEntry entry = list[index];
                NameLabels[i].Text = (entry.Active ? "★ " : "") + entry.Name;
                NameLabels[i].ForeColour = entry.Colour.A == 0 ? Color.White : entry.Colour;
                DescLabels[i].Text = string.IsNullOrEmpty(entry.Description) ? "无属性" : entry.Description;
                WearLabels[i].Text = entry.Active ? "[卸下]" : "[佩戴]";
            }

            EmptyLabel.Visible = list.Count == 0;
            EmptyLabel.Text = "还没有" + KindNames[Kind] + "。\n可以通过 NPC 脚本或 GM 命令获得。";
            PageLabel.Text = list.Count == 0 ? string.Empty : string.Format("{0} / {1}", Page + 1, pages);
            PrevButton.Visible = Page > 0;
            NextButton.Visible = Page < pages - 1;
        }

        private void ToggleRow(int row)
        {
            List<S.ExtraLookEntry> list = Current();
            int index = Page * RowCount + row;
            if (index >= list.Count) return;

            S.ExtraLookEntry entry = list[index];
            Network.Enqueue(new C.Chat { Message = "@" + KindNames[Kind] + " " + (entry.Active ? 0 : entry.Index) });
        }

        public void Toggle()
        {
            if (Visible) Hide();
            else Show();
        }

        internal bool IsEtPage(EtDialogId id) => Kind == (id == EtDialogId.Title ? 0 : 1);

        internal void SelectEtPage(EtDialogId id)
        {
            Kind = (byte)(id == EtDialogId.Title ? 0 : 1);
            Page = 0;
        }

        private static GameFeature TabFeature(byte kind) => kind switch
        {
            0 => GameFeature.Titles,
            1 => GameFeature.Fashion,
            _ => GameFeature.None
        };

        public override void Show()
        {
            if (GameScene.RefuseClosed(GameFeature.Appearance)) return;
            if (GameScene.Scene?.DisabledFeatures.Blocks(TabFeature(Kind)) == true)
            {
                Kind = (byte)(!GameScene.Scene.DisabledFeatures.Blocks(GameFeature.Titles) ? 0 :
                    !GameScene.Scene.DisabledFeatures.Blocks(GameFeature.Fashion) ? 1 : 2);
                Page = 0;
            }
            base.Show();
            RefreshRows();
        }
    }
}
