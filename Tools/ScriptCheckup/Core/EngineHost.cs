// SPDX-License-Identifier: GPL-3.0-only
using System.Collections;
using System.Collections.Concurrent;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirNetwork;
using Server.MirObjects;

namespace ScriptCheckup;

/// <summary>
/// 在工具里起一个没有地图、没有网络的服务端，用引擎自己的代码读脚本。
/// 一条命令认不认、一页里有哪些按钮，全部由引擎回答，这里不抄命令表。
/// 引擎读脚本时会按当前文件夹建空文件，所以全程待在一个临时文件夹里，用完删掉。
/// 引擎内部成员改名时会直接报出缺了哪一个，跑一遍 Tests 就能发现。
/// </summary>
/// <summary>引擎碰到一种 # 段落的反应：认识、报个错跳过、当场停下。</summary>
public enum SectionFate { Fine, Skipped, Stops }

public sealed class EngineHost : IDisposable
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static int _serial;

    private readonly string _home, _previous;
    private readonly MethodInfo _parsePage, _readLines, _origin;
    private readonly FieldInfo _checkSource, _actSource;
    private readonly PropertyInfo _pointNumber, _pointFile;
    private readonly FieldInfo _externalCallbacks, _progressPages;
    private readonly HashSet<string> _literals = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, SectionFate> _badSections = [];
    private readonly Dictionary<string, bool> _known = new(StringComparer.OrdinalIgnoreCase), _tokens = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ItemInfo?> _items = new(StringComparer.OrdinalIgnoreCase);
    private readonly NPCScript _reader;

    internal const string TempPrefix = "脚本体检_";
    public string Home => _home;
    public string Envir => Path.Combine(_home, "Envir");
    public bool HasDatabase { get; private set; }
    public bool HasChineseNames { get; private set; }

    public EngineHost()
    {
        _previous = Environment.CurrentDirectory;
        _home = Path.Combine(Path.GetTempPath(), TempPrefix + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(_home, "Envir", "NPCs"));
        Directory.CreateDirectory(Path.Combine(_home, "Configs"));
        Environment.CurrentDirectory = _home;

        var world = Server.MirEnvir.Envir.Main;
        // 引擎把脚本和数据记在全局里，上一次留下的要清掉
        world.Scripts.Clear();
        world.ItemInfoList.Clear();
        world.MonsterInfoList.Clear();
        world.MapInfoList.Clear();
        world.NPCInfoList.Clear();
        world.CustomCommands.Clear();
        DisplayNames.Load(Path.Combine(_home, "没有"));

        _parsePage = Member(typeof(NPCScript).GetMethod("ParsePage", Any, [typeof(IList<string>), typeof(string), typeof(bool)]), "NPCScript.ParsePage");
        _readLines = Member(typeof(NPCScript).GetMethod("ReadScriptLines", Any, [typeof(string), typeof(bool)]), "NPCScript.ReadScriptLines");
        _checkSource = Member(typeof(NPCChecks).GetField("Source", Any), "NPCChecks.Source");
        _actSource = Member(typeof(NPCActions).GetField("Source", Any), "NPCActions.Source");
        _pointNumber = Member(_actSource.FieldType.GetProperty("Number", Any), "ScriptPoint.Number");
        _pointFile = Member(_actSource.FieldType.GetProperty("File", Any), "ScriptPoint.File");
        _origin = Member(Member(typeof(NPCScript).Assembly.GetType("Server.MirObjects.ScriptLines"), "ScriptLines").GetMethod("Origin", Any), "ScriptLines.Origin");
        _externalCallbacks = Member(typeof(NPCPage).GetField("ExternalCallbacks", Any), "NPCPage.ExternalCallbacks");
        _progressPages = Member(typeof(NPCPage).GetField("ProgressPages", Any), "NPCPage.ProgressPages");
        ReadLiterals(typeof(NPCSegment).Assembly);
        _reader = NPCScript.GetOrAdd(0, "体检_" + ++_serial, NPCScriptType.Normal);
        Drain();
    }

    /// <summary>服务端的配置和汉化表抄进来以后再叫一次，让引擎按用户的设置认变量和名字。</summary>
    public void LoadSettings(string serverFolder)
    {
        ScriptVars.LoadConfig();
        string names = Path.Combine(serverFolder, "Localization", "Chinese");
        if (Directory.Exists(names)) { DisplayNames.Load(names); HasChineseNames = true; }
        _items.Clear();
        Drain();
    }

    private static T Member<T>(T? found, string name) where T : class =>
        found ?? throw new InvalidOperationException($"这一版引擎里找不到 {name}，工具要跟着引擎改，请把这句话发给 Codex");

    /// <summary>编译时打包进来的仓库源文件。</summary>
    public static string Source(string name)
    {
        using var stream = typeof(EngineHost).Assembly.GetManifestResourceStream(name) ?? throw new InvalidOperationException("工具里缺少 " + name);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static List<string> Drain()
    {
        var list = new List<string>();
        while (MessageQueue.Instance.MessageLog.TryDequeue(out string? text)) list.Add(Regex.Replace(text, @"^\[[^\]]*\]:\s*", "").Trim());
        return list;
    }

    private static object? Invoke(MethodInfo method, object? target, params object?[] args)
    {
        try { return method.Invoke(target, args); }
        catch (TargetInvocationException error) when (error.InnerException != null) { throw error.InnerException; }
    }

    // ---------------- 读文件 ----------------

    /// <summary>引擎报的一条错，带位置。</summary>
    public sealed record Complaint(string File, int Number, string Text);

    private static readonly Regex Located = new(@"^脚本报错｜(?<file>[^｜]*)｜第 (?<line>\d+) 行｜[^｜]*｜(?<why>.*)$", RegexOptions.Singleline);

    private static (List<Complaint> Located, List<string> Others) Sort(List<string> messages)
    {
        var located = new List<Complaint>();
        var others = new List<string>();
        foreach (string message in messages)
            if (Located.Match(message) is { Success: true } m) located.Add(new Complaint(m.Groups["file"].Value, int.Parse(m.Groups["line"].Value), m.Groups["why"].Value));
            else others.Add(message);
        return (located, others);
    }

    /// <summary>让引擎读一个文件，#INSERT、#INCLUDE 也由它展开。path 相对临时文件夹。</summary>
    public (List<SourceLine> Lines, List<Complaint> Complaints) Read(string path)
    {
        Drain();
        var rows = (List<string>)Invoke(_readLines, _reader, path, false)!;
        var lines = new List<SourceLine>(rows.Count);
        for (int i = 0; i < rows.Count; i++)
        {
            object point = _origin.Invoke(rows, [i])!;
            lines.Add(new SourceLine(rows[i], ((string)_pointFile.GetValue(point)!).Replace('\\', '/'), (int)_pointNumber.GetValue(point)!));
        }
        return (lines, Sort(Drain()).Located.Select(c => c with { File = c.File.Replace('\\', '/') }).ToList());
    }

    /// <summary>引擎读出来的一页：每一行记了哪些命令，能走去哪些页，报了什么错。行号是在 lines 里从 0 数的位置。</summary>
    public sealed class ParsedPage
    {
        public Dictionary<int, List<(string Type, string[] Params)>> Commands { get; } = [];
        public Dictionary<int, string> Complaints { get; } = [];
        public List<string> Loose { get; } = [];
        public List<string> Targets { get; } = [];
        public int Segments { get; set; }
    }

    private bool? _unknownKept;

    /// <summary>lines[0] 是页名那一行。引擎不认识的 # 段落要先换成空行，否则它会当场出错。</summary>
    public ParsedPage Parse(IReadOnlyList<string> lines)
    {
        Drain();
        // 有的版本认不出的判断也留一条“无效”的，那时候都照没收下算
        bool unknownKept = _unknownKept ??= Rehearse(0, "#IF", "没有这条判断 1", "#ACT", "GIVEGOLD 5").Gold != 5;
        var copy = lines.Select(StayInside).ToList();
        copy.Add("[@体检_到此为止]");
        var page = (NPCPage)Invoke(_parsePage, _reader, copy, copy[0], true)!;
        var result = new ParsedPage { Segments = page.SegmentList.Count };
        foreach (var segment in page.SegmentList)
        {
            foreach (var check in segment.CheckList.Where(c => !unknownKept || c.Type != CheckType.Invalid)) Add(_checkSource.GetValue(check)!, check.Type.ToString(), check.Params);
            foreach (var act in segment.ActList.Concat(segment.ElseActList)) Add(_actSource.GetValue(act)!, act.Type.ToString(), act.Params);
        }
        var (located, others) = Sort(Drain());
        foreach (var complaint in located) result.Complaints[complaint.Number - 1] = Original(Tidy(complaint.Text), complaint.Number <= lines.Count ? lines[complaint.Number - 1] : "");
        result.Loose.AddRange(others);
        result.Targets.AddRange(page.Buttons.Concat((IEnumerable<string>)_externalCallbacks.GetValue(page)!).Concat((IEnumerable<string>)_progressPages.GetValue(page)!));
        return result;

        void Add(object source, string type, List<string> args)
        {
            int index = (int)_pointNumber.GetValue(source)! - 1;
            if (!result.Commands.TryGetValue(index, out var list)) result.Commands.Add(index, list = []);
            list.Add((type, args.ToArray()));
        }
    }

    /// <summary>M2 的机器人定时：开关开没开、有哪几页会跑；写法不对时引擎怎么说。</summary>
    public (bool Enabled, string Problem, List<string> Pages) ReadRobotSchedules()
    {
        string file = Path.Combine(Envir, "Robot_def", "RobotManage.txt");
        var pages = File.ReadLines(file).Select(l => l.Trim().Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries)).Where(p => p.Length > 1 && p[0].Equals("#AutoRun", StringComparison.OrdinalIgnoreCase)).Select(p => $"[{p[^1]}]").ToList();
        try
        {
            var settings = RobotScheduleSettings.Read();
            try { Invoke(Member(typeof(RobotScheduleSettings).GetMethod("ReadRules", Any), "RobotScheduleSettings.ReadRules"), settings); }
            catch (FormatException error)
            {
                // 引擎数行号的时候不算第一行的开关
                int skipped = File.ReadLines(file).FirstOrDefault()?.StartsWith(";!") == true ? 1 : 0;
                return (settings.Enabled, Regex.Replace(error.Message, @"(?<=第 )\d+(?= 行)", m => (int.Parse(m.Value) + skipped).ToString()), pages);
            }
            return (settings.Enabled, "", pages);
        }
        catch (FormatException error) { return (false, error.Message, pages); }
    }

    /// <summary>单独读一行，看引擎收不收、说什么。</summary>
    public (bool Taken, string Message) Probe(string line, bool check)
    {
        Drain();
        var segment = Blank();
        var acts = new List<NPCActions>();
        string inside = StayInside(line);
        try { if (check) segment.ParseCheck(inside); else segment.ParseAct(acts, inside); }
        catch (Exception error) { Drain(); return (false, "引擎读这一行会出错：" + error.Message); }
        return ((check ? segment.CheckList.Count : acts.Count) > 0, Original(string.Join("；", Drain().Select(m => Tidy(Located.Match(m) is { Success: true } l ? l.Groups["why"].Value : m)).Distinct()), line));
    }

    /// <summary>引擎的提示里带着页名和整行原文，报告里已经有了，去掉。</summary>
    private static string Tidy(string message) => Regex.Replace(message, @"（(页面 [^）]*|[^（）]*，页面 [^）]*|)）", "").Trim().TrimEnd('。');

    // ---------------- 不碰外面的文件 ----------------

    private const string Placeholder = "工具占位.txt";
    private static readonly Regex Piece = new("\"[^\"]*\"|[^\\s\"(),\\[\\]]+", RegexOptions.Compiled);

    /// <summary>
    /// 引擎读到名单、存数值这一类命令，会当场把文件和文件夹建出来，临时文件夹只挡得住普通写法。
    /// 写成盘符、斜杠开头，或者用 .. 跳出 Envir 的，交给引擎以前先换成占位的名字。
    /// 没有要换的就原样返回同一个字符串。报告里写的还是用户的原文。
    /// </summary>
    internal static string StayInside(string line) => line.IndexOfAny(['\\', '/', ':']) < 0 || !Piece.Matches(line).Any(m => Leaves(m.Value)) ? line
        : Piece.Replace(line, m => !Leaves(m.Value) ? m.Value : m.Value[0] == '"' ? $"\"{Placeholder}\"" : Placeholder);

    private static bool Leaves(string piece)
    {
        string path = piece.Trim('"').Trim();
        // “/@页”是按钮，不是路径
        if (path is [(>= 'A' and <= 'Z') or (>= 'a' and <= 'z'), ':', ..] or ['\\' or '/', not '@', ..]) return true;
        int depth = 0;
        foreach (string part in path.Split('\\', '/'))
        {
            // Windows 会去掉文件夹名后面的点和空格，“.. ”也是往上跳
            string name = part.Trim();
            if (name.Length == 0 || name == ".") continue;
            if (name.All(c => c is '.' or ' ')) depth--; else depth++;
            // 名单、数值都放在 Envir 下面一层，往上跳一层还在 Envir 里
            if (depth < -1) return true;
        }
        return false;
    }

    private static string Original(string message, string line) => !message.Contains(Placeholder) ? message
        : message.Replace(Placeholder, Piece.Matches(line).Select(m => m.Value).First(Leaves).Trim('"'));

    internal static NPCSegment Blank() => new(new NPCPage("[@体检]"), [], [], [], [], []);

    /// <summary># 开头的一行，引擎读到会怎样。</summary>
    public SectionFate BadSection(string line)
    {
        if (_badSections.TryGetValue(line, out var fate)) return fate;
        Drain();
        try { Invoke(_parsePage, _reader, new List<string> { "[@段落]", StayInside(line), "" }, "[@段落]", true); }
        catch (InvalidDataException) { fate = SectionFate.Stops; }
        catch (Exception) { }
        if (fate == SectionFate.Fine && Drain().Any(m => m.Contains("段落"))) fate = SectionFate.Skipped;
        Drain();
        return _badSections[line] = fate;
    }

    /// <summary>这一类脚本里，没有别的页指过来、引擎也会自己载入的页。</summary>
    public HashSet<string> SelfLoaded(IEnumerable<string> keys, ScriptKind kind)
    {
        string name = "体检_" + ++_serial;
        string path = Path.Combine(Envir, "NPCs", name + ".txt");
        File.WriteAllLines(path, keys.SelectMany(k => new[] { k, "#ACT", "BREAK", "" }));
        var type = kind switch
        {
            ScriptKind.Default => NPCScriptType.AutoPlayer, ScriptKind.Monster => NPCScriptType.AutoMonster,
            ScriptKind.Robot => NPCScriptType.Robot, ScriptKind.Called => NPCScriptType.Called, _ => NPCScriptType.Normal,
        };
        try
        {
            return NPCScript.GetOrAdd(0, name, type).NPCPages.Where(p => p.SegmentList.Count > 0).Select(p => p.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        }
        finally { Drain(); File.Delete(path); }
    }

    /// <summary>整个脚本交给引擎载入，看每一页在它手里有几份。同一页有几份，玩家走到那里就会执行几遍。</summary>
    public Dictionary<string, int> Copies(IEnumerable<string> lines, ScriptKind kind)
    {
        string name = "体检_" + ++_serial;
        string path = Path.Combine(Envir, "NPCs", name + ".txt");
        File.WriteAllLines(path, lines.Select(StayInside));
        try
        {
            return NPCScript.GetOrAdd(0, name, kind == ScriptKind.Default ? NPCScriptType.AutoPlayer : NPCScriptType.Normal).NPCPages
                .GroupBy(p => p.Key, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
        }
        catch (InvalidDataException) { return []; }
        finally { Drain(); File.Delete(path); }
    }

    /// <summary>引擎自己处理的页名，比如 [@BUY]。脚本里不写这一页也能点。</summary>
    public static readonly HashSet<string> BuiltInPages = typeof(NPCScript).GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
        .Where(f => f is { IsLiteral: true, FieldType.Name: "String" }).Select(f => (string)f.GetRawConstantValue()!).Where(v => v.StartsWith("[@"))
        .Append("[@EXIT]").ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>不是页，是货物、材料这些清单的名字，比如 [TRADE]。</summary>
    public static readonly HashSet<string> Sections = typeof(NPCScript).GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
        .Where(f => f is { IsLiteral: true, FieldType.Name: "String" }).Select(f => (string)f.GetRawConstantValue()!).Where(v => v.StartsWith('[') && !v.StartsWith("[@")).ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>按引擎的规则拆一行：引号里的空格不拆。</summary>
    public static string[] Tokens(string line)
    {
        var list = new List<string>();
        var text = new StringBuilder();
        bool quote = false;
        foreach (char c in line)
        {
            if (c == '"') quote = !quote;
            if (quote || c != ' ') { text.Append(c); continue; }
            if (text.Length > 0) list.Add(text.ToString());
            text.Clear();
        }
        if (text.Length > 0) list.Add(text.ToString());
        return list.ToArray();
    }

    // ---------------- 引擎认得哪些词 ----------------

    /// <summary>引擎程序里出现过的所有文字，用来分清“没有这个命令”和“有，但写法不对”。</summary>
    private unsafe void ReadLiterals(Assembly assembly)
    {
        if (!assembly.TryGetRawMetadata(out byte* blob, out int length)) throw new InvalidOperationException("读不到引擎的命令表");
        var reader = new MetadataReader(blob, length);
        for (var handle = MetadataTokens.UserStringHandle(1); !handle.IsNil; handle = reader.GetNextHandle(handle))
        {
            string text = reader.GetUserString(handle);
            if (text.Length is > 1 and < 60) _literals.Add(text);
        }
    }

    public bool HasLiteral(string text) => _literals.Contains(text);

    private static readonly string[] Patterns =
    [
        "", "1", "检查.txt", "= 1", "1 1", "U1 1", "U1 = 1", "T1 1 1", "1 1 1", "1 1 1 1", "[1] 1", "1 1 1 1 1", "@页 1", "1 @页", "1 1 1 1 1 1", "HUMAN 名字 = 1", "1 = 1", "1 1 = 1", "\"字\" System", "\"检查.txt\" 1 1 1",
    ];

    /// <summary>有没有这个命令：名字在引擎程序里出现过，而且换几种参数总有一种能让它有反应。</summary>
    public bool IsCommand(string name, bool check)
    {
        string key = (check ? "?" : "!") + name;
        if (_known.TryGetValue(key, out bool known)) return known;
        if (_literals.Contains(name))
        {
            Directory.CreateDirectory(Path.Combine(Envir, "NameLists"));
            File.WriteAllText(Path.Combine(Envir, "NameLists", "检查.txt"), "");
            known = Patterns.Any(p => Probe((name + " " + p).TrimEnd(), check) is var r && (r.Taken || r.Message.Length > 0));
        }
        return _known[key] = known;
    }

    /// <summary>类是「判」「动」「量」「页」：这一版引擎认不认得这个词。</summary>
    public bool Knows(string kind, string word) => kind switch
    {
        "判" => IsCommand(word, true) && !Misplaced(word, true), "动" => IsCommand(word, false) && !Misplaced(word, false), "量" => SupportsToken("<$" + word + ">") ,
        _ => _pages.TryGetValue(word, out bool known) ? known : _pages[word] = new[] { word, word + "0", word + "1" }.Any(n => SelfLoaded([$"[@{n}]"], ScriptKind.Default).Count > 0),
    };
    /// <summary>[@名字] 引擎不会自己载入，[@名字0]、[@名字1] 会。</summary>
    public bool WantsNumber(string page) => page.Length > 1 && page[0] == '@' && page.Skip(1).All(char.IsAsciiLetter) && SelfLoaded([$"[{page}]"], ScriptKind.Default).Count == 0 && SelfLoaded([$"[{page}0]", $"[{page}1]"], ScriptKind.Default).Count > 0;
    private bool Misplaced(string word, bool check) => Probe(word, check).Message.Contains(check ? "是动作，要写在" : "是判断，要写在");
    private readonly Dictionary<string, bool> _pages = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>和写错的命令名长得最像的那个，差两个字母以内才算。</summary>
    public string? Similar(string name, bool check)
    {
        if (name.Length < 4 || !name.All(c => c is >= 'A' and <= 'Z' or '_' or '.' or >= '0' and <= '9')) return null;
        return _literals.Where(l => Math.Abs(l.Length - name.Length) <= 2 && l.All(c => c is >= 'A' and <= 'Z'))
            .Select(l => (Word: l, Far: Distance(l, name))).Where(x => x.Far <= (name.Length < 7 ? 1 : 2)).OrderBy(x => x.Far)
            .Select(x => x.Word).FirstOrDefault(w => IsCommand(w, check));
    }

    internal static int Distance(string a, string b)
    {
        var row = Enumerable.Range(0, b.Length + 1).ToArray();
        for (int i = 1; i <= a.Length; i++)
        {
            int corner = row[0];
            row[0] = i;
            for (int j = 1; j <= b.Length; j++)
            {
                int next = Math.Min(Math.Min(row[j], row[j - 1]) + 1, corner + (a[i - 1] == b[j - 1] ? 0 : 1));
                corner = row[j];
                row[j] = next;
            }
        }
        return row[^1];
    }

    /// <summary>&lt;$名字&gt; 引擎会不会换成内容。</summary>
    public bool SupportsToken(string token)
    {
        if (_tokens.TryGetValue(token, out bool known)) return known;
        string name = token.Trim('<', '>', '$').Split('(')[0].Trim();
        known = new[] { name, name + "()", "<$" + name + ">", "<$" + name, "$" + name, "<$" + name + "(" }.Any(_literals.Contains);
        if (!known)
            try { known = Blank().ReplaceValue((PlayerObject)null!, token) != token; }
            catch (NullReferenceException) { known = true; }
            catch (Exception) { }
        Drain();
        return _tokens[token] = known;
    }

    // ---------------- 物品、怪物、地图 ----------------

    /// <summary>只读打开 Server.MirDB：先抄一份到临时文件夹。读不了返回原因。</summary>
    public string? LoadDatabase(string database)
    {
        string copy = Path.Combine(_home, "数据库副本.MirDB");
        try
        {
            if (TextFile.Bytes(database) is not { } bytes) return "文件正被别的程序占着，或者没有权限";
            File.WriteAllBytes(copy, bytes);
            bool loaded = (bool)Invoke(Member(typeof(Envir).GetMethod("LoadMergeDatabase", Any), "Envir.LoadMergeDatabase"), Server.MirEnvir.Envir.Main, copy)!;
            string why = string.Join("；", Drain());
            HasDatabase = loaded && Server.MirEnvir.Envir.Main.ItemInfoList.Count > 0;
            return HasDatabase ? null : why.Length > 0 ? why : "里面没有物品";
        }
        catch (Exception error) { Drain(); return error.Message; }
        finally { File.Delete(copy); _items.Clear(); }
    }

    public int ItemCount => Server.MirEnvir.Envir.Main.ItemInfoList.Count;
    public ItemInfo? Item(string name)
    {
        if (_items.TryGetValue(name, out var info)) return info;
        return _items[name] = (ItemInfo?)Invoke(Member(typeof(Envir).GetMethod("GetItemInfo", Any, [typeof(string), typeof(int).MakeByRefType(), typeof(bool)]), "Envir.GetItemInfo"), Server.MirEnvir.Envir.Main, name, 0, true);
    }
    /// <summary>同一件东西，不管写的是库里的名字还是中文名。</summary>
    public bool SameItem(string a, string b)
    {
        a = a.Trim('"').Replace(" ", ""); b = b.Trim('"').Replace(" ", "");
        return a.Equals(b, StringComparison.OrdinalIgnoreCase) || HasDatabase && Item(a) is { } x && Item(b) is { } y && x == y;
    }
    public bool HasMonster(string name) => Server.MirEnvir.Envir.Main.GetMonsterInfo(name) != null;
    public bool HasMap(string name) => Server.MirEnvir.Envir.Main.MapInfoList.Any(m => m.FileName.Equals(name, StringComparison.OrdinalIgnoreCase));
    public MapInfo? MapByTitle(string title) => Server.MirEnvir.Envir.Main.MapInfoList.FirstOrDefault(m =>
        m.Title.Equals(title, StringComparison.OrdinalIgnoreCase) || DisplayNames.Map(m.FileName, m.Title).Equals(title, StringComparison.OrdinalIgnoreCase));
    public MonsterInfo? MonsterByChineseName(string name) => Server.MirEnvir.Envir.Main.MonsterInfoList.FirstOrDefault(m => m.MatchesGameName(name, StringComparison.Ordinal));
    private static readonly Lazy<Dictionary<string, string>> SkillNames = new(() => Source("Magics.txt").Split('\n').Select(l => l.TrimEnd('\r').Split('\t')).Where(p => p.Length == 2)
        .GroupBy(p => p[1]).ToDictionary(g => g.Key, g => g.First()[0].Replace(" ", "")));
    /// <summary>中文技能名换成脚本里要写的英文名。</summary>
    public static string? SkillByChineseName(string name) => SkillNames.Value.TryGetValue(name, out string? english) && Enum.TryParse<Spell>(english, true, out _) ? english : null;
    public IEnumerable<string> NpcFiles => Server.MirEnvir.Envir.Main.NPCInfoList.Select(n => n.FileName);

    // ---------------- 没有玩家的脚本 ----------------

    private static readonly Lazy<(HashSet<string> Robot, HashSet<string> Monster)> Lonely = new(() =>
    {
        string source = Source("NPCSegment.cs");
        HashSet<string> Cases(string start, string next)
        {
            int from = source.IndexOf(start, StringComparison.Ordinal);
            int to = from < 0 ? -1 : source.IndexOf(next, from + start.Length, StringComparison.Ordinal);
            if (to < 0) throw new InvalidOperationException("引擎的脚本执行代码改了写法，工具要跟着改：" + start);
            return Regex.Matches(source[from..to], @"case\s+ActionType\.(\w+)").Select(m => m.Groups[1].Value).ToHashSet();
        }
        return (Cases("void Act(IList<NPCActions> acts)", "void Act(IList<NPCActions> acts,"), Cases("void Act(IList<NPCActions> acts, MonsterObject", "void Success("));
    });

    /// <summary>机器人和怪物脚本里没有玩家，引擎只执行一小部分动作，别的一声不吭地跳过。</summary>
    public static bool RunsWithoutPlayer(string type, ScriptKind kind) => (kind == ScriptKind.Robot ? Lonely.Value.Robot : Lonely.Value.Monster).Contains(type);

    // ---------------- 演练 ----------------

    private PlayerObject? _dummy;

    /// <summary>让一个假玩家点一次这一页，看引擎现在到底怎么做。只用来确认规则说的毛病还在不在，不跑用户的脚本。</summary>
    public (uint Gold, string? Crash) Rehearse(uint gold, params string[] body)
    {
        var player = _dummy ??= MakeDummy();
        player.Account.Gold = gold;
        try
        {
            var page = (NPCPage)Invoke(_parsePage, _reader, new List<string>(["[@演练]", .. body.Select(StayInside), ""]), "[@演练]", true)!;
            foreach (var segment in page.SegmentList)
            {
                if (page.BreakFromSegments) break;
                segment.Check(player);
            }
            return (player.Account.Gold, null);
        }
        catch (Exception error) { return (player.Account.Gold, error.GetType().Name); }
        finally { Drain(); }
    }

    /// <summary>让假玩家连点几次，看金币和元宝剩多少。测试里用来核对规则说得对不对。</summary>
    internal NPCPage Prepare(IReadOnlyList<string> body) => (NPCPage)Invoke(_parsePage, _reader, new List<string>(["[@演练]", .. body.Select(StayInside), ""]), "[@演练]", true)!;
    internal (uint Gold, uint Credit) Rehearse(NPCPage page, uint gold, uint credit, int times, bool fresh = true)
    {
        var player = _dummy ??= MakeDummy();
        (player.Account.Gold, player.Account.Credit) = (gold, credit);
        if (fresh) Array.Clear(player.Info.Flags);
        for (int n = 0; n < times; n++)
        {
            page.BreakFromSegments = false;
            foreach (var segment in page.SegmentList)
            {
                segment.Check(player);
                if (page.BreakFromSegments) break;
            }
        }
        Drain();
        return (player.Account.Gold, player.Account.Credit);
    }

    /// <summary>最后一段写了 BREAK 的页，整页点一次，看记号还在不在。没跑起来就当它还在。</summary>
    internal bool BreakLeaks()
    {
        string name = "体检_" + ++_serial;
        string path = Path.Combine(Envir, "NPCs", name + ".txt");
        File.WriteAllLines(path, ["[@MAIN]", "#ACT", "GIVEGOLD 5", "BREAK"]);
        var player = _dummy ??= MakeDummy();
        player.Account.Gold = 0;
        try
        {
            var script = NPCScript.GetOrAdd(0, name, NPCScriptType.Normal);
            // 假玩家没有画面，回话那一步可能走不完，不影响看记号
            try { script.Call(player, 0, "[@MAIN]"); } catch (Exception) { }
            return player.Account.Gold != 5 || script.NPCPages.Any(p => p.BreakFromSegments);
        }
        finally { Drain(); File.Delete(path); }
    }

    internal bool HourMatchesEveryMinute()
    {
        try
        {
            Robot.Clear();
            Robot.AddRobot("[@_TIME(#,#,12,#,#)]");
            return ((List<Robot>)Member(typeof(Robot).GetField("Robots", Any), "Robot.Robots").GetValue(null)!).Any(r => r.Minute == null);
        }
        finally { Robot.Clear(); Drain(); }
    }

    private static PlayerObject MakeDummy()
    {
        var connection = (MirConnection)RuntimeHelpers.GetUninitializedObject(typeof(MirConnection));
        Set(connection, "_sendList", new ConcurrentQueue<Packet>());
        Set(connection, "SentItemInfo", new List<ItemInfo>());
        connection.Observers = [];
        connection.Account = new AccountInfo();
        var player = new PlayerObject();
        Set(player, "Info", new CharacterInfo { Name = "体检假人", Level = 1 });
        Set(player, "Connection", connection);
        Set(player, "Account", connection.Account);
        connection.Player = player;
        player.CurrentMap = new Map(new MapInfo { FileName = "体检", Title = "体检" });
        player.Stats = new Stats();
        player.Info.Mount = new MountInfo(player);
        return player;
    }

    private static void Set(object target, string name, object value)
    {
        for (var type = target.GetType(); type != null; type = type.BaseType)
        {
            if (type.GetField(name, Any | BindingFlags.DeclaredOnly) is { } field) { field.SetValue(target, value); return; }
            if (type.GetProperty(name, Any | BindingFlags.DeclaredOnly) is { CanWrite: true } property) { property.SetValue(target, value); return; }
        }
        Member<object>(null, $"{target.GetType().Name}.{name}");
    }

    public void Dispose()
    {
        Environment.CurrentDirectory = _previous;
        try { Directory.Delete(_home, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
