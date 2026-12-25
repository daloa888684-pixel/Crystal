using Server.MirEnvir;

namespace Server.MirObjects
{
    public partial class PlayerObject
    {
        internal bool MonsterLootToBag { get; set; }

        internal bool TryReceiveMonsterLoot(UserItem item, Map map)
        {
            if (!MonsterLootToBag || PickupBlockedByScript || Node == null || Dead || CurrentMap != map || !CanGainItem(item))
                return false;

            var count = item.Count;
            GainItem(item);
            Report.ItemChanged(item, count, 2);
            return true;
        }
    }
}
