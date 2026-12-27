using Server.MirDatabase;
using Server.WorldMerge;

namespace Server.MirEnvir;

public partial class Envir
{
    // 原始记录继续跟随账号库保存，不加入市场展示、结算和邮件发放流程。
    private readonly List<AuctionInfo> heldAuctions = new();
    private readonly List<EtMailStorage.Row> heldMail = new();

    private static void RoleNotice(string message) => MessageQueue.Enqueue($"【角色资料】{message}");

    internal bool ReservedRole(int id) =>
        heldMail.Any(row => row.Role == id) ||
        heldAuctions.Any(row => row.SellerIndex == id || row.CurrentBuyerIndex == id);

    internal int AllocateCharacterIndex()
    {
        // 只跳过实际占用的编号，旧记录中的大编号不能抬高整个区的上限。
        while (NextCharacterID is >= 0 and < int.MaxValue)
        {
            int id = ++NextCharacterID;
            if (!ReservedRole(id) && GetCharacterInfo(id) == null) return id;
        }
        RoleNotice("角色编号不可用，本次没有创建角色。");
        return 0;
    }

    private static bool Due(DateTime date, int months, DateTime now)
    {
        if (date == DateTime.MinValue || months < 1 || date > now) return false;
        int elapsed = (now.Year - date.Year) * 12 + now.Month - date.Month;
        return months <= elapsed && date.AddMonths(months) <= now;
    }

    private bool ArchiveDue(CharacterInfo info, DateTime now)
    {
        if (info.Deleted && Due(info.DeleteDate, Settings.ArchiveDeletedCharacterAfterMonths, now))
            return true;
        DateTime last = info.LastLoginDate == DateTime.MinValue ? info.CreationDate : info.LastLoginDate;
        return Due(last, Settings.ArchiveInactiveCharacterAfterMonths, now);
    }

    private HashSet<int> ArchiveHolds()
    {
        var ids = new HashSet<int>();
        foreach (var listing in Auctions.Concat(heldAuctions))
        {
            ids.Add(listing.SellerIndex);
            if (listing.CurrentBuyerIndex != 0) ids.Add(listing.CurrentBuyerIndex);
        }
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var role in CharacterList)
        {
            if (role.Player != null || role.RentedItems.Count != 0 || role.HasRentedItem ||
                CharacterExtraStore.HasOpenStall(role.Index) ||
                role.Mail.Any(mail => mail.EtId.HasValue || mail.Parcel))
                ids.Add(role.Index);
            foreach (var record in role.RentedItems) names.Add(record.RentingPlayerName);
            foreach (var item in role.Inventory.Concat(role.Equipment))
                if (item?.RentalInformation is { RentalLocked: false } rental)
                {
                    ids.Add(role.Index);
                    names.Add(rental.OwnerName);
                }
        }
        foreach (var role in CharacterList)
            if (names.Contains(role.Name)) ids.Add(role.Index);
        return ids;
    }

    private void ArchiveInactiveRoles()
    {
        if (!Settings.ArchiveEnabled || ReadingMergeData || MergeNames.IsMergedWorld) return;
        var now = Now;
        var due = CharacterList.Where(info => ArchiveDue(info, now)).ToArray();
        if (due.Length == 0) return;
        var holds = ArchiveHolds();
        foreach (var role in due)
        {
            if (holds.Contains(role.Index))
            {
                RoleNotice($"{role.Name}（{role.Index}）有关联资产或在线状态，本次未归档。");
                continue;
            }
            if (ArchiveRole(role))
                RoleNotice($"{role.Name}（{role.Index}）已按配置归档，原账号保留。");
        }
    }

    internal bool TryArchiveRole(CharacterInfo info)
    {
        if (info?.AccountInfo == null || !info.AccountInfo.Characters.Contains(info) ||
            !CharacterList.Contains(info) || ArchiveHolds().Contains(info.Index))
            return false;
        if (!ArchiveRole(info)) return false;
        foreach (var role in CharacterList)
        {
            if (role.Married == info.Index) ForgetPartner(role, mentor: false);
            if (role.Mentor == info.Index) ForgetPartner(role, mentor: true);
        }
        return true;
    }

    internal bool TryBackupRole(CharacterInfo info)
    {
        try
        {
            SaveArchivedCharacter(info);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            RoleNotice($"备份或归档 {info.Name}（{info.Index}）失败，原资料保留。{error.Message}");
            return false;
        }
    }

    private bool ArchiveRole(CharacterInfo info)
    {
        if (!TryBackupRole(info)) return false;
        CharacterList.Remove(info);
        info.AccountInfo.Characters.Remove(info);
        RankTop.RemoveAll(rank => rank.PlayerId == info.Index);
        if ((uint)info.Class < RankClass.Length)
            RankClass[(int)info.Class]?.RemoveAll(rank => rank.PlayerId == info.Index);
        return true;
    }

    private void RepairRoleLinks()
    {
        var roles = new Dictionary<int, CharacterInfo>();
        foreach (var role in CharacterList) roles.TryAdd(role.Index, role);
        var names = CharacterList.Select(role => role.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var role in CharacterList)
        {
            if (role.Married != 0 && !MatchesPartner(role, roles.GetValueOrDefault(role.Married), false))
                ForgetPartner(role, mentor: false);
            if (role.Mentor != 0 && !MatchesPartner(role, roles.GetValueOrDefault(role.Mentor), true))
                ForgetPartner(role, mentor: true);
            role.RentedItems.RemoveAll(item =>
            {
                if (names.Contains(item.RentingPlayerName)) return false;
                RoleNotice($"{role.Name}（{role.Index}）物品 {item.ItemId} 找不到租客 {item.RentingPlayerName}，解除失效关系。");
                return true;
            });
            foreach (var item in role.Inventory.Concat(role.Equipment))
                if (item?.RentalInformation is { RentalLocked: false } rental && !names.Contains(rental.OwnerName))
                    MissingOwner(role, item, rental.OwnerName);
        }
    }

    private static void MissingOwner(CharacterInfo role, UserItem item, string owner) =>
        RoleNotice($"{role.Name}（{role.Index}）物品 {item.UniqueID} 找不到物主 {owner}，原物及限制保留，未执行归还。");

    private static bool MatchesPartner(CharacterInfo role, CharacterInfo other, bool mentor) =>
        other != null && other != role && (mentor ? other.Mentor : other.Married) == role.Index;

    internal void CheckRestoredPartners(CharacterInfo role)
    {
        Partner(role, mentor: false);
        Partner(role, mentor: true);
    }

    internal CharacterInfo Partner(CharacterInfo role, bool mentor)
    {
        int id = mentor ? role.Mentor : role.Married;
        if (id == 0) return null;
        var other = GetCharacterInfo(id);
        if (MatchesPartner(role, other, mentor)) return other;
        ForgetPartner(role, mentor);
        return null;
    }

    private void ForgetPartner(CharacterInfo role, bool mentor)
    {
        int id = mentor ? role.Mentor : role.Married;
        RoleNotice($"{role.Name}（{role.Index}）找不到{(mentor ? "师徒" : "配偶")}关系角色 {id}，已解除失效关系。");
        if (mentor)
        {
            role.Mentor = 0;
            role.IsMentor = false;
            if (role.Player is { } player)
            {
                if (player.MenteeEXP != 0)
                    RoleNotice($"{role.Name}（{role.Index}）与原师父 {id} 的待结经验 {player.MenteeEXP} 已单独登记，不计给新师父。");
                player.MenteeEXP = 0;
                player.GetMentor(false);
            }
        }
        else
        {
            role.Married = 0;
            role.MarriedDate = Now;
            if (role.Equipment[(int)EquipmentSlot.RingL] is { WeddingRing: not -1 } ring)
            {
                ring.WeddingRing = -1;
                role.Player?.Enqueue(new ServerPackets.RefreshItem { Item = ring });
            }
            role.Player?.GetRelationship(false);
        }
    }
}
