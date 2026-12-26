namespace Server.MirEnvir
{
    internal static class GomScriptHashTable
    {
        private const int EntryLimit = 100_000;
        private const int KeyLimit = 256;
        private const int ValueLimit = 2048;
        private static readonly Dictionary<string, string> Entries = new(StringComparer.OrdinalIgnoreCase);
        private static readonly object Gate = new();

        internal static bool Contains(string key)
        {
            lock (Gate) return Entries.ContainsKey(key.Trim());
        }

        internal static string Get(string key)
        {
            lock (Gate) return Entries.GetValueOrDefault(key.Trim(), "");
        }

        internal static void Remove(string key)
        {
            lock (Gate) Entries.Remove(key.Trim());
        }

        internal static void Clear()
        {
            lock (Gate) Entries.Clear();
        }

        internal static string Write(string key, string value)
        {
            key = key.Trim();
            if (!ValidKey(key)) return $"键必须包含 1 至 {KeyLimit} 个字符";
            if (value.Length > ValueLimit) return $"值不能超过 {ValueLimit} 个字符";
            lock (Gate)
            {
                if (Entries.Count >= EntryLimit && !Entries.ContainsKey(key)) return $"键值表已达 {EntryLimit} 条";
                Entries[key] = value;
            }
            return null;
        }

        internal static string Load(string input, string prefix, string value, string separator)
        {
            if (value.Length > ValueLimit) return $"值不能超过 {ValueLimit} 个字符";
            if (!GomFlowFiles.TryPath(input, false, out string path, out string error)) return error;
            if (!File.Exists(path)) return $"找不到文件 {input}";
            var lines = GomTextFiles.PeekLines(path, out error);
            if (lines == null) return error;
            IEnumerable<string> fields = separator.Length == 0 ? lines :
                lines.SelectMany(line => line.Split(separator, StringSplitOptions.RemoveEmptyEntries));
            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string field in fields)
            {
                string key = field.Trim();
                if (key.Length == 0) continue;
                key = prefix + key;
                if (!ValidKey(key)) return $"导入的键不能超过 {KeyLimit} 个字符，也不能包含控制字符";
                keys.Add(key);
                if (keys.Count > EntryLimit) return $"导入文件超过 {EntryLimit} 个不同的键";
            }
            lock (Gate)
            {
                if (Entries.Count + keys.Count(key => !Entries.ContainsKey(key)) > EntryLimit)
                    return $"导入后会超过 {EntryLimit} 条";
                foreach (string key in keys) Entries[key] = value;
            }
            return null;
        }

        private static bool ValidKey(string key) => key.Length is > 0 and <= KeyLimit && !key.Any(char.IsControl);
    }
}
