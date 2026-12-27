using System.Runtime.InteropServices;

namespace TrialStart;

/// <summary>服务端目录的临时副本。地图用硬链接，不占空间，其余需要的文件照原样复制。</summary>
internal sealed class TrialCopy : IDisposable
{
    private const string Prefix = "试开检查-临时-";
    private const string Marker = ".trial-start-owner";
    private static readonly string[] SkippedFolders = ["Logs", "Back Up", "控制台备份", "Exports"];
    private static readonly string[] SkippedTypes = [".exe", ".dll", ".pdb", ".zip", ".rar", ".7z"];

    // 这几项会连外部机器或别的区，试开时一律按没开处理。
    private static readonly string[] ExternalConfigs = ["CrossSiege.ini", "Recharge.ini", "ScriptExternalData.ini"];

    private readonly string token = Guid.NewGuid().ToString("N");
    public string Root { get; }

    private TrialCopy(string root) => Root = root;

    public static TrialCopy Create(string server)
    {
        // 放在服务端旁边，和地图在同一个盘才能做硬链接。
        string parent = Path.GetDirectoryName(server) ?? throw new IOException("服务端不能直接放在盘的根目录。");
        var files = new List<FileInfo>();
        Collect(new DirectoryInfo(server), top: true, files);
        long bytes = files.Sum(file => file.Length);
        string volume = Path.GetPathRoot(parent)!;
        if (!volume.StartsWith(@"\\", StringComparison.Ordinal) && new DriveInfo(volume).AvailableFreeSpace < bytes + 200L * 1024 * 1024)
            throw new IOException($"{volume} 剩余空间不够放临时副本，需要约 {bytes / 1048576 + 200} MB。");

        var copy = new TrialCopy(Path.Combine(parent, Prefix + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N")[..6]));
        Directory.CreateDirectory(copy.Root);
        File.WriteAllText(Path.Combine(copy.Root, Marker), copy.token);
        try
        {
            foreach (FileInfo file in files)
            {
                string relative = Path.GetRelativePath(server, file.FullName);
                if (Path.GetDirectoryName(relative) == "Configs" && ExternalConfigs.Contains(file.Name, StringComparer.OrdinalIgnoreCase)) continue;
                string target = Path.Combine(copy.Root, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file.FullName, target);
                File.SetAttributes(target, FileAttributes.Normal);
            }

            string maps = Path.Combine(server, "Maps");
            if (Directory.Exists(maps))
                foreach (string map in Directory.EnumerateFiles(maps, "*", SearchOption.AllDirectories))
                    Link(map, Path.Combine(copy.Root, "Maps", Path.GetRelativePath(maps, map)));
            return copy;
        }
        catch
        {
            copy.Dispose();
            throw;
        }
    }

    private static void Collect(DirectoryInfo folder, bool top, List<FileInfo> files)
    {
        foreach (FileSystemInfo entry in folder.EnumerateFileSystemInfos())
        {
            if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
            if (entry is DirectoryInfo child)
            {
                if (top && (SkippedFolders.Contains(child.Name, StringComparer.OrdinalIgnoreCase) ||
                    child.Name.Equals("Maps", StringComparison.OrdinalIgnoreCase))) continue;
                Collect(child, false, files);
            }
            else if (!SkippedTypes.Contains(entry.Extension, StringComparer.OrdinalIgnoreCase))
                files.Add((FileInfo)entry);
        }
    }

    private static void Link(string source, string target)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        // 只读文件不做链接：删除副本时要去掉只读标记，会连原件一起改掉。
        if (!File.GetAttributes(source).HasFlag(FileAttributes.ReadOnly))
        {
            if (OperatingSystem.IsWindows() ? CreateHardLink(target, source, IntPtr.Zero) : link(source, target) == 0) return;
        }
        File.Copy(source, target);
        File.SetAttributes(target, FileAttributes.Normal);
    }

    public void Dispose()
    {
        // 只删自己这次建的目录。
        string marker = Path.Combine(Root, Marker);
        if (!Path.GetFileName(Root).StartsWith(Prefix, StringComparison.Ordinal) ||
            !File.Exists(marker) || File.ReadAllText(marker) != token) return;
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                Directory.Delete(Root, recursive: true);
                return;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                if (attempt < 5) { Thread.Sleep(400); continue; }
                Console.Error.WriteLine($"临时目录没有删干净，可以手动删掉：{Root}");
                return;
            }
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateHardLink(string newFile, string existingFile, IntPtr security);

    [DllImport("libc", SetLastError = true, CharSet = CharSet.Ansi)]
    private static extern int link(string existing, string created);
}
