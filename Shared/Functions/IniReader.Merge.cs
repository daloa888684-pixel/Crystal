using System.Security.Cryptography;
using System.Text;

// 客户端用的保存方式：先写临时文件再替换，每次打开后第一次保存前留一份 .bak，
// 保存前重新读一遍文件，只改自己动过的那几项。服务端不打开它，写法不变。
public partial class InIReader
{
    public static bool MergeOnSave { get; set; }

    private const int Attempts = 8, AttemptDelay = 60;
    private List<string> _saved;
    private bool _merge, _unreadable, _backedUp, _saveReported;

    // 文件在，但一直读不出来。这时读到的都是默认值，不能写回去。
    public bool Unreadable => _unreadable;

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
            ReportFile($"读不出来，这次先用默认值，也不会改动它｜{reason}");
        }
        _saved = new List<string>(_contents);
    }

    private bool TryReadFile(out string[] rows, out string reason)
    {
        reason = string.Empty;
        for (int i = 0; i < Attempts; i++)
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
        if (_unreadable || _contents.SequenceEqual(_saved, StringComparer.Ordinal)) return;

        using var gate = new Mutex(false, GateName());
        bool held = false;
        try
        {
            try { held = gate.WaitOne(TimeSpan.FromSeconds(5)); }
            catch (AbandonedMutexException) { held = true; }

            string reason = "另一个程序一直占着";
            if (!held || !TryReadFile(out var disk, out reason))
            {
                ReportFile($"没有存上，下次保存再试｜{reason}");
                return;
            }

            if (disk.Length > 0 && !disk.SequenceEqual(_saved, StringComparer.Ordinal)) MergeInto(disk);
            if (disk.SequenceEqual(_contents, StringComparer.Ordinal) || ReplaceFile(disk.Length > 0))
                _saved = new List<string>(_contents);
        }
        finally
        {
            if (held) gate.ReleaseMutex();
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
                    File.WriteAllLines(temporary, _contents);
                    if (backup && !_backedUp) File.Copy(_fileName, _fileName + ".bak", true);
                    _backedUp = true;
                    File.Move(temporary, _fileName, true);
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
        ReportFile($"没有存上，下次保存再试｜{reason}");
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
