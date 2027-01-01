using System.Text;
using System.Text.RegularExpressions;
using GomImportCheck;

namespace ArrivalCheck;

public enum Secret { Has, Empty, NotListed, MayBeEmpty }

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
            else if (Known.IsMatch(file.Name) || InFolder.IsMatch(file.Folder) && Texts.Contains(file.Ext)) { if (Interface.Count < 400) Interface.Add(Look(all, file)); }
        }
        HasPakTxt = all.Named(@"^paks?\.txt$").Any();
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

    private static readonly Regex PakName = new(@"(?<file>[^|\t,;=*?""<>\[\]]*\*\.pak|[^|\t,;=*?""<>\[\]]*?\.pak)(?![a-z0-9])", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex Strict = new(@"\.pak""?\s*[|,=\t]\s*[!-~]+\s*$|^\s*\[[^\]]+\.pak\]", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private bool _all;
    private static readonly char[] Separators = ['|', ',', ';', '=', ':', '：', '，', ' ', '\t', '\u3000', '"', '\'', ']', '['];

    /// <param name="sure">true：名字就叫 pak.txt 这类，里面的每一行都当密码表看。false：别的设置文件，要写得像“文件|密码”才算，免得把补丁说明当成密码。</param>
    private void ReadSecrets(Inventory all, Entry file, Dictionary<string, bool> known, Secrets secrets, bool sure)
    {
        if (!all.Real) { SecretFiles.Add((file, "清单里有这个文件，里面写没写要看截图", true)); return; }
        var text = TextFile.Read(file.Full!, file.Path);
        if (text.State != FileState.Normal) { if (sure) SecretFiles.Add((file, "在，但是打开看不懂，可能加了密", false)); return; }
        int lines = 0, with = 0, other = 0;
        string section = "";
        foreach (string raw in text.Lines)
        {
            string line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("//")) continue;
            if (line[0] == '[') section = "";
            if (Regex.Match(line, @"^[^=]*(?:密码|pass(?:word|wd)?|pwd)[^=]*=\s*(?<v>.*)$", RegexOptions.IgnoreCase) is { Success: true } setting && !PakName.IsMatch(line))
            {
                string value = setting.Groups["v"].Value.Trim();
                secrets.Saw(value);
                if (section.Length > 0 && value.Length > 0 && !known.GetValueOrDefault(section)) { known[section] = true; with++; }
                continue;
            }
            if (PakName.Match(line) is not { Success: true } hit) { other++; continue; }
            if (!sure && !Strict.IsMatch(line)) continue;
            lines++;
            string name = Base(hit.Groups["file"].Value), after = line[(hit.Index + hit.Length)..].Trim(Separators), before = line[..hit.Index].Trim(Separators);
            // 前面只是个编号或者键名（1=Data\x.pak）的不算密码
            string password = after.Length > 0 ? after : Regex.IsMatch(line[..hit.Index], @"=\s*$") || Regex.IsMatch(before, @"^\d{0,3}$") ? "" : before;
            if (password.Length > 0) { secrets.Saw(password); with++; }
            // D:\客户端\Data\*.pak|密码：一个密码管全部
            if (name == "*.pak") { if (password.Length > 0) _all = true; continue; }
            known[name] = known.GetValueOrDefault(name) || password.Length > 0;
            if (line[0] == '[') section = name;
        }
        if (!sure) { if (lines > 0) SecretFiles.Add((file, $"写着 {lines} 个 PAK，{with} 个有密码", with > 0)); return; }
        SecretFiles.Add((file, lines == 0
            ? other == 0 ? "在，但是空的。有的登录器一运行就会把它清空，找卖家再要一份" : $"在，有 {other} 行，但没有一行认得出是 PAK 和密码"
            : $"写着 {lines} 个 PAK，{with} 个有密码" + (other > 0 ? $"，另外 {other} 行认不出" : ""), with > 0));
    }

    private static string Base(string path) => Regex.Replace(path.Trim(Separators), @"^.*[\\/]", "").Trim();

    private void Pair(Patches patches, Dictionary<string, bool> known, bool judge)
    {
        foreach (var group in patches.Of("PAK").GroupBy(p => p.File.Name, StringComparer.OrdinalIgnoreCase))
        {
            bool listed = known.TryGetValue(group.Key, out bool has);
            has |= _all;
            // 说明书写着：NewopUI.pak 的密码可以是空的
            var state = has ? Secret.Has : group.Key.Equals("NewopUI.pak", StringComparison.OrdinalIgnoreCase) ? Secret.MayBeEmpty : listed ? Secret.Empty : Secret.NotListed;
            if (judge) Paks.Add(new(group.Key, group.Count(), state, group.First().Use));
        }
        var own = patches.Of("PAK").Select(p => p.File.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        ListedButAbsent.AddRange(known.Keys.Where(k => !own.Contains(k)).Order(StringComparer.OrdinalIgnoreCase));
        Paks.Sort((a, b) => (a.State == Secret.Has, a.Use, a.Name).CompareTo((b.State == Secret.Has, b.Use, b.Name)));
    }

    public IEnumerable<PakSecret> Locked => Paks.Where(p => p.State is Secret.Empty or Secret.NotListed);

    // ---------- 界面配置 ----------

    private const string PositionWords = @"(?:left|top|right|bottom|width|height|pos_?[xy]|offset_?[xy]|[xywh]|坐标_?[xy]?|横坐标|纵坐标|宽|高)";
    private const string PictureWords = @"(?:\w*(?:image|img|pic|picture|face|normalindex|downindex|hotindex|imgid)\w*|图号|图片|图片编号|图库编号)";
    private static readonly Regex Pair2 = new($@"(?<![\w.])[""']?(?<key>{PositionWords}|{PictureWords}|\w*(?:left|top|width|height|_x|_y|PosX|PosY))[""']?\s*[:=]\s*[""']?(?<value>-?\d{{1,6}})(?![\w.])", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex IsPicture = new($"^{PictureWords}$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex Points = new(@"(?:setPosition|setContentSize|cc\.p|Point|Rect)\s*\(\s*-?\d+(?:\.\d+)?\s*,\s*-?\d+", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private InterfaceFile Look(Inventory all, Entry file)
    {
        if (!all.Real) return new(file, "只有名字", false, 0, 0, [], "没到手，里面看不到");
        if (file.Size == 0) return new(file, "空文件", false, 0, 0, [], "里面什么都没有");
        byte[] head;
        try { using var stream = File.OpenRead(file.Full!); head = new byte[16]; stream.ReadAtLeast(head, 16, false); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return new(file, "打不开", false, 0, 0, [], error.Message); }
        if (SqliteFile.Is(head)) return Database(file);
        if (head.AsSpan().StartsWith("TPF0"u8)) return Binary(file);
        var text = TextFile.Read(file.Full!, file.Path);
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
                var use = table.Columns.Select((c, i) => (Name: c, At: i, Picture: IsPicture.IsMatch(c), Position: Regex.IsMatch(c, $@"^(?:{PositionWords}|\w*(?:left|top|width|height|_x|_y|PosX|PosY))$", RegexOptions.IgnoreCase))).Where(c => c.Picture || c.Position).ToList();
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
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return new(file, "打不开", false, 0, 0, [], error.Message); }

        static int Count(string text, string word) => Regex.Count(text, word);
    }
}
