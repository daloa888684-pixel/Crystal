using System.Drawing;
using System.Net;
using System.Security.Cryptography;
using Server.MirDatabase;
using Server.MirNetwork;
using Server.MirObjects;
using S = ServerPackets;

namespace Server.MirEnvir;

internal static class CrossSiege
{
    private enum Role { Disabled, Origin, Center }

    private static Role mode;
    private static string zone;
    private static string catalog;
    private static string centerAddress;
    private static ushort centerPort;
    private static string centerMap;
    private static Point entry;
    private static HashSet<string> allowedZones;
    private static CrossSiegeStore store;
    private static FileStream nodeLease;
    private static MessageQueue Log => MessageQueue.Instance;

    internal static bool IsCenter => mode == Role.Center;

    internal static void Load()
    {
        CrossSiegeWar.Unload();
        CrossSiegeRewards.Unload();
        store = null;
        ReleaseNode();
        mode = Role.Disabled;
        string config = Path.Combine(Settings.ConfigPath, "CrossSiege.ini");
        if (!File.Exists(config)) return;

        var ini = new InIReader(config);
        const string section = "CrossSiege";
        if (!ini.ReadBoolean(section, "Enabled", false)) return;
        if (!Enum.TryParse(ini.ReadString(section, "Mode", ""), true, out mode) || mode is not (Role.Origin or Role.Center))
        {
            mode = Role.Disabled;
            Log.Enqueue("跨服沙城：请设置 Mode=Origin 或 Mode=Center。");
            return;
        }

        try
        {
            zone = ini.ReadString(section, "ZoneId", "").Trim().ToUpperInvariant();
            string directory = ini.ReadString(section, "SharedDirectory", "");
            centerAddress = ini.ReadString(section, "CenterAddress", "127.0.0.1");
            centerPort = ini.ReadUInt16(section, "CenterPort", 7510);
            centerMap = ini.ReadString(section, "Map", "cross-siege");
            entry = new Point(ini.ReadInt32(section, "EntryX", 16), ini.ReadInt32(section, "EntryY", 16));
            allowedZones = ini.ReadString(section, "AllowedZones", "").Split(',', StringSplitOptions.RemoveEmptyEntries |
                StringSplitOptions.TrimEntries).Select(s => s.ToUpperInvariant()).ToHashSet(StringComparer.Ordinal);
            if (!CrossSiegeStore.ValidZone(zone) || !Path.IsPathFullyQualified(directory) ||
                !Directory.Exists(directory) || !IPAddress.TryParse(centerAddress, out _) || centerPort == 0 ||
                (IsCenter && (allowedZones.Count == 0 || allowedZones.Contains(zone) || !allowedZones.All(CrossSiegeStore.ValidZone))))
                throw new InvalidDataException("区号、中心服地址或受保护的共享目录配置无效。");

            catalog = Envir.Main.WorldTemplateHash();
            nodeLease = CrossSiegeStore.HoldNode(directory, zone);
            store = new CrossSiegeStore(directory);
            if (IsCenter) store.PublishCenter(zone, catalog);
            CrossSiegeWar.Load(ini, directory, zone, IsCenter);
            if (mode == Role.Origin) CrossSiegeRewards.Load(ini, directory, zone);
            Log.Enqueue($"跨服沙城：{zone} {mode} 已就绪。");
        }
        catch (Exception error) when (IsStorageError(error))
        {
            Log.Enqueue($"跨服沙城初始化失败：{error.Message}");
        }
    }

    // 关服后放开节点锁，本区据此知道中心服没有开。
    internal static void ReleaseNode()
    {
        nodeLease?.Dispose();
        nodeLease = null;
    }

    internal static bool OriginCanPlay(CharacterInfo info) =>
        mode != Role.Origin || (store != null && store.OriginCanPlay(zone, info.Index));

    internal static bool HandleCommand(PlayerObject player, string text)
    {
        if (text.Equals("@跨服进入", StringComparison.Ordinal) ||
            text.Equals("@ENTERCROSSSIEGE", StringComparison.OrdinalIgnoreCase))
        {
            Enter(player);
            return true;
        }
        if (text.Equals("@跨服离开", StringComparison.Ordinal) ||
            text.Equals("@LEAVECROSSSIEGE", StringComparison.OrdinalIgnoreCase))
        {
            if (!player.Connection.ReturnFromCrossSiege())
                player.ReceiveChat("当前角色没有在跨服中心服。", ChatType.System);
            return true;
        }
        return false;
    }

    internal static void Enter(PlayerObject player)
    {
        var connection = player.Connection;
        if (mode != Role.Origin || store == null || !connection.SupportsCrossSiege)
        {
            player.ReceiveChat("跨服中心服不可用，请核对本区配置和客户端版本。", ChatType.System);
            return;
        }
        if (player.Dead || player.TradePartner != null || player.ItemRentalPartner != null)
        {
            player.ReceiveChat("请结束当前操作再进入跨服。", ChatType.System);
            return;
        }
        if (!store.OriginCanPlay(zone, player.Info.Index))
        {
            player.ReceiveChat("角色已有跨服行程，请稍候。", ChatType.System);
            return;
        }
        // 先看中心服在不在、底板对不对，再让角色下线。
        if (store.CenterProblem(catalog) is string problem)
        {
            player.ReceiveChat(problem, ChatType.System);
            return;
        }

        var original = player.Info;
        bool detached = false;
        try
        {
            var snapshot = new CharacterInfo
            {
                Index = original.Index, Name = original.Name, Level = original.Level, Class = original.Class,
                Gender = original.Gender, Hair = original.Hair, Experience = original.Experience, HP = original.HP, MP = original.MP,
                Direction = original.Direction, AMode = original.AMode, PKPoints = original.PKPoints,
                Inventory = original.Inventory, Equipment = original.Equipment, Magics = original.Magics,
                Buffs = original.Buffs, Poisons = original.Poisons, CreationIP = "", Heroes = new HeroInfo[1]
            };
            Array.Copy(original.CurrencyBalances, snapshot.CurrencyBalances, original.CurrencyBalances.Length);
            using var data = new MemoryStream();
            using (var writer = new BinaryWriter(data, System.Text.Encoding.UTF8, leaveOpen: true))
                snapshot.Save(writer);
            var visit = new CrossSiegeVisit(zone, original.Index, CrossSiegeStore.NewSecret(),
                DateTimeOffset.UtcNow.AddSeconds(35), false, catalog, original.Name, player.MyGuild?.Name ?? "",
                original.GuildIndex, original.AccountInfo.Gold, original.AccountInfo.Credit, data.ToArray(), connection.IPAddress);

            connection.DetachForCrossSiege();
            detached = true;
            if (!Envir.Main.TrySaveAccounts() || !store.Publish(visit))
                throw new IOException("角色未能安全保存或领取跨服位置。");
            connection.Enqueue(new S.CrossSiegeTravel
            {
                Address = centerAddress, Port = centerPort, Ticket = CrossSiegeStore.Passport(visit)
            });
        }
        catch (Exception error) when (IsStorageError(error))
        {
            Log.Enqueue($"跨服进入失败：{error.Message}");
            if (detached)
                connection.CancelCrossSiegeDetach();
            else
                player.ReceiveChat("暂时无法进入跨服中心服。", ChatType.System);
        }
    }

    internal static bool Authenticate(MirConnection connection, string passport)
    {
        if (store == null || !connection.SupportsCrossSiege || connection.Stage != GameStage.Login)
            return false;

        CrossSiegeSession session = null;
        try
        {
            if (mode == Role.Origin)
            {
                int index = store.ClaimReturn(passport, zone, connection.IPAddress);
                if (index == 0) return false;
                CharacterInfo original = Envir.Main.CharacterList.FirstOrDefault(info => info.Index == index);
                if (original == null || original.Deleted || original.Banned || original.AccountInfo == null ||
                    original.AccountInfo.Banned || original.AccountInfo.Connection != null || !Settings.AllowLogin) return false;
                connection.AcceptCrossSiegeCharacter(original, null);
                return true;
            }
            if (!IsCenter) return false;
            Map map = Envir.Main.GetMapByNameAndInstance(centerMap);
            if (map == null || !map.ValidPoint(entry) || map.Info.NoReconnect ||
                map.Info.Movements.Any(move => !CrossSiegeWar.IsBattleMap(move.MapIndex)))
                return false;

            session = store.Claim(passport, catalog, connection.IPAddress, allowedZones);
            if (session == null) return false;
            CrossSiegeVisit visit = session.Visit;
            using var reader = new BinaryReader(new MemoryStream(visit.CharacterData, writable: false));
            var info = new CharacterInfo(reader, Envir.Version, Envir.CustomVersion);
            if (reader.BaseStream.Position != reader.BaseStream.Length || info.Index != visit.Character ||
                info.Name != visit.Name || info.Deleted || info.Banned) return false;

            info.Index = Envir.Main.AllocateCharacterIndex();
            if (info.Index == 0) return false;
            info.Name = $"[{visit.Zone}]{visit.Name}";
            info.CurrentMapIndex = info.BindMapIndex = map.Info.Index;
            info.CurrentLocation = info.BindLocation = entry;
            info.AccountInfo = new AccountInfo
            {
                Index = ++Envir.Main.NextAccountID, AccountID = $"cross-{visit.Zone}-{visit.Character}",
                Gold = visit.Gold, Credit = visit.Credit
            };
            info.AccountInfo.Characters.Add(info);
            info.GuildIndex = -1;
            info.Mentor = info.Married = 0;
            info.Heroes = new HeroInfo[info.MaximumHeroCount];
            info.CurrentHeroIndex = 0;
            info.Pets.Clear();
            info.Mail.Clear();
            info.Friends.Clear();
            foreach (Buff buff in info.Buffs) buff.ObjectID = 0;
            foreach (UserItem item in info.Inventory.Concat(info.Equipment)) AssignVisitorItemId(item);
            info.AllowGroup = info.AllowObserve = info.AllowTrade = false;
            connection.AcceptCrossSiegeCharacter(info, session);
            session = null;
            return true;
        }
        catch (Exception error) when (IsStorageError(error))
        {
            Log.Enqueue($"跨服登入失败：{error.Message}");
            return false;
        }
        finally
        {
            session?.Dispose();
        }
    }

    private static void AssignVisitorItemId(UserItem item)
    {
        if (item == null) return;
        item.UniqueID = Interlocked.Increment(ref Envir.Main.NextUserItemID);
        foreach (UserItem slot in item.Slots) AssignVisitorItemId(slot);
    }

    private static bool IsStorageError(Exception error) =>
        error is IOException or UnauthorizedAccessException or ArgumentException;
}
