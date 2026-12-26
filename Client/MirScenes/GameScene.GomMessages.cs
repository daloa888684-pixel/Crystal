using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Client.MirControls;
using Client.MirNetwork;
using C = ClientPackets;
using S = ServerPackets;

namespace Client.MirScenes
{
    public sealed partial class GameScene
    {
        private static readonly Regex GomClientVariable = new(@"\{\{CLIENTVAR:([^{}]{1,48})\}\}",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private readonly Dictionary<string, string> _gomVariables = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<(GomPanel, byte), MirLabel> _gomPanelButtons = new();

        private string ExpandGomClientVars(string text) => GomClientVariable.Replace(text,
            match => _gomVariables.TryGetValue(match.Groups[1].Value, out string value) ? value : string.Empty);

        private void ReceiveGomClientAction(S.GomClientAction packet)
        {
            switch (packet.Kind)
            {
                case GomClientActionKind.ChatColour:
                    ChatDialog.SetGomColour(packet.ChatType, packet.Foreground, packet.Background);
                    break;
                case GomClientActionKind.EtDialog:
                    ApplyEtDialog(packet.EtDialog);
                    break;
                case GomClientActionKind.OpenWindow:
                    OpenGomWindow(packet.Window);
                    break;
                case GomClientActionKind.CopyText:
                    ShowCopyPrompt(ExpandGomClientVars(packet.Text));
                    break;
                case GomClientActionKind.PublishVariable:
                    if (_gomVariables.Count < 64 || _gomVariables.ContainsKey(packet.Key))
                        _gomVariables[packet.Key] = packet.Text;
                    break;
                case GomClientActionKind.PanelButton:
                    UpdateGomPanelButton(packet);
                    break;
            }
        }

        private void OpenGomWindow(GomClientWindow window)
        {
            switch (window)
            {
                case GomClientWindow.Inventory:
                    InventoryDialog.Show();
                    break;
                case GomClientWindow.Equipment:
                    CharacterDialog.ShowCharacterPage();
                    CharacterDialog.Show();
                    break;
                case GomClientWindow.Skills:
                    CharacterDialog.ShowSkillPage();
                    CharacterDialog.Show();
                    break;
                case GomClientWindow.Mail:
                    MailListDialog.UpdateInterface();
                    MailListDialog.Show();
                    break;
                case GomClientWindow.Storage:
                    StorageDialog.Hide();
                    StorageDialog.Show();
                    break;
                case GomClientWindow.Shop:
                    GameShopDialog.Show();
                    break;
                case GomClientWindow.Quests:
                    QuestLogDialog.Show();
                    break;
                case GomClientWindow.Map:
                    BigMapDialog.Show();
                    break;
                case GomClientWindow.Group:
                    GroupDialog.Show();
                    break;
                case GomClientWindow.Guild:
                    GuildDialog.Show();
                    break;
            }
        }

        private void ShowCopyPrompt(string text)
        {
            if (string.IsNullOrEmpty(text) || text.Length > 512) return;

            var prompt = new MirMessageBox($"复制以下文字到剪贴板？\n{text}", MirMessageBoxButtons.OKCancel);
            prompt.OKButton.Click += (_, _) =>
            {
                try { Clipboard.SetText(text); }
                catch (ExternalException) { ChatDialog.ReceiveChat("剪贴板暂时不可用。", ChatType.Hint); }
            };
            prompt.Show();
        }

        private void UpdateGomPanelButton(S.GomClientAction packet)
        {
            if (packet.Slot is < 1 or > 5 || !Enum.IsDefined(packet.Panel)) return;

            var key = (packet.Panel, packet.Slot);
            if (_gomPanelButtons.Remove(key, out MirLabel previous))
                previous.Dispose();
            if (!packet.Visible) return;

            MirControl panel = packet.Panel == GomPanel.Bag ? InventoryDialog : CharacterDialog;
            var button = new MirLabel
            {
                Parent = panel,
                Size = new Size(66, 19),
                Location = new Point(packet.X, packet.Y),
                AutoSize = false,
                Border = true,
                BorderColour = Color.FromArgb(200, 160, 90),
                BackColour = Color.FromArgb(70, 50, 26),
                ForeColour = Color.White,
                Text = "操作 " + packet.Slot.ToString(),
                Hint = ExpandGomClientVars(packet.Text),
            };
            button.Click += (_, _) => Network.Enqueue(new C.GomPanelButtonClick { Panel = packet.Panel, Slot = packet.Slot });
            _gomPanelButtons.Add(key, button);
        }
    }
}
