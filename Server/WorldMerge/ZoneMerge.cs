using System.Globalization;
using System.Text.RegularExpressions;
using Server.MirDatabase;
using Server.MirEnvir;

namespace Server.WorldMerge;

public sealed record MergeName(string Kind, string Zone, string Before, string After);
public sealed record MergeCount(string Kind, long Main, long Secondary, long Output);
public sealed record MergeReport(List<MergeName> Names, List<MergeCount> Counts,
    Dictionary<string, int> IdConflicts, List<string> Decisions)
{
    public int LostRecords { get; internal set; }
}

internal sealed class ZoneMap
{
    internal Dictionary<int, int> Accounts = new(), Roles = new(), Heroes = new(), Guilds = new();
    internal Dictionary<ulong, ulong> Items = new(), Mail = new(), Auctions = new();
    internal Dictionary<string, string> AccountNames = new(StringComparer.OrdinalIgnoreCase);
    internal Dictionary<string, string> RoleNames = new(StringComparer.OrdinalIgnoreCase);
    internal Dictionary<string, string> GuildNames = new(StringComparer.OrdinalIgnoreCase);

    internal static int Ref(Dictionary<int, int> map, int old, string field) =>
        old <= 0 ? old : map.TryGetValue(old, out int value) ? value :
        throw new InvalidDataException($"{field} 引用了不存在的编号 {old}。");
    internal static string Label(Dictionary<string, string> map, string old) =>
        old != null && map.TryGetValue(old, out string value) ? value : old;
}

internal sealed class ZoneMerge
{
    internal ZoneMap Main { get; } = new();
    internal ZoneMap Secondary { get; } = new();
    internal MergeReport Report { get; } = new(new(), new(), new(), new());

    internal ZoneMerge(ZoneData primary, ZoneData secondary, string suffix)
    {
        if (!Regex.IsMatch(suffix ?? "", @"\A[A-Za-z0-9]{1,6}\z"))
            throw new ArgumentException("后缀须为 1 至 6 个英文字母或数字。");

        ReleaseMissingRoles(primary, "主区");
        ReleaseMissingRoles(secondary, "副区");
        var first = CountRecords(primary);
        var second = CountRecords(secondary);
        RemapIds(primary.Accounts.Select(a => a.Index), secondary.Accounts.Select(a => a.Index),
            Main.Accounts, Secondary.Accounts, ref primary.AccountCeiling, secondary.AccountCeiling, "账号");
        RemapIds(primary.Roles.Select(a => a.Index), secondary.Roles.Select(a => a.Index),
            Main.Roles, Secondary.Roles, ref primary.RoleCeiling, secondary.RoleCeiling, "角色");
        int heroFloor = Math.Max(Math.Max(primary.HeroCeiling, secondary.HeroCeiling), primary.RoleCeiling);
        RemapIds(primary.Heroes.Select(a => a.Index), secondary.Heroes.Select(a => a.Index),
            Main.Heroes, Secondary.Heroes, ref heroFloor, secondary.HeroCeiling, "英雄");
        primary.HeroCeiling = heroFloor;
        RemapIds(primary.Guilds.Select(a => a.GuildIndex), secondary.Guilds.Select(a => a.GuildIndex),
            Main.Guilds, Secondary.Guilds, ref primary.GuildCeiling, secondary.GuildCeiling, "行会");
        RemapIds(primary.Items().Select(a => a.UniqueID), secondary.Items().Select(a => a.UniqueID),
            Main.Items, Secondary.Items, ref primary.ItemCeiling, secondary.ItemCeiling, "物品实例");
        RemapIds(primary.Mail.Select(a => a.MailID), secondary.Mail.Select(a => a.MailID),
            Main.Mail, Secondary.Mail, ref primary.MailCeiling, secondary.MailCeiling, "邮件");
        RemapIds(primary.Auctions.Select(a => a.AuctionID), secondary.Auctions.Select(a => a.AuctionID),
            Main.Auctions, Secondary.Auctions, ref primary.AuctionCeiling, secondary.AuctionCeiling, "拍卖寄售");

        PlanNames(primary.Accounts.Select(a => a.AccountID), secondary.Accounts.Select(a => a.AccountID),
            Main.AccountNames, Secondary.AccountNames, Globals.MaxAccountIDLength, suffix, "账号");
        PlanNames(primary.Roles.Select(a => a.Name), secondary.Roles.Select(a => a.Name),
            Main.RoleNames, Secondary.RoleNames, Globals.MaxCharacterNameLength, suffix, "角色");
        PlanNames(primary.Guilds.Select(a => a.Name), secondary.Guilds.Select(a => a.Name),
            Main.GuildNames, Secondary.GuildNames, 20, suffix, "行会");

        Rewrite(primary, Main);
        Rewrite(secondary, Secondary);
        primary.Accounts.AddRange(secondary.Accounts);
        primary.Heroes.AddRange(secondary.Heroes);
        primary.Guilds.AddRange(secondary.Guilds);
        primary.Auctions.AddRange(secondary.Auctions);
        foreach (var (id, items) in secondary.Goods)
        {
            if (!primary.Goods.TryGetValue(id, out var merged)) primary.Goods.Add(id, merged = new());
            merged.AddRange(items);
        }
        foreach (var (id, sale) in secondary.ShopSales) primary.ShopSales[id] = checked(primary.ShopSales.GetValueOrDefault(id) + sale);
        foreach (var (id, state) in secondary.Respawns)
            if (!primary.Respawns.TryAdd(id, state)) Report.Decisions.Add($"重生点 {id} 使用主区运行状态，副区备份保留原记录。");
        foreach (var (id, castle) in secondary.Castles)
        {
            if (!primary.Castles.TryGetValue(id, out var main)) primary.Castles.Add(id, main = new());
            main.GoldStorage = checked(main.GoldStorage + castle.GoldStorage);
            Report.Decisions.Add($"城堡 {id} 使用主区归属 {main.Owner}，副区归属已清空。副区城堡金库并入 {castle.GoldStorage} 金币。");
        }
        primary.Claims.UnionWith(secondary.Claims);
        var after = CountRecords(primary);
        foreach (var (kind, count) in first)
        {
            long result = after[kind];
            Report.Counts.Add(new(kind, count, second[kind], result));
            if (count + second[kind] != result) throw new InvalidDataException($"{kind} 合区前后数量或余额不一致。");
        }
    }

    internal static Dictionary<string, long> CountRecords(ZoneData data) => new()
    {
        ["账号"] = data.Accounts.Count, ["角色"] = data.Roles.LongCount(), ["英雄"] = data.Heroes.Count,
        ["行会"] = data.Guilds.Count, ["行会成员"] = data.Guilds.Sum(guild => (long)guild.Ranks.Sum(rank => rank.Members.Count)),
        ["行会仓库存物"] = data.Guilds.Sum(guild => (long)guild.StoredItems.Count(item => item != null)),
        ["物品实例"] = data.Items().LongCount(), ["账号仓库存物"] = data.Accounts.Sum(account => (long)account.Storage.Count(item => item != null)),
        ["好友或黑名单"] = data.Roles.Sum(role => (long)role.Friends.Count),
        ["邮件"] = data.Mail.LongCount(), ["邮件附件"] = data.Mail.Sum(mail => (long)mail.Items.Count),
        ["邮件元宝"] = data.Mail.Sum(mail => (long)mail.Credit), ["邮件金币"] = data.Mail.Sum(mail => (long)mail.Gold),
        ["自定义邮件"] = data.Mail.LongCount(mail => mail.EtId.HasValue),
        ["拍卖寄售"] = data.Auctions.Count, ["金币"] = data.Accounts.Sum(account => (long)account.Gold),
        ["元宝"] = data.Accounts.Sum(account => (long)account.Credit),
        ["城堡金库金币"] = data.Castles.Values.Sum(castle => (long)castle.GoldStorage)
    };

    private void RemapIds<T>(IEnumerable<T> first, IEnumerable<T> second, Dictionary<T, T> left,
        Dictionary<T, T> right, ref T ceiling, T other, string kind) where T : struct, System.Numerics.INumber<T>
    {
        var a = first.ToArray();
        var b = second.ToArray();
        Report.IdConflicts[kind] = a.Intersect(b).Count();
        T next = a.Concat(b).Aggregate(T.Max(ceiling, other), T.Max);
        foreach (var (ids, map) in new[] { (a, left), (b, right) })
            foreach (T old in ids)
            {
                next = checked(next + T.One);
                if (old <= T.Zero || !map.TryAdd(old, next))
                    throw new InvalidDataException($"同一区内的{kind}编号无效或重复 {old}。");
            }
        ceiling = next;
    }

    private void PlanNames(IEnumerable<string> first, IEnumerable<string> second, Dictionary<string, string> left,
        Dictionary<string, string> right, int limit, string suffix, string kind)
    {
        foreach (string name in first) left.Add(name, name);
        string[] secondary = second.ToArray();
        var reserved = new HashSet<string>(left.Keys.Concat(secondary), StringComparer.OrdinalIgnoreCase);
        foreach (string name in secondary)
        {
            string planned = name;
            if (left.ContainsKey(name))
            {
                string basis = name.Length == 0 ? "Merge" : name;
                for (int n = 1; ; n++)
                {
                    string tail = suffix + (n == 1 ? "" : n.ToString(CultureInfo.InvariantCulture));
                    planned = basis[..Math.Min(basis.Length, limit - tail.Length)] + tail;
                    if (reserved.Add(planned)) break;
                }
                Report.Names.Add(new(kind, "副区", name, planned));
            }
            right.Add(name, planned);
        }
    }

    // 角色归档后，别人的好友名单、绑定和存物记录里还留着旧编号。合区时按人已不在处理。
    private const int GoneRole = int.MaxValue; // 绑定给已不在的角色：物品留着，照旧谁也用不了。

    private void ReleaseMissingRoles(ZoneData zone, string side)
    {
        var roles = zone.Roles.Select(role => role.Index).ToHashSet();
        bool Missing(int id) => id > 0 && !roles.Contains(id);
        int friends = 0, partners = 0, bindings = 0, members = 0, keepers = 0;
        foreach (CharacterInfo role in zone.Roles)
        {
            friends += role.Friends.RemoveAll(friend => Missing(friend.Index));
            if (Missing(role.Married))
            {
                role.Married = 0;
                role.MarriedDate = DateTime.UtcNow;
                partners++;
            }
            if (Missing(role.Mentor))
            {
                role.Mentor = 0;
                role.IsMentor = false;
                partners++;
            }
        }
        foreach (UserItem item in zone.Items())
        {
            if (Missing(item.SoulBoundId)) { item.SoulBoundId = GoneRole; bindings++; }
            if (Missing(item.WeddingRing)) { item.WeddingRing = -1; bindings++; }
        }
        foreach (GuildInfo guild in zone.Guilds)
        {
            foreach (GuildRank rank in guild.Ranks) members += rank.Members.RemoveAll(member => Missing(member.Id));
            foreach (GuildStorageItem slot in guild.StoredItems.Where(slot => slot != null && slot.UserId > 0 && Missing((int)Math.Min(slot.UserId, GoneRole))))
            {
                slot.UserId = 0;
                keepers++;
            }
        }
        if (friends + partners + bindings + members + keepers > 0)
            Report.Decisions.Add($"{side}有角色已经归档，按人不在处理：好友 {friends} 条、配偶和师徒 {partners} 条、行会成员 {members} 条已去掉，" +
                $"物品绑定 {bindings} 条、行会存物人 {keepers} 条已改为无主，物品都保留。");
    }

    private static void Rewrite(ZoneData zone, ZoneMap ids)
    {
        foreach (UserItem item in zone.Items())
        {
            item.UniqueID = ids.Items[item.UniqueID];
            if (item.SoulBoundId != GoneRole) item.SoulBoundId = ZoneMap.Ref(ids.Roles, item.SoulBoundId, "物品绑定");
            item.WeddingRing = ZoneMap.Ref(ids.Roles, item.WeddingRing, "婚戒");
            if (item.RentalInformation != null)
                item.RentalInformation.OwnerName = ZoneMap.Label(ids.RoleNames, item.RentalInformation.OwnerName);
        }
        foreach (AccountInfo account in zone.Accounts)
        {
            account.Index = ids.Accounts[account.Index];
            account.AccountID = ids.AccountNames[account.AccountID];
        }
        foreach (CharacterInfo role in zone.Roles)
        {
            role.Index = ids.Roles[role.Index];
            role.Name = ids.RoleNames[role.Name];
            role.GuildIndex = ZoneMap.Ref(ids.Guilds, role.GuildIndex, "角色所属行会");
            role.Married = ZoneMap.Ref(ids.Roles, role.Married, "配偶");
            role.Mentor = ZoneMap.Ref(ids.Roles, role.Mentor, "师徒");
            role.CurrentHeroIndex = ZoneMap.Ref(ids.Heroes, role.CurrentHeroIndex, "当前英雄");
            foreach (FriendInfo friend in role.Friends) friend.Index = ZoneMap.Ref(ids.Roles, friend.Index, "好友");
            foreach (ItemRentalInformation rental in role.RentedItems)
            {
                rental.ItemId = ids.Items[rental.ItemId];
                rental.RentingPlayerName = ZoneMap.Label(ids.RoleNames, rental.RentingPlayerName);
            }
        }
        foreach (HeroInfo hero in zone.Heroes) hero.Index = ids.Heroes[hero.Index];
        foreach (GuildInfo guild in zone.Guilds)
        {
            guild.GuildIndex = ids.Guilds[guild.GuildIndex];
            guild.Name = ids.GuildNames[guild.Name];
            foreach (GuildMember member in guild.Ranks.SelectMany(rank => rank.Members))
            {
                member.Id = ZoneMap.Ref(ids.Roles, member.Id, "行会成员");
                member.Name = ZoneMap.Label(ids.RoleNames, member.Name);
            }
            foreach (GuildStorageItem slot in guild.StoredItems.Where(slot => slot != null))
                slot.UserId = ZoneMap.Ref(ids.Roles, checked((int)slot.UserId), "行会存物人");
        }
        foreach (MailInfo mail in zone.Mail)
        {
            mail.MailID = ids.Mail[mail.MailID];
            mail.RecipientIndex = ZoneMap.Ref(ids.Roles, mail.RecipientIndex, "邮件收件人");
            mail.Sender = ZoneMap.Label(ids.RoleNames, mail.Sender);
        }
        foreach (AuctionInfo auction in zone.Auctions)
        {
            auction.AuctionID = ids.Auctions[auction.AuctionID];
            auction.SellerIndex = ZoneMap.Ref(ids.Roles, auction.SellerIndex, "寄售卖家");
            auction.CurrentBuyerIndex = ZoneMap.Ref(ids.Roles, auction.CurrentBuyerIndex, "寄售买家");
        }
        foreach (ConquestGuildInfo castle in zone.Castles.Values)
        {
            castle.Owner = ZoneMap.Ref(ids.Guilds, castle.Owner, "城堡所有者");
            castle.AttackerID = ZoneMap.Ref(ids.Guilds, castle.AttackerID, "攻城行会");
        }
    }
}
