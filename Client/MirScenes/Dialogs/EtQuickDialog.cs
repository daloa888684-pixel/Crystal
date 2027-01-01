using Client.MirControls;
using Client.MirGraphics;

namespace Client.MirScenes.Dialogs;

// 两个原来仅有文字入口的窗口。私聊只读当前会话，摆摊命令只填入聊天栏。
internal sealed class EtQuickDialog : MirControl
{
    private readonly GameScene _scene;
    private readonly MirLabel[] _lines;
    private readonly MirLabel TitleLabel, CloseButton, HelpLabel;
    private readonly MirLabel[] Commands;

    internal EtQuickDialog(GameScene scene, bool stall)
    {
        _scene = scene;
        Parent = scene;
        Size = new Size(382, 278);
        Location = new Point((Settings.ScreenWidth - Size.Width) / 2, (Settings.ScreenHeight - Size.Height) / 2);
        Border = DrawControlTexture = Movable = Sort = true;
        BorderColour = Color.FromArgb(153, 117, 65);
        BackColour = Color.FromArgb(240, 25, 20, 14);
        TitleLabel = Label(stall ? "个人商店" : "私聊信息", 14, 12, 270, Color.Gold);
        CloseButton = Label("关闭", 334, 12, 42, Color.Orange);
        CloseButton.Click += (_, _) => Hide();
        if (stall)
        {
            HelpLabel = Label("点选命令后，在聊天栏补齐参数并按回车。", 14, 41, 350, Color.Bisque);
            string[] actions = { "建店 店名", "查看", "开张", "收摊", "背包", "上架 物品编号 金币", "下架 挂单号", "查看 角色名", "购买 挂单号" };
            Commands = new MirLabel[actions.Length];
            for (int i = 0; i < actions.Length; i++)
            {
                string action = actions[i];
                var label = Commands[i] = Label(action, 16 + i % 2 * 181, 73 + i / 2 * 37, 168, Color.LightSkyBlue);
                label.BackColour = Color.FromArgb(76, 59, 38);
                label.DrawControlTexture = true;
                label.Click += (_, _) =>
                {
                    if (scene.ChatDialog.ChatTextBox.Text.Length != 0)
                    {
                        scene.ChatDialog.ReceiveChat("请先处理聊天栏中已有的文字。", ChatType.System);
                        return;
                    }
                    scene.ChatDialog.InsertPlayerName("@摆摊 " + action.Split(' ')[0] + (action.Contains(' ') ? " " : ""));
                };
            }
            CommunityLayout.Bind(this, InterfacePanel.Stall, () => "摆摊");
            return;
        }

        _lines = new MirLabel[10];
        for (int i = 0; i < _lines.Length; i++) _lines[i] = Label("", 14, 42 + 22 * i, 350, Color.White);
    }

    protected internal override void DrawControl()
    {
        if (Commands == null || InterfaceImages.Current?.TryDrawPanel(InterfacePanel.Stall, this) != true) base.DrawControl();
    }

    public override void Show()
    {
        if (_lines != null)
        {
            var messages = _scene.ChatDialog.FullHistory.Where(row => row.Type is ChatType.WhisperIn or ChatType.WhisperOut)
                .TakeLast(_lines.Length).ToArray();
            for (int i = 0; i < _lines.Length; i++)
            {
                string value = i < messages.Length ? messages[i].Text : "";
                if (messages.Length == 0 && i == 0) value = "本次登录还没有私聊信息。";
                _lines[i].Text = value;
                _lines[i].Hint = value;
                _lines[i].ForeColour = i < messages.Length && messages[i].Type == ChatType.WhisperOut ?
                    Color.LightSkyBlue : Color.Bisque;
            }
        }
        base.Show();
    }

    private MirLabel Label(string text, int x, int y, int width, Color color) => new()
    {
        Parent = this, Location = new Point(x, y), Size = new Size(width, 20), AutoSize = false, Text = text,
        ForeColour = color, DrawFormat = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter |
            TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis
    };
}
