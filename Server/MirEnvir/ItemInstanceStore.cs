using System.Globalization;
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
        }

        private static readonly Details Empty = new();
        private static readonly object Gate = new();
        private static Dictionary<ulong, Details> _details = new();
        private static bool _dirty;
        private static bool _available = true;
        private static string PathName => Path.Combine("Server.MirItemDetails.json");

        internal static void Load(ulong maximumSavedId)
        {
            lock (Gate)
            {
                try
                {
                    _details = File.Exists(PathName)
                        ? JsonSerializer.Deserialize<Dictionary<ulong, Details>>(File.ReadAllText(PathName)) ?? new()
                        : new();
                    _dirty = false;
                    _available = true;
                    foreach (var key in _details.Keys.Where(key => key == 0 || key > maximumSavedId).ToArray())
                        _dirty |= _details.Remove(key);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
                {
                    _available = false;
                    throw new IOException("物品实例数据加载失败，保留原文件。", error);
                }
            }
        }

        internal static void Save()
        {
            lock (Gate)
            {
                if (!_dirty || !_available) return;
                string pending = PathName + ".tmp";
                File.WriteAllText(pending, JsonSerializer.Serialize(_details));
                File.Move(pending, PathName, true);
                _dirty = false;
            }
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
            return details.BoundCharacter != -1 || (details.Restrictions & action) != 0;
        }

        internal static bool BoundElsewhere(UserItem item, int character)
        {
            int bound = Read(item).BoundCharacter;
            return bound != -1 && bound != character;
        }

        internal static bool CanStack(UserItem first, UserItem second) =>
            first.CanStackWith(second) && Read(first) == Read(second);

        internal static void RecordDrop(UserItem item, MonsterObject monster, MapObject killer)
        {
            if (killer == null || monster.CurrentMap == null) return;
            var map = monster.CurrentMap.Info;
            var source = new Origin(killer.Name, monster.Name, DisplayNames.Map(map.FileName, map.Title), DateTime.UtcNow);
            Set(item, Empty with { DropOrigin = source });
        }

        internal static S.ItemInstanceDetails Packet(UserItem item, Envir world)
        {
            Details details = Read(item);
            string owner = details.BoundCharacter == -1 ? "" :
                world.GetCharacterInfo(details.BoundCharacter)?.Name ?? details.BoundCharacter.ToString(CultureInfo.InvariantCulture);
            return new S.ItemInstanceDetails
            {
                ItemId = item.UniqueID,
                BoundTo = owner,
                Restrictions = details.Restrictions,
                DisplayName = details.Name,
                NameColor = details.Color,
                DropSource = details.DropOrigin?.ToString() ?? "",
                LooksOverride = details.LooksOverride,
                ShapeOverride = details.ShapeOverride,
                EtUpgradeCount = details.EtUpgradeCount,
            };
        }

        internal static bool HasPresentation(UserItem item)
        {
            Details details = Read(item);
            return details.BoundCharacter != -1 || details.Restrictions != Restriction.None ||
                details.Name.Length != 0 || details.Color != 0 || details.DropOrigin != null ||
                details.LooksOverride != 0 || details.ShapeOverride != 0 || details.EtUpgradeCount.HasValue;
        }
    }
}
