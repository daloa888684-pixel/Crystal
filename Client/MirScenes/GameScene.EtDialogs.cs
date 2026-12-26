using Client.MirControls;
using Client.MirScenes.Dialogs;

namespace Client.MirScenes;

public sealed partial class GameScene
{
    private EtQuickDialog _stallPanel, _whisperPanel;
    private MirMessageBox _etLeavePrompt;
    private EtDialogId _etLeaveId;

    internal void ApplyEtDialog(EtDialogRequest request)
    {
        if (!request.Valid) return;
        bool close = request.Mode == EtDialogMode.Hide;

        switch (request.Id)
        {
            case EtDialogId.Shop: Display(GameShopDialog); break;
            case EtDialogId.Stall:
                if (_stallPanel == null && !close) _stallPanel = new EtQuickDialog(this, true);
                Display(_stallPanel);
                break;
            case EtDialogId.Quests:
                if (close) QuestTrackingDialog.Hide();
                else
                {
                    QuestTrackingDialog.DisplayQuests();
                    if (!QuestTrackingDialog.Visible) ChatDialog.ReceiveChat("还没有追踪的任务，可在任务日志中选择。", ChatType.System);
                    else Place(QuestTrackingDialog);
                }
                break;
            case EtDialogId.Diary: Display(QuestLogDialog); break;
            case EtDialogId.MiniMap:
                if (!close) MiniMapDialog.ExpandForScript();
                Display(MiniMapDialog);
                break;
            case EtDialogId.Trade:
                // 交易建立和解散都走原流程。只允许前置已存在的窗口，不能由脚本代替本人确认。
                if (string.IsNullOrEmpty(GuestTradeDialog.GuestName)) return;
                if (close)
                {
                    if (Controls.OfType<MirMessageBox>().Any(m => m.Visible)) return;
                    var partner = GuestTradeDialog.GuestName;
                    var confirm = new MirMessageBox($"是否取消和 {partner} 的交易？", MirMessageBoxButtons.YesNo, false);
                    confirm.YesButton.Click += (_, _) =>
                    {
                        if (TradeDialog.Visible && partner == GuestTradeDialog.GuestName) TradeDialog.TradeCancel();
                    };
                    confirm.Show();
                }
                else
                {
                    GuestTradeDialog.Show();
                    Display(TradeDialog);
                }
                break;
            case EtDialogId.Guild: Display(GuildDialog); break;
            case EtDialogId.Group: Display(GroupDialog); break;
            case EtDialogId.Relationship: Display(RelationshipDialog); break;
            case EtDialogId.Help: Display(HelpDialog); break;
            case EtDialogId.Ranking: Display(RankingDialog); break;
            case EtDialogId.Whispers:
                if (_whisperPanel == null && !close) _whisperPanel = new EtQuickDialog(this, false);
                Display(_whisperPanel);
                break;
            case EtDialogId.Inventory: Display(InventoryDialog); break;
            case EtDialogId.Equipment:
            case EtDialogId.Skills:
            case EtDialogId.Status:
            case EtDialogId.Attributes:
                if (close && !CharacterDialog.IsEtPage(request.Id)) return;
                if (!close) CharacterDialog.SelectEtPage(request.Id);
                Display(CharacterDialog);
                break;
            case EtDialogId.Fashion:
            case EtDialogId.Title:
                if (close && !ExtraLookDialog.IsEtPage(request.Id)) return;
                if (!close) ExtraLookDialog.SelectEtPage(request.Id);
                Display(ExtraLookDialog);
                break;
            case EtDialogId.GeneralChat:
            case EtDialogId.ShoutChat:
            case EtDialogId.WhisperChat:
            case EtDialogId.GuildChat:
                if (close && ChatOptionDialog.EtFilter != request.Id) return;
                if (!close) ChatOptionDialog.SelectEtFilter(request.Id);
                Display(ChatOptionDialog);
                break;
            case EtDialogId.Logout:
            case EtDialogId.Quit:
                if (close)
                {
                    if (_etLeaveId == request.Id && _etLeavePrompt is { IsDisposed: false }) _etLeavePrompt.Dispose();
                    return;
                }
                if (_etLeavePrompt is { IsDisposed: false })
                {
                    if (_etLeaveId == request.Id) Place(_etLeavePrompt);
                    return;
                }
                if (Controls.OfType<MirMessageBox>().Any(m => m.Visible)) return;
                _etLeaveId = request.Id;
                _etLeavePrompt = ShowLeavePrompt(request.Id == EtDialogId.Quit, false);
                if (_etLeavePrompt != null) Place(_etLeavePrompt);
                break;
            case EtDialogId.Sound: Display(OptionDialog); break;
        }

        void Display(MirControl control)
        {
            if (control == null || control.IsDisposed) return;
            if (close)
            {
                if (control.Visible) control.Hide();
                return;
            }
            control.Show();
            if (control.Visible) Place(control);
        }

        void Place(MirControl control)
        {
            if (request.Mode == EtDialogMode.Position)
            {
                // 任务追踪由多行文字构成，本身没有固定窗口尺寸。
                var size = control.Size;
                if (control == QuestTrackingDialog)
                    foreach (var row in QuestTrackingDialog.TaskLines)
                        size = new Size(Math.Max(size.Width, row.Location.X + row.Size.Width),
                            Math.Max(size.Height, row.Location.Y + row.Size.Height));
                control.Location = new Point(Math.Min(request.X, Math.Max(0, Settings.ScreenWidth - Math.Max(1, size.Width))),
                    Math.Min(request.Y, Math.Max(0, Settings.ScreenHeight - Math.Max(1, size.Height))));
            }
            control.BringToFront();
        }
    }
}
