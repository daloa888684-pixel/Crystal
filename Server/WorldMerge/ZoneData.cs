using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;

namespace Server.WorldMerge;

internal sealed class ZoneData
{
    internal List<AccountInfo> Accounts { get; } = new();
    internal List<HeroInfo> Heroes { get; } = new();
    internal List<GuildInfo> Guilds { get; } = new();
    internal List<AuctionInfo> Auctions { get; } = new();
    internal Dictionary<int, ConquestGuildInfo> Castles { get; } = new();
    internal Dictionary<int, List<UserItem>> Goods { get; } = new();
    internal Dictionary<int, int> ShopSales { get; } = new();
    internal Dictionary<int, RespawnSave> Respawns { get; } = new();
    internal HashSet<string> Claims { get; } = new(StringComparer.Ordinal);
    internal string WorldTemplate { get; private set; }
    internal int AccountCeiling, RoleCeiling, HeroCeiling, GuildCeiling;
    internal ulong ItemCeiling, MailCeiling, AuctionCeiling;
    internal IEnumerable<CharacterInfo> Roles => Accounts.SelectMany(account => account.Characters);
    internal IEnumerable<MailInfo> Mail => Roles.SelectMany(role => role.Mail);

    private static BinaryReader Open(string root, string path) => new(File.OpenRead(Path.Combine(root, path)));
    private static BinaryWriter Create(string root, string path) => new(File.Create(Path.Combine(root, path)));
    private static int Count(BinaryReader reader)
    {
        int count = reader.ReadInt32();
        ValidateCount(reader, count);
        return count;
    }

    private static void ValidateCount(BinaryReader reader, int count)
    {
        if (count < 0 || count > reader.BaseStream.Length - reader.BaseStream.Position)
            throw new InvalidDataException("存档条目数量无效。");
    }

    private static void CurrentVersion(BinaryReader reader)
    {
        if (reader.ReadInt32() != Envir.Version || reader.ReadInt32() != Envir.CustomVersion)
            throw new InvalidDataException("存档格式与当前引擎版本不同，请先在隔离区升级存档。");
    }

    private static void End(BinaryReader reader)
    {
        if (reader.BaseStream.Position != reader.BaseStream.Length)
            throw new InvalidDataException("存档存在未识别的字段，停止合区。");
    }

    internal static ZoneData Read(string root)
    {
        var zone = new ZoneData();
        using (BinaryReader world = Open(root, "Server.MirDB")) CurrentVersion(world);
        Envir.Main.MagicInfoList.Clear(); // 读库只补缺少的技能，不清空会留下上一份库的数值。
        if (!Envir.Main.LoadMergeDatabase(Path.Combine(root, "Server.MirDB")))
            throw new InvalidDataException("无法加载世界模板。");
        zone.WorldTemplate = Envir.Main.WorldTemplateHash();
        using (BinaryReader reader = Open(root, "Server.MirADB"))
        {
            CurrentVersion(reader);
            zone.AccountCeiling = reader.ReadInt32();
            zone.RoleCeiling = reader.ReadInt32();
            zone.ItemCeiling = reader.ReadUInt64();
            zone.HeroCeiling = reader.ReadInt32();
            int guildCount = reader.ReadInt32();
            zone.GuildCeiling = reader.ReadInt32();
            for (int i = 0, count = Count(reader); i < count; i++)
                zone.Heroes.Add(new HeroInfo(reader, Envir.Version, Envir.CustomVersion));
            Envir.Main.HeroList = zone.Heroes;
            for (int i = 0, count = Count(reader); i < count; i++) zone.Accounts.Add(new AccountInfo(reader));
            zone.AuctionCeiling = reader.ReadUInt64();
            for (int i = 0, count = Count(reader); i < count; i++)
                zone.Auctions.Add(new AuctionInfo(reader, Envir.Version, Envir.CustomVersion));
            zone.MailCeiling = reader.ReadUInt64();
            for (int i = 0, count = Count(reader); i < count; i++) zone.ShopSales.Add(reader.ReadInt32(), reader.ReadInt32());
            for (int i = 0, count = Count(reader); i < count; i++)
            {
                var spawn = new RespawnSave(reader);
                zone.Respawns.Add(spawn.RespawnIndex, spawn);
            }
            GiftCodeRewards.ReadClaims(reader, zone.Claims);
            EtMailStorage.Read(reader, zone.Accounts);
            End(reader);
            string guildDir = Path.Combine(root, "Guilds");
            string[] guildFiles = Directory.Exists(guildDir) ? Directory.GetFiles(guildDir, "*.mgd") : Array.Empty<string>();
            if (guildCount != guildFiles.Length || guildCount < 0) throw new InvalidDataException("行会文件数与账号库存档不符。");
            for (int i = 0; i < guildCount; i++)
            {
                using BinaryReader guild = Open(root, $"Guilds/{i}.mgd");
                zone.Guilds.Add(new GuildInfo(guild));
                End(guild);
            }
        }

        foreach (string path in Files(root, "Conquests", "*.mcd"))
        {
            using BinaryReader reader = Open(root, path);
            zone.Castles.Add(FileNumber(path), new ConquestGuildInfo(reader));
            End(reader);
        }
        foreach (string path in Files(root, "Envir/Goods", "*.msd"))
        {
            using BinaryReader reader = Open(root, path);
            var (version, customVersion, count) =
                NPCScript.ReadUsedGoodsHeader(reader, Envir.LoadVersion, Envir.LoadCustomVersion);
            if (version < Envir.MinVersion || version > Envir.Version || customVersion < 0 || customVersion > Envir.CustomVersion)
                throw new InvalidDataException($"NPC 二手货的存档版本不受支持 {path}。");
            ValidateCount(reader, count);
            var items = new List<UserItem>();
            for (int i = 0; i < count; i++)
            {
                var item = new UserItem(reader, version, customVersion);
                Envir.Main.BindItem(item);
                items.Add(item);
            }
            zone.Goods.Add(FileNumber(path), items);
            End(reader);
        }
        return zone;
    }

    internal void Write(string root)
    {
        using (BinaryWriter writer = Create(root, "Server.MirADB"))
        {
            writer.Write(Envir.Version);
            writer.Write(Envir.CustomVersion);
            writer.Write(AccountCeiling);
            writer.Write(RoleCeiling);
            writer.Write(ItemCeiling);
            writer.Write(HeroCeiling);
            writer.Write(Guilds.Count);
            writer.Write(GuildCeiling);
            writer.Write(Heroes.Count);
            foreach (HeroInfo hero in Heroes) hero.Save(writer);
            writer.Write(Accounts.Count);
            foreach (AccountInfo account in Accounts) account.Save(writer);
            writer.Write(AuctionCeiling);
            writer.Write(Auctions.Count);
            foreach (AuctionInfo auction in Auctions) auction.Save(writer);
            writer.Write(MailCeiling);
            writer.Write(ShopSales.Count);
            foreach (var (key, value) in ShopSales)
            {
                writer.Write(key);
                writer.Write(value);
            }
            writer.Write(Respawns.Count);
            foreach (RespawnSave spawn in Respawns.Values) spawn.Save(writer);
            GiftCodeRewards.WriteClaims(writer, Claims);
            EtMailStorage.Write(writer, Accounts);
        }
        Directory.CreateDirectory(Path.Combine(root, "Guilds"));
        for (int i = 0; i < Guilds.Count; i++)
        {
            using BinaryWriter writer = Create(root, $"Guilds/{i}.mgd");
            Guilds[i].Save(writer);
        }
        Directory.CreateDirectory(Path.Combine(root, "Conquests"));
        foreach (var (id, castle) in Castles)
        {
            using BinaryWriter writer = Create(root, $"Conquests/{id}.mcd");
            castle.Save(writer);
        }
        Directory.CreateDirectory(Path.Combine(root, "Envir/Goods"));
        foreach (var (id, items) in Goods)
        {
            using BinaryWriter writer = Create(root, $"Envir/Goods/{id}.msd");
            writer.Write(9999);
            writer.Write(Envir.Version);
            writer.Write(Envir.CustomVersion);
            writer.Write(items.Count);
            foreach (UserItem item in items) item.Save(writer);
        }
    }

    internal static IEnumerable<string> Files(string root, string path, string glob) =>
        Directory.Exists(Path.Combine(root, path))
            ? Directory.EnumerateFiles(Path.Combine(root, path), glob).Select(file => Path.GetRelativePath(root, file))
            : Enumerable.Empty<string>();

    private static int FileNumber(string path) => int.Parse(Path.GetFileNameWithoutExtension(path), System.Globalization.CultureInfo.InvariantCulture);

    internal IEnumerable<UserItem> Items()
    {
        var roots = Accounts.SelectMany(account => account.Storage)
            .Concat(Roles.Concat(Heroes).SelectMany(role => role.Inventory.Concat(role.Equipment)
                .Concat(role.QuestInventory).Append(role.CurrentRefine)))
            .Concat(Mail.SelectMany(mail => mail.Items))
            .Concat(Auctions.Select(auction => auction.Item))
            .Concat(Guilds.SelectMany(guild => guild.StoredItems).Select(slot => slot?.Item))
            .Concat(Goods.Values.SelectMany(items => items));
        return roots.Where(item => item != null).SelectMany(WithSlots);
    }

    private static IEnumerable<UserItem> WithSlots(UserItem item)
    {
        yield return item;
        foreach (UserItem nested in item.Slots.Where(slot => slot != null).SelectMany(WithSlots)) yield return nested;
    }
}
