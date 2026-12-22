using Client.MirControls;
using Client.MirGraphics;

namespace Client.MirScenes.Dialogs
{
    public class ChatNoticeDialog : MirImageControl
    {
        public MirImageControl Layout;
        public MirLabel TextLabel1, TextLabel2;
        private long ViewTime = 10000;
        private long CurrentTime = 0;
        private List<MirLabel> _richLines = new();
        private UserItem _linkedItem;

        public ChatNoticeDialog()
        {
            Index = 1361;
            Library = Libraries.Prguse;
            Movable = false;
            Sort = false;
            Location = new Point(Settings.ScreenWidth / 2 - Size.Width / 2, Settings.ScreenHeight / 6 - Size.Height / 2);
            Opacity = 0.7F;

            TextLabel1 = new MirLabel
            {
                Text = "",
                Font = new Font(Settings.FontName, 10F),
                DrawFormat = TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter,
                Parent = this,
                NotControl = true,
                Location = new Point(0, -6),
                Size = new Size(660, 40),
                ForeColour = Color.Yellow,
                OutLineColour = Color.Black,
            };

            TextLabel2 = new MirLabel
            {
                Text = "",
                Font = new Font(Settings.FontName, 15F),
                DrawFormat = TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter,
                Parent = this,
                NotControl = true,
                Location = new Point(0, 0),
                Size = new Size(660, 40),
                ForeColour = Color.Yellow,
                OutLineColour = Color.Black,
            };

            Layout = new MirImageControl
            {
                Index = 1360,
                Library = Libraries.Prguse,
                Location = new Point(0, 0),
                Parent = this,
                NotControl = true
            };

            AfterDraw += ChatNotice_AfterDraw;
            Click += (_, _) =>
            {
                if (_linkedItem != null) GameScene.Scene.CreateItemLabel(_linkedItem);
            };
            MouseLeave += (_, _) => CloseLinkedTooltip();
        }

        private void ChatNotice_AfterDraw(object sender, EventArgs e)
        {

            if (CurrentTime < CMain.Time)
            {
                CloseLinkedTooltip();
                Hide();
            }
        }

        public void ShowNotice(string text, int type = 0)
        {
            ShowNotice(text, type, null);
        }

        public void ShowLinkedNotice(string text)
        {
            UserItem item = null;
            var match = RegexFunctions.ChatItemLinks.Match(text);
            if (match.Success)
            {
                string link = match.Groups[1].Value;
                int marker = link.LastIndexOf('/');
                if (marker >= 0 && ulong.TryParse(link[(marker + 1)..], out ulong id))
                    item = GameScene.ChatItemList.FirstOrDefault(entry => entry.UniqueID == id);
            }
            ShowNotice(RegexFunctions.CleanChatString(text), 0, item);
        }

        private void ShowNotice(string text, int type, UserItem item)
        {
            CloseLinkedTooltip();
            _linkedItem = item;
            NotControl = item == null;
            foreach (var label in _richLines) label.Dispose();
            _richLines.Clear();

            Index = type == 0 ? 1361 : 1363;
            Layout.Index = type == 0 ? 1360 : 1362;
            TextLabel1.Text = TextLabel2.Text = text;
            TextLabel1.Visible = type == 0;
            TextLabel2.Visible = type == 1;
            if (NpcAdvancedLayout.HasRichText(text))
            {
                MirLabel template = type == 0 ? TextLabel1 : TextLabel2;
                TextLabel1.Visible = TextLabel2.Visible = false;
                _richLines = NpcRichNotice.Create(this, text, template.Font, new Point(0, 4),
                    660, template.ForeColour, Color.Transparent, centered: true);
            }

            Show();
            CurrentTime = CMain.Time + ViewTime;
        }

        private void CloseLinkedTooltip()
        {
            if (_linkedItem != null && GameScene.HoverItem == _linkedItem)
                GameScene.Scene?.DisposeItemLabel();
        }
    }
}
