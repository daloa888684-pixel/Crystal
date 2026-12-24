using System.Globalization;

namespace Server.MirObjects;

public partial class NPCSegment
{
    private void RunCreditGift(PlayerObject player, IList<string> args)
    {
        string name = ReplaceValue(player, SLValue(player, args[1])).Trim();
        string quantity = ReplaceValue(player, SLValue(player, args[2])).Trim();
        var result = PlayerObject.CreditGiftResult.Unavailable;
        if (name.Length > 0 && uint.TryParse(quantity, NumberStyles.None, CultureInfo.InvariantCulture, out uint amount))
            result = args[0].Equals("GIFTCREDITTOCHAR", StringComparison.OrdinalIgnoreCase)
                ? player.GiftCreditToCharacter(Envir.GetCharacterInfo(name), amount)
                : player.GiftCredit(Envir.GetPlayer(name), amount);
        SLSet(player, args[3], (int)result);
    }
}
