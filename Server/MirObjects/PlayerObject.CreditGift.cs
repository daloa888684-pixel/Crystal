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
        if (amount == 0 || Account == null || recipient?.Account == null ||
            recipient.Connection?.Connected != true || recipient.Node == null ||
            Account.Index == recipient.Account.Index)
            return CreditGiftResult.Unavailable;

        if (Account.Credit < amount) return CreditGiftResult.InsufficientFunds;
        if (amount > uint.MaxValue - recipient.Account.Credit) return CreditGiftResult.RecipientAtLimit;

        Account.Credit -= amount;
        recipient.GainCredit(amount);
        Enqueue(new S.LoseCredit { Credit = amount });
        Report?.CreditChanged(amount, true, $"赠送元宝给 {recipient.Name}");
        recipient.Report?.CreditChanged(amount, false, $"收到 {Name} 赠送的元宝");
        recipient.ReceiveChat($"{Name} 赠送给你 {amount} 元宝。", ChatType.System);
        return CreditGiftResult.Sent;
    }
}
