using System.Globalization;
using System.Text.RegularExpressions;
using Server.MirEnvir;

namespace Server.MirObjects
{
    public partial class NPCSegment
    {
        private const string EtBagListPrefix = "EtBagList:";
        private static readonly Regex EtBagListToken = new(
            @"<\$STR\((L\$[^()\[\]<>]{1,64})(?:\[(\d{1,3})\])?\)>",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static string EtBagListKey(string name) => EtBagListPrefix + name.ToUpperInvariant();

        private static string ReplaceEtBagLists(PlayerObject player, string text)
        {
            if (player == null || string.IsNullOrEmpty(text) || !text.Contains("L$", StringComparison.OrdinalIgnoreCase)) return text;
            return EtBagListToken.Replace(text, match =>
            {
                string key = EtBagListKey(match.Groups[1].Value);
                if (!player.NPCData.TryGetValue(key, out object stored) || stored is not string[] items)
                    return string.Empty;
                Group index = match.Groups[2];
                if (!index.Success) return string.Join(",", items);
                return int.TryParse(index.Value, NumberStyles.None, CultureInfo.InvariantCulture, out int i) && i < items.Length
                    ? items[i]
                    : string.Empty;
            });
        }

        private void EtGetBagInfo(PlayerObject player, List<string> args, string target)
        {
            string field = SLValue(player, args[1]).ToUpperInvariant();
            string filter = args.Count == 4 ? SLValue(player, args[3]) : string.Empty;
            if (field == "AVAILABLECOUNT")
            {
                if (filter.Length == 0)
                    SetEtQueryNumber(player, target, player.Info.Inventory.Count(item => item == null));
                return;
            }

            var items = player.Info.Inventory.Where(item => item?.Info != null);
            if (filter.Length > 0)
            {
                var types = filter.Split('|', StringSplitOptions.TrimEntries).Select(GomItemType).ToArray();
                if (types.Any(type => !type.HasValue)) return;
                items = items.Where(item => types.Contains(item.Info.Type));
            }

            if (field == "ITEMCOUNT")
            {
                SetEtQueryNumber(player, target, items.Count());
                return;
            }

            if (!target.StartsWith("L$", StringComparison.OrdinalIgnoreCase) || target.Length is < 3 or > 66 ||
                target[2..].Any(character => !char.IsLetterOrDigit(character) && character != '_')) return;

            string[] values = field switch
            {
                "ITEMMAKEINDEX" => items.Select(item => item.UniqueID.ToString(CultureInfo.InvariantCulture)).ToArray(),
                "ITEMIDX" => items.Select(item => item.ItemIndex.ToString(CultureInfo.InvariantCulture)).ToArray(),
                "ITEMNAME" => items.Select(item => item.Info.FriendlyName).ToArray(),
                _ => null
            };
            if (values != null) player.NPCData[EtBagListKey(target)] = values;
        }

        private void EtGetBagItemField(PlayerObject player, List<string> args, string target)
        {
            string selector = SLValue(player, args[2]);
            if (!ulong.TryParse(selector, NumberStyles.None, CultureInfo.InvariantCulture, out ulong index)) return;
            var items = player.Info.Inventory.Where(item => item?.Info != null);
            UserItem item = SLValue(player, args[1]) switch
            {
                "0" when index < (ulong)player.Info.Inventory.Length => items.ElementAtOrDefault((int)index),
                "1" => items.FirstOrDefault(entry => entry.UniqueID == index),
                _ => null
            };
            string field = SLValue(player, args[3]).ToUpperInvariant();
            string value = field switch
            {
                "NAME" => item?.Info.FriendlyName,
                "IDX" => item?.ItemIndex.ToString(CultureInfo.InvariantCulture),
                "MAKEINDEX" => item?.UniqueID.ToString(CultureInfo.InvariantCulture),
                "UPGRADECOUNT" => item == null ? null : ItemInstanceStore.UpgradeCount(item).ToString(CultureInfo.InvariantCulture),
                "COUNT" => item?.Count.ToString(CultureInfo.InvariantCulture),
                "DURA" => item?.CurrentDura.ToString(CultureInfo.InvariantCulture),
                "MAXDURA" => item?.MaxDura.ToString(CultureInfo.InvariantCulture),
                _ => null
            };
            GmpSetVar(player, target, value ?? string.Empty);
        }
    }
}
