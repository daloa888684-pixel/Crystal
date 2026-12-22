using Server.MirObjects;

namespace Server.MirEnvir
{
    public static partial class ScriptTriggers
    {
        public static void OnItemExpired(HumanObject holder, UserItem item, MirGridType grid, int slot)
        {
            var player = holder as PlayerObject ?? (holder as HeroObject)?.Owner;
            if (player?.Node == null || item?.Info == null) return;

            string[] keys = FindKeys("ItemExpired", item.Info.Name, item.Info.FriendlyName);
            if (keys == null) return;

            var values = ItemArgs(item, slot);
            values["EXPIREDITEMNAME"] = item.Info.Name;
            values["ITEMGRID"] = grid.ToString();
            Enqueue(player, keys, values);
        }
    }
}
