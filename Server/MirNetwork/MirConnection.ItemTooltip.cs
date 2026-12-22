using Server.MirEnvir;
using S = ServerPackets;

namespace Server.MirNetwork
{
    public partial class MirConnection
    {
        private readonly Dictionary<ulong, (UserItem Item, long Expires)> _visibleTooltipItems = new();
        private long _nextTooltipRequest;

        private void TrackTooltipItems(Packet packet)
        {
            if (!SupportsCustomItemTooltip) return;
            switch (packet)
            {
                case S.PlayerInspect inspect:
                    foreach (UserItem item in inspect.Equipment) TrackTooltipItem(item);
                    break;
                case S.TradeItem trade:
                    foreach (UserItem item in trade.TradeItems) TrackTooltipItem(item);
                    break;
                case S.ChatItemStats chat:
                    TrackTooltipItem(chat.Stats);
                    break;
                case S.NPCMarket market:
                    foreach (var listing in market.Listings) TrackTooltipItem(listing.Item);
                    break;
                case S.NPCMarketPage marketPage:
                    foreach (var listing in marketPage.Listings) TrackTooltipItem(listing.Item);
                    break;
            }
        }

        private void TrackTooltipItem(UserItem item)
        {
            if (item == null || item.UniqueID == 0) return;
            lock (_visibleTooltipItems)
            {
                if (_visibleTooltipItems.Count >= 512 && !_visibleTooltipItems.ContainsKey(item.UniqueID))
                    _visibleTooltipItems.Remove(_visibleTooltipItems.Keys.First());
                _visibleTooltipItems[item.UniqueID] = (item, Envir.Time + 180000);
            }
        }

        private void RequestCustomItemTooltip(ulong id)
        {
            if (!SupportsCustomItemTooltip || Stage != GameStage.Game || Player?.Info == null || id == 0 ||
                Envir.Time < _nextTooltipRequest)
                return;

            _nextTooltipRequest = Envir.Time + 40;
            UserItem item = FindTooltipItem(Player.Info.Equipment, id) ??
                FindTooltipItem(Player.Info.Inventory, id) ??
                FindTooltipItem(Player.Account?.Storage, id) ??
                FindTooltipItem(Player.Hero?.Info?.Equipment, id) ??
                FindTooltipItem(Player.Hero?.Info?.Inventory, id);

            if (item == null)
            {
                lock (_visibleTooltipItems)
                {
                    if (_visibleTooltipItems.TryGetValue(id, out var visible) && visible.Expires >= Envir.Time)
                        item = visible.Item;
                }
            }
            if (item == null)
            {
                Enqueue(new S.CustomItemTooltipInfo { ItemId = id, Tooltip = CustomItemTooltip.Empty(0) });
                return;
            }
            ItemTooltipStore.Send(Player, item);
        }

        private static UserItem FindTooltipItem(UserItem[] items, ulong id)
        {
            if (items == null) return null;
            foreach (UserItem item in items)
            {
                if (item == null) continue;
                if (item.UniqueID == id) return item;
                UserItem socket = FindTooltipItem(item.Slots, id);
                if (socket != null) return socket;
            }
            return null;
        }
    }
}
