using Server.MirDatabase;
using S = ServerPackets;

namespace Server.MirObjects;

public partial class PlayerObject
{
    internal enum CreditGiftResult
    {
        Unavailable = 0,
        Sent = 1,
        InsufficientFunds = 2,
        RecipientAtLimit = 3
    }

    internal CreditGiftResult GiftCredit(PlayerObject recipient, uint amount)
    {
        if (recipient?.Account == null || recipient.Connection?.Connected != true || recipient.Node == null)
            return CreditGiftResult.Unavailable;

        return GiftCredit(recipient.Account, recipient.Name, recipient, amount);
    }

    internal CreditGiftResult GiftCreditToCharacter(CharacterInfo recipient, uint amount)
    {
        if (recipient is not { Deleted: false, AccountInfo: { } account })
            return CreditGiftResult.Unavailable;

        PlayerObject online = account.Connection?.Player;
        if (online?.Account != account || online.Node == null || online.Connection?.Connected != true)
            online = null;

        return GiftCredit(account, recipient.Name, online, amount);
    }

    private CreditGiftResult GiftCredit(AccountInfo recipientAccount, string recipientName, PlayerObject online, uint amount)
    {
        if (amount == 0 || Account == null || Account.Index == recipientAccount.Index)
            return CreditGiftResult.Unavailable;

        if (Account.Credit < amount) return CreditGiftResult.InsufficientFunds;
        if (amount > uint.MaxValue - recipientAccount.Credit) return CreditGiftResult.RecipientAtLimit;

        Account.Credit -= amount;
        if (online != null)
            online.GainCredit(amount);
        else
            recipientAccount.Credit += amount;

        Enqueue(new S.LoseCredit { Credit = amount });
        Report?.CreditChanged(amount, true, $"赠送元宝给 {recipientName}");
        if (online != null)
        {
            online.Report?.CreditChanged(amount, false, $"收到 {Name} 赠送的元宝");
            online.ReceiveChat($"{Name} 赠送给你 {amount} 元宝。", ChatType.System);
        }

        return CreditGiftResult.Sent;
    }
}
