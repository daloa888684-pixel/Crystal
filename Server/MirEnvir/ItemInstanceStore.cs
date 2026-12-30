using System.Globalization;
using System.Net;
using System.Text.Json.Serialization;
using System.Text.Json;
using Server.MirObjects;
using S = ServerPackets;
using Restriction = ServerPackets.InstanceItemRestrictions;

namespace Server.MirEnvir
{
    internal static class ItemInstanceStore
    {
        internal sealed record Origin(string Player, string Monster, string Map, DateTime UtcTime)
        {
            public int SourceType { get; init; } = 5;
            public string SourceLabel { get; init; } = "";

            public string LocalTime => UtcTime == DateTime.MinValue ? "" :
                ScriptLang.ToLocal(UtcTime).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

            public override string ToString()
            {
                if (SourceLabel.Length != 0) return SourceLabel;
                if (SourceType == 5 && Player != "*" && Monster != "*")
                    return $"{Player} 在 {Map} 击杀 {Monster}" + (LocalTime.Length == 0 ? "" : $"，{LocalTime}");
                string type = SourceType switch
                {
                    1 => "GM制造",
                    2 => "NPC制造",
                    3 => "购买商铺",
                    4 => "购买商店",
                    5 => "怪物掉落",
                    6 => "系统给予",
                    7 => "挖矿",
                    8 => "挖肉",
                    9 => "宝箱",
                    _ => "",
                };
                return string.Join(" · ", new[] { type, Map, Player, Monster, LocalTime }
                    .Where(field => !string.IsNullOrEmpty(field) && field != "*"));
            }
        }

        internal sealed record Details(
            int BoundCharacter = -1,
            Restriction Restrictions = Restriction.None,
            ushort Flags = 0,
            string Name = "",
            int Color = 0,
            Origin DropOrigin = null)
        {
            [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
            public ushort LooksOverride { get; init; }

            [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
            public short ShapeOverride { get; init; }

            [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
            public byte? EtUpgradeCount { get; init; }

            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
            public WeaponUpgradeRules.Pending Upgrade { get; init; }

            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
            public int? BoundAccount { get; init; }

            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
            public string BoundAddress { get; init; }

            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
            public EtMailRule MailRules { get; init; }
        }

        private static readonly Details Empty = new();
        private static readonly object Gate = new();
        private static Dictionary<ulong, Details> _details = new();
        private static bool _dirty;
        private static bool _available = true;
        internal const string PathName = "Server.MirItemDetails.json";

        internal static void Load(ulong maximumSavedId)
        {
            lock (Gate)
            {
                try
                {
                    string text = DurableStore.OptionalText(PathName);
                    _details = text == null ? new() : JsonSerializer.Deserialize<Dictionary<ulong, Details>>(text) ?? new();
                    _dirty = false;
                    _available = true;
                    foreach (var key in _details.Keys.Where(key => key == 0 || key > maximumSavedId).ToArray())
                        _dirty |= _details.Remove(key);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
                {
                    _available = false;
                    if (error is DurableStore.BlockedFileException) throw;
                    throw new IOException("物品实例数据加载失败，保留原文件。", error);
                }
            }
        }

        internal static byte[] Snapshot()
        {
            lock (Gate)
            {
                if (!_available) throw new IOException("物品实例数据未完整读入，保留原文件。");
                return JsonSerializer.SerializeToUtf8Bytes(_details);
            }
        }

        internal static byte[] Capture(bool force = false)
        {
            lock (Gate)
            {
                if (!force && !_dirty && _available) return null;
                var data = Snapshot();
                _dirty = false;
                return data;
            }
        }

        internal static void Retry(byte[] snapshot)
        {
            // 只有失败时重新标记。成功时不能清掉后台写入期间产生的新变更。
            if (snapshot != null) lock (Gate) _dirty = true;
        }

        internal static Details Read(UserItem item)
        {
            if (item == null || item.UniqueID == 0) return Empty;
            lock (Gate) return _details.GetValueOrDefault(item.UniqueID, Empty);
        }

        internal static int UpgradeCount(UserItem item) => item == null ? 0 : Read(item).EtUpgradeCount ?? item.StrengthenLevel;

        internal static void Set(UserItem item, Details value)
        {
            if (item == null || item.UniqueID == 0) return;
            lock (Gate)
            {
                if (value == Empty) _dirty |= _details.Remove(item.UniqueID);
                else
                {
                    _details[item.UniqueID] = value;
                    _dirty = true;
                }
            }
        }

        internal static void BindMailReward(UserItem item, EtMailRule rules)
        {
            if (rules == EtMailRule.None) return;
            const EtMailRule standard = EtMailRule.Drop | EtMailRule.Trade | EtMailRule.Store;
            var details = Read(item);
            Set(item, details with
            {
                Restrictions = details.Restrictions | (Restriction)(rules & standard),
                MailRules = rules & ~standard
            });
        }

        internal static bool HasMailRule(UserItem item, EtMailRule flags) =>
            item != null && (Read(item).MailRules & flags) != 0;

        internal static bool MustDropOnce(UserItem item)
        {
            var details = Read(item);
            return !IsBound(details) && (details.MailRules & (EtMailRule.DropOnce | EtMailRule.KeepOnDeath)) == EtMailRule.DropOnce;
        }

        internal static bool ConsumeMailDrop(UserItem item)
        {
            var details = Read(item);
            if ((details.MailRules & EtMailRule.DropOnce) == 0) return false;
            Set(item, details with { MailRules = details.MailRules & ~EtMailRule.DropOnce });
            return true;
        }

        internal static void Copy(UserItem original, UserItem copy)
        {
            Details details = Read(original);
            if (details != Empty) Set(copy, details);
        }

        internal static void RemoveLostDrop(UserItem item)
        {
            lock (Gate) _dirty |= _details.Remove(item.UniqueID);
        }

        internal static bool Blocks(UserItem item, Restriction action)
        {
            Details details = Read(item);
            return details.BoundCharacter != -1 ||
                (action != Restriction.Store && (details.BoundAccount.HasValue || details.BoundAddress != null)) ||
                (details.Restrictions & action) != 0;
        }

        internal static bool IsBound(Details details) => details.BoundCharacter != -1 ||
            details.BoundAccount.HasValue || details.BoundAddress != null;

        internal static bool HasAccountOrAddressBinding(UserItem item)
        {
            var details = Read(item);
            return details.BoundAccount.HasValue || details.BoundAddress != null;
        }

        internal static bool BoundElsewhere(UserItem item, PlayerObject player)
        {
            Details details = Read(item);
            return (details.BoundCharacter != -1 && details.BoundCharacter != player.Info.Index) ||
                AdditionalBindingMismatch(details, player);
        }

        internal static bool AdditionalBindingMismatch(UserItem item, PlayerObject player) =>
            AdditionalBindingMismatch(Read(item), player);

        private static bool AdditionalBindingMismatch(Details details, PlayerObject player) =>
            (details.BoundAccount.HasValue && details.BoundAccount != player.Account?.Index) ||
            (details.BoundAddress != null && details.BoundAddress != player.Connection?.ItemBindingAddress);

        internal static string NormalizeAddress(string address)
        {
            if (!IPAddress.TryParse(address, out var parsed)) return null;
            return (parsed.IsIPv4MappedToIPv6 ? parsed.MapToIPv4() : parsed).ToString();
        }

        internal static string OwnerLabel(UserItem item, Envir world)
        {
            Details details = Read(item);
            if (details.BoundCharacter != -1)
                return world.GetCharacterInfo(details.BoundCharacter)?.Name ?? details.BoundCharacter.ToString(CultureInfo.InvariantCulture);
            if (details.BoundAccount.HasValue) return "账号绑定";
            return details.BoundAddress == null ? "" : "IP 绑定";
        }

        internal static bool CanStack(UserItem first, UserItem second) =>
            first.CanStackWith(second) && StackDetails(first) == StackDetails(second);

        // 能叠放的物品，怪物掉落的来源每次都不同，不拦着叠在一起，也不发给客户端，两边叠放才一致。
        // 脚本写的自定义来源照旧分开放。
        private static Details StackDetails(UserItem item)
        {
            var details = Read(item);
            return item.Info?.StackSize > 1 && details.DropOrigin is { SourceType: 5, SourceLabel: "" }
                ? details with { DropOrigin = null } : details;
        }

        internal static (int Total, int Unused) CountUnused(IReadOnlySet<ulong> ids)
        {
            lock (Gate) return (_details.Count, _details.Keys.Count(id => !ids.Contains(id)));
        }

        internal static void RecordDrop(UserItem item, MonsterObject monster, MapObject killer)
        {
            // 能叠放的物品不逐件记来源，否则叠不到一起，记录也越攒越多。
            if (killer == null || monster.CurrentMap == null || item.Info.StackSize > 1) return;
            var map = monster.CurrentMap.Info;
            var source = new Origin(killer.Name, monster.Name, DisplayNames.Map(map.FileName, map.Title), DateTime.UtcNow);
            Set(item, Empty with { DropOrigin = source });
        }

        internal static S.ItemInstanceDetails Packet(UserItem item, Envir world, bool includeMailRules = false)
        {
            Details details = StackDetails(item);
            return new S.ItemInstanceDetails
            {
                ItemId = item.UniqueID,
                BoundTo = OwnerLabel(item, world),
                Restrictions = details.Restrictions,
                DisplayName = details.Name,
                NameColor = ItemNameColors.Resolve(item, details.Color),
                DropSource = details.DropOrigin?.ToString() ?? "",
                LooksOverride = details.LooksOverride,
                ShapeOverride = details.ShapeOverride,
                EtUpgradeCount = details.EtUpgradeCount,
                MailRules = includeMailRules ? details.MailRules : EtMailRule.None,
            };
        }

        internal static bool HasPresentation(UserItem item)
        {
            Details details = StackDetails(item);
            return IsBound(details) || details.Restrictions != Restriction.None || details.MailRules != EtMailRule.None ||
                details.Name.Length != 0 || ItemNameColors.Resolve(item, details.Color) != 0 || details.DropOrigin != null ||
                details.LooksOverride != 0 || details.ShapeOverride != 0 || details.EtUpgradeCount.HasValue;
        }
    }
}
