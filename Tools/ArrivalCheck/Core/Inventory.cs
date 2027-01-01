using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using GomImportCheck;

namespace ArrivalCheck;

/// <param name="Path">从最外层算起的位置，一律用 / 分隔。</param>
/// <param name="Size">字节数，清单里没写的是 -1。</param>
/// <param name="Full">硬盘上的位置；照清单对的时候没有。</param>
public sealed record Entry(string Path, long Size, string? Full)
{
    public string Name { get; } = Path[(Path.LastIndexOf('/') + 1)..];
    public string Folder { get; } = Path.LastIndexOf('/') is >= 0 and var at ? Path[..at] : "";
    public string Ext { get; } = System.IO.Path.GetExtension(Path).ToLowerInvariant();
    public string Stem { get; } = System.IO.Path.GetFileNameWithoutExtension(Path);
}

/// <summary>一个版本里有哪些文件。真文件夹只读地走一遍；没买之前，也能从卖家给的文字清单里读。</summary>
public sealed class Inventory
{
    public string Root { get; private init; } = "";
    /// <summary>true：真的文件夹，可以打开看内容。false：只有清单，只认得名字。</summary>
    public bool Real { get; private init; }
    public List<Entry> Files { get; } = [];
    public HashSet<string> Folders { get; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>打不开的文件和文件夹。这里面只要有东西，就不能说“齐了”。</summary>
    public SortedSet<string> Closed { get; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>指到别处去的链接，没有跟过去看。</summary>
    public List<string> Links { get; } = [];

    /// <summary>这个文件没读出来，记一笔。</summary>
    public void Shut(Entry file) { lock (Closed) Closed.Add(file.Path); }

    /// <summary>读文字文件；打不开的记下来。</summary>
    public TextFile Read(Entry file, string name, bool script = false)
    {
        var text = TextFile.Read(file.Full!, name, script);
        if (Blocked(text)) Shut(file);
        return text;
    }
    /// <summary>打不开，和加了密、太大没读，是三回事。</summary>
    public static bool Blocked(TextFile text) => text.State == FileState.Unreadable && text.Reason.StartsWith("打不开");
    public long Bytes => Files.Sum(f => Math.Max(0, f.Size));

    private static readonly EnumerationOptions Quiet = new() { IgnoreInaccessible = false, AttributesToSkip = 0 };
    /// <summary>每个盘根上都有的系统文件夹，本来就不让看，不是版本的东西。</summary>
    private static readonly HashSet<string> SystemFolders = new(StringComparer.OrdinalIgnoreCase) { "System Volume Information", "$RECYCLE.BIN" };

    public static Inventory FromFolder(string path, Action<string>? progress = null)
    {
        path = path.Trim().Trim('"');
        if (File.Exists(path))
            throw new UserException(System.IO.Path.GetExtension(path).ToLowerInvariant() is ".zip" or ".rar" or ".7z"
                ? "这是压缩包，先解压，再把解压出来的文件夹拖进来。还没付钱、只想看清单的，用第二页。" : "要拖的是版本的文件夹，不是单个文件。");
        if (!Directory.Exists(path)) throw new UserException("找不到这个文件夹：" + path);
        var all = new Inventory { Root = System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(path)), Real = true };
        var queue = new Stack<string>([all.Root]);
        while (queue.Count > 0)
        {
            string folder = queue.Pop();
            try
            {
                var files = new DirectoryInfo(folder).EnumerateFiles("*", Quiet).ToList();
                // 自己和导入检查工具写出来的结果，不算版本的东西
                if (folder != all.Root && files.Any(f => f.Name == GameVersion.ResultMark)) continue;
                if (folder != all.Root) all.Folders.Add(all.Relative(folder));
                foreach (var file in files)
                    if (Link(file)) all.Links.Add(all.Relative(file.FullName));
                    else all.Files.Add(new(all.Relative(file.FullName), file.Length, file.FullName));
                foreach (var child in new DirectoryInfo(folder).EnumerateDirectories("*", Quiet))
                    if (Link(child)) all.Links.Add(all.Relative(child.FullName));
                    else if (!SystemFolders.Contains(child.Name)) queue.Push(child.FullName);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                all.Closed.Add(folder == all.Root ? "最外面这一层" : all.Relative(folder));
            }
            if (all.Folders.Count % 200 == 0) progress?.Invoke($"数文件… {all.Files.Count:N0}");
        }
        all.Files.Sort((a, b) => string.Compare(a.Path, b.Path, StringComparison.OrdinalIgnoreCase));
        return all;
    }

    /// <summary>网盘、压缩存储也会带“重解析”标记，那些照样能读；只有真指到别处的才算链接。</summary>
    private static bool Link(FileSystemInfo item) => item.Attributes.HasFlag(FileAttributes.ReparsePoint) && item.LinkTarget != null;

    private string Relative(string full) => System.IO.Path.GetRelativePath(Root, full).Replace('\\', '/');

    /// <summary>压缩包不解开，只读里面的文件名。只有 zip 能这样看。</summary>
    public static Inventory FromZip(string path)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        try
        {
            using var stream = File.OpenRead(path);
            using var zip = new ZipArchive(stream, ZipArchiveMode.Read, false, Encoding.GetEncoding("GB18030"));
            return FromPaths(zip.Entries.Select(e => (e.FullName, e.FullName.EndsWith('/') || e.FullName.EndsWith('\\') ? -2 : e.Length)));
        }
        catch (InvalidDataException) { throw new UserException("这个 zip 打不开，可能没下完，也可能加了密。"); }
    }

    // ---------- 卖家给的清单 ----------

    private static Regex R(string pattern) => new(pattern, RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private const string Date = @"\d{2,4}[-/.年]\d{1,2}[-/.月]\d{1,4}日?", Clock = @"(?:(?:周|星期)\S+\s+)?(?:(?:上午|下午)\s*)?\d{1,2}:\d{2}(?::\d{2})?(?:\s*[AP]M)?";
    private static readonly Regex TreeLine = R(@"^(?<lead>[│┃| \t\u00A0\u3000]*)(?<mark>[├└┣┗][─━]+|[+\\`|]-{2,})\s*(?<name>.+)$");
    private static readonly Regex DirHead = R(@"^\s*(?:(?:Directory of|Directory:|目录[:：])\s*(?<path>.+?)|(?<path>[A-Za-z]:\\.*?|\\\\.*?)\s*的目录)\s*$");
    private static readonly Regex DirLine = R($@"^\s*{Date}\s+{Clock}\s+(?<size><DIR>|<JUNCTION>|[\d,.]+)\s+(?<name>.+?)\s*$");
    /// <summary>PowerShell 的 ls：d-----  日期 时间  名字；-a----  日期 时间  大小 名字。</summary>
    private static readonly Regex ShellLine = R($@"^\s*(?:(?<dir>d)[a-z\-]{{4,5}}\s+{Date}\s+{Clock}\s+(?<name>.+?)|[\-l][a-z\-]{{4,5}}\s+{Date}\s+{Clock}\s+(?<size>\d+)\s+(?<name>.+?))\s*$");
    /// <summary>7z l：日期 时间 属性 大小 压缩后 名字。</summary>
    private static readonly Regex SevenLine = R($@"^\s*{Date}\s+{Clock}\s+(?<attr>[D.][RHSALCIN.]{{4}})\s+(?:(?<size>\d+)\s+)?(?:\d+\s+)?(?<name>\S.*?)\s*$");
    /// <summary>unrar l：属性 大小 [压缩后 压缩率] 日期 时间 [校验] 名字。</summary>
    private static readonly Regex RarLine = R($@"^\s*(?<attr>[\-.DRHSAIC]{{7,10}}|[d\-][rwxst\-]{{9}})\s+(?<size>\d+)\s+(?:\d+\s+\d+%\s+)?{Date}\s+{Clock}\s+(?:[0-9A-F]{{8}}\s+)?(?<name>\S.*?)\s*$");
    private static readonly Regex Summary = R(@"^[\d,]+\s*(?:个文件|个项目|File\(s\)|个目录|Dir\(s\)|files?,|folders?)|^共\s*[\d,]+|^(?:文件夹 PATH|Folder PATH|卷 .*PATH|卷序列号|卷的序列号|Volume |驱动器 |所列文件总数|Total Files|Mode\s+LastWriteTime|Date\s+Time\s+Attr|名称\s|[-=\s]{6,}$)|^(?:文件名|名称|大小|修改日期|修改时间|类型)$");
    private const string Unit = @"(?:字节|bytes?|[KMGT]i?B|[KMG])";
    private static readonly Regex SizeTail = R($@"(?:\s*[（(\[]\s*(?<n>\d[\d,]*(?:\.\d+)?)\s*(?<u>{Unit})\s*[)）\]]|\s+(?<n>\d[\d,]*(?:\.\d+)?)\s*(?<u>{Unit})|(?:\s{{2,}}|\t+)(?<n>\d[\d,]*))\s*$");
    private static readonly Regex DateTail = R($@"\s+{Date}(?:\s+{Clock})?\s*$|\s+(?:文件夹|应用程序|文本文档|\S{{1,8}}\s?文件|--?)\s*$");

    /// <summary>
    /// 卖家给的清单：dir、tree、PowerShell 的 ls、7z 和 rar 的列表、网盘里复制出来的名字，或者照着截图自己打的，都行。一行一个。
    /// </summary>
    public static Inventory FromListing(string text)
    {
        var found = new List<(string, long)>();
        string folder = "";
        // tree 的每一层：缩进多宽 → 文件夹名
        var levels = new List<(int Width, string Name)>();
        string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        bool tree = lines.Count(l => l.Length < 1000 && TreeLine.IsMatch(l)) >= 2;
        foreach (string raw in lines)
        {
            string line = raw.TrimEnd();
            if (line.Trim().Length == 0 || line.Length > 1000) continue;
            if (DirHead.Match(line) is { Success: true } head) { folder = head.Groups["path"].Value.TrimEnd('\\', '/') + "/"; continue; }
            if (Row(line) is var (name, size)) { if (name is not ("." or "..")) found.Add((name, size)); continue; }
            if (tree && Tree(line)) continue;
            string item = line.Trim().Trim('"').TrimStart('·', '•', '●', '*').Trim();
            if (item.StartsWith("- ")) item = item[2..].Trim();
            if (Summary.IsMatch(item)) continue;
            if (item.Contains('\t')) item = Columns(item, out size);
            else size = Trim(ref item);
            if (item.Length is 0 or > 400) continue;
            found.Add((item, item.EndsWith('\\') || item.EndsWith('/') ? -2 : size));
        }
        return FromPaths(found);

        // dir、ls、7z、rar 的一行
        (string, long)? Row(string line)
        {
            if (SevenLine.Match(line) is { Success: true } seven) return (seven.Groups["name"].Value, seven.Groups["attr"].Value[0] is 'D' or 'd' ? -2 : Number(seven));
            if (DirLine.Match(line) is { Success: true } dir) return (Put(dir), dir.Groups["size"].Value[0] == '<' ? -2 : Number(dir));
            if (ShellLine.Match(line) is { Success: true } shell) return (Put(shell), shell.Groups["dir"].Success ? -2 : Number(shell));
            if (RarLine.Match(line) is { Success: true } rar) return (rar.Groups["name"].Value, rar.Groups["attr"].Value.Contains('D', StringComparison.OrdinalIgnoreCase) ? -2 : Number(rar));
            return null;
            string Put(Match m) => m.Groups["name"].Value is "." or ".." ? "." : folder + m.Groups["name"].Value;
            static long Number(Match m) => long.TryParse(Regex.Replace(m.Groups["size"].Value, "[,.]", ""), out long n) ? n : -1;
        }

        // 网盘和资源管理器里复制出来的：名字、日期、大小用制表符隔开，先后不一定
        static string Columns(string line, out long size)
        {
            size = -1;
            string name = "";
            foreach (string cell in line.Split('\t').Select(c => c.Trim()).Where(c => c.Length > 0))
            {
                if (Regex.IsMatch(cell, $@"^(?:{Date}(?:\s+{Clock})?|{Clock}|--?|文件夹|\S{{1,8}}\s?文件)$", RegexOptions.IgnoreCase)) continue;
                if (SizeTail.Match("  " + cell) is { Success: true, Index: 0 } tail) { size = Inventory.Size(tail); continue; }
                if (name.Length == 0) name = cell;
            }
            return name;
        }

        // 名字后面粘着日期、大小的，一截一截去掉
        static long Trim(ref string item)
        {
            long size = -1;
            for (int i = 0; i < 4; i++)
                if (SizeTail.Match(item) is { Success: true, Index: > 0 } tail) (size, item) = (Inventory.Size(tail), item[..tail.Index].TrimEnd());
                else if (DateTail.Match(item) is { Success: true, Index: > 0 } date) item = item[..date.Index].TrimEnd();
                else break;
            return size;
        }

        bool Tree(string line)
        {
            var match = TreeLine.Match(line);
            string name;
            int width;
            bool isFolder = false;
            if (match.Success)
            {
                (width, name) = (match.Groups["lead"].Length, match.Groups["name"].Value.Trim());
                // Windows 的 tree 有横线的全是文件夹；Linux 的 tree（├── 、|--）文件也有横线，看后缀
                string mark = match.Groups["mark"].Value;
                isFolder = mark is "├─" or "└─" or "┣━" or "┗━" or "+---" or "\\---" || !Regex.IsMatch(name, @"\.[A-Za-z0-9]{1,5}$");
            }
            else
            {
                // tree /f 里文件前面只有竖线和空格，没有横线
                int at = 0;
                while (at < line.Length && (line[at] is '│' or '┃' or '|' or ' ' or '\t' or '\u00A0' or '\u3000')) at++;
                if (at == 0) return false;
                (width, name) = (at, line[at..].Trim());
            }
            if (name.Length == 0) return true;
            long size = Trim(ref name);
            while (levels.Count > 0 && levels[^1].Width >= width) levels.RemoveAt(levels.Count - 1);
            found.Add((string.Join('/', levels.Select(l => l.Name).Append(name)), isFolder ? -2 : size));
            if (match.Success) levels.Add((width, name));
            return true;
        }
    }

    private static long Size(Match tail)
    {
        if (!double.TryParse(tail.Groups["n"].Value.Replace(",", ""), NumberStyles.Any, CultureInfo.InvariantCulture, out double n)) return -1;
        return (long)(n * (tail.Groups["u"].Value.ToUpperInvariant() is { Length: > 0 } u ? u[0] switch { 'K' => 1024d, 'M' => 1048576d, 'G' => 1073741824d, 'T' => 1099511627776d, _ => 1d } : 1d));
    }

    /// <param name="paths">大小写 -2 的是文件夹。</param>
    private static Inventory FromPaths(IEnumerable<(string Path, long Size)> paths)
    {
        var all = new Inventory();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var files = new List<Entry>();
        foreach (var (raw, size) in paths)
        {
            string path = Regex.Replace(raw.Replace('\\', '/'), @"/{2,}", "/").Trim('/', ' ');
            if (path.Length == 0 || !seen.Add(path)) continue;
            for (int at = path.IndexOf('/'); at > 0; at = path.IndexOf('/', at + 1)) all.Folders.Add(path[..at]);
            if (size == -2) all.Folders.Add(path);
            else files.Add(new(path, size, null));
        }
        // 后面出现过“它下面的东西”的，就是文件夹
        all.Files.AddRange(files.Where(f => !all.Folders.Contains(f.Path)).OrderBy(f => f.Path, StringComparer.OrdinalIgnoreCase));
        return all;
    }

    /// <summary>有没有叫这个名字的文件夹（不管在哪一层）。</summary>
    public IEnumerable<string> FoldersNamed(string pattern) => Folders.Where(f => Regex.IsMatch(f[(f.LastIndexOf('/') + 1)..], pattern, RegexOptions.IgnoreCase));
    public IEnumerable<Entry> Named(string pattern) => Files.Where(f => Regex.IsMatch(f.Name, pattern, RegexOptions.IgnoreCase));
    public IEnumerable<Entry> Under(string folder) => folder.Length == 0 ? Files : Files.Where(f => f.Path.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase));
}
