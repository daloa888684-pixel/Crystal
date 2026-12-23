using System.Globalization;

namespace Server.MirEnvir
{
    internal static class GomVariableRanking
    {
        public static bool Export(string variable, string source, string destination, bool ascending, bool includeValue, out string error)
        {
            var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (string.Equals(source, destination, comparison))
            {
                error = "变量来源和排行榜输出必须是不同文件。";
                return false;
            }

            var lines = GomTextFiles.PeekLines(source, out error);
            if (lines == null) return false;

            var byVariable = new List<(string Player, string Value)>();
            var byPlayer = new List<(string Player, string Value)>();
            string section = string.Empty;
            bool hasVariableSection = false;
            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (line.Length == 0 || GomTextFiles.IsComment(line)) continue;
                if (line.StartsWith('[') && line.EndsWith(']'))
                {
                    section = line[1..^1].Trim();
                    hasVariableSection |= section.Equals(variable, StringComparison.OrdinalIgnoreCase);
                    continue;
                }

                int separator = line.IndexOf('=');
                if (separator <= 0 || section.Length == 0) continue;
                string key = line[..separator].Trim();
                string value = line[(separator + 1)..].Trim();
                if (section.Equals(variable, StringComparison.OrdinalIgnoreCase))
                    byVariable.Add((key, value));
                else if (key.Equals(variable, StringComparison.OrdinalIgnoreCase))
                    byPlayer.Add((section, value));
            }

            var entries = hasVariableSection ? byVariable : byPlayer;
            if (entries.Count == 0)
            {
                error = $"变量文件中没有 {variable} 的可排序记录。";
                return false;
            }

            var scores = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            foreach (var (player, value) in entries)
            {
                if (player.Length == 0 || !long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long number)
                    || (scores.TryGetValue(player, out long previous) && previous != number))
                {
                    error = $"排行榜数据含无效数值或重复角色：{player}。";
                    return false;
                }

                scores[player] = number;
            }

            var ordered = ascending ? scores.OrderBy(row => row.Value) : scores.OrderByDescending(row => row.Value);
            var result = ordered.ThenBy(row => row.Key, StringComparer.OrdinalIgnoreCase)
                .Select(row => includeValue ? $"{row.Key} {row.Value.ToString(CultureInfo.InvariantCulture)}" : row.Key).ToList();
            return GomTextFiles.WriteLines(destination, result, out error, atomic: true);
        }
    }
}
