using Client.MirScenes;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1511, "客户端交易余额和护身符佩戴提示")]
    public static Task<string> ClientTradeAndCharm(string root, string evidence, CancellationToken token)
    {
        var equipment = new UserItem[BagSlotTable.TotalSlots];
        var charm = new UserItem(new ItemInfo { Type = ItemType.Amulet, Shape = 0, StackSize = 500 }) { Count = 5 };
        var poison = new UserItem(new ItemInfo { Type = ItemType.Amulet, Shape = 2, StackSize = 500 }) { Count = 1 };
        equipment[BagSlotTable.BaseIndex] = charm;
        equipment[^1] = poison;
        Check.That(!ClientRules.HasCharm(equipment, Spell.SoulFireBall) && !ClientRules.HasCharm(equipment, Spell.SummonShinsu) &&
                   !ClientRules.HasCharm(equipment, Spell.Poisoning), "背包专属格里的物品不算佩戴");
        equipment[(int)EquipmentSlot.Amulet] = charm;
        Check.That(ClientRules.HasCharm(equipment, Spell.SoulFireBall) && ClientRules.HasCharm(equipment, Spell.SummonShinsu) &&
                   !ClientRules.HasCharm(equipment, Spell.Poisoning), "护身符佩戴和数量不符");
        equipment[(int)EquipmentSlot.Amulet] = poison;
        Check.That(!ClientRules.HasCharm(equipment, Spell.SoulFireBall) && ClientRules.HasCharm(equipment, Spell.Poisoning),
                   "护身符和毒药要分开认");

        Check.That(ClientRules.TradeGoldAvailable(100, 0, []) == 100 && ClientRules.TradeGoldAvailable(100, 0, [70]) == 30 &&
                   ClientRules.TradeGoldAvailable(100, 0, [40, 40]) == 20 && ClientRules.TradeGoldAvailable(60, 40, [40]) == 20,
                   "已确认和等回话的金币没有分开算");
        Check.That(ClientRules.TradeGoldAvailable(30, 70, [30]) == 0 && ClientRules.TradeGoldAvailable(5, 0, [6]) == 0 &&
                   ClientRules.TradeGoldAvailable(uint.MaxValue, 0, [uint.MaxValue, 1]) == 0 &&
                   ClientRules.TradeGoldAvailable(50, uint.MaxValue - 20, [12]) == 8, "可放入的金币越界");
        return Task.FromResult("待确认的交易金币逐笔扣除，内挂按实际佩戴判断护身符和毒药");
    }
}
