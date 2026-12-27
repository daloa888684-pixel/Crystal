using Server.MirDatabase;
using Server.MirEnvir;
using S = ServerPackets;

namespace Server.MirObjects;

/// <summary>交易格、精炼格、租借窗口里还没成交的东西和钱：退回、核对。</summary>
public partial class PlayerObject
{
    /// <summary>退钱。加不下的部分寄邮件，不截掉。</summary>
    private void RefundGold(uint amount)
    {
        uint fits = Math.Min(amount, uint.MaxValue - Account.Gold);
        GainGold(fits);
        if (amount > fits)
            Envir.MailCharacter(Info, gold: amount - fits, customMessage: "身上的金币放不下，退回的部分请在邮箱里领取。");
    }

    /// <summary>没有交易对象、交易格里却还有东西时，退回背包，放不下就寄邮件。</summary>
    private void ReturnLooseTrade()
    {
        for (int t = 0; t < Info.Trade.Length; t++)
        {
            UserItem item = Info.Trade[t];
            if (item == null) continue;
            int free = Array.IndexOf(Info.Inventory, null);
            if (free >= 0 && CanGainItem(item)) RetrieveTradeItem(t, free);
            else
            {
                GainItemMail(item, 1);
                Report.ItemMailed(item, item.Count, 1);
                Enqueue(new S.DeleteItem { UniqueID = item.UniqueID, Count = item.Count });
            }
            Info.Trade[t] = null;
        }
        if (TradeGoldAmount == 0) return;
        RefundGold(TradeGoldAmount);
        TradeGoldAmount = 0;
    }

    // 原底板按矿石的英文基础名接受不同纯度编号。
    private static bool IsRefineOre(UserItem item, ItemInfo ore) =>
        item.Info == ore || ore.Name == ore.BaseName && item.Info.BaseName == ore.Name;

    /// <summary>精炼栏里有没有用不上的东西、缺不缺矿石。返回 null = 可以开始。</summary>
    private string RefineMaterialProblem(ItemInfo ore)
    {
        bool hasOre = false;
        foreach (UserItem item in Info.Refine)
        {
            if (item == null) continue;
            if (IsRefineOre(item, ore)) hasOre = true;
            else if (item.Info.Type == ItemType.Weapon ||
                     item.Info.Stats[Stat.MaxDC] <= 0 && item.Info.Stats[Stat.MaxMC] <= 0 && item.Info.Stats[Stat.MaxSC] <= 0)
                return $"{item.FriendlyName} 用不上，请先拿出来。";
        }
        return hasOre ? null : $"没有放 {ore.FriendlyName}，不会成功。";
    }
}

/// <summary>
/// 存盘时把还没成交的东西和钱写成一封退回邮件，只进这一份存档，在线的玩家不受影响。
/// 正常退出时这些已经退回，写不到；中途停下的，重开后在邮箱里领。
/// </summary>
internal sealed class HeldGoods : IDisposable
{
    private const int ItemsPerMail = 5;
    private readonly List<(CharacterInfo Role, MailInfo Mail)> parked = new();

    internal static HeldGoods Park(Envir world)
    {
        var held = new HeldGoods();
        if (world != Envir.Main) return held;
        foreach (var role in world.CharacterList)
        {
            if (role == null) continue;
            var player = role.Player;
            var items = role.Trade.Concat(role.Refine).Append(player?.ItemRentalDepositedItem).Where(item => item != null).ToArray();
            var gold = new[] { player?.TradeGoldAmount ?? 0, player?.ItemRentalFeeAmount ?? 0 }.Where(amount => amount > 0).ToArray();
            for (int i = 0; i * ItemsPerMail < items.Length || i < gold.Length; i++)
            {
                var mail = new MailInfo(role.Index)
                {
                    Sender = "系统",
                    Message = "上次停服时还没成交的东西和金币，已经退回。",
                    Items = items.Skip(i * ItemsPerMail).Take(ItemsPerMail).ToList(),
                    Gold = i < gold.Length ? gold[i] : 0,
                    DateSent = world.Now
                };
                role.Mail.Add(mail);
                held.parked.Add((role, mail));
            }
        }
        return held;
    }

    public void Dispose()
    {
        foreach (var (role, mail) in parked) role.Mail.Remove(mail);
    }
}
