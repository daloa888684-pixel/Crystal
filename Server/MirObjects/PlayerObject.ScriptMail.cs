using Server.MirDatabase;
using Server.MirEnvir;

namespace Server.MirObjects;

/// <summary>脚本给的东西：放得下的进背包，放不下的寄到邮箱。</summary>
public partial class PlayerObject
{
    internal const int ScriptGiveLimit = 500; // 一条命令最多给多少格，防止数量写错
    private const int ScriptMailSlots = 5, ScriptMailWarning = 100;
    private const long ScriptMailNoticeDelay = 10_000;
    private const string ScriptMailSender = "系统", ScriptMailText = "背包放不下，东西先放在这里。腾出空位以后，点领取就进背包。";
    private int scriptMailed;
    private long scriptMailNotice;

    /// <summary>GIVE 这类命令给东西：进了背包的跑“给东西”触发；LINKGIVEITEM 认最后给的那件，寄走的也认。</summary>
    internal void GiveFromScript(IReadOnlyList<UserItem> items)
    {
        foreach (UserItem item in GainOrMail(items)) ScriptTriggers.OnEtItemGiven(this, item);
        ScriptTriggers.LinkGiven(this, items[^1]);
    }

    internal UserItem FindScriptMailItem(ulong id) =>
        Info.Mail.Where(IsScriptMail).SelectMany(mail => mail.Items).FirstOrDefault(item => item.UniqueID == id);

    /// <summary>返回进了背包的那几件。寄走的照样是原来那件，叠放、绑定、期限都不变。</summary>
    internal List<UserItem> GainOrMail(IReadOnlyList<UserItem> items)
    {
        var gained = new List<UserItem>();
        bool all = CanReceiveDelivery(items);
        foreach (UserItem item in items)
        {
            if (all || CanReceiveDelivery([item]))
            {
                gained.Add(item);
                GainItem(item);
                continue;
            }
            TopUpPiles(item);
            Report?.ItemMailed(item, item.Count, 1);
            scriptMailed += item.Count;
            StoreScriptMail(item);
        }
        return gained;
    }

    // 背包里同样的那几叠还差几个，先补满，剩下的才寄。
    private void TopUpPiles(UserItem item)
    {
        int room = Info.Inventory.Where(pile => pile?.Count < pile?.Info.StackSize && ItemInstanceStore.CanStack(item, pile)).Sum(pile => pile.Info.StackSize - pile.Count);
        if (item.Info.StackSize <= 1 || room <= 0 || room >= item.Count) return;
        UserItem part = item.Clone();
        part.UniqueID = Envir.CreateFreshItem(item.Info).UniqueID;
        part.Count = (ushort)room;
        ItemInstanceStore.Copy(item, part);
        item.Count -= part.Count;
        GainItem(part);
    }

    // 循环给东西时接着往还没看过的那封里放，不会一件一封。
    private void StoreScriptMail(UserItem item)
    {
        MailInfo mail = Info.Mail.FindLast(entry => IsScriptMail(entry) && !entry.Opened && !entry.Locked && entry.Items.Count > 0);
        if (mail != null)
        {
            foreach (UserItem pile in mail.Items.Where(stored => stored.Count < stored.Info.StackSize && ItemInstanceStore.CanStack(item, stored)))
            {
                ushort moved = (ushort)Math.Min(item.Count, pile.Info.StackSize - pile.Count);
                pile.Count += moved;
                item.Count -= moved;
                if (item.Count > 0) continue;
                ItemInstanceStore.RemoveLostDrop(item);
                return;
            }
            if (mail.Items.Count < ScriptMailSlots)
            {
                mail.Items.Add(item);
                return;
            }
        }
        Info.Mail.Add(new MailInfo(Info.Index)
        {
            Sender = ScriptMailSender,
            Message = ScriptMailText,
            Items = [item],
            Collected = Settings.MailAutoSendItems,
            DateSent = Envir.Now
        });
        // 信箱没有封数上限，超出的先不显示，领走前面的就露出来。这里只提醒管理员。
        int waiting = Info.Mail.Count(entry => IsScriptMail(entry) && entry.Items.Count > 0);
        if (waiting % ScriptMailWarning == 0)
            MessageQueue.Enqueue($"【邮件】{Name} 的邮箱里有 {waiting} 封脚本寄的东西没领，看看是不是有脚本一直在给。");
    }

    private static bool IsScriptMail(MailInfo mail) => !mail.CanReply && mail.Sender == ScriptMailSender && mail.Message == ScriptMailText;

    private void AnnounceScriptMail()
    {
        if (scriptMailed == 0 || Envir.Time < scriptMailNotice) return;
        ReceiveChat($"背包放不下，{scriptMailed} 件东西寄到邮箱了，腾出空位再去领。", ChatType.System);
        scriptMailed = 0;
        scriptMailNotice = Envir.Time + ScriptMailNoticeDelay;
        GetMail();
    }
}
