using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

// 客户端用的保存方式：先写临时文件再替换，每次打开后第一次保存前留一份 .bak，
// 保存前重新读一遍文件，只改自己动过的那几项。服务端不打开它，写法不变。
public partial class InIReader
{
    public static bool MergeOnSave { get; set; }

    private const int Attempts = 8, AttemptDelay = 60;
    private const long RestMs = 10000;
    // 哪个文件刚才读不出来或存不上。10 秒内不再一遍遍等，免得一项一项存时把调用的人停住。
    private static readonly ConcurrentDictionary<string, long> Failed = new(StringComparer.OrdinalIgnoreCase);
    private List<string> _saved;
    private bool _merge, _unreadable, _backedUp, _saveReported;

    // 文件在，但一直读不出来。这时读到的都是默认值，不能写回去。
    public bool Unreadable => _unreadable;

    private bool Resting => Failed.TryGetValue(Path.GetFullPath(_fileName), out long since) && Environment.TickCount64 - since < RestMs;

    private void Remember(bool good)
    {
        if (good) Failed.TryRemove(Path.GetFullPath(_fileName), out _);
        else Failed[Path.GetFullPath(_fileName)] = Environment.TickCount64;
    }

    /// <summary>忘掉刚才的失败，下次保存马上再试。</summary>
    public static void RetryNow() => Failed.Clear();

    private void OpenForMerge()
    {
        _merge = true;
        if (TryReadFile(out var rows, out string reason))
        {
            _contents.AddRange(rows);
            _lines.AddRange(Enumerable.Range(1, _contents.Count));
        }
        else
        {
            _unreadable = true;
            Remember(false);
            ReportFile($"读不出来，这次先用默认值，也不会改动它｜{reason}");
        }
        _saved = new List<string>(_contents);
    }

    private bool TryReadFile(out string[] rows, out string reason)
    {
        reason = string.Empty;
        int attempts = Resting ? 4 : Attempts;
        for (int i = 0; i < attempts; i++)
        {
            if (i > 0) Thread.Sleep(AttemptDelay);
            try
            {
                rows = File.Exists(_fileName) ? File.ReadAllLines(_fileName) : [];
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                reason = ex.GetType().Name;
            }
        }
        rows = [];
        return false;
    }

    private void SaveMerged()
    {
        if (_unreadable || Resting || _contents.SequenceEqual(_saved, StringComparer.Ordinal)) return;

        Mutex gate = null;
        bool held = false;
        try
        {
            string reason = "另一个程序一直占着";
            try
            {
                gate = new Mutex(false, GateName());
                held = gate.WaitOne(TimeSpan.FromSeconds(2));
            }
            catch (AbandonedMutexException) { held = true; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or WaitHandleCannotBeOpenedException) { reason = ex.GetType().Name; }

            string[] disk = [];
            if (!held || !TryReadFile(out disk, out reason))
            {
                Remember(false);
                ReportFile($"没有存上，过十秒再试｜{reason}");
                return;
            }

            if (disk.Length > 0 && !disk.SequenceEqual(_saved, StringComparer.Ordinal)) MergeInto(disk);
            if (disk.SequenceEqual(_contents, StringComparer.Ordinal) || ReplaceFile(disk.Length > 0))
                _saved = new List<string>(_contents);
        }
        finally
        {
            if (held) gate.ReleaseMutex();
            gate?.Dispose();
        }
    }

    // 以磁盘上现在的内容为准，再把自己上次保存以后改过的项写进去。
    private void MergeInto(string[] disk)
    {
        var before = Entries(_saved);
        var changed = Entries(_contents)
            .Where(entry => !before.TryGetValue(entry.Key, out string old) || old != entry.Value).ToList();

        _contents.Clear();
        _contents.AddRange(disk);
        _lines.Clear();
        _lines.AddRange(Enumerable.Range(1, _contents.Count));
        foreach (var ((section, key), row) in changed) _contents[FindIndex(section, key)] = row;
    }

    private static Dictionary<(string Section, string Key), string> Entries(List<string> rows)
    {
        var entries = new Dictionary<(string, string), string>();
        string section = null;
        foreach (string row in rows)
        {
            if (row.StartsWith('[') && row.EndsWith(']')) { section = row[1..^1]; continue; }
            int split = row.IndexOf('=');
            if (section != null && split > 0) entries.TryAdd((section, row[..split]), row);
        }
        return entries;
    }

    private bool ReplaceFile(bool backup)
    {
        string temporary = _fileName + "." + Guid.NewGuid().ToString("N") + ".tmp", reason = string.Empty;
        try
        {
            for (int i = 0; i < Attempts; i++)
            {
                if (i > 0) Thread.Sleep(AttemptDelay);
                try
                {
                    using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
                    using (var writer = new StreamWriter(stream))
                    {
                        foreach (string row in _contents) writer.WriteLine(row);
                        writer.Flush();
                        stream.Flush(true);
                    }
                    if (backup && !_backedUp) File.Copy(_fileName, _fileName + ".bak", true);
                    _backedUp = true;
                    File.Move(temporary, _fileName, true);
                    Remember(true);
                    return true;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    reason = ex.GetType().Name;
                }
            }
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        Remember(false);
        ReportFile($"没有存上，过十秒再试｜{reason}");
        return false;
    }

    private string GateName()
    {
        string path = Path.GetFullPath(_fileName).ToUpperInvariant();
        return @"Local\XiongGeEngine.Ini." + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path)))[..24];
    }

    private void ReportFile(string text)
    {
        if (_saveReported) return;
        _saveReported = true;
        string message = $"配置报错｜{Path.GetFileName(_fileName)}｜{text}";
        if (Diagnostic != null) Diagnostic(message);
        else System.Diagnostics.Trace.WriteLine(message);
    }
}
