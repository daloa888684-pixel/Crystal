using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Text.RegularExpressions;
using Server;
using Server.MirEnvir;
using Server.MirObjects;

namespace GomImportCheck;

/// <summary>引擎自己的脚本解析器对一行脚本的反应。</summary>
public enum Verdict
{
    /// <summary>认得，没有意见。</summary>
    Ok,
    /// <summary>认得，但提示有问题（参数不对、缺东西）。</summary>
    Complained,
    /// <summary>有这个命令名，但这种写法被悄悄丢掉。</summary>
    WrongUsage,
    /// <summary>引擎里没有这个命令。</summary>
    Unknown,
}

/// <param name="WithoutPlayer">没有玩家在场（机器人定时）也能执行。</param>
public readonly record struct ProbeResult(Verdict Verdict, string Message, bool WithoutPlayer = false);

/// <summary>
/// 直接调用引擎的 NPCSegment.ParseCheck / ParseAct 来判断支不支持，不手抄命令表。
/// 引擎加了命令，重新编译这个工具就跟着准。引擎会按当前目录读写配置，所以全程在一个临时目录里跑，用完删掉。
/// </summary>
public sealed class Engine : IDisposable
{
    private readonly string _sandbox, _previous;
    private readonly HashSet<string> _literals = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(bool, string), bool> _known = new();
    private readonly Dictionary<(bool, string), ProbeResult> _cache = new();
    private readonly Dictionary<string, bool> _pages = new(StringComparer.OrdinalIgnoreCase);
    private int _pageFile;
    private string[] _lastTypes = [];

    public string Sandbox => _sandbox;
    public string EnvirFolder => Path.Combine(_sandbox, "Envir");

    public Engine()
    {
        _previous = Environment.CurrentDirectory;
        _sandbox = Path.Combine(Path.GetTempPath(), "GomImportCheck_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(_sandbox, "Envir", "NPCs"));
        Directory.CreateDirectory(Path.Combine(_sandbox, "Configs"));
        Environment.CurrentDirectory = _sandbox;
        // 引擎把脚本和数据记在全局里，上一次扫描留下的要清掉
        Envir.Main.Scripts.Clear();
        Envir.Main.ItemInfoList.Clear();
        Envir.Main.MonsterInfoList.Clear();
        ReadLiterals(typeof(NPCSegment).Assembly);
        ScriptVars.LoadConfig();
        (_actsWithoutPlayer, _checksWithoutPlayer) = ReadRobotSupport();
        Drain();
    }

    /// <summary>编译时打包进来的仓库源文件。</summary>
    public static string Source(string name)
    {
        using var stream = typeof(Engine).Assembly.GetManifestResourceStream(name) ?? throw new InvalidOperationException("工具里缺少 " + name);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private readonly HashSet<string> _actsWithoutPlayer, _checksWithoutPlayer;

    /// <summary>机器人定时脚本没有玩家，只能走引擎里不带玩家的那两个函数，所以看那两个函数处理了哪些命令。</summary>
    private static (HashSet<string>, HashSet<string>) ReadRobotSupport()
    {
        string source = Source("NPCSegment.cs");
        HashSet<string> Cases(string start, string next, string type)
        {
            int from = source.IndexOf(start, StringComparison.Ordinal);
            int to = from < 0 ? -1 : source.IndexOf(next, from + start.Length, StringComparison.Ordinal);
            if (to < 0) throw new InvalidOperationException("引擎的脚本执行代码改了写法，要更新这个工具：" + start);
            return Regex.Matches(source[from..to], @"case\s+" + type + @"\.(\w+)").Select(m => m.Groups[1].Value).ToHashSet();
        }
        return (Cases("void Act(IList<NPCActions> acts)", "void Act(IList<NPCActions> acts,", "ActionType"), Cases("bool Check()", "bool Check(", "CheckType"));
    }

    /// <summary>&lt;$名字&gt; 引擎会不会换成内容。</summary>
    public bool SupportsToken(string token)
    {
        string name = token.Trim('<', '>', '$').Split('(')[0].Trim();
        if (_tokens.TryGetValue(token, out bool known)) return known;
        known = _literals.Contains(name) || _literals.Contains("<$" + name + ">") || _literals.Contains("$" + name);
        if (!known)
        {
            var none = new List<string>();
            var segment = new NPCSegment(new NPCPage("[@检查]"), none, none, none, none, none);
            try { known = segment.ReplaceValue((PlayerObject)null!, token) != token; }
            catch (NullReferenceException) { }
        }
        Drain();
        return _tokens[token] = known;
    }
    private readonly Dictionary<string, bool> _tokens = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>把版本里的物品、怪物告诉引擎，载入改好的脚本和爆率时才查得到名字。</summary>
    public void AddNames(IEnumerable<string> items, IEnumerable<string> monsters)
    {
        int index = Envir.Main.ItemInfoList.Count;
        foreach (string name in items) Envir.Main.ItemInfoList.Add(new ItemInfo { Index = ++index, Name = name });
        index = Envir.Main.MonsterInfoList.Count;
        foreach (string name in monsters) Envir.Main.MonsterInfoList.Add(new Server.MirDatabase.MonsterInfo { Index = ++index, Name = name });
    }

    /// <summary>让引擎自己读一行爆率，看收不收。</summary>
    public bool ReadsDrop(string line)
    {
        try { return Server.MirDatabase.DropInfo.FromLine(line) != null; }
        catch (Exception error) when (error is ArgumentException or FormatException) { return false; }
        finally { Drain(); }
    }

    /// <summary>用引擎自己的规则检查临时目录里的机器人定时文件，没问题返回空。</summary>
    public string CheckRobots()
    {
        try { RobotScheduleSettings.Read().Save(); return ""; }
        catch (Exception error) when (error is FormatException or InvalidDataException or IOException) { return error.Message; }
    }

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
    public IReadOnlyCollection<string> Literals => _literals;

    private static List<string> Drain()
    {
        var list = new List<string>();
        while (MessageQueue.Instance.MessageLog.TryDequeue(out string? text))
            list.Add(Regex.Replace(text, @"^\[[^\]]*\]: ", "").Trim());
        return list;
    }

    private (bool Added, List<string> Messages) Run(string line, bool check)
    {
        // 名单文件的反斜杠只有 Windows 认；在 Linux 上跑测试时换一下
        if (Path.DirectorySeparatorChar == '/' && line.Contains(".txt", StringComparison.OrdinalIgnoreCase)) line = line.Replace('\\', '/');
        _lastTypes = [];
        Drain();
        var none = new List<string>();
        var segment = new NPCSegment(new NPCPage("[@检查]"), none, none, none, none, none);
        try
        {
            if (check)
            {
                segment.ParseCheck(line);
                _lastTypes = segment.CheckList.Select(c => c.Type.ToString()).ToArray();
                return (segment.CheckList.Count > 0, Drain());
            }
            var acts = new List<NPCActions>();
            segment.ParseAct(acts, line);
            _lastTypes = acts.Select(a => a.Type.ToString()).ToArray();
            return (acts.Count > 0, Drain());
        }
        catch (Exception error)
        {
            var messages = Drain();
            messages.Add("引擎读这一行会出错：" + error.Message);
            return (false, messages);
        }
    }

    /// <summary>名单类命令要文件存在才收，先在临时目录里放个空文件。</summary>
    private void PrepareLists(string line)
    {
        foreach (Match m in Regex.Matches(line, @"[^\s""\[\]<>|*?:]+\.txt", RegexOptions.IgnoreCase))
        {
            string name = m.Value.Replace('\\', '/').TrimStart('.', '/');
            if (name.Contains("..")) continue;
            foreach (string root in new[] { "Envir", "Envir/NameLists" })
            {
                string path = Path.Combine(_sandbox, root, name);
                if (File.Exists(path)) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, "");
            }
        }
    }

    public ProbeResult Probe(string line, bool check)
    {
        line = line.Trim();
        if (_cache.TryGetValue((check, line), out var cached)) return cached;
        PrepareLists(line);
        var (added, messages) = Run(line, check);
        bool alone = _lastTypes.Length > 0 && _lastTypes.All((check ? _checksWithoutPlayer : _actsWithoutPlayer).Contains);
        string text = messages.Count == 0 ? "" : string.Join("；", messages);
        string name = Regex.Split(line, @"\s+")[0];
        ProbeResult result =
            messages.Count > 0 ? new(Verdict.Complained, text) :
            added ? new(Verdict.Ok, "", alone) :
            IsKnown(name, check) ? new(Verdict.WrongUsage, "") : new(Verdict.Unknown, "");
        return _cache[(check, line)] = result;
    }

    /// <summary>引擎有没有这个命令：名字在引擎程序里出现过，而且换几种参数总有一种能让解析器有反应。</summary>
    public bool IsKnown(string name, bool check)
    {
        name = name.ToUpperInvariant();
        if (_known.TryGetValue((check, name), out bool known)) return known;
        known = false;
        PrepareLists("检查.txt");
        if (_literals.Contains(name) || _literals.Contains(name.TrimStart('#')))
            foreach (string args in ArgumentPatterns)
            {
                var (added, messages) = Run((name + " " + args).Trim(), check);
                if (!added && messages.Count == 0) continue;
                known = true;
                break;
            }
        return _known[(check, name)] = known;
    }

    private static readonly string[] ArgumentPatterns =
    [
        "", "1", "检查.txt", "= 1", "1 1", "U1 1", "U1 = 1", "T1 1 1", "1 1 1", "1 1 1 1", "[1] 1", "1 1 1 1 1", "@页 1", "1 @页", "1 1 1 1 1 1", "HUMAN 名字 = 1", "1 = 1", "1 1 = 1",
    ];

    /// <summary>触发页面：写进全局脚本后，没有别的页面引用它，引擎也会自己载入的，就是引擎认得的触发。</summary>
    public bool AutoLoadsPage(string page)
    {
        page = page.Trim();
        if (_pages.TryGetValue(page, out bool known)) return known;
        string name = "probe" + ++_pageFile;
        string path = Path.Combine(_sandbox, "Envir", "NPCs", name + ".txt");
        File.WriteAllText(path, $"[@Main]\n#ACT\nBREAK\n\n{page}\n#ACT\nBREAK\n");
        try
        {
            var script = NPCScript.GetOrAdd(0, name, NPCScriptType.AutoPlayer);
            known = script.NPCPages.Any(p => p.Key.Equals(page, StringComparison.OrdinalIgnoreCase) && p.SegmentList.Count > 0);
        }
        catch { known = false; }
        Drain();
        File.Delete(path);
        return _pages[page] = known;
    }

    /// <summary>用引擎真正载入一个脚本文件（路径相对临时目录的 Envir\NPCs，不带 .txt），返回引擎的全部意见。</summary>
    public (int Pages, List<string> Messages) Load(string name, bool global)
    {
        Drain();
        try
        {
            var script = NPCScript.GetOrAdd(0, name, global ? NPCScriptType.AutoPlayer : NPCScriptType.Normal);
            var messages = Drain();
            return (script.NPCPages.Count(p => p.SegmentList.Count > 0), messages);
        }
        catch (Exception error)
        {
            var messages = Drain();
            messages.Add("整个脚本载入失败：" + error.Message);
            return (0, messages);
        }
    }

    public void Dispose()
    {
        Environment.CurrentDirectory = _previous;
        try { Directory.Delete(_sandbox, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
