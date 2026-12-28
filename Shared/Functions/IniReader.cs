using System.Drawing;
using System.Text;

public partial class InIReader
{
    #region Fields
    private readonly List<string> _contents;
    private readonly string _fileName;
    private bool _batching;
    // 上次读到或写下的原文。整批写入前拿它和磁盘比，别处改过就不覆盖。
    private byte[] _known = Array.Empty<byte>();
    private bool _unread, _saveFailed;
    #endregion

    #region Constructor
    public InIReader(string fileName)
    {
        _fileName = fileName;

        if (!Directory.Exists(Path.GetDirectoryName(fileName)))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(fileName));
        }

        _contents = new List<string>();
        if (MergeOnSave)
        {
            OpenForMerge();
            return;
        }

        Reload();
    }

    // 重新读一遍文件，丢掉还没写下去的内容。
    public void Reload()
    {
        if (_batching) throw new InvalidOperationException("An INI write batch is already running.");
        _contents.Clear();
        _lines.Clear();
        _reported.Clear();
        _known = Array.Empty<byte>();
        _unread = false;
        try
        {
            if (!File.Exists(_fileName)) return;
            _known = File.ReadAllBytes(_fileName);
            using var text = new StreamReader(new MemoryStream(_known));
            while (text.ReadLine() is { } row) _contents.Add(row);
            _lines.AddRange(Enumerable.Range(1, _contents.Count));
        }
        catch (Exception error)
        {
            // 读不到原文时不能拿缺省值去覆盖它。
            _unread = true;
            ReportFile("读取失败，先用默认值，也不会改写这个文件", error);
        }
    }
    #endregion

    #region Functions
    // 在补写缺省键前记录源文件的物理行，报错只标位置与约束，不抄出配置值。
    public static Action<string> Diagnostic { get; set; }
    private readonly List<int> _lines = new();
    private readonly HashSet<int> _reported = new();
    public int ErrorCount => _reported.Count;
    // 需要区分缺省和用户显式留空的配置表，不补写文件。
    public string ReadExisting(string section, string key) => FindValue(section, key);

    public int SourceLine(string section, string key)
    {
        int index = Lookup(section, key, out _);
        return index < 0 ? 0 : _lines[index];
    }

    private void ReportFile(string reason, Exception error)
    {
        string file = Path.GetRelativePath(Environment.CurrentDirectory, Path.GetFullPath(_fileName));
        string message = $"配置报错｜{file}｜{reason}｜{error.Message}".ReplaceLineEndings(" ");
        if (Diagnostic != null) Diagnostic(message);
        else System.Diagnostics.Trace.WriteLine(message);
    }

    private void Report(int index, string section, string key, string reason)
    {
        if (index < 0 || _lines[index] == 0 || !_reported.Add(_lines[index])) return;
        string file = Path.GetRelativePath(Environment.CurrentDirectory, Path.GetFullPath(_fileName));
        string message = $"配置报错｜{file}｜第 {_lines[index]} 行｜[{section}] {key}｜{reason}".ReplaceLineEndings(" ");
        if (Diagnostic != null) Diagnostic(message);
        else System.Diagnostics.Trace.WriteLine(message);
    }

    public void ReportInvalid(string section, string key, string reason)
    {
        Report(Lookup(section, key, out _), section, key, reason);
    }

    private int Lookup(string section, string key, out int end)
    {
        int header = _contents.IndexOf("[" + section + "]");
        end = -1;
        if (header < 0) return -1;
        int first = -1;
        for (end = header + 1; end < _contents.Count; end++)
        {
            string row = _contents[end];
            if (row.StartsWith('[') && row.EndsWith(']')) break;
            int separator = row.IndexOf('=');
            if (!row.AsSpan(0, separator < 0 ? row.Length : separator).SequenceEqual(key.AsSpan())) continue;
            if (first < 0) first = end;
            else Report(end, section, key, "同一配置项重复，沿用第一条");
        }
        return first;
    }

    private string FindValue(string section, string key)
    {
        int index = Lookup(section, key, out _);
        if (index < 0) return null;
        string row = _contents[index];
        int split = row.IndexOf('=');
        if (split >= 0) return row[(split + 1)..];
        Report(index, section, key, "键名后缺少等号");
        return string.Empty;
    }

    private int FindIndex(string section, string key)
    {
        _written?.Add((section, key));
        int index = Lookup(section, key, out int end);
        if (index >= 0) return index;
        if (end < 0)
        {
            if (_contents.Count > 0) { _contents.Add(""); _lines.Add(0); }
            _contents.Add("[" + section + "]");
            _lines.Add(0);
            end = _contents.Count;
        }
        if (end > 0 && string.IsNullOrEmpty(_contents[end - 1])) end--;
        _contents.Insert(end, key + "=");
        _lines.Insert(end, 0);
        return end;
    }

    public void Save()
    {
        if (_batching || _unread) return;
        if (_merge)
        {
            SaveMerged();
            return;
        }

        try
        {
            byte[] text = Encode();
            File.WriteAllBytes(_fileName, text);
            _known = text;
            if (_tracked) _loaded[Path.GetFullPath(_fileName)] = text;
            _saveFailed = false;
        }
        catch (Exception error)
        {
            if (!_saveFailed) ReportFile("保存失败", error);
            _saveFailed = true;
        }
    }

    private byte[] Encode()
    {
        var text = new StringBuilder();
        if (_listed == null || _known.Length == 0)
        {
            foreach (string row in _contents) text.AppendLine(row);
            return new UTF8Encoding(false).GetBytes(text.ToString());
        }

        // 列表整份存回时按原行号保留每一行的换行符，包括没有换行的末行。
        using var reader = new StreamReader(new MemoryStream(_known));
        string original = reader.ReadToEnd();
        Encoding encoding = reader.CurrentEncoding;
        if (!encoding.Preamble.IsEmpty && _known.AsSpan().StartsWith(encoding.Preamble)) text.Append('\uFEFF');
        var endings = System.Text.RegularExpressions.Regex.Matches(original, @"\r\n?|\n");
        string newLine = endings.Count == 0 ? Environment.NewLine : endings[0].Value;
        for (int i = 0; i < _contents.Count; i++)
        {
            text.Append(_contents[i]);
            int line = _lines[i];
            if (line > 0 && line <= endings.Count) text.Append(endings[line - 1].Value);
            else if (line == 0 || i + 1 < _contents.Count) text.Append(newLine);
        }
        return encoding.GetBytes(text.ToString());
    }

    // 先写到旁边的临时文件并落盘，再换上去。中途断电，原来的一份还在。
    private void Replace()
    {
        byte[] disk = File.Exists(_fileName) ? File.ReadAllBytes(_fileName) : Array.Empty<byte>();
        if (_unread) throw new IOException($"{Path.GetFileName(_fileName)} 打开时没有读到，这次没有改写它。请重开程序后再改。");
        if (!disk.AsSpan().SequenceEqual(_known))
            throw new IOException($"{Path.GetFileName(_fileName)} 已被别处改过，这次没有覆盖它。请重开程序后再改。");
        byte[] text = Encode();
        string temporary = _fileName + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(text);
                stream.Flush(true);
            }
            File.Move(temporary, _fileName, overwrite: true);
            _known = text;
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    // 整份存回：EndRewrite 时一次换上，中间出错原文件不动。注释和程序不认识的内容照留。
    // listed 说明哪些小节（键为 null）、哪些键是程序自己管的列表，这次没写到就是已经删掉的，跟着去掉。
    public static InIReader BeginRewrite(string fileName, Func<string, string, bool> listed = null)
    {
        var writer = new InIReader(fileName) { _listed = listed, _written = new HashSet<(string, string)>() };
        writer._batching = true;
        return writer;
    }

    public void EndRewrite()
    {
        if (!_batching) throw new InvalidOperationException("No INI rewrite is running.");
        _batching = false;
        if (_loaded.TryGetValue(Path.GetFullPath(_fileName), out byte[] loaded) && _known.Length > 0 && !Values(loaded).SequenceEqual(Values(_known)))
            throw new IOException($"{Path.GetFileName(_fileName)} 已被别处改过，这次没有覆盖它。请重开程序后再改。");
        DropUnlisted();
        Replace();
        _loaded[Path.GetFullPath(_fileName)] = _known;
    }

    // 读进来当作现行设置的文件用这个打开，存的时候才知道它有没有在别处被改过。
    public static InIReader OpenSettings(string fileName)
    {
        var reader = new InIReader(fileName) { _tracked = true };
        if (!reader._unread) _loaded[Path.GetFullPath(fileName)] = reader._known;
        return reader;
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte[]> _loaded = new(StringComparer.OrdinalIgnoreCase);
    private bool _tracked;
    private Func<string, string, bool> _listed;
    private HashSet<(string Section, string Key)> _written;

    private static bool Remark(string row) => row.StartsWith(';') || row.StartsWith('#') || row.StartsWith("//");

    // 只加了注释或空行不算改过。
    private static IEnumerable<string> Values(byte[] text)
    {
        using var reader = new StreamReader(new MemoryStream(text));
        while (reader.ReadLine() is { } row)
            if (row.Trim() is { Length: > 0 } value && !Remark(value)) yield return value;
    }

    private void DropUnlisted()
    {
        if (_listed == null) return;
        string section = null;
        bool gone = false;
        for (int i = 0; i < _contents.Count; i++)
        {
            string row = _contents[i];
            bool drop;
            if (row.StartsWith('[') && row.EndsWith(']'))
            {
                section = row[1..^1];
                drop = gone = _listed(section, null) && !_written.Any(entry => entry.Section == section);
                // FindIndex 新建一节时在前面加一个空行，删节时只带走这一行。
                if (gone && i > 0 && _contents[i - 1].Length == 0)
                {
                    i--;
                    _contents.RemoveAt(i);
                    _lines.RemoveAt(i);
                }
            }
            else if (section == null || Remark(row.TrimStart())) continue;
            else
            {
                int separator = row.IndexOf('=');
                string key = separator < 0 ? row : row[..separator];
                drop = gone || key.Length > 0 && _listed(section, key) && !_written.Contains((section, key));
            }
            if (!drop) continue;
            _contents.RemoveAt(i);
            _lines.RemoveAt(i--);
        }
    }
    #endregion

    public void WriteBatch(Action write)
    {
        if (_batching) throw new InvalidOperationException("An INI write batch is already running.");
        var original = new List<string>(_contents);
        var originalLines = new List<int>(_lines);
        _batching = true;
        try
        {
            write();
            if (_contents.SequenceEqual(original, StringComparer.Ordinal)) return;
            Replace();
        }
        catch
        {
            _contents.Clear();
            _contents.AddRange(original);
            _lines.Clear();
            _lines.AddRange(originalLines);
            throw;
        }
        finally
        {
            _batching = false;
        }
    }

    #region Read
    private delegate bool TryRead<T>(string input, out T value);

    private T ReadValue<T>(string section, string key, T fallback, bool writeWhenNull,
        TryRead<T> parse, string reason)
    {
        string raw = FindValue(section, key);
        if (raw == null)
        {
            if (writeWhenNull) Write(section, key, fallback.ToString());
            return fallback;
        }
        if (parse(raw, out T value) && !(value is float f && !float.IsFinite(f)) &&
            !(value is double d && !double.IsFinite(d))) return value;
        ReportInvalid(section, key, reason);
        return fallback;
    }

    public bool ReadBoolean(string section, string key, bool Default, bool writeWhenNull = true) =>
        ReadValue(section, key, Default, writeWhenNull, bool.TryParse, "开关须写 True 或 False");

    public byte ReadByte(string section, string key, byte Default, bool writeWhenNull = true) =>
        ReadValue(section, key, Default, writeWhenNull, byte.TryParse, "应为 0 至 255 的整数");

    public sbyte ReadSByte(string section, string key, sbyte Default, bool writeWhenNull = true) =>
        ReadValue(section, key, Default, writeWhenNull, sbyte.TryParse, "应为 -128 至 127 的整数");

    public ushort ReadUInt16(string section, string key, ushort Default, bool writeWhenNull = true) =>
        ReadValue(section, key, Default, writeWhenNull, ushort.TryParse, "应为 0 至 65535 的整数");

    public short ReadInt16(string section, string key, short Default, bool writeWhenNull = true) =>
        ReadValue(section, key, Default, writeWhenNull, short.TryParse, "应为 -32768 至 32767 的整数");

    public uint ReadUInt32(string section, string key, uint Default, bool writeWhenNull = true) =>
        ReadValue(section, key, Default, writeWhenNull, uint.TryParse, "无符号 32 位整数非法或越界");

    public int ReadInt32(string section, string key, int Default, bool writeWhenNull = true) =>
        ReadValue(section, key, Default, writeWhenNull, int.TryParse, "有符号 32 位整数非法或越界");

    public ulong ReadUInt64(string section, string key, ulong Default, bool writeWhenNull = true) =>
        ReadValue(section, key, Default, writeWhenNull, ulong.TryParse, "无符号 64 位整数非法或越界");

    public long ReadInt64(string section, string key, long Default, bool writeWhenNull = true) =>
        ReadValue(section, key, Default, writeWhenNull, long.TryParse, "有符号 64 位整数非法或越界");

    public float ReadSingle(string section, string key, float Default, bool writeWhenNull = true) =>
        ReadValue(section, key, Default, writeWhenNull, float.TryParse, "单精度数值非法或越界");

    public double ReadDouble(string section, string key, double Default, bool writeWhenNull = true) =>
        ReadValue(section, key, Default, writeWhenNull, double.TryParse, "双精度数值非法或越界");

    public decimal ReadDecimal(string section, string key, decimal Default, bool writeWhenNull = true) =>
        ReadValue(section, key, Default, writeWhenNull, decimal.TryParse, "十进制数值非法或越界");

    public char ReadChar(string section, string key, char Default, bool writeWhenNull = true) =>
        ReadValue(section, key, Default, writeWhenNull, char.TryParse, "应填写单个字符");

    public TimeSpan ReadTimeSpan(string section, string key, TimeSpan Default) =>
        ReadValue(section, key, Default, true, TimeSpan.TryParse, "时间间隔格式非法或越界");

    public int ReadBoundedInt(string section, string key, int fallback, int minimum, int maximum, bool writeWhenNull = true)
    {
        int value = ReadInt32(section, key, fallback, writeWhenNull);
        if (value < minimum || value > maximum)
            ReportInvalid(section, key, $"数值越界，允许范围为 {minimum} 至 {maximum}");
        return Math.Clamp(value, minimum, maximum);
    }

    public uint ReadBoundedUInt(string section, string key, uint fallback, uint minimum, uint maximum, bool writeWhenNull = true)
    {
        uint value = ReadUInt32(section, key, fallback, writeWhenNull);
        if (value < minimum || value > maximum)
            ReportInvalid(section, key, $"数值越界，允许范围为 {minimum} 至 {maximum}");
        return Math.Clamp(value, minimum, maximum);
    }

    public byte ReadPositiveByte(string section, string key, byte fallback)
    {
        byte value = ReadByte(section, key, fallback);
        if (value == 0) ReportInvalid(section, key, "数值越界，允许范围为 1 至 255");
        return Math.Max((byte)1, value);
    }

    public ushort ReadPositiveUInt16(string section, string key, ushort fallback, bool writeWhenNull = true)
    {
        ushort value = ReadUInt16(section, key, fallback, writeWhenNull);
        if (value == 0) ReportInvalid(section, key, "数值越界，允许范围为 1 至 65535");
        return Math.Max((ushort)1, value);
    }

    public string ReadString(string section, string key, string Default, bool writeWhenNull = true)
    {
        string result = FindValue(section, key);
        if (!string.IsNullOrEmpty(result)) return result;
        if (result == null && writeWhenNull) Write(section, key, Default);
        return Default;
    }

    private bool Pair(string section, string key, out int x, out int y)
    {
        string text = FindValue(section, key);
        x = y = 0;
        if (text == null) return false;
        string[] parts = text.Split(',');
        if (parts.Length == 2 && int.TryParse(parts[0], out x) && int.TryParse(parts[1], out y)) return true;
        ReportInvalid(section, key, "需要两个用英文逗号分开的整数，数值缺失、格式非法或越界");
        return false;
    }

    public Point ReadPoint(string section, string key, Point Default)
    {
        if (Pair(section, key, out int x, out int y)) return new Point(x, y);
        if (FindValue(section, key) == null) Write(section, key, Default);
        return Default;
    }

    public Size ReadSize(string section, string key, Size Default)
    {
        if (Pair(section, key, out int x, out int y)) return new Size(x, y);
        if (FindValue(section, key) == null) Write(section, key, Default);
        return Default;
    }

    public float ReadFloat(string section, string key, float Default) => ReadSingle(section, key, Default);
    #endregion

    #region Write
    public void Write(string section, string key, bool value)
    {
        _contents[FindIndex(section, key)] = key + "=" + value;
        Save();
    }

    public void Write(string section, string key, byte value)
    {
        _contents[FindIndex(section, key)] = key + "=" + value;
        Save();
    }

    public void Write(string section, string key, sbyte value)
    {
        _contents[FindIndex(section, key)] = key + "=" + value;
        Save();
    }

    public void Write(string section, string key, ushort value)
    {
        _contents[FindIndex(section, key)] = key + "=" + value;
        Save();
    }

    public void Write(string section, string key, short value)
    {
        _contents[FindIndex(section, key)] = key + "=" + value;
        Save();
    }

    public void Write(string section, string key, uint value)
    {
        _contents[FindIndex(section, key)] = key + "=" + value;
        Save();
    }

    public void Write(string section, string key, int value)
    {
        _contents[FindIndex(section, key)] = key + "=" + value;
        Save();
    }

    public void Write(string section, string key, ulong value)
    {
        _contents[FindIndex(section, key)] = key + "=" + value;
        Save();
    }

    public void Write(string section, string key, long value)
    {
        _contents[FindIndex(section, key)] = key + "=" + value;
        Save();
    }

    public void Write(string section, string key, float value)
    {
        _contents[FindIndex(section, key)] = key + "=" + value;
        Save();
    }

    public void Write(string section, string key, double value)
    {
        _contents[FindIndex(section, key)] = key + "=" + value;
        Save();
    }

    public void Write(string section, string key, decimal value)
    {
        _contents[FindIndex(section, key)] = key + "=" + value;
        Save();
    }

    public void Write(string section, string key, string value)
    {
        _contents[FindIndex(section, key)] = key + "=" + value;
        Save();
    }

    public void Write(string section, string key, char value)
    {
        _contents[FindIndex(section, key)] = key + "=" + value;
        Save();
    }

    public void Write(string section, string key, Point value)
    {
        _contents[FindIndex(section, key)] = key + "=" + value.X + "," + value.Y;
        Save();
    }

    public void Write(string section, string key, Size value)
    {
        _contents[FindIndex(section, key)] = key + "=" + value.Width + "," + value.Height;
        Save();
    }

    public void Write(string section, string key, TimeSpan value)
    {
        _contents[FindIndex(section, key)] = key + "=" + value;
        Save();
    }
    #endregion
}