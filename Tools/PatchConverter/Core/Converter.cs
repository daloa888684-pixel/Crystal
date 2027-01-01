using System.Security.Cryptography;

namespace PatchConverter;

public enum LibraryStatus { Done, DoneWithWarnings, Failed, NotSelected }

public sealed class LibraryResult
{
    public required string Name { get; init; }
    public LibraryStatus Status { get; set; }
    public string OutputPath { get; set; } = "";
    public string BackupPath { get; set; } = "";
    /// <summary>合并时用的旧库，写进报告，方便以后核对版本。</summary>
    public string BaseInfo { get; set; } = "";
    public string Error { get; set; } = "";
    /// <summary>真的合并进了已有的库。</summary>
    public bool Merged { get; set; }
    public int TotalSlots { get; set; }
    public List<int> Written { get; } = [];
    public List<int> Replaced { get; } = [];
    public List<int> Added { get; } = [];
    public int KeptOld { get; set; }
    public List<int> Empty { get; } = [];
    public List<int> NoCoord { get; } = [];
    public List<int> OldCoordKept { get; } = [];
    public List<int> BlankImages { get; } = [];
    public List<int> TinyBlank { get; } = [];
    public List<int> TinyAsEmpty { get; } = [];
    public int BlackRemoved { get; set; }
    public List<(int Index, string File, string Reason)> Failed { get; } = [];
    public List<string> Notes { get; } = [];
}

public sealed class ConvertResult
{
    public required ScanResult Scan { get; init; }
    public required ConvertOptions Options { get; init; }
    public required string OutputDir { get; init; }
    /// <summary>放报告和备份的文件夹，在图片文件夹旁边，不混进补丁目录。</summary>
    public required string RecordDir { get; init; }
    public DateTime Started { get; init; } = DateTime.Now;
    public List<LibraryResult> Libraries { get; } = [];
    public string ReportPath { get; set; } = "";

    public bool HasProblems => Libraries.Count == 0 || Libraries.Any(l => l.Status is LibraryStatus.Failed or LibraryStatus.DoneWithWarnings)
        || Scan.UnknownNames.Count > 0 || Scan.BadImages.Count > 0 || Scan.CoordProblems.Count > 0;
}

public readonly record struct ConvertProgress(string Library, int Done, int Total);

public static class Converter
{
    private const int BatchSize = 256;

    public static ConvertResult Convert(ScanResult scan, string outputDir, ConvertOptions options, IProgress<ConvertProgress>? progress = null, CancellationToken cancel = default)
    {
        outputDir = Path.GetFullPath(outputDir);
        // 旧库和输出不在一起时，旧库只读，合并好的另存
        string baseDir = options.Mode == ConvertMode.Merge && options.BaseDir.Trim().Length > 0 ? Path.GetFullPath(options.BaseDir) : outputDir;
        bool separate = !Path.TrimEndingDirectorySeparator(baseDir).Equals(Path.TrimEndingDirectorySeparator(outputDir), StringComparison.OrdinalIgnoreCase);
        if (options.Mode == ConvertMode.Merge && !Directory.Exists(baseDir))
            throw new UserException($"旧库的文件夹不存在：{baseDir}");
        Directory.CreateDirectory(outputDir);

        string? home = Path.GetDirectoryName(scan.Source);
        var result = new ConvertResult
        {
            Scan = scan, Options = options, OutputDir = outputDir,
            RecordDir = options.RecordDir.Length > 0 ? Path.GetFullPath(options.RecordDir) :
                home == null ? Path.Combine(scan.Source, "转换记录") : Path.Combine(home, Path.GetFileName(scan.Source) + "_转换记录")
        };
        int total = scan.Libraries.Where(l => l.Selected).Sum(l => l.Images.Count), done = 0;

        foreach (var plan in scan.Libraries.Where(l => !l.Selected))
            result.Libraries.Add(new LibraryResult { Name = plan.Name, Status = LibraryStatus.NotSelected });

        // 名字相同的几批图合成一个库（例如用户把两行改成了同一个库名）
        foreach (var group in scan.Libraries.Where(l => l.Selected).GroupBy(l => l.Name.Trim(), StringComparer.OrdinalIgnoreCase))
        {
            cancel.ThrowIfCancellationRequested();
            var library = new LibraryResult { Name = group.Key };
            result.Libraries.Add(library);
            var plans = group.ToList();
            string? temp = null;

            try
            {
                CheckName(group.Key);
                if (plans.Count > 1) library.Notes.Add($"由 {plans.Count} 批图片合成：{string.Join("、", plans.Select(p => ShowFolder(scan, p)))}");
                foreach (var plan in plans) library.Notes.AddRange(plan.Notes);

                var images = CollectImages(scan, plans);
                string source = FindTarget(baseDir, group.Key, options.Mode, library);
                string target = separate ? Path.Combine(outputDir, Path.GetRelativePath(baseDir, source)) : source;
                bool exists = File.Exists(target);
                if (exists && options.Mode == ConvertMode.New)
                    throw new UserException("输出文件夹里已经有同名的库，没有动它。要往里面加图就选“合并进已有的库”，要整个换掉就选“重做”，或者换一个输出文件夹");

                if (exists && separate)
                    throw new UserException("输出文件夹里已经有这个库，没有动它。要接着往它里面加图，就把“旧库在哪”选成输出文件夹；要重新来，先把它移走或者换一个输出文件夹");

                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                temp = target + ".正在转换";
                using (var old = options.Mode == ConvertMode.Merge && File.Exists(source) ? OpenOld(source) : null)
                {
                    library.Merged = old != null;
                    if (old != null) library.BaseInfo = $"{source}（{old.Count} 个编号，第 {old.Version} 版，修改时间 {File.GetLastWriteTime(source):yyyy-MM-dd HH:mm:ss}）";
                    BuildLibrary(temp, images, old, library, options, n => progress?.Report(new ConvertProgress(library.Name, done += n, total)), cancel);
                }

                if (exists)
                {
                    library.BackupPath = BackupName(result, target);
                    Directory.CreateDirectory(Path.GetDirectoryName(library.BackupPath)!);
                    File.Copy(target, library.BackupPath);
                }
                File.Move(temp, target, true);
                library.OutputPath = target;
                bool warn = library.Failed.Count > 0 || library.NoCoord.Count > 0 || library.Notes.Count > 0;
                library.Status = warn ? LibraryStatus.DoneWithWarnings : LibraryStatus.Done;
            }
            catch (UserException ex) { Fail(library, ex.Message); }
            catch (UnauthorizedAccessException) { Fail(library, "没有权限写这个位置，或者文件是只读的。换一个输出文件夹，或者先关掉正在用它的程序"); }
            catch (IOException ex) { Fail(library, "写文件时出错，多半是文件正被客户端或编辑器打开，或者磁盘满了。系统的说法：" + ex.Message); }
            finally
            {
                if (temp != null && File.Exists(temp)) File.Delete(temp);
            }
        }

        result.ReportPath = Report.Save(result);
        return result;
    }

    private static void Fail(LibraryResult library, string message)
    {
        library.Status = LibraryStatus.Failed;
        library.Error = message;
    }

    private static void CheckName(string name)
    {
        var parts = name.Split('\\', '/');
        // 在哪个系统上都按 Windows 的规矩检查
        if (parts.Any(p => p.Trim().Length == 0 || p.Trim('.').Length == 0 || p.IndexOfAny(['<', '>', ':', '"', '|', '?', '*']) >= 0 || p.Any(char.IsControl)))
            throw new UserException("库名是空的，或者有不能当文件名的符号");
    }

    private static Dictionary<int, ImageItem> CollectImages(ScanResult scan, List<LibraryPlan> plans)
    {
        var images = new Dictionary<int, ImageItem>();
        var duplicates = new List<string>();
        foreach (var item in plans.SelectMany(p => p.Images))
        {
            if (images.TryAdd(item.Index, item)) continue;
            duplicates.Add($"编号 {item.Index}：{Path.GetRelativePath(scan.Source, images[item.Index].Path)} 和 {Path.GetRelativePath(scan.Source, item.Path)}");
        }
        if (duplicates.Count > 0)
            throw new UserException($"有 {duplicates.Count} 个编号重复，不知道该用哪张，这个库没有生成。{string.Join("；", duplicates.Take(20))}{(duplicates.Count > 20 ? "……" : "")}"
                + (plans.Count > 1 ? "。如果它们本来就是不同的库，请勾选“保留子文件夹”，或者把库名改成不一样的" : ""));
        return images;
    }

    private static string FindTarget(string outputDir, string name, ConvertMode mode, LibraryResult library)
    {
        string direct = Path.Combine(outputDir, name.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar) + ".Lib");
        var ignoreCase = new EnumerationOptions { MatchCasing = MatchCasing.CaseInsensitive };
        string folder = Path.GetDirectoryName(direct)!;
        if (Directory.Exists(folder))
        {
            var same = Directory.GetFiles(folder, Path.GetFileName(direct), ignoreCase);
            if (same.Length > 0) return same[0];
        }
        if (mode != ConvertMode.Merge) return direct;

        ignoreCase.RecurseSubdirectories = true;
        var found = Directory.GetFiles(outputDir, Path.GetFileName(direct), ignoreCase);
        if (found.Length > 1) throw new UserException($"旧库的文件夹里有 {found.Length} 个同名的库，不知道合进哪个。请直接选它所在的那个文件夹");
        if (found.Length == 1)
        {
            library.Notes.Add($"在子文件夹里找到同名库，合并进：{Path.GetRelativePath(outputDir, found[0])}");
            return found[0];
        }
        library.Notes.Add("旧库的文件夹里没有这个库，已经新建了一个，里面只有这次给的图");
        return direct;
    }

    private static LibFile OpenOld(string path)
    {
        try { return new LibFile(path); }
        catch (UserException ex) { throw new UserException("原来的库打不开，没有动它。" + ex.Message); }
    }

    private static string BackupName(ConvertResult result, string target)
    {
        string folder = Path.Combine(result.RecordDir, $"备份_{result.Started:yyyyMMdd-HHmmss}"), relative = Path.GetRelativePath(result.OutputDir, target);
        string path = Path.Combine(folder, relative);
        for (int i = 2; File.Exists(path); i++) path = Path.Combine($"{folder}-{i}", relative);
        return path;
    }

    private static string ShowFolder(ScanResult scan, LibraryPlan plan)
    {
        string relative = Path.GetRelativePath(scan.Source, plan.Folder);
        return relative == "." ? Path.GetFileName(scan.Source) : relative;
    }

    private enum Slot : byte { Empty, Old, Image }

    private static void BuildLibrary(string temp, Dictionary<int, ImageItem> images, LibFile? old, LibraryResult library, ConvertOptions options, Action<int> advance, CancellationToken cancel)
    {
        int count = Math.Max(old?.Count ?? 0, images.Keys.Max() + 1);
        var kinds = new Slot[count];
        var hashes = new byte[count][];
        var heads = new LibEntry[count];
        int blackRemoved = 0;

        using (var writer = new LibWriter(temp, count))
        {
            for (int start = 0; start < count; start += BatchSize)
            {
                cancel.ThrowIfCancellationRequested();
                int size = Math.Min(BatchSize, count - start);
                var raws = new byte[size][];
                int pictures = 0;

                Run(size, slot =>
                {
                    int index = start + slot;
                    bool inOld = old != null && index < old.Count;

                    if (images.TryGetValue(index, out var item))
                    {
                        Interlocked.Increment(ref pictures);
                        Image32? image = null;
                        string error = "";
                        bool black = false;
                        try { image = Prepare(item.Path, options.Black, out black); }
                        catch (UserException ex) { error = ex.Message; }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { error = "读不了这个文件：" + ex.Message; }

                        if (image == null)
                        {
                            lock (library) library.Failed.Add((index, item.Path, error + (inOld ? "。这个编号保持原样" : "。这个编号先空着")));
                        }
                        else
                        {
                            bool blank = IsBlank(image);
                            bool tiny = blank && image is { Width: 1, Height: 1 };
                            if (tiny && options.TinyBlankAsEmpty)
                            {
                                lock (library) library.TinyAsEmpty.Add(index);
                            }
                            else
                            {
                                short x = item.X, y = item.Y;
                                var before = inOld ? old!.GetEntry(index) : default;
                                bool replaces = inOld && !before.IsEmpty;
                                bool keepCoord = !item.HasCoord && replaces;
                                if (keepCoord) (x, y) = (before.X, before.Y);

                                raws[slot] = LibWriter.Pack(image, x, y);
                                kinds[index] = Slot.Image;
                                heads[index] = new LibEntry((short)image.Width, (short)image.Height, x, y, 0, raws[slot].Length - LibFile.EntryHead);
                                hashes[index] = SHA256.HashData(image.Pixels);

                                lock (library)
                                {
                                    library.Written.Add(index);
                                    (replaces ? library.Replaced : library.Added).Add(index);
                                    if (keepCoord) library.OldCoordKept.Add(index);
                                    else if (!item.HasCoord) library.NoCoord.Add(index);
                                    if (blank) library.BlankImages.Add(index);
                                    if (tiny) library.TinyBlank.Add(index);
                                    if (black) blackRemoved++;
                                    if (replaces && before.HasMask) library.Notes.Add($"编号 {index} 原来有第二层（染色用的遮罩），换图以后没有了");
                                    if (image.Width > 8192 || image.Height > 8192) library.Notes.Add($"编号 {index} 有 {image.Width}×{image.Height} 这么大，有些显卡显示不了");
                                    if (Suspicious(image)) library.Failed.Add((index, item.Path, "整张都是透明的，但里面有颜色，游戏里会看不见。多半是导出工具没把透明度写对，图照样放进去了"));
                                }
                                return;
                            }
                        }
                    }

                    if (inOld)
                    {
                        raws[slot] = old!.GetRaw(index);
                        heads[index] = LibFile.ParseHead(raws[slot]);
                        hashes[index] = SHA256.HashData(raws[slot]);
                        kinds[index] = Slot.Old;
                    }
                    else raws[slot] = LibWriter.EmptyEntry;
                });

                foreach (var raw in raws) writer.Add(raw);
                advance(pictures);
            }
            writer.Finish(old?.Frames ?? new byte[4]);
        }

        if (library.Written.Count == 0) throw new UserException("没有一张图能放进去，这个库没有生成。" + string.Join("；", library.Failed.Take(5).Select(f => $"编号 {f.Index}：{f.Reason}")));
        library.TotalSlots = count;
        library.BlackRemoved = blackRemoved;
        Verify(temp, count, kinds, heads, hashes, old, cancel);

        for (int i = 0; i < count; i++)
        {
            if (heads[i].IsEmpty) library.Empty.Add(i);
            else if (kinds[i] == Slot.Old) library.KeptOld++;
        }
        foreach (var list in new[] { library.Written, library.Replaced, library.Added, library.NoCoord, library.OldCoordKept, library.BlankImages, library.TinyBlank, library.TinyAsEmpty }) list.Sort();
        library.Failed.Sort((a, b) => a.Index.CompareTo(b.Index));

        if (library.TinyBlank.Count > 0)
            library.Notes.Add($"有 {library.TinyBlank.Count} 张是 1×1 的空白小图，按“真的空白图”放进去了，游戏里会盖住底包同编号的图。如果它们其实是“这个编号没有图”，请勾选“1×1 空白图当空号”重做一次");
        if (library.TinyAsEmpty.Count > 0)
            library.Notes.Add($"有 {library.TinyAsEmpty.Count} 张 1×1 的空白小图按你的选择当成空号：{Ranges.Text(library.TinyAsEmpty)}");
    }

    /// <summary>并行跑，出错时把里面真正的错误抛出来。</summary>
    private static void Run(int count, Action<int> body)
    {
        try { Parallel.For(0, count, body); }
        catch (AggregateException ex) { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(ex.InnerExceptions[0]); }
    }

    /// <summary>写完从硬盘重新读一遍：每张图的大小、坐标、像素都要对，没给的编号要和原来一个字节不差。</summary>
    private static void Verify(string path, int count, Slot[] kinds, LibEntry[] heads, byte[][] hashes, LibFile? old, CancellationToken cancel)
    {
        const string message = "写完以后自己检查没有通过，这个库没有生成。请再试一次，还不行就把报告发给 Claude。编号 ";
        using var library = new LibFile(path);
        if (library.Count != count || !library.Frames.AsSpan().SequenceEqual(old?.Frames ?? new byte[4])) throw new UserException(message + "总数");

        Run(count, index =>
        {
            cancel.ThrowIfCancellationRequested();
            var raw = library.GetRaw(index);
            bool good = LibFile.ParseHead(raw) == heads[index] && kinds[index] switch
            {
                Slot.Image => SHA256.HashData(LibFile.Unpack(raw)).AsSpan().SequenceEqual(hashes[index]),
                Slot.Old => SHA256.HashData(raw).AsSpan().SequenceEqual(hashes[index]),
                _ => raw.All(b => b == 0) && raw.Length == LibFile.EntryHead
            };
            if (!good) throw new UserException(message + index);
        });
    }

    private static Image32 Prepare(string path, BlackMode mode, out bool removed)
    {
        var image = ImageReader.Read(path);
        removed = false;
        if (mode == BlackMode.Never || (mode == BlackMode.Auto && image.HasAlphaInfo)) return image;

        var pixels = image.Pixels;
        for (int i = 0; i < pixels.Length; i += 4)
        {
            if (pixels[i] != 0 || pixels[i + 1] != 0 || pixels[i + 2] != 0 || pixels[i + 3] == 0) continue;
            pixels[i + 3] = 0;
            removed = true;
        }
        return image;
    }

    private static bool IsBlank(Image32 image)
    {
        for (int i = 3; i < image.Pixels.Length; i += 4)
            if (image.Pixels[i] != 0) return false;
        return true;
    }

    private static bool Suspicious(Image32 image) => IsBlank(image) && image.Pixels.AsSpan().IndexOfAnyExcept((byte)0) >= 0;
}
