using Server.MirEnvir;

namespace Server.MirObjects;

public partial class PlayerObject
{
    private ItemInfo _waitingHorn;

    // 上一个喇叭还没喊出去，先不让再用一个
    private bool HornWaiting(Packet reply)
    {
        if (!HasMapShout && !HasServerShout) return false;
        ReceiveChat("上一个喇叭还没喊，先喊完再用。", ChatType.System);
        Enqueue(reply);
        return true;
    }

    // 用了喇叭没喊就下线，把喇叭还回来
    private void ReturnWaitingHorn()
    {
        if ((HasMapShout || HasServerShout) && _waitingHorn != null)
        {
            var horn = Envir.CreateFreshItem(_waitingHorn);
            if (CanGainItem(horn)) GainItem(horn);
            else new MailInfo(Info.Index) { Sender = Name, Message = "没喊出去的喇叭", Items = [horn] }.Send();
        }
        _waitingHorn = null;
        HasMapShout = HasServerShout = false;
    }

    private void SendNationChat(string text, List<ChatItem> linkedItems)
    {
        int nation = ScriptVars.NationOf(this);
        if (nation == 0)
        {
            ReceiveChat("请先加入国家。", ChatType.System);
            return;
        }
        if (Level < Settings.MinimumNationLevel)
        {
            ReceiveChat($"国家聊天需要 {Settings.MinimumNationLevel} 级。", ChatType.System);
            return;
        }
        if (string.IsNullOrWhiteSpace(text) || text.Any(char.IsControl))
        {
            ReceiveChat("用法：@国家聊天 内容", ChatType.System);
            return;
        }
        if (!ScriptTriggers.BeforePlayerChat(this, text) || ScriptVars.NationOf(this) != nation) return;

        var receivers = Envir.Players.Where(p => p.Node != null && ScriptVars.NationOf(p) == nation).ToList();
        var body = ProcessChatItems(text, receivers, linkedItems);
        var packet = ChatColours.Message(ChatColours.Nation, $"[{ScriptVars.NationName(nation)}] {Name}：{body}", ChatType.Group);
        packet.RecipientsOnly = true;
        foreach (var player in receivers) player.Enqueue(packet);
    }

    internal void SendNpcBlessing(string value)
    {
        if (CrossSiege.IsCenter || Node == null) return;
        string text = value.Trim();
        if (text.Length == 0 || text.Length > Globals.MaxChatLength || text.Any(char.IsControl) ||
            text.Contains('<') || text.Contains('>'))
        {
            ReceiveChat($"请输入 1 至 {Globals.MaxChatLength} 字的单行祝福语，不含尖括号。", ChatType.System);
            return;
        }
        if (!CanSendChatNow() || !ScriptTriggers.BeforePlayerChat(this, text)) return;
        var packet = ChatColours.Message(ChatColours.Blessing, $"[祝福] {Name}：{text}", ChatType.Announcement);
        foreach (var recipient in Envir.Players) recipient.Enqueue(packet);
    }
}
