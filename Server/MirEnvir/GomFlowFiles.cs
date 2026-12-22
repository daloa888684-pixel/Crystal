using System.Globalization;
using System.Text.RegularExpressions;

namespace Server.MirEnvir
{
    internal static class GomFlowFiles
    {
        private static readonly Regex DefineToken = new(@"#([\p{L}\p{N}_-]{1,64})#|\$\(([\p{L}\p{N}_-]{1,64})\)", RegexOptions.Compiled);
        private static readonly Regex DefineLine = new(@"^(?:#?DEFINE)\s+(?:#?([\p{L}\p{N}_-]{1,64})#?|\$\(([\p{L}\p{N}_-]{1,64})\))\s+(.+)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static string _cachedRoot;
        private static DateTime _cachedDefinitionsWriteTime;
        private static Dictionary<string, string> _constants = new(StringComparer.OrdinalIgnoreCase);

        internal static void ExpandDefinitions(List<string> lines)
        {
            string root = Path.GetFullPath(Settings.EnvirPath);
            string definitions = Path.Combine(root, "Defines", "脚本常量.txt");
            DateTime modified = File.GetLastWriteTimeUtc(definitions);
            if (_cachedRoot != root || _cachedDefinitionsWriteTime != modified)
            {
                _cachedRoot = root;
                _cachedDefinitionsWriteTime = modified;
                var next = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                if (File.Exists(definitions) && TryPath(Path.Combine("Defines", "脚本常量.txt"), false, out _, out _))
                {
                    var source = GomTextFiles.ReadLines(definitions, out string error);
                    if (source == null)
                        MessageQueue.Instance.Enqueue($"DEFINE：{error}");
                    else
                        foreach (string line in source)
                        {
                            var m = DefineLine.Match(line.Trim());
                            if (m.Success)
                                next[m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value] = m.Groups[3].Value;
                        }
                }
                _constants = next;
            }

            if (_constants.Count == 0) return;
            for (int i = 0; i < lines.Count; i++)
                lines[i] = DefineToken.Replace(lines[i], m => _constants.TryGetValue(
                    m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value, out string value) ? value : m.Value);
        }

        internal static bool TryPath(string raw, bool directory, out string full, out string error)
        {
            full = null;
            if (string.IsNullOrWhiteSpace(raw))
            {
                error = "路径不能为空";
                return false;
            }

            string normalized = raw.Trim().Trim('"').Replace('\\', '/').TrimEnd('/');
            const string directoryMarker = "_directory.txt";
            string input = directory ? normalized + "/" + directoryMarker : normalized;
            if (!GomTextFiles.TryResolve(input, out full, out error)) return false;
            if (directory) full = Path.GetDirectoryName(full);

            string root = Path.GetFullPath(Settings.EnvirPath);
            var names = Path.GetRelativePath(root, full).Split(Path.DirectorySeparatorChar);
            if (names.Length == 0 || names[0] == "." || names[0] == "..")
            {
                error = "路径必须是 Envir 下的子项";
                return false;
            }

            string current = root;
            try
            {
                if (Directory.Exists(root) && (File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0)
                {
                    error = "Envir 根目录是目录联接";
                    return false;
                }
                foreach (string name in names)
                {
                    if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
                        name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ||
                        name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                    {
                        error = $"禁止路径段 {name}";
                        return false;
                    }

                    current = Path.Combine(current, name);
                    FileAttributes attributes;
                    try { attributes = File.GetAttributes(current); }
                    catch (FileNotFoundException) { continue; }
                    catch (DirectoryNotFoundException) { continue; }

                    if ((attributes & FileAttributes.ReparsePoint) != 0)
                    {
                        error = $"禁止经过文件链接或目录联接 {current}";
                        return false;
                    }
                }
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                error = ex.Message;
                return false;
            }
        }

        internal static int ParseCount(string text) =>
            int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int count) && count is > 0 and <= 255 ? count : 0;

        internal static IEnumerable<long> Draw(long range, int count)
        {
            var swapped = new Dictionary<long, long>();
            for (long i = 0; i < count && i < range; i++)
            {
                long selection = Random.Shared.NextInt64(i, range);
                long drawn = swapped.TryGetValue(selection, out long value) ? value : selection;
                swapped[selection] = swapped.TryGetValue(i, out value) ? value : i;
                yield return drawn;
            }
        }

        internal static void CreateText(string path)
        {
            if (File.Exists(path)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
        }

        internal static void CopyText(string from, string to, bool replace)
        {
            if (!File.Exists(from)) throw new FileNotFoundException("源文件不存在", from);
            if (new FileInfo(from).Length > GomTextFiles.MaxFileKB * 1024L)
                throw new IOException("源文件超过脚本文件大小上限");
            Directory.CreateDirectory(Path.GetDirectoryName(to));
            string temporary = Path.Combine(Path.GetDirectoryName(to), $".{Guid.NewGuid():N}.tmp");
            try
            {
                File.Copy(from, temporary, overwrite: false);
                File.Move(temporary, to, replace);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }
    }
}
