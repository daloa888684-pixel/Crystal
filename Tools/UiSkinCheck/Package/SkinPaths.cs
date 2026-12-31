namespace UiSkinPackage;

internal static class SkinPaths
{
    public static string Name(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 255 || name == "自带" ||
            name != name.Trim() || name.EndsWith('.') ||
            name.Any(c => char.IsControl(c) || "<>:\"/\\|?*~\uFFFD".Contains(c)))
            throw new InvalidDataException("套名应为一级文件夹名，不能使用「自带」、路径或特殊字符。");
        string device = name.Split('.')[0].TrimEnd().ToUpperInvariant();
        if (device is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$" ||
            device.Length == 4 && (device.StartsWith("COM") || device.StartsWith("LPT")) &&
            "0123456789¹²³".Contains(device[3]))
            throw new InvalidDataException("套名不能使用设备名。");
        return name;
    }

    // 每个已存在的上级目录也要检查。失效的链接同样不可当成空目录。
    public static string Plain(string path)
    {
        path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        for (string? part = path; part != null; part = Path.GetDirectoryName(part))
        {
            try
            {
                if ((File.GetAttributes(part) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException($"不能使用链接或联接点「{part}」。");
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }
        return path;
    }

    public static string Folder(string path)
    {
        path = Plain(path);
        if (!Directory.Exists(path)) throw new DirectoryNotFoundException($"找不到目录「{path}」。");
        return path;
    }

    public static string Inside(string root, string key)
    {
        if (!SkinFiles.Allowed(key)) throw new InvalidDataException($"不是允许的界面文件「{key}」。");
        string path = Path.GetFullPath(key, root);
        if (!path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("文件超出套名目录。");
        return Plain(path);
    }

    public static IEnumerable<(string Key, string File)> Members(string root, Action<string>? skipped = null)
    {
        if (!Directory.Exists(Plain(root))) yield break;
        foreach (string path in Directory.EnumerateFileSystemEntries(root).Order(StringComparer.Ordinal))
        {
            string folder = Path.GetFileName(path);
            if (folder is not ("图" or "布局" or "启动") || !Directory.Exists(Plain(path)))
            {
                skipped?.Invoke(folder);
                continue;
            }
            foreach (string file in Directory.EnumerateFileSystemEntries(path).Order(StringComparer.Ordinal))
            {
                string key = folder + "/" + Path.GetFileName(file);
                if (!SkinFiles.Allowed(key) || Directory.Exists(file))
                {
                    skipped?.Invoke(key);
                    continue;
                }
                yield return (key, Inside(root, key));
            }
        }
    }
}
