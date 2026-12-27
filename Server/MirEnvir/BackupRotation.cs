using System.Globalization;

namespace Server.MirEnvir;

internal static class BackupRotation
{
    private const string Format = "yyyy-MM-dd HH-mm-ss";
    private static readonly string[] Formats = { Format, Format + "-fffffff" };

    internal static string NewPath(bool accounts, DateTime now)
    {
        string folder = accounts ? Envir.AccountsBackUpPath : Envir.DatabaseBackUpPath;
        string prefix = accounts ? "Accounts " : "Database ";
        for (int i = 0; i <= TimeSpan.TicksPerSecond; i++)
        {
            string stamp = i == 0 ? now.ToString(Format, CultureInfo.InvariantCulture) :
                now.AddTicks(i - 1).ToString(Formats[1], CultureInfo.InvariantCulture);
            string path = Path.Combine(folder, prefix + stamp);
            if (!Directory.Exists(path) && !File.Exists(path) && !File.Exists(path + ".bak"))
                return accounts ? path : path + ".bak";
        }
        throw new IOException("同批次的备份文件名已占用。");
    }

    internal static string CopyDatabase(DateTime now)
    {
        string source = Envir.DatabasePath;
        if (!File.Exists(source)) return null;
        string folder = Envir.DatabaseBackUpPath;
        CheckLocation(folder);
        Directory.CreateDirectory(folder);
        string target = NewPath(false, now);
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

    internal static void CheckLocation(string folder)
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

    internal static bool FileStamp(string name, string prefix, out DateTime stamp)
    {
        stamp = default;
        return name.StartsWith(prefix, StringComparison.Ordinal) && name.EndsWith(".bak", StringComparison.Ordinal)
            && DateTime.TryParseExact(name[prefix.Length..^4], Formats, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out stamp);
    }

    internal static void Sweep(bool accounts, DateTime now, string latest)
    {
        if (latest == null) return;
        string folder = accounts ? Envir.AccountsBackUpPath : Envir.DatabaseBackUpPath;
        string prefix = accounts ? "Accounts " : "Database ";
        CheckLocation(folder);
        string main = accounts ? Path.Combine(latest, Path.GetFileName(Envir.AccountPath)) : latest;
        if (!EngineFile(new FileInfo(main))) throw new IOException("本批备份文件未通过格式检查，已暂停轮换。");
        var entries = new List<(FileSystemInfo File, DateTime When)>();
        if (accounts)
        {
            foreach (var group in new DirectoryInfo(folder).EnumerateDirectories(prefix + "*", SearchOption.TopDirectoryOnly))
            {
                if (!group.Name.StartsWith(prefix, StringComparison.Ordinal) ||
                    !DateTime.TryParseExact(group.Name[prefix.Length..], Formats, CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var stamp)) continue;
                if (stamp > now || stamp >= now.AddDays(-1) && stamp.Date != now.AddDays(-1).Date ||
                    (group.Attributes & (FileAttributes.ReparsePoint | FileAttributes.ReadOnly)) != 0) continue;
                entries.Add((group, stamp));
            }
        }
        foreach (var file in new DirectoryInfo(folder).EnumerateFiles("*.bak", SearchOption.TopDirectoryOnly))
        {
            string name = file.Name;
            if (!FileStamp(name, prefix, out var stamp)) continue;
            if (stamp > now) continue;
            // 原版复制会沿用源文件修改时间。迁移后可能只剩它能证明时间顺序。
            // 目录中有同格式的手工改名或重新编辑的文件时保留，不凭名字删除。
            if (file.LastWriteTimeUtc > stamp.AddSeconds(2)) continue;
            if (Math.Abs((file.CreationTimeUtc - stamp).TotalMinutes) > 2 &&
                Math.Abs((file.LastWriteTimeUtc - stamp).TotalHours) > 24) continue;
            if (stamp >= now.AddDays(-1) && stamp.Date != now.AddDays(-1).Date) continue;
            if (EngineFile(file)) entries.Add((file, stamp));
        }

        // 先筛选需要轮换的日期。只有实际存在超期副本时才回读整套清单。
        var removed = new List<FileSystemInfo>();
        foreach (var day in entries.GroupBy(e => e.When.Date))
        {
            if (day.All(e => e.When >= now.AddDays(-1))) continue;
            if (day.Count() == 1 && day.First().When >= now.AddDays(-30)) continue;
            bool haveCopy = false;
            foreach (var (file, stamp) in day.OrderByDescending(e => e.File is DirectoryInfo).ThenByDescending(e => e.When))
            {
                if (!haveCopy && stamp >= now.AddDays(-30))
                {
                    if (file is DirectoryInfo copy && !ArchiveSet.Unchanged(copy.FullName, false)) continue;
                    haveCopy = true;
                    continue;
                }
                if (stamp < now.AddDays(-1)) removed.Add(file);
            }
        }
        if (removed.Count == 0) return;
        MessageQueue.Instance.Enqueue("自动备份轮换候选清单 " + folder + "｜" +
            string.Join("、", removed.Select(f => f.Name)));
        foreach (var file in removed)
        {
            CheckLocation(folder);
            if (file is DirectoryInfo group) ArchiveSet.Unchanged(group.FullName, true);
            else if (file is FileInfo single && EngineFile(single)) single.Delete();
        }
    }
}
