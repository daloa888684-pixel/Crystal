using System.Text;
using System.Text.RegularExpressions;
using GomImportCheck;

namespace ArrivalCheck;

public enum Secret { Has, NoneNeeded, MayBeEmpty, Empty, NotListed }

/// <summary>一个 PAK 有没有对应的密码。密码本身不留。</summary>
public sealed record PakSecret(string Name, int Copies, Secret State, Use Use);

/// <summary>一份界面配置。</summary>
/// <param name="Positions">写着位置的有几处，-1 是看得出有、数不出来。</param>
/// <param name="Pictures">写着图号的有几处。</param>
public sealed record InterfaceFile(Entry File, string Kind, bool Readable, int Positions, int Pictures, IReadOnlyList<string> Windows, string Note);

/// <summary>从界面配置里抄出来的一个数：位置或者图号。只抄数字。</summary>
public sealed record InterfaceValue(string File, string Window, string Key, string Value, bool Picture);

/// <summary>登录器配置器：程序在哪、界面配置在哪、PAK 密码写了没有。</summary>
public sealed class Launcher
{
    public List<string> Folders { get; } = [];
    public List<Entry> Programs { get; } = [];
    public List<InterfaceFile> Interface { get; } = [];
    public List<InterfaceValue> Values { get; } = [];
    /// <summary>写着 PAK 密码的文件（pak.txt，或者别的名字）。</summary>
    public List<(Entry File, string Result, bool Good)> SecretFiles { get; } = [];
    public bool HasPakTxt { get; }
    public List<PakSecret> Paks { get; } = [];
    /// <summary>密码文件里写了，包里却没有的 PAK。</summary>
    public List<string> ListedButAbsent { get; } = [];
    /// <summary>也是写了、包里没有的，但名字像是跟密码粘在一起，或者没写密码分不清，只报个数。</summary>
    public int Unnamed { get; private set; }
    /// <summary>密码文件里一共写了几个 PAK。</summary>
    public int Listed { get; private set; }
    private readonly HashSet<string> _glued = new(StringComparer.OrdinalIgnoreCase);
    public bool Found => Programs.Count + Interface.Count > 0 || HasPakTxt;

    private static readonly Regex ProgramName = new(@"配置器|生成器|MakeGameLogin|LoginMaker|LoginConfig|登录器设置", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex Known = new(@"^(mir|mirs|mirreturn|mir2013|ui|stateui|statewin|configui|mir(s|return)?configdlg(2013)?)\.(db|ui)$|\.ui$|^gui_config\.ini$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex InFolder = new(@"(^|/)(游戏界面UI|newui|UI_\d|GUILayout|GUIExport|界面配置|UI配置)(/|$)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex SecretName = new(@"^paks?\.txt$|pak.*(密码|pass)|(密码|pass).*pak|补丁.*密码|密码.*补丁|^密码\.txt$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex LauncherFolder = new(@"登录器|登陆器|配置器|GameLogin", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly HashSet<string> Texts = new(StringComparer.OrdinalIgnoreCase) { ".ini", ".txt", ".json", ".xml", ".lua", ".cfg", ".ui", ".db", ".dat" };

    public Launcher(Inventory all, Patches patches, Secrets secrets)
    {
        foreach (var file in all.Files)
        {
            if (file.Ext == ".exe" && ProgramName.IsMatch(file.Name)) Programs.Add(file);
            else if (Known.IsMatch(file.Name) || InFolder.IsMatch(file.Folder) && Texts.Contains(file.Ext)) { if (Interface.Count < 400) { Interface.Add(Look(all, file)); if (Interface[^1].Kind == "打不开") all.Shut(file); } }
        }
        HasPakTxt = all.Named(@"^paks?\.txt$").Any();
        _own = patches.Of("PAK").Select(p => p.File.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var known = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        var beside = Programs.Concat(Interface.Select(i => i.File)).Select(f => f.Folder).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var file in all.Files.Where(f => f.Ext is ".txt" or ".ini"))
            if (SecretName.IsMatch(file.Name)) ReadSecrets(all, file, known, secrets, true);
            // 有的引擎把密码写在配置器的别的设置里
            else if (all.Real && file.Size is > 0 and < 1024 * 1024 && (LauncherFolder.IsMatch(file.Folder) || beside.Contains(file.Folder))) ReadSecrets(all, file, known, secrets, false);
        Pair(patches, known, all.Real);
        Folders.AddRange(Programs.Concat(Interface.Select(i => i.File)).Concat(SecretFiles.Select(s => s.File)).Select(f => Top(f.Folder)).Distinct(StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>配置器最外面那一层文件夹。</summary>
    private static string Top(string folder)
    {
        var match = Regex.Match(folder, @"^(?:.*?/)?[^/]*(?:登录器|登陆器|配置器|GameLogin)[^/]*", RegexOptions.IgnoreCase);
        return match.Success ? match.Value : folder;
    }

    // ---------- 密码 ----------

    private static readonly Regex Strict = new(@"\.pak""?\s*[|,=\t]\s*[!-~]{1,80}\s*$|^\s*\[[^\]]{1,300}\.pak\]|^\s*\w{1,40}\s*=\s*[^=|]{1,300}\.pak""?\s*$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex Setting = new(@"^\s*(?<key>[^=]{0,60}?(?:密码|password|passwd|pass|pwd)[^=]{0,20}?)\s*=\s*(?<v>.*)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex NoneWords = new(@"^(?:无|没有|没设|空|无密码|没密码|没有密码|没设密码|不用密码|免密码?|none|null|no)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex LostWords = new(@"^(?:未知|不知道|不清楚|忘了|待补|找卖家|密码未知|\?+|？+|\*+|＊+|x{3,})$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly char[] Separators = ['|', ',', ';', '=', ':', '：', '，', ' ', '\t', '\u3000', '"', '\'', ']', '[', '-'];
    /// <summary>D:\客户端\Data\*.pak|密码：一个密码管那个文件夹。</summary>
    private readonly HashSet<string> _wild = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>密码文件里写明没设密码的。</summary>
    private readonly HashSet<string> _open = new(StringComparer.OrdinalIgnoreCase);
    private HashSet<string> _own = [];
    /// <summary>认不准是不是文件名的，只报个数，不抄名字：万一是密码呢。</summary>
    public int Unclear { get; private set; }

    /// <param name="sure">true：名字就叫 pak.txt 这类，里面的每一行都当密码表看。false：别的设置文件，要写得像“文件|密码”才算，免得把补丁说明当成密码。</param>
    private void ReadSecrets(Inventory all, Entry file, Dictionary<string, bool> known, Secrets secrets, bool sure)
    {
        if (!all.Real) { SecretFiles.Add((file, "清单里有这个文件，里面写没写要看截图", true)); return; }
        var text = all.Read(file, file.Path);
        if (text.State != FileState.Normal) { if (sure) SecretFiles.Add((file, Inventory.Blocked(text) ? "在，但是打不开" : "在，但是打开看不懂，可能加了密", false)); return; }
        int lines = 0, other = 0;
        var here = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        var numbered = new Dictionary<string, string>();
        string last = "";
        foreach (string raw in Lines(file, text))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line[0] is ';' or '#' or '；' || line.StartsWith("//")) continue;
            if (line.Length > 2000) { other++; continue; }
            int at = line.IndexOf(".pak", StringComparison.OrdinalIgnoreCase);
            if (at < 0)
            {
                // 密码单独写一行：Password=xxx、Pass1=xxx，或者一行名字一行密码
                if (Setting.Match(line) is { Success: true } setting)
                {
                    string value = setting.Groups["v"].Value.Trim(), digits = Regex.Match(setting.Groups["key"].Value, @"\d+$").Value;
                    secrets.Saw(value);
                    Set(digits.Length > 0 && numbered.TryGetValue(digits, out string? owner) ? owner : last, value);
                }
                else if (sure && last.Length > 0 && !here[last] && Regex.IsMatch(line, @"^[!-~]{3,60}$") && !line.Contains('\\') && line[0] != '[') { secrets.Saw(line); Set(last, line); }
                else other++;
                continue;
            }
            if (!sure && !Strict.IsMatch(line)) continue;
            lines++;
            var (name, folder, before, clear) = Split(line, at);
            string after = Regex.Replace(line[(at + 4)..], @"(?:^|\s)(?://|;|#).*$", "").Trim(Separators);
            string password = after.Length > 0 ? after : before;
            secrets.Saw(password);
            if (name == "*.pak") { if (Real(password)) _wild.Add(folder); last = ""; continue; }
            last = "";
            // 包里没有这个名字：密码可能紧贴在名字前面（中间没隔开），这时“名字”里就带着密码
            if (clear && !_own.Contains(name) && (Glued(name, secrets) || !password.Any(char.IsAscii))) _glued.Add(name);
            if (!clear) { Unclear++; continue; }
            here.TryAdd(name, false);
            Set(last = name, password);
            if (Regex.Match(line[..at], @"^\s*[^=\d]{0,30}(?<n>\d+)\s*=") is { Success: true } number) numbered[number.Groups["n"].Value] = name;
        }
        foreach (var (name, has) in here) known[name] = known.GetValueOrDefault(name) || has;
        int with = here.Count(h => h.Value);
        string open = here.Keys.Count(_open.Contains) is > 0 and var n ? $"，{n} 个写明没设密码" : "";
        if (!sure) { if (here.Count > 0) SecretFiles.Add((file, $"写着 {here.Count} 个 PAK，{with} 个有密码{open}", with > 0)); return; }
        SecretFiles.Add((file, lines == 0
            ? other == 0 ? "在，但是空的。有的登录器一运行就会把它清空，找卖家再要一份" : $"在，有 {other} 行，但没有一行认得出是 PAK 和密码"
            : _wild.Count > 0 && here.Count == 0 ? "写着整个文件夹共用一个密码" : $"写着 {here.Count} 个 PAK，{with} 个有密码{open}" + (Unclear > 0 ? $"，还有 {Unclear} 行认不准" : ""), with + _wild.Count > 0 || open.Length > 0));

        void Set(string name, string password)
        {
            if (name.Length == 0) return;
            if (NoneWords.IsMatch(password)) { _open.Add(name); return; }
            if (Real(password)) here[name] = true;
        }
        static bool Real(string password) => password.Length > 0 && !LostWords.IsMatch(password) && !NoneWords.IsMatch(password);
    }

    /// <summary>名字前面像是粘着一截密码。整个名字以包里某个 PAK 的名字结尾的，或者不像平常图库名的。</summary>
    private bool Glued(string name, Secrets secrets)
    {
        string? own = _own.Where(o => name.Length > o.Length && name.EndsWith(o, StringComparison.OrdinalIgnoreCase)).MaxBy(o => o.Length);
        if (own != null) { secrets.Saw(name[..^own.Length]); return true; }
        // 平常的图库名：汉字、字母、末尾几位数字。别的样子都不敢抄
        return !Regex.IsMatch(name, @"^[一-鿿]*[A-Za-z_\- ]*\d{0,4}\.pak$", RegexOptions.IgnoreCase);
    }

    /// <summary>很短的 GBK 文字碰巧也是合法的 UTF-8（“未知”会读成两个怪字母）。读出来有怪字母、一个汉字都没有的，按 GBK 重读。</summary>
    private static string[] Lines(Entry file, TextFile text)
    {
        if (text.Encoding != "UTF-8" || !text.Lines.Any(l => l.Any(c => c is >= '\u0080' and < '\u0800')) || text.Lines.Any(l => l.Any(c => c >= '\u0800'))) return text.Lines;
        try { return System.Text.Encoding.GetEncoding("GB18030").GetString(File.ReadAllBytes(file.Full!)).Split('\n'); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return text.Lines; }
    }

    /// <summary>
    /// 一行里哪一截是文件名。包里真有的名字先对，对不上再按分隔符切。名字前面除了路径、编号，还有别的字的，多半是密码写在前面。
    /// </summary>
    private (string Name, string Folder, string Before, bool Clear) Split(string line, int at)
    {
        string head = line[..at];
        int slash = head.LastIndexOfAny(['\\', '/']);
        string tail = head[(slash + 1)..];
        // 名字里可能有空格，所以从最长的开始对
        for (int start = 0; start < tail.Length; start++)
        {
            if (start > 0 && tail[start - 1] is not (' ' or '\t' or '\u3000' or '|' or ',' or ';' or '=' or ':' or '：' or '，' or '"' or '\'' or '[' or '-')) continue;
            string name = tail[start..] + ".pak";
            if (_own.Contains(name)) return (name, Folder(), slash < 0 ? Left(tail[..start]) : Left(Path(head[..(slash + 1)])), true);
        }
        // 包里没有这个文件：分不清哪截是名字、哪截是密码时，不下结论
        var cut = Regex.Match(tail, @"^(?<left>.*[|,;=\t"" \u3000:：\[])?(?<name>[^|,;=\t"" \u3000:：\[]+)$");
        string left = slash < 0 ? Left(cut.Groups["left"].Value) : Left(Path(head[..(slash + 1)]));
        return cut.Success ? (cut.Groups["name"].Value + ".pak", Folder(), left, left.Length == 0 && !(slash >= 0 && cut.Groups["left"].Length > 0)) : ("", "", "", false);

        string Folder() => slash < 0 ? "" : head[..slash].TrimEnd('\\', '/') is var f ? f[(f.LastIndexOfAny(['\\', '/', ':', '|', '=']) + 1)..] : "";
        // 去掉路径本身，剩下的是路径前面的字。相对路径的第一截里有空格时，前面那截像密码才算
        static string Path(string path)
        {
            if (Regex.Match(path, @"(?:^|[\s|,;=""\[])(?<p>[A-Za-z]:[\\/])") is { Success: true } full) return path[..full.Groups["p"].Index];
            string first = path[..path.IndexOfAny(['\\', '/'])];
            var match = Regex.Match(first, @"^(?<left>.*[|,;=\t""\[])?(?<rest>.*)$");
            return match.Groups["left"].Value + (Regex.Match(match.Groups["rest"].Value, @"^(?<w>[!-~]{3,60}) +\S*$") is { Success: true } word ? word.Groups["w"].Value : "");
        }
        // 编号（1=）和键名（File1=）不算
        static string Left(string text) => !Regex.IsMatch(text, "密码|口令|pass|pwd", RegexOptions.IgnoreCase) && Regex.IsMatch(text, @"^\s*[\w.]{0,40}\s*=\s*$|^\s*\d{0,3}[\s.、|,]*$") ? "" : text.Trim(Separators);
    }

    private void Pair(Patches patches, Dictionary<string, bool> known, bool judge)
    {
        foreach (var group in patches.Of("PAK").GroupBy(p => p.File.Name, StringComparer.OrdinalIgnoreCase))
        {
            bool listed = known.TryGetValue(group.Key, out bool has);
            has |= group.All(p => _wild.Contains("") || _wild.Contains(p.File.Folder[(p.File.Folder.LastIndexOf('/') + 1)..]));
            // 说明书写着：NewopUI.pak 的密码可以是空的
            var state = has ? Secret.Has : _open.Contains(group.Key) ? Secret.NoneNeeded : group.Key.Equals("NewopUI.pak", StringComparison.OrdinalIgnoreCase) ? Secret.MayBeEmpty : listed ? Secret.Empty : Secret.NotListed;
            if (judge) Paks.Add(new(group.Key, group.Count(), state, group.First().Use));
        }
        // 后面没有密码的那几行，密码也许就粘在名字里，名字不往外抄
        var absent = known.Where(k => !_own.Contains(k.Key)).ToList();
        ListedButAbsent.AddRange(absent.Where(k => k.Value && !_glued.Contains(k.Key)).Select(k => k.Key).Order(StringComparer.OrdinalIgnoreCase));
        (Unnamed, Listed) = (absent.Count - ListedButAbsent.Count, known.Count);
        Paks.Sort((a, b) => (a.State == Secret.Has, a.Use, a.Name).CompareTo((b.State == Secret.Has, b.Use, b.Name)));
    }

    public IEnumerable<PakSecret> Locked => Paks.Where(p => p.State is Secret.Empty or Secret.NotListed);

    // ---------- 界面配置 ----------

    private const string PositionWords = @"(?:left|top|right|bottom|width|height|pos_?[xy]|offset_?[xy]|[xywh]|坐标_?[xy]?|横坐标|纵坐标|宽|高)";
    private const string PictureWords = @"(?:\w{0,24}(?:image|img|pic|picture|face|normalindex|downindex|hotindex|imgid)\w{0,24}|图号|图片|图片编号|图库编号)";
    private static readonly Regex Pair2 = new($@"(?<![\w.])[""']?(?<key>{PositionWords}|{PictureWords}|\w{0,24}(?:left|top|width|height|_x|_y|PosX|PosY))[""']?\s*[:=]\s*[""']?(?<value>-?\d{{1,6}})(?![\w.])", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex IsPicture = new($"^{PictureWords}$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex Points = new(@"(?:setPosition|setContentSize|cc\.p|Point|Rect)\s*\(\s*-?\d+(?:\.\d+)?\s*,\s*-?\d+", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private InterfaceFile Look(Inventory all, Entry file)
    {
        if (!all.Real) return new(file, "只有名字", false, 0, 0, [], "没到手，里面看不到");
        if (file.Size == 0) return new(file, "空文件", false, 0, 0, [], "里面什么都没有");
        byte[] head;
        try { using var stream = File.OpenRead(file.Full!); head = new byte[16]; stream.ReadAtLeast(head, 16, false); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return new(file, "打不开", false, 0, 0, [], "没有权限，或者被别的程序占着、拦着"); }
        if (SqliteFile.Is(head)) return Database(file);
        if (head.AsSpan().StartsWith("TPF0"u8)) return Binary(file);
        var text = all.Read(file, file.Path);
        if (text.State == FileState.Normal && !text.Lines.Any(l => l.Contains('\0'))) return Plain(file, text);
        return Binary(file);
    }

    private InterfaceFile Plain(Entry file, TextFile text)
    {
        int positions = 0, pictures = 0;
        string window = "";
        var windows = new List<string>();
        foreach (string line in text.Lines)
        {
            // 每个窗口的名字：[背包]、object BagDlg: TForm、"BagDlg": {
            if (Regex.Match(line, @"^\s*(?:\[(?<n>[^\]]{1,40})\]|object\s+(?<n>\w{1,40})\s*:|[""']?(?<n>[\w一-鿿]{1,40})[""']?\s*[:=]\s*\{|<(?<n>\w{1,40})[\s>])") is { Success: true } name) window = name.Groups["n"].Value;
            bool any = false;
            foreach (Match pair in Pair2.Matches(line))
            {
                bool picture = IsPicture.IsMatch(pair.Groups["key"].Value);
                if (picture) pictures++; else positions++;
                any = true;
                if (Values.Count < 50000) Values.Add(new(file.Path, window, pair.Groups["key"].Value, pair.Groups["value"].Value, picture));
            }
            positions += Points.Count(line);
            if (any && window.Length > 0 && !windows.Contains(window)) windows.Add(window);
        }
        string note = positions + pictures > 0 ? "" : "能打开，但没找到窗口位置和图号";
        return new(file, $"文字（{text.Encoding}）", true, positions, pictures, windows, note);
    }

    private InterfaceFile Database(Entry file)
    {
        try
        {
            var database = new SqliteFile(file.Full!);
            int positions = 0, pictures = 0;
            var windows = new List<string>();
            foreach (var table in database.Tables)
            {
                var use = table.Columns.Select((c, i) => (Name: c, At: i, Picture: IsPicture.IsMatch(c), Position: Regex.IsMatch(c, $@"^(?:{PositionWords}|\w{0,24}(?:left|top|width|height|_x|_y|PosX|PosY))$", RegexOptions.IgnoreCase))).Where(c => c.Picture || c.Position).ToList();
                if (use.Count == 0) continue;
                windows.Add(table.Name);
                int number = 0;
                foreach (var row in database.Rows(table))
                {
                    number++;
                    foreach (var column in use)
                    {
                        if (column.At >= row.Length || !int.TryParse(row[column.At], out _)) continue;
                        if (column.Picture) pictures++; else positions++;
                        if (Values.Count < 50000) Values.Add(new(file.Path, $"{table.Name} 第 {number} 行", column.Name, row[column.At], column.Picture));
                    }
                }
            }
            return new(file, "SQLite 数据库", true, positions, pictures, windows, positions + pictures > 0 ? "" : $"能打开，有 {database.Tables.Count} 张表，但没找到写位置和图号的列");
        }
        catch (Exception error) when (error is UserException or IOException or ArgumentException or IndexOutOfRangeException or OverflowException)
        { return new(file, "SQLite 数据库", false, 0, 0, [], "读不完整：" + (error is UserException ? error.Message : "文件可能坏了")); }
    }

    /// <summary>格式没有公开说明的，只看里面有没有 Left、Top、Image 这些字，不去猜数值。</summary>
    private static InterfaceFile Binary(Entry file)
    {
        try
        {
            using var stream = File.OpenRead(file.Full!);
            var data = new byte[Math.Min(stream.Length, 16 * 1024 * 1024)];
            stream.ReadExactly(data);
            string narrow = Encoding.Latin1.GetString(data), wide = Encoding.Unicode.GetString(data);
            int positions = Count(narrow, @"(Left|Top|Width|Height|PosX|PosY)") + Count(wide, @"(Left|Top|Width|Height|PosX|PosY)"), pictures = Count(narrow, @"(Image|Picture|Face)(Index|ID|No)?") + Count(wide, @"(Image|Picture|Face)(Index|ID|No)?");
            string kind = narrow.StartsWith("TPF0") ? "Delphi 窗口格式" : "没有公开说明的格式";
            return positions > 0
                ? new(file, kind, false, -1, pictures > 0 ? -1 : 0, [], "里面看得到位置的字样，应该写着窗口位置，数值没去读，要用配置器打开看")
                : new(file, kind, false, 0, 0, [], "看不懂，也可能加了密。原样列在这里，要用配置器打开看");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return new(file, "打不开", false, 0, 0, [], "读到一半读不下去"); }

        static int Count(string text, string word) => Regex.Count(text, word);
    }
}
