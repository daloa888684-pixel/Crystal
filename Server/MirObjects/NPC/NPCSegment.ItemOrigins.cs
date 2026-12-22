using System.Globalization;
using Server.MirEnvir;

namespace Server.MirObjects
{
    public partial class NPCSegment
    {
        private static ItemInstanceStore.Origin TakeItemOrigin(ref ItemInstanceStore.Origin pending)
        {
            var origin = pending;
            pending = null;
            return origin;
        }

        private static ItemInstanceStore.Origin TakeThrowItemOrigin(
            IList<string> args, ref ItemInstanceStore.Origin pending) =>
            args.Count > 0 && args[0] == "THROWITEM" ? TakeItemOrigin(ref pending) : null;

        private static ItemInstanceStore.Origin ParseItemOrigin(IList<string> args)
        {
            if (args.Count != 7) return null;
            DateTime now = ScriptLang.LocalNow;
            DateTime date = now.Date;
            TimeSpan time = now.TimeOfDay;
            if (!args[5].Equals("DATE", StringComparison.OrdinalIgnoreCase) &&
                !DateTime.TryParseExact(args[5], "yyyy-M-d", CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
                return null;
            if (!args[6].Equals("TIME", StringComparison.OrdinalIgnoreCase))
            {
                if (!DateTime.TryParseExact(args[6], "H:m:s", CultureInfo.InvariantCulture, DateTimeStyles.NoCurrentDateDefault,
                        out DateTime parsedTime))
                    return null;
                time = parsedTime.TimeOfDay;
            }
            if (date.Year is < 2 or > 9998) return null;
            return CreateItemOrigin(args[1], args[2], args[3], args[4], ScriptLang.ToUtc(date + time));
        }

        private static ItemInstanceStore.Origin CreateItemOrigin(
            string source, string map, string monster, string player, DateTime utc)
        {
            if (!ValidOriginField(source, 50) || !ValidOriginField(map, 64) ||
                !ValidOriginField(monster, 64) || !ValidOriginField(player, 64) || source == "0") return null;
            int type = source.Length == 1 && source[0] is >= '1' and <= '9' ? source[0] - '0' : 0;
            return new ItemInstanceStore.Origin(player, monster, map, utc)
            {
                SourceType = type,
                SourceLabel = type == 0 ? source : "",
            };
        }

        private static bool ValidOriginField(string field, int limit) =>
            !string.IsNullOrWhiteSpace(field) && field.Length <= limit && !field.Any(char.IsControl);

        private static UserItem FindGomOriginItem(PlayerObject player, string position)
        {
            if (!int.TryParse(position, out int number)) return FindInstanceItem(player, position);
            return number switch
            {
                -1 => FindInstanceItem(player, "-1"),
                0 => FindInstanceItem(player, "衣服"),
                1 => FindInstanceItem(player, "武器"),
                3 => FindInstanceItem(player, "项链"),
                4 => FindInstanceItem(player, "头盔"),
                5 => FindInstanceItem(player, "左手镯"),
                6 => FindInstanceItem(player, "右手镯"),
                7 => FindInstanceItem(player, "右戒指"),
                8 => FindInstanceItem(player, "左戒指"),
                _ => null,
            };
        }

        private static void ChangeItemOrigin(PlayerObject player, IList<string> args, ItemInstanceStore.Origin pending)
        {
            if (args.Count < 2) return;
            UserItem item = FindGomOriginItem(player, args[1]);
            if (item == null) return;

            var details = ItemInstanceStore.Read(item);
            ItemInstanceStore.Origin origin;
            if (args.Count == 3 && args[2] == "0") origin = null;
            else if (args.Count == 2 && pending != null) origin = pending;
            else if (args.Count is 6 or 7 && (args.Count != 7 || args[6] is "0" or "1"))
            {
                DateTime time = args.Count == 7 && args[6] == "1" ?
                    ScriptLang.UtcNow : details.DropOrigin?.UtcTime ?? DateTime.MinValue;
                origin = CreateItemOrigin(args[2], args[3], args[5], args[4], time);
                if (origin == null) return;
            }
            else return;

            ItemInstanceStore.Set(item, details with { DropOrigin = origin });
            player.Connection.SendItemInstanceDetails(item, force: true);
        }
    }
}
