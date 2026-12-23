using System.Text;
using System.Text.RegularExpressions;

namespace Server
{
    internal sealed class M2FeatureIni
    {
        private static readonly UTF8Encoding Utf8 = new(false, true);
        private static readonly Regex Sections = new(@"^[ \t]*\[(?<name>[^\r\n\]]+)\][ \t]*(?=\r?$)", RegexOptions.Multiline);
        private readonly string _path;
        private byte[] _original;
        private string _contents;
        private readonly bool _hasBom;
        private readonly bool _semicolonComments;
        private readonly bool _spaceSemicolonComments;
        private readonly StringComparison _comparison;
        private readonly RegexOptions _keyOptions;

        public M2FeatureIni(string path, bool exactKeys, bool semicolonComments = false, bool spaceSemicolonComments = false)
        {
            _path = path;
            _semicolonComments = semicolonComments;
            _spaceSemicolonComments = spaceSemicolonComments;
            _comparison = exactKeys ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
            _keyOptions = exactKeys ? RegexOptions.Multiline : RegexOptions.Multiline | RegexOptions.IgnoreCase;
            _original = File.Exists(path) ? File.ReadAllBytes(path) : Array.Empty<byte>();
            _hasBom = _original.AsSpan().StartsWith(Encoding.UTF8.GetPreamble());
            _contents = Utf8.GetString(_original.AsSpan(_hasBom ? 3 : 0));
        }

        public string Read(string section, string key, string fallback)
        {
            var (start, end) = SectionBody(_contents, section);
            if (start < 0) return fallback;
            var match = KeyMatch(_contents[start..end], key);
            return match.Success ? match.Groups["value"].Value.Trim() : fallback;
        }

        public bool HasSection(string section) => SectionBody(_contents, section).Start >= 0;

        public string Text => _contents;

        public void Save(IEnumerable<(string Section, string Key, string Value)> edits)
        {
            string revised = _contents;
            foreach (var (section, key, value) in edits)
            {
                if (value.Contains('\r') || value.Contains('\n'))
                    throw new InvalidOperationException("设置值只能占一行。");

                string lineBreak = revised.Contains("\r\n") ? "\r\n" : "\n";
                var (start, end) = SectionBody(revised, section);
                if (start < 0)
                {
                    if (revised.Length > 0 && !revised.EndsWith('\n')) revised += lineBreak;
                    revised += $"[{section}]{lineBreak}{key}={value}{lineBreak}";
                    continue;
                }

                var match = KeyMatch(revised[start..end], key);
                if (match.Success)
                {
                    Group previous = match.Groups["value"];
                    int length = _semicolonComments || _spaceSemicolonComments ? previous.Value.TrimEnd().Length : previous.Length;
                    revised = revised.Remove(start + previous.Index, length).Insert(start + previous.Index, value);
                }
                else
                {
                    string prefix = end > 0 && revised[end - 1] != '\n' ? lineBreak : "";
                    revised = revised.Insert(end, $"{prefix}{key}={value}{lineBreak}");
                }
            }
            SaveText(revised);
        }

        public void SaveText(string revised)
        {
            if (revised == _contents) return;
            byte[] current = File.Exists(_path) ? File.ReadAllBytes(_path) : Array.Empty<byte>();
            if (!current.AsSpan().SequenceEqual(_original))
                throw new IOException("文件已被其他窗口或编辑器修改。请重开设置后再保存。");

            byte[] encoded = Utf8.GetBytes(revised);
            if (_hasBom) encoded = Encoding.UTF8.GetPreamble().Concat(encoded).ToArray();
            string temporary = $"{_path}.{Guid.NewGuid():N}.tmp";
            try
            {
                File.WriteAllBytes(temporary, encoded);
                File.Move(temporary, _path, true);
                _original = encoded;
                _contents = revised;
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }

        private (int Start, int End) SectionBody(string text, string section)
        {
            Match[] matches = Sections.Matches(text).Where(candidate =>
                _comparison == StringComparison.Ordinal
                    ? candidate.Value.Equals($"[{section}]", _comparison)
                    : candidate.Groups["name"].Value.Trim().Equals(section, _comparison)).ToArray();
            if (matches.Length == 0) return (-1, -1);
            if (matches.Length > 1) throw new IOException($"配置节 [{section}] 重复，请先整理配置文件。");
            Match match = matches[0];
            Match next = match.NextMatch();
            return (match.Index + match.Length, next.Success ? next.Index : text.Length);
        }

        private Match KeyMatch(string body, string key)
        {
            var pattern = _comparison == StringComparison.Ordinal
                ? "^" + Regex.Escape(key) + "=(?<value>[^\\r\\n]*)"
                : @"^[ \t]*" + Regex.Escape(key) + @"[ \t]*=[ \t]*(?<value>[^\r\n]*)";
            if (_semicolonComments) pattern = pattern.Replace(@"[^\r\n]*", @"[^;\r\n]*", StringComparison.Ordinal);
            if (_spaceSemicolonComments)
                pattern = pattern.Replace(@"[^\r\n]*", @"[^\r\n]*?(?= ;|\r?$)", StringComparison.Ordinal);
            MatchCollection matches = Regex.Matches(body, pattern, _keyOptions);
            if (matches.Count > 1) throw new IOException($"配置键 {key} 重复，请先整理配置文件。");
            return matches.Count == 1 ? matches[0] : Match.Empty;
        }
    }
}
