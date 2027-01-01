using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace GomImportCheck.Import;

internal enum QuickStep { Check, Convert, Start, Play, Finished }

/// <summary>只接受新目录。续跑也要核对任务、原路径、目录边界和上次停服后的数据。</summary>
internal sealed class QuickFolders : IDisposable
{
    internal const string Page = "一键转结果.html";
    private const string Record = "一键转进度.json", Lease = ".gom-trial";
    private readonly FileStream _lease;
    public string Root { get; }
    public Job State { get; }
    public string CopyRoot => Path.Combine(Root, $"搬入-{State.Batch}");
    public string Server => Path.Combine(CopyRoot, "测试服");

    internal sealed class Job
    {
        public string Source { get; init; } = "";
        public string Root { get; init; } = "";
        public string Id { get; init; } = "";
        public QuickStep Step { get; set; }
        public int Batch { get; set; }
        public int CheckNumber { get; set; }
        public int Attempt { get; set; }
        public string Original { get; set; } = "";
        public string Seal { get; set; } = "";
        public string Problem { get; set; } = "";
        public List<string> Missing { get; set; } = [];
        public List<string> Done { get; set; } = [];
    }

    private QuickFolders(string root, Job state, FileStream lease)
        => (Root, State, _lease) = (root, state, lease);

    public static QuickFolders Open(string version, string destination, bool resume)
    {
        string source = Full(version), root = Full(destination);
        string whole = GameVersion.Whole(source);
        if (FolderTools.Inside(root, whole) || FolderTools.Inside(whole, root))
            throw new UserException("结果要放在原版本外面，请另选独立的新目录。");
        if (!Directory.Exists(source)) throw new UserException("找不到版本文件夹。");
        CheckParents(source);
        CheckParents(root);
        string parent = Path.GetDirectoryName(root) ?? throw new UserException("不能用盘符根目录。");
        if (!Directory.Exists(parent)) throw new UserException("请先选一个已有的上级目录。");
        string record = Path.Combine(root, Record), lease = Path.Combine(root, Lease);
        if (!resume)
        {
            if (Path.Exists(root)) throw new UserException("目标已存在。请选择从未用过的新文件夹名。");
            // 同名任务同时到达也只能有一个取得目录，绝不接管别人的空目录。
            string fresh = Path.Combine(parent, ".gom-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(fresh);
            try { Directory.Move(fresh, root); }
            catch { Directory.Delete(fresh); throw; }
            var job = new Job { Source = source, Root = root, Id = Guid.NewGuid().ToString("N") };
            File.WriteAllText(lease, job.Id);
            GameVersion.Mark(root);
            return new(root, job, new FileStream(lease, FileMode.Open, FileAccess.Read, FileShare.None));
        }

        if (!File.Exists(record) || !File.Exists(lease) || !File.Exists(Path.Combine(root, GameVersion.ResultMark)))
            throw new UserException("这里只能继续本工具自己建立的一键转任务。");
        foreach (var _ in Contents(root)) { } // 逐层拒绝链接，包括已有报告和服务端子目录
        var handle = new FileStream(lease, FileMode.Open, FileAccess.Read, FileShare.None);
        try
        {
            using var reader = new StreamReader(handle, leaveOpen: true);
            var state = ReadJob(root, reader.ReadToEnd());
            if (state.Source != source || state.Step == QuickStep.Finished)
                throw new UserException("路径或记录不匹配，或这次已经完成。请用新目录。");
            var job = new QuickFolders(root, state, handle);
            if (state.Step >= QuickStep.Start && (state.Seal.Length == 0 || state.Seal != Stamp(job.Server, true)))
                throw new UserException("试开目录、配置或存档已变化，不接管现有服务端。请另选新目录重新转。");
            return job;
        }
        catch { handle.Dispose(); throw; }
    }

    internal static QuickFolders OpenFinished(string destination)
    {
        var snapshot = Inspect(destination);
        var handle = new FileStream(Path.Combine(snapshot.Root, Lease), FileMode.Open, FileAccess.Read, FileShare.None);
        try
        {
            using var reader = new StreamReader(handle, leaveOpen: true);
            var state = ReadJob(snapshot.Root, reader.ReadToEnd());
            if (state.Step != QuickStep.Finished || state.Batch < 1)
                throw new UserException("请先完成第一次一键转。");
            var job = new QuickFolders(snapshot.Root, state, handle);
            // 只认本次一键转自己生成的批次。此处不沿着目录扫描账号存档。
            foreach (string path in new[] { job.CopyRoot, job.Server, Path.Combine(job.Server, GameVersion.ResultMark) })
                Reimport.RejectLink(path);
            if (!File.Exists(Path.Combine(job.Server, GameVersion.ResultMark)))
                throw new UserException("找不到一键转自己生成的试开目录。");
            return job;
        }
        catch { handle.Dispose(); throw; }
    }

    private static Job ReadJob(string root, string id)
    {
        var state = JsonSerializer.Deserialize<Job>(File.ReadAllText(Path.Combine(root, Record)));
        if (state == null || state.Root != root || !Guid.TryParseExact(id, "N", out _) || state.Id != id ||
            state.Batch < 0 || state.Attempt < 1 || !Enum.IsDefined(state.Step) || state.Done == null ||
            state.Missing == null || string.IsNullOrWhiteSpace(state.Source))
            throw new UserException("路径或记录不匹配，请选择本工具生成的原结果目录。");
        return state;
    }

    // 窗口只读上次的摘要。点击继续后，仍由 Open 独占任务并完整核对工作目录和存档。
    internal static Job Inspect(string destination)
    {
        string root = Full(destination);
        CheckParents(root);
        foreach (string name in new[] { Record, Lease, GameVersion.ResultMark, Page })
        {
            var entry = new FileInfo(Path.Combine(root, name));
            if (entry.LinkTarget != null || entry.Exists && entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new UserException("结果里有链接，请使用本机原来的任务目录。");
            if (name != Page && !entry.Exists)
                throw new UserException("请选上次一键转的结果目录，里面应有一键转进度记录。");
        }
        using var lease = new FileStream(Path.Combine(root, Lease), FileMode.Open, FileAccess.Read, FileShare.Read);
        using var reader = new StreamReader(lease);
        var job = ReadJob(root, reader.ReadToEnd());
        if (Full(job.Source) != job.Source) throw new UserException("记录里的版本路径不对。");
        return job;
    }

    private static string Full(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new UserException("请指定版本文件夹和新的结果路径。");
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (Path.GetDirectoryName(full) == null) throw new UserException("请选择具体的文件夹，不能直接用盘符根目录。");
        if (full.StartsWith(@"\\") || full.StartsWith("//") ||
            (OperatingSystem.IsWindows() && (full.AsSpan(2).Contains(':') ||
                new DriveInfo(Path.GetPathRoot(full)!).DriveType == DriveType.Network)))
            throw new UserException("请选择本机普通目录。");
        return full;
    }

    internal static void CheckParents(string path)
    {
        for (DirectoryInfo? d = new(path); d != null; d = d.Parent)
        {
            if (d.LinkTarget != null || d.Exists && d.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new UserException("请使用真实目录，不接受链接或挂接点。");
            if (d.Name.Contains("测试服") || d.Name.Contains("正式服") ||
                d.Name.ToLowerInvariant() is "testserver" or "production" or "live" ||
                File.Exists(Path.Combine(d.FullName, "Server.MirDB")) ||
                File.Exists(Path.Combine(d.FullName, "Server.MirADB")) ||
                File.Exists(Path.Combine(d.FullName, "Configs", "Setup.ini")))
                throw new UserException("不能选测试服、正式服或它们的子目录。");
        }
    }

    private static IEnumerable<FileInfo> Contents(string dir)
    {
        var pending = new Stack<DirectoryInfo>();
        pending.Push(new(dir));
        while (pending.TryPop(out var folder))
            foreach (var entry in folder.EnumerateFileSystemInfos())
            {
                if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
                    throw new UserException("目录内有链接或挂接点，请改用普通文件夹。");
                if (entry is DirectoryInfo sub) pending.Push(sub);
                else if (entry is FileInfo f) yield return f;
            }
    }

    // 原版只用大小和修改时间判断是否要重查。试开时另核对库、配置和账号内容，不读入整份大文件。
    internal static string Stamp(string folder, bool trial)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var item in Contents(folder).OrderBy(f => f.FullName, StringComparer.Ordinal))
        {
            string relative = Path.GetRelativePath(folder, item.FullName);
            if (trial && relative.Split(Path.DirectorySeparatorChar)[0] is "Maps" or "Envir") continue;
            hash.AppendData(Encoding.UTF8.GetBytes($"{relative}\0{item.Length}\0{item.LastWriteTimeUtc.Ticks}\n"));
            if (trial)
            {
                using var file = item.OpenRead();
                hash.AppendData(SHA256.HashData(file));
            }
        }
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    internal static bool OwnsServer(string? id)
    {
        if (!Guid.TryParseExact(id, "N", out _)) return false;
        string server = Environment.CurrentDirectory;
        if (Directory.GetParent(server)?.Parent is not { } output) return false;
        CheckParents(output.FullName);
        string record = Path.Combine(output.FullName, Record);
        if (!File.Exists(record) || !File.Exists(Path.Combine(server, GameVersion.ResultMark))) return false;
        var job = JsonSerializer.Deserialize<Job>(File.ReadAllText(record));
        if (job == null || job.Root != output.FullName || job.Id != id || job.Step is not (QuickStep.Start or QuickStep.Play) ||
            server != Path.Combine(job.Root, $"搬入-{job.Batch}", "测试服")) return false;
        return job.Seal == Stamp(server, true);
    }

    public void Save() => Put(Record, JsonSerializer.Serialize(State));
    public void Put(string file, string content)
    {
        string next = Path.Combine(Root, Guid.NewGuid().ToString("N") + ".tmp");
        File.WriteAllText(next, content, new UTF8Encoding(false));
        File.Move(next, Path.Combine(Root, file), true);
    }

    public void Dispose() => _lease.Dispose();
}