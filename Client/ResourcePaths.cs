namespace Client;

// 补丁和本机选择在客户端根下单独保留。原版必须在根外，更新器只认根内的相对文件名。
internal static class ResourcePaths
{
    internal const string Patches = "补丁", LocalFile = "共用图库.ini";
    private static readonly char[] Invalid = Path.GetInvalidFileNameChars();
    private const StringComparison IgnoreCase = StringComparison.OrdinalIgnoreCase;

    internal static bool ValidPart(string part)
    {
        if (string.IsNullOrEmpty(part) || part.EndsWith('.') || part.EndsWith(' ') ||
            part.Contains('~') || part.IndexOfAny(Invalid) >= 0) return false;
        string stem = part.Split('.')[0].TrimEnd().ToUpperInvariant();
        return stem is not ("AUX" or "PRN" or "NUL" or "CON" or "CONIN$" or "CONOUT$") &&
               !(stem.Length == 4 && (stem.StartsWith("COM") || stem.StartsWith("LPT")) &&
                 "0123456789¹²³".Contains(stem[3]));
    }

    private static bool Plain(string path)
    {
        try { return !File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint); }
        catch (FileNotFoundException) { return true; }
        catch (DirectoryNotFoundException) { return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    internal static string LocalDirectory(string value)
    {
        if (string.IsNullOrEmpty(value) || !Path.IsPathFullyQualified(value) ||
            !char.IsAsciiLetter(value[0]) || value[1] != ':') return null;
        var drive = new DriveInfo(value[..2]);
        if (drive.DriveType is not (DriveType.Fixed or DriveType.Removable)) return null;
        string name = Path.TrimEndingDirectorySeparator(value[3..]);
        string path = Resolve(drive.RootDirectory.FullName, name);
        return Directory.Exists(path) ? path : null;
    }

    internal static bool Inside(string root, string path)
    {
        root = Path.TrimEndingDirectorySeparator(root);
        return path.Equals(root, IgnoreCase) || path.StartsWith(root + Path.DirectorySeparatorChar, IgnoreCase);
    }

    internal static string Resolve(string root, string relative)
    {
        if (root == null || string.IsNullOrEmpty(relative)) return null;
        string path = root;
        foreach (string part in relative.Split('\\', '/'))
        {
            if (!ValidPart(part)) return null;
            path = Path.Combine(path, part);
            if (!Plain(path)) return null;
        }
        return path;
    }

    internal static bool Reserved(string relative)
    {
        if (string.IsNullOrEmpty(relative)) return false;
        string name = relative.Split('\\', '/')[0];
        return name.Equals(Patches, IgnoreCase) || name.Equals(LocalFile, IgnoreCase);
    }

    // 玩家装的界面、自己的布局、登录器外观、回退备份和个人设置都不在更新清单里，清理时不能当成多余文件。
    // 更新清单里列出的同名文件仍照常下载和替换。
    private static readonly string[] KeptFolders = ["界面", "界面回退", "布局", "登录器", "Screenshots", @"Data\UserData"];
    private static readonly string[] KeptFiles = ["Mir2Config.ini", "Mir2Test.ini", "KeyBinds.ini"];

    internal static bool KeptByCleaning(string relative)
    {
        relative = relative.Replace('/', '\\');
        return KeptFolders.Any(folder => relative.StartsWith(folder + "\\", IgnoreCase)) ||
               KeptFiles.Any(file => relative.Equals(file, IgnoreCase));
    }

    internal static string UpdateTarget(string root, string relative) =>
        Reserved(relative) ? null : Resolve(root, relative);

    // 清理和恢复也从同一个入口取文件，受保护的子树不进入遍历。
    internal static IEnumerable<string> Files(string root, bool updating = false)
    {
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.TryPop(out string folder))
        {
            foreach (FileSystemInfo entry in new DirectoryInfo(folder).EnumerateFileSystemInfos())
            {
                if (!ValidPart(entry.Name) || entry.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
                if (updating && folder == root && UpdateTarget(root, entry.Name) == null) continue;
                if (entry is DirectoryInfo) pending.Push(entry.FullName);
                else yield return entry.FullName;
            }
        }
    }

    internal static void Write(string path, byte[] bytes, DateTime? time = null)
    {
        // 先写同目录的新文件，再整体替换。写入失败或正在读取时保留原文件。
        string temp = Path.Combine(Path.GetDirectoryName(path), Path.GetRandomFileName());
        var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            using (output) output.Write(bytes);
            if (time.HasValue) File.SetLastWriteTime(temp, time.Value);
            File.Move(temp, path, true);
        }
        finally { File.Delete(temp); }
    }
}