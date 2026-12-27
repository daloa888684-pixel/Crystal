using System.Globalization;

namespace Server.MirEnvir;

internal static class BackupRotation
{
    private const string Format = "yyyy-MM-dd HH-mm-ss";
    private static readonly string[] Formats = { Format, Format + "-fffffff" };

    internal static string Copy(bool accounts, DateTime now)
    {
        string source = accounts ? Envir.AccountPath : Envir.DatabasePath;
        if (!File.Exists(source)) return null;
        string folder = accounts ? Envir.AccountsBackUpPath : Envir.DatabaseBackUpPath;
        string prefix = accounts ? "Accounts " : "Database ";
        CheckLocation(folder);
        Directory.CreateDirectory(folder);
        string target = Path.Combine(folder, prefix + now.ToString(Format, CultureInfo.InvariantCulture) + ".bak");
        // 同秒的多次显式保存互不替换。
        if (File.Exists(target))
        {
            long offset = now.Ticks % TimeSpan.TicksPerSecond;
            var whole = now.AddTicks(-offset);
            for (long i = 0; i < TimeSpan.TicksPerSecond; ++i)
            {
                target = Path.Combine(folder, prefix + whole.AddTicks((offset + i) % TimeSpan.TicksPerSecond)
                    .ToString(Formats[1], CultureInfo.InvariantCulture) + ".bak");
                if (!File.Exists(target)) break;
            }
        }
        string temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var input = File.OpenRead(source))
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                input.CopyTo(output);
                output.Flush(true);
            }
            File.Move(temp, target);
            return target;
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    private static void CheckLocation(string folder)
    {
        for (var directory = new DirectoryInfo(folder); directory != null; directory = directory.Parent)
            if (directory.Exists && (directory.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("备份目录经过链接，已停止自动备份和清理 " + directory.FullName);
    }

    private static bool EngineFile(FileInfo f)
    {
        f.Refresh();
        if (!f.Exists || f.Attributes.HasFlag(FileAttributes.ReparsePoint) ||
            f.Attributes.HasFlag(FileAttributes.ReadOnly) || f.Length < 32) return false;
        using var reader = new BinaryReader(f.OpenRead());
        return reader.ReadInt32() is >= Envir.MinVersion and <= Envir.Version &&
               reader.ReadInt32() is >= 0 and <= Envir.CustomVersion;
    }

    internal static void Sweep(bool accounts, DateTime now, string latest)
    {
        if (latest == null) return;
        string folder = accounts ? Envir.AccountsBackUpPath : Envir.DatabaseBackUpPath;
        string prefix = accounts ? "Accounts " : "Database ";
        CheckLocation(folder);
        if (!EngineFile(new FileInfo(latest))) throw new IOException("本批备份文件未通过格式检查，已暂停轮换。");
        var entries = new List<(FileInfo File, DateTime When)>();
        foreach (var file in new DirectoryInfo(folder).EnumerateFiles("*.bak", SearchOption.TopDirectoryOnly))
        {
            string name = file.Name;
            if (!name.StartsWith(prefix, StringComparison.Ordinal) || !name.EndsWith(".bak", StringComparison.Ordinal)) continue;
            if (!DateTime.TryParseExact(name[prefix.Length..^4], Formats, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var stamp)) continue;
            if (stamp > now) continue;
            // 原版复制会沿用源文件修改时间。迁移后可能只剩它能证明时间顺序。
            // 目录中有同格式的手工改名或重新编辑的文件时保留，不凭名字删除。
            if (file.LastWriteTimeUtc > stamp.AddSeconds(2)) continue;
            if (Math.Abs((file.CreationTimeUtc - stamp).TotalMinutes) > 2 &&
                Math.Abs((file.LastWriteTimeUtc - stamp).TotalHours) > 24) continue;
            if (stamp >= now.AddDays(-1) && stamp.Date != now.AddDays(-1).Date) continue;
            if (EngineFile(file)) entries.Add((file, stamp));
        }

        var days = new HashSet<DateTime>();
        var removed = new List<FileInfo>();
        foreach (var (file, stamp) in entries.OrderByDescending(e => e.When))
        {
            bool first = days.Add(stamp.Date);
            if (stamp >= now.AddDays(-1) || stamp >= now.AddDays(-30) && first) continue;
            removed.Add(file);
        }
        if (removed.Count == 0) return;
        MessageQueue.Instance.Enqueue("自动备份轮换清单 " + folder + "｜" +
            string.Join("、", removed.Select(f => f.Name)));
        foreach (var file in removed)
        {
            CheckLocation(folder);
            if (EngineFile(file)) file.Delete();
        }
    }
}
