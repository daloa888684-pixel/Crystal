using System.Globalization;
using Server.MirEnvir;
using S = ServerPackets;

namespace Server.MirObjects
{
    public partial class PlayerObject
    {
        private readonly long[] _currencyOffer = new long[CurrencySystem.Count];

        private bool ProcessCurrencyCommand(string[] parts)
        {
            string command = parts[0].ToUpperInvariant();
            if (command is "RELOADCURRENCIES" or "重载货币")
            {
                if (RequireCommandGm())
                {
                    CurrencySystem.Load();
                    ReceiveChat("已读取货币配置，请查看服务端日志确认结果。", ChatType.System);
                }
                return true;
            }

            if (command is not ("TRADECURRENCY" or "交易货币")) return false;
            if (TradePartner == null || !ReferenceEquals(TradePartner.TradePartner, this))
            {
                ReceiveChat("请先打开双方的交易窗口。", ChatType.System);
                return true;
            }
            if (parts.Length != 3 || !CurrencySystem.TrySlot(parts[1], out int slot) ||
                !long.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out long amount))
            {
                ReceiveChat("用法：@交易货币 货币名或编号 数量。填 0 可撤回。", ChatType.System);
                return true;
            }

            CurrencyRule rule = CurrencySystem.Rules[slot];
            if (amount > 0 && (!rule.Trade || amount > CurrencySystem.Balance(this, slot)))
            {
                ReceiveChat($"{rule.Name}禁止交易或余额不足。", ChatType.System);
                return true;
            }

            _currencyOffer[slot] = amount;
            TradeUnlock();
            string notice = $"{Name} 的交易报价：{rule.Name} {amount}";
            ReceiveChat(notice, ChatType.System);
            TradePartner.ReceiveChat(notice, ChatType.System);
            Enqueue(new S.TradeCancel { Unlock = true });
            TradePartner.Enqueue(new S.TradeCancel { Unlock = true });
            return true;
        }

        private bool TryPrepareCurrencyTrade(PlayerObject partner, out long[] own, out long[] other)
        {
            own = null;
            other = null;
            if (!_currencyOffer.Any(amount => amount > 0) &&
                !partner._currencyOffer.Any(amount => amount > 0))
                return true;

            own = new long[CurrencySystem.Count];
            other = new long[CurrencySystem.Count];
            var rules = CurrencySystem.Rules;
            for (int i = 0; i < own.Length; i++)
            {
                long offered = _currencyOffer[i], requested = partner._currencyOffer[i];
                long ownBalance = CurrencySystem.Balance(this, i), otherBalance = CurrencySystem.Balance(partner, i);
                CurrencyRule rule = rules[i];

                if (offered == 0 && requested == 0)
                {
                    own[i] = ownBalance;
                    other[i] = otherBalance;
                    continue;
                }
                if (!rule.Trade || offered > ownBalance || requested > otherBalance)
                    return false;

                long ownRemainder = ownBalance - offered, otherRemainder = otherBalance - requested;
                if (requested > long.MaxValue - ownRemainder || offered > long.MaxValue - otherRemainder)
                    return false;

                own[i] = ownRemainder + requested;
                other[i] = otherRemainder + offered;
                if ((own[i] > ownBalance && own[i] > rule.Maximum) ||
                    (other[i] > otherBalance && other[i] > rule.Maximum))
                    return false;
            }
            return true;
        }
    }
}
