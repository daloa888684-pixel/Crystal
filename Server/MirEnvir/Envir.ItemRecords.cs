using Server.MirDatabase;
using Server.MirObjects;

namespace Server.MirEnvir;

public partial class Envir
{
    // 物品绑给谁记在账号那批存档里，要等账号读完才数得准，所以不在读货单时报。
    private void ReportKeptGoods()
    {
        foreach (var npc in NPCs)
        {
            var kept = npc.UsedGoods.Where(item => !NPCObject.CanResell(item)).ToList();
            if (kept.Count == 0) continue;
            MessageQueue.Enqueue($"【二手货】{npc.Info.Name}（编号 {npc.Info.Index}）有 {kept.Count} 件绑定、限时或不让交易的旧货，不再卖给别人：" +
                $"{string.Join("、", kept.Take(10).Select(item => item.Info.FriendlyName))}{(kept.Count > 10 ? " 等" : "")}。绑着主人的主人还能买回，别的留在货单里没有删。");
        }
    }

    // 只统计，不清理：物品用掉、卖掉以后，它的来源、改名这类记录还留在 Server.MirItemDetails.json 里。
    private void ReportItemRecords()
    {
        var ids = new HashSet<ulong>();
        void Keep(IEnumerable<UserItem> items)
        {
            foreach (var item in items)
            {
                if (item == null) continue;
                ids.Add(item.UniqueID);
                if (item.Slots.Length > 0) Keep(item.Slots);
            }
        }
        foreach (var account in AccountList)
        {
            Keep(account.Storage);
            foreach (var role in account.Characters) KeepRole(role);
        }
        foreach (var hero in HeroList) KeepRole(hero);
        foreach (var guild in GuildList) Keep(guild.StoredItems.Select(slot => slot?.Item));
        foreach (var npc in NPCs) Keep(npc.UsedGoods);
        Keep(Auctions.Concat(heldAuctions).Select(auction => auction.Item));

        var (total, unused) = ItemInstanceStore.CountUnused(ids);
        if (unused > 0)
            MessageQueue.Enqueue($"【物品记录】物品来源、改名等记录共 {total} 条，其中 {unused} 条的物品已经不在了。这里只统计，没有清理。");

        void KeepRole(CharacterInfo role)
        {
            Keep(role.Inventory);
            Keep(role.Equipment);
            Keep(role.QuestInventory);
            Keep([role.CurrentRefine]);
            foreach (var mail in role.Mail) Keep(mail.Items);
        }
    }
}
