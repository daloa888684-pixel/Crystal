// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Concurrent;
using System.Collections;
using System.Drawing;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirNetwork;
using Server.MirObjects;
using PatchConverter;

namespace UiEditor;

/// <summary>引擎读出来的一条动作。Line 是在文件里的行号，从 0 数。</summary>
public sealed record EngineAction(int Line, string[] Tokens, bool Conditional, bool Else)
{
    /// <summary>同一段 #ACT（或 #ELSEACT）里的动作才可以互换先后。</summary>
    public bool SameBlock(EngineAction other) => ReferenceEquals(Segment, other.Segment) && Else == other.Else;

    internal NPCSegment Segment { get; init; } = null!;
    internal NPCActions Source { get; init; } = null!;
    internal bool IsVariable { get; init; }
    public string Command => Tokens[0].ToUpperInvariant();
}

public sealed record EnginePage(int Line, string Key, List<EngineAction> Actions)
{
    internal NPCPage Source { get; init; } = null!;
}

/// <summary>
/// 在工具里起一个没有地图、没有网络的服务端，用引擎自己的代码读脚本、跑界面命令。
/// 这里不写任何界面规则；命令收不收、发给客户端什么，全部由引擎回答。
/// 引擎内部成员改名时这里会直接报出缺了哪一个，跑一遍 Tests 就能发现。
/// </summary>
public sealed class EngineHost
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private const uint NpcId = 900001;

    private static readonly Lazy<EngineHost> Shared = new(() => new EngineHost());
    public static EngineHost Instance => Shared.Value;

    private readonly NPCScript _defaultScript, _npcScript;
    private readonly PlayerObject _player;
    private readonly ConcurrentQueue<Packet> _sent = new();
    private readonly MethodInfo _parsePage, _act, _resetUi;
    private readonly FieldInfo _source, _extraActions;
    private readonly PropertyInfo _pointNumber;
    private readonly Dictionary<string, (int Min, int Max)> _arity = new(StringComparer.OrdinalIgnoreCase);
    private readonly ItemInfo _placeholderItem = new() { Name = "工具占位物品" };
    private readonly NPCPage _nullPage = new("[@工具]");
    private readonly NPCSegment _segment;
    private readonly Dictionary<string, bool> _badSections = [];
    private static readonly string _home = Path.Combine(Path.GetTempPath(), "雄哥界面编辑器", Environment.ProcessId.ToString());

    /// <summary>选文件的窗口会把当前文件夹换走。每次调引擎前换回来，不然名单一类的命令会在别人的服务端里建文件。</summary>
    private static void GoHome()
    {
        if (Environment.CurrentDirectory != _home) Environment.CurrentDirectory = _home;
    }

    /// <summary>引擎认识的 UI 命令，和每条命令要几段（连命令名在内）。</summary>
    public IReadOnlyDictionary<string, (int Min, int Max)> UiCommands => _arity;

    private EngineHost()
    {
        // 引擎用相对路径找 Envir、Configs。换到一个空文件夹，保证不会碰到用户的服务端。
        Directory.CreateDirectory(Path.Combine(_home, "Envir", "NPCs"));
        GoHome();

        var world = Envir.Main;
        _parsePage = Member(typeof(NPCScript).GetMethod("ParsePage", Any, [typeof(IList<string>), typeof(string), typeof(bool)]), "NPCScript.ParsePage");
        _act = Member(typeof(NPCSegment).GetMethod("Act", Any, [typeof(IList<NPCActions>), typeof(PlayerObject), typeof(bool).MakeByRefType()]), "NPCSegment.Act");
        _source = Member(typeof(NPCActions).GetField("Source", Any), "NPCActions.Source");
        _pointNumber = Member(_source.FieldType.GetProperty("Number", Any), "ScriptPoint.Number");
        _extraActions = Member(typeof(NPCSegment).GetField("PlayerActions", Any), "NPCSegment.PlayerActions");
        var runtime = Member(typeof(Envir).Assembly.GetType("Server.MirEnvir.ScriptUiRuntime"), "ScriptUiRuntime");
        _resetUi = Member(runtime.GetMethod("Reset", Any), "ScriptUiRuntime.Reset");

        foreach (DictionaryEntry entry in (IDictionary)_extraActions.GetValue(null)!)
            if (((string)entry.Key).StartsWith("UI", StringComparison.OrdinalIgnoreCase))
                _arity.Add((string)entry.Key, ((int, int))entry.Value!);

        world.ItemInfoList.Add(_placeholderItem);
        _defaultScript = NPCScript.GetOrAdd(NpcId + 1, "工具默认脚本", NPCScriptType.AutoPlayer);
        _npcScript = NPCScript.GetOrAdd(NpcId, "工具脚本", NPCScriptType.Normal);
        world.DefaultNPC = _defaultScript;

        var map = new Map(new MapInfo { FileName = "工具", Title = "工具" });
        var npc = (NPCObject)RuntimeHelpers.GetUninitializedObject(typeof(NPCObject));
        npc.Info = new NPCInfo { Name = "工具" };
        npc.CurrentMap = map;
        npc.Node = new LinkedListNode<MapObject>(npc);
        Set(npc, "ObjectID", NpcId);
        world.NPCs.Add(npc);

        var connection = (MirConnection)RuntimeHelpers.GetUninitializedObject(typeof(MirConnection));
        Set(connection, "_sendList", _sent);
        Set(connection, "<ScriptUiVersion>k__BackingField", byte.MaxValue);
        connection.Observers = [];
        connection.Account = new AccountInfo();

        _player = new PlayerObject();
        Set(_player, "Info", new CharacterInfo { Name = "玩家名字", Level = 60 });
        Set(_player, "Connection", connection);
        Set(_player, "Account", connection.Account);
        connection.Player = _player;
        _player.CurrentMap = map;
        _player.Stats = new Stats();
        _segment = new NPCSegment(_nullPage, [], [], [], [], []);
        Drain();
    }

    private static T Member<T>(T? found, string name) where T : class =>
        found ?? throw new InvalidOperationException($"这一版引擎里找不到 {name}，工具要跟着引擎重新编译，请把这句话发给 Codex");

    private static void Set(object target, string name, object value)
    {
        for (var type = target.GetType(); type != null; type = type.BaseType)
        {
            if (type.GetField(name, Any | BindingFlags.DeclaredOnly) is { } field) { field.SetValue(target, value); return; }
            if (type.GetProperty(name, Any | BindingFlags.DeclaredOnly) is { CanWrite: true } property) { property.SetValue(target, value); return; }
        }
        Member<object>(null, $"{target.GetType().Name}.{name}");
    }

    private static List<string> Drain()
    {
        var result = new List<string>();
        while (MessageQueue.Instance.MessageLog.TryDequeue(out var line)) result.Add(line.Trim());
        return result;
    }

    // ---------------- 读脚本 ----------------

    /// <summary>
    /// 用引擎的 ParsePage 逐页读，只读 wanted 认可的页，别的页只登记名字。
    /// lines 是整份文件，引用别的文件的行由调用方先换成空行。otherPages 是别的文件里有的页，按钮可以指过去。
    /// </summary>
    public List<EnginePage> Read(IReadOnlyList<string> lines, bool defaultNpc, Func<int, bool> wanted, IEnumerable<string> otherPages)
    {
        var script = defaultNpc ? _defaultScript : _npcScript;
        var copy = lines.Select(StayInside).ToList();
        var pages = new List<EnginePage>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < copy.Count; i++)
        {
            if (!copy[i].StartsWith("[@") || !copy[i].EndsWith(']') || !seen.Add(copy[i])) continue;
            if (!wanted(i)) { pages.Add(new EnginePage(i, copy[i], []) { Source = Named(copy[i]) }); continue; }
            var page = (NPCPage)Invoke(_parsePage, script, copy, copy[i], true)!;
            var actions = new List<EngineAction>();
            foreach (var segment in page.SegmentList)
            {
                Collect(segment, segment.ActList, segment.CheckList.Count > 0, false);
                Collect(segment, segment.ElseActList, true, true);
            }
            actions.Sort((a, b) => a.Line.CompareTo(b.Line));
            pages.Add(new EnginePage(i, copy[i], actions) { Source = page });

            void Collect(NPCSegment segment, List<NPCActions> list, bool conditional, bool isElse)
            {
                foreach (var act in list)
                {
                    bool ui = act.Type == ActionType.GomPlayer && _arity.ContainsKey(act.Params[0]);
                    bool variable = act.Type is ActionType.Mov or ActionType.Calc or ActionType.ScriptVar or ActionType.ScriptLang;
                    if (!ui && !variable) continue;
                    int number = (int)_pointNumber.GetValue(_source.GetValue(act))!;
                    actions.Add(new EngineAction(number - 1, act.Params.ToArray(), conditional, isElse) { Segment = segment, Source = act, IsVariable = variable });
                }
            }
        }
        Drain();
        script.NPCPages = pages.Select(p => p.Source).Concat(otherPages.Select(Named)).ToList();
        return pages;
    }

    /// <summary>只有名字的页：引擎查按钮目标时要求这一页存在并且有内容。</summary>
    private static NPCPage Named(string key)
    {
        var page = new NPCPage(key);
        page.SegmentList.Add(new NPCSegment(page, [], [], [], [], []));
        return page;
    }

    /// <summary>只问引擎认不认这一行，不执行。认就返回 null，不认就返回原因。</summary>
    public string? Understand(string line, bool action)
    {
        line = StayInside(line);
        lock (this)
        {
            GoHome();
            Drain();
            var segment = new NPCSegment(_nullPage, [], [], [], [], []);
            var acts = new List<NPCActions>();
            string word = line.Trim().Split(' ')[0];
            try
            {
                if (action) segment.ParseAct(acts, line); else segment.ParseCheck(line);
            }
            catch (Exception error)
            {
                Drain();
                return $"{word} 引擎读的时候出错：{error.Message}";
            }
            // 查名单的命令，名单文件还没建时引擎不收。工具里没有名单，不算写错
            if (word.EndsWith("NAMELIST", StringComparison.OrdinalIgnoreCase) && line.Trim().Contains(' ')) { Drain(); return null; }
            var said = Drain();
            if (said.Count > 0) return $"{word} 引擎不收：{Regex.Replace(said[0], @"^\[[^\]]*\]:\s*|脚本报错｜[^｜]*｜[^｜]*｜[^｜]*｜|（页面 \[@工具\]）", "")}";
            if (action ? acts.Count > 0 : segment.CheckList.Count > 0) return null;
            return action ? $"{word} 引擎不认识，或者后面少写了东西" : $"{word} 不是引擎认识的条件，或者后面少写了东西";
        }
    }

    /// <summary>
    /// 引擎读到名单、存数值这一类命令，会当场把文件和文件夹建出来。写成绝对路径或者用 .. 往上跳的，
    /// 就建到用户的硬盘上去了，所以交给引擎以前先换掉。只影响查对错，用户的脚本不变。
    /// </summary>
    internal static string StayInside(string line) =>
        line.IndexOfAny(['\\', '/', ':']) < 0 || line.TrimStart() is not [(>= 'A' and <= 'Z') or (>= 'a' and <= 'z'), ..] text || text.StartsWith("UI", StringComparison.OrdinalIgnoreCase) ? line
            : Outside.Replace(line, "${1}工具占位.txt");
    private static readonly Regex Outside = new(@"((?:^|\s)""?)(?:[A-Za-z]:|[\\/]|[^\s""]*\.\.[\\/])[^\s""]*", RegexOptions.Compiled);

    /// <summary># 开头的一行，引擎读到会不会当场停下。</summary>
    public bool BadSection(string line)
    {
        // 这两种引擎在分页以前就换掉了
        if (line.StartsWith("#INSERT", StringComparison.OrdinalIgnoreCase) || line.StartsWith("#INCLUDE", StringComparison.OrdinalIgnoreCase)) return false;
        lock (this)
        {
            if (_badSections.TryGetValue(line, out bool bad)) return bad;
            try { Invoke(_parsePage, _npcScript, new List<string> { "[@段落]", line, "" }, "[@段落]", true); }
            catch (InvalidDataException) { bad = true; }
            catch (Exception) { }
            Drain();
            return _badSections[line] = bad;
        }
    }

    /// <summary>让一个假玩家点一次这一页，看钱和物品怎么变。测试用。</summary>
    internal (uint Gold, uint Credit, int Items) Rehearse(IReadOnlyList<string> body, uint gold, uint credit, int items = 0, bool full = false, int times = 1, bool resume = false)
    {
        Set(_player.Connection, "SentItemInfo", new List<ItemInfo>());
        _player.Info.Mount = new MountInfo(_player);
        _player.HasUpdatedBaseStats = true;
        var filler = new ItemInfo { Name = "占满背包", StackSize = 1 };
        _placeholderItem.StackSize = 1;
        if (!resume) (_player.Account.Gold, _player.Account.Credit) = (gold, credit);
        for (int i = 0; !resume && i < _player.Info.Inventory.Length; i++) _player.Info.Inventory[i] = i < items ? new UserItem(_placeholderItem) { Count = 1 } : full ? new UserItem(filler) { Count = 1 } : null;
        for (int n = 0; n < times; n++)
        {
            var page = (NPCPage)Invoke(_parsePage, _npcScript, new List<string>(["[@演练]", .. body.Select(StayInside), ""]), "[@演练]", true)!;
            foreach (var segment in page.SegmentList)
            {
                segment.Check(_player);
                if (page.BreakFromSegments) break;
            }
        }
        Drain();
        TakePackets();
        return (_player.Account.Gold, _player.Account.Credit, _player.Info.Inventory.Count(i => i?.Info == _placeholderItem));
    }

    /// <summary>几个人轮流点同一个按钮，每人带的金币不同，返回每人点完剩多少。停下的记号留在页上，和引擎一样。测试用。</summary>
    internal uint[] Clicks(IReadOnlyList<string> body, params uint[] golds)
    {
        var page = (NPCPage)Invoke(_parsePage, _npcScript, new List<string>(["[@演练]", .. body, ""]), "[@演练]", true)!;
        for (int n = 0; n < golds.Length; n++)
        {
            _player.Account.Gold = golds[n];
            foreach (var segment in page.SegmentList)
            {
                if (page.BreakFromSegments) { page.BreakFromSegments = false; break; }
                segment.Check(_player);
            }
            golds[n] = _player.Account.Gold;
        }
        Drain();
        TakePackets();
        return golds;
    }

    // ---------------- 跑命令 ----------------

    /// <summary>开始一次新的界面会话，等于一个刚进游戏、什么窗口都没开的玩家。</summary>
    public void Begin(bool defaultNpc)
    {
        var script = defaultNpc ? _defaultScript : _npcScript;
        Invoke(_resetUi, null, _player);
        _player.NPCScriptID = script.ScriptID;
        _player.NPCObjectID = script.LoadedObjectID;
        _sent.Clear();
        Drain();
    }

    /// <summary>执行一条读出来的动作。返回引擎报的错，空的就是引擎收下了。</summary>
    public string Run(EngineAction action) => Run(action.Segment, action.Source);

    /// <summary>执行一条临时拼的命令。</summary>
    public string Run(params string[] tokens) => Run(_segment, new NPCActions(ActionType.GomPlayer, tokens));

    private string Run(NPCSegment segment, NPCActions action)
    {
        try
        {
            Invoke(_act, segment, new List<NPCActions> { action }, _player, false);
        }
        catch (Exception error)
        {
            Drain();
            return "引擎执行这一行时出错：" + error.Message;
        }
        return string.Join("；", Drain());
    }

    /// <summary>取走引擎要发给客户端的界面封包。</summary>
    public List<Packet> TakePackets()
    {
        var result = new List<Packet>();
        while (_sent.TryDequeue(out var packet)) result.Add(packet);
        return result;
    }

    // ---------------- 物品 ----------------

    /// <summary>物品名要有服务端数据库才能查。没有数据库时用一个占位物品，让别的参数照样能核对。</summary>
    public string PlaceholderItem => _placeholderItem.Name;
    public bool HasItems { get; private set; }

    /// <summary>只读打开服务端的 Server.MirDB，取出物品表。先抄一份到临时文件夹，不碰原文件。</summary>
    public int LoadItems(string database)
    {
        var world = Envir.Main;
        string copy = Path.Combine(_home, "物品库.MirDB");
        File.Copy(database, copy, true);
        try
        {
            bool loaded = (bool)Invoke(Member(typeof(Envir).GetMethod("LoadMergeDatabase", Any), "Envir.LoadMergeDatabase"), world, copy)!;
            string why = string.Join("；", Drain());
            if (!loaded) throw new UserException("这个数据库读不了：" + why);
            HasItems = world.ItemInfoList.Count > 0;
            return world.ItemInfoList.Count;
        }
        finally
        {
            if (!world.ItemInfoList.Contains(_placeholderItem)) world.ItemInfoList.Add(_placeholderItem);
            File.Delete(copy);
        }
    }

    /// <summary>按引擎的规则查物品。返回图片编号，查不到返回 null。</summary>
    public int? FindItemImage(string name) => Envir.Main.GetItemInfo(name) is { } info && info != _placeholderItem ? info.Image : null;

    public List<(string Name, string Shown, int Image)> Items() => Envir.Main.ItemInfoList
        .Where(i => i != _placeholderItem).Select(i => (i.Name, i.FriendlyName, (int)i.Image)).ToList();

    private static object? Invoke(MethodInfo method, object? target, params object?[] args)
    {
        GoHome();
        try { return method.Invoke(target, args); }
        catch (TargetInvocationException error) when (error.InnerException != null) { throw error.InnerException; }
    }
}
