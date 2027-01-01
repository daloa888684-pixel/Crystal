using System.Runtime.CompilerServices;
using System.Text;
using Server.MirObjects;
using C = ClientPackets;
using S = ServerPackets;

namespace Server.MirEnvir;

/// <summary>
/// 脚本面板（claude/script-panels）：屏幕上同时挂多个，互不顶掉，照 GOM 的 AddDlg / DelDlg。
///   ADDDLG 编号 图库 图号 可移动 X:Y 文字X:文字Y 位置 @页 [同步:重摆]
///   REFRESHDLG 编号 [@页]      只换内容，位置和图不动（雄哥引擎加的）
///   DELDLG 编号                关掉，写 ALL 全关
/// 内容就是默认脚本里的一页，#SAY 里的字、图、按钮照普通对话写；面板里点的链接仍在这个面板里打开。
/// 玩家正开着的 NPC 对话不受影响。换地图还在，下线就没了，重进由登录页再开。
/// </summary>
public static class ScriptPanels
{
    private const string Section = "ScriptPanels", LibrarySection = "图库";
    private const int Depth = 4, SpentTime = 60000;
    internal const int MostPanels = 50;
    internal static string IniPath => Path.Combine(Settings.ConfigPath, "ScriptPanels.ini");

    /// <summary>某个面板跑的某一次。跳转带着它走，当场的只归排它的那一次接着跑，过后的按名字和号找面板。</summary>
    internal sealed class Target(string name, int instance, Target outer, string clicked = null, bool later = false)
    {
        internal readonly string Name = name;
        internal string Page; //现在跑到哪一页
        internal readonly int Instance = instance;
        internal readonly Target Outer = outer;
        internal readonly string Clicked = clicked; //玩家点了哪个链接带出来的
        internal readonly bool Later = later;       //过了一会儿才到的，不是点的当下
        internal HashSet<string> Left;              //面板关了以后又跑过哪几页，跑过的不再排
    }

    private sealed class Panel
    {
        internal S.ScriptPanel Frame;  //现在该是什么样
        internal S.ScriptPanel Sent;   //客户端上是什么样
        internal string Page;          //REFRESHDLG 不写页时重跑哪一页
        internal int Script;           //现在这些字来自哪个脚本，链接也在那里找
        internal List<string> Links = new();
        internal readonly Dictionary<string, long> Spent = new(); //给过东西的链接，到什么时候才能再点。换了内容就清掉
    }

    private sealed class Session
    {
        internal readonly Dictionary<string, Panel> Open = new(StringComparer.OrdinalIgnoreCase);
        internal long NextClick;
        internal int Changes; //这个玩家的面板一共换过几次内容
    }

    private static readonly ConditionalWeakTable<PlayerObject, Session> Sessions = new();
    private static int lastInstance;
    [ThreadStatic] private static (PlayerObject Player, Target Panel, int Depth) running;

    internal static bool Enabled { get; private set; }
    private static int limit = 20, clickMs = 200;
    private static (short Width, short Height) written;
    private static Dictionary<string, string> libraries = new(StringComparer.OrdinalIgnoreCase);

    public static void Load()
    {
        Enabled = false;
        try
        {
            if (!File.Exists(IniPath))
            {
                Directory.CreateDirectory(Settings.ConfigPath);
                File.WriteAllText(IniPath, Default, new UTF8Encoding(false));
            }
            var ini = new InIReader(IniPath);
            int Number(string key, int usual, int least, int most)
            {
                int value = ini.ReadInt32(Section, key, usual);
                if (value >= least && value <= most) return value;
                ConfigReport.Bad(IniPath, Section, key, $"需要填 {least} 到 {most} 的整数", usual);
                return usual;
            }
            limit = Number("MaxPanels", 20, 1, MostPanels);
            clickMs = Number("ClickMs", 200, 50, 5000);
            string screen = ini.ReadString(Section, "Screen", "0x0");
            if (TryPair(screen.Replace('x', ':').Replace('X', ':').Replace('*', ':'), out short width, out short height) &&
                (width == 0 && height == 0 || width >= 640 && height >= 480)) written = (width, height);
            else
            {
                written = default;
                ConfigReport.Bad(IniPath, Section, "Screen", "写法是 宽x高，比如 1024x768", "0x0");
            }

            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < 1000; i++)
            {
                string name = ini.ReadString(LibrarySection, i.ToString(), "", false).Trim();
                if (name.Length == 0) continue;
                if (ValidLibrary(name)) map[i.ToString()] = name;
                else ConfigReport.Bad(IniPath, LibrarySection, i.ToString(), "图库名不能带空格和点，也不能太长", "不用这一条");
            }
            libraries = map;
            Enabled = ini.ReadBoolean(Section, "Enabled", false);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            MessageQueue.Instance.Enqueue($"配置报错｜{IniPath}｜读不出来，脚本面板先关着：{error.Message}");
        }
    }

    public const string Default = """
        ; 脚本面板：ADDDLG 在玩家屏幕上同时挂多个面板，DELDLG 关掉。改完重启服务端生效
        ; Enabled 改成 True 才能用。关着的时候脚本里写了也不会挂
        ; MaxPanels 一个玩家最多同时挂几个，1 到 50
        ; ClickMs 连着点，两次之间最少隔多少毫秒
        ; Screen 脚本里的坐标是照多大的画面写的，比如 1024x768。写了以后，玩家画面更大时，靠右靠下的面板仍然贴着右边和下边。0x0 是照写的坐标摆
        [ScriptPanels]
        Enabled=False
        MaxPanels=20
        ClickMs=200
        Screen=0x0
        ; 老脚本的第二个参数是图片文件序号，这里写序号对应哪个图库，比如 1=NewopUI。脚本里直接写图库名就不用填
        [图库]

        """;

    private static bool ValidLibrary(string name) => name.Length is > 0 and <= S.ScriptPanel.MaxLibrary &&
        name.Split('\\', '/').All(part => part.Length > 0 && part.All(c => char.IsLetterOrDigit(c) || c is '_' or '-'));

    private static bool TryPair(string text, out short first, out short second)
    {
        first = second = 0;
        string[] parts = (text ?? "").Split(':');
        return parts.Length == 2 && short.TryParse(parts[0].Trim(), out first) && short.TryParse(parts[1].Trim(), out second) &&
            Math.Abs((int)first) <= 8192 && Math.Abs((int)second) <= 8192;
    }

    private static bool Supports(PlayerObject player) =>
        player.Connection?.ScriptUiVersion >= C.ClientVersion.ScriptPanelVersion;

    private static void Problem(string reason) => ScriptRun.Write(ScriptPoint.Current, reason);

    /// <summary>正在跑的这一页属于哪个面板。这一页排的跳转也归它。</summary>
    internal static Target Running(PlayerObject player) => running.Player == player ? running.Panel : null;

    /// <summary>
    /// 面板里的页排一条过一会儿跑的页，收不收。别的一次排过同一页的，只留这一条，点几下不会多出几份；
    /// 面板已经关了的，跑过的页不再排，倒数这种自己重跑的就停了。
    /// </summary>
    internal static bool Accept(PlayerObject player, DelayedAction action)
    {
        var target = action.ScriptPanel;
        if (target == null || action.Time <= Envir.Main.Time || action.Params.Length is not (3 or 4)) return true;
        string page = Waiting(action);
        if (target.Left?.Contains(Bare(PageName((string)action.Params[2]))) == true) return false;
        player.ActionList.RemoveAll(known => known.ScriptPanel is { } other && other != target && other.Instance == target.Instance &&
            known.Time > Envir.Main.Time && known.Params.Length == action.Params.Length && Waiting(known) == page);
        return true;

        static string Waiting(DelayedAction action) => PageName((string)action.Params[2]) + (action.Params.Length > 3 ? " " + action.Params[3] : "");
    }

    internal static bool IsOpen(PlayerObject player, Target target) => Sessions.TryGetValue(player, out var session) &&
        session.Open.TryGetValue(target.Name, out var panel) && panel.Frame.Instance == target.Instance;

    /// <summary>页跑到一半要填字、开商店：外面那一页跑完会还原这些状态，等它跑完再开。</summary>
    internal static void AfterPage(PlayerObject player, Target target, NPCScript script, string link) =>
        player.ActionList.Add(new DelayedAction(DelayedType.NPC, Envir.Main.Time + 1, script.LoadedObjectID, script.ScriptID, "[" + link.Trim('[', ']') + "]") { ScriptPanel = target });

    /// <summary>面板页里带出来的事件页（捡到东西、升级这些）不算面板的，它们的跳转照原来走。</summary>
    internal static Scope Aside()
    {
        var scope = new Scope(running);
        running = (null, null, running.Depth);
        return scope;
    }

    internal readonly struct Scope((PlayerObject, Target, int) outer) : IDisposable
    {
        public void Dispose() => running = outer;
    }

    internal static void Apply(PlayerObject player, string[] args)
    {
        if (!Enabled)
        {
            Problem("脚本面板没打开，这一行不执行。要用就把 Configs/ScriptPanels.ini 里的 Enabled 改成 True 再重启");
            return;
        }
        if (!Supports(player)) return; //老客户端画不了，跳过，别的照跑

        string name = args[1].Trim();
        var open = Sessions.GetOrCreateValue(player).Open;
        string command = args[0].ToUpperInvariant();
        if (command == "DELDLG")
        {
            if (name.Equals("ALL", StringComparison.OrdinalIgnoreCase))
                foreach (string each in open.Keys.ToArray()) Close(player, open, each);
            else Close(player, open, name);
            return;
        }

        if (name.Length is 0 or > S.ScriptPanel.MaxName || name.Any(char.IsControl) || name.Equals("ALL", StringComparison.OrdinalIgnoreCase))
        {
            Problem($"面板的编号或名字不对：「{name}」，最多 {S.ScriptPanel.MaxName} 个字，不能叫 ALL");
            return;
        }
        open.TryGetValue(name, out var panel);

        string page = command == "ADDDLG" ? args[8] : args.Length > 2 ? args[2] : panel?.Page;
        if (command == "REFRESHDLG" && panel == null) return; //没开着就没有可刷新的，不算错
        S.ScriptPanel frame = null;
        if (command == "ADDDLG" && !TryFrame(name, args, out frame)) return;
        if (!Envir.Main.DefaultNPC.HasPanelPage(page))
        {
            Problem($"默认脚本里找不到 {page} 这一页，面板「{name}」没有内容可放");
            return;
        }
        for (var outer = Running(player); outer != null; outer = outer.Outer)
            if (outer.Name.Equals(name, StringComparison.OrdinalIgnoreCase) && outer.Page == PageName(page))
            {
                Problem($"{page} 这一页正在面板「{name}」里跑，又让它从头跑一遍，到此为止。请检查有没有自己开自己");
                return;
            }

        bool isNew = panel == null;
        if (isNew && open.Count >= limit)
        {
            Problem($"这个玩家已经挂了 {open.Count} 个面板，「{name}」不再开。上限在 Configs/ScriptPanels.ini 的 MaxPanels");
            return;
        }
        panel ??= open[name] = new Panel();
        if (frame != null)
        {
            frame.Instance = panel.Frame?.Instance ?? ++lastInstance;
            frame.Lines = panel.Frame?.Lines ?? frame.Lines;
            panel.Frame = frame;
        }
        panel.Page = page;
        if (frame != null) Changed(player, panel); // 重新开过，按钮都算新的
        Run(player, name, panel.Frame.Instance, panel, Envir.Main.DefaultNPC, page, nested: true);
        // 出错了没跑完的新面板不占名额
        if (isNew && panel.Sent == null && open.GetValueOrDefault(name) == panel) open.Remove(name);
    }

    /// <summary>[@_页]、[@页]、@页 是同一页。带参数的连参数一起算。</summary>
    private static string PageName(string page)
    {
        page = (page ?? "").Trim().Trim('[', ']');
        return (page.StartsWith("@_") ? "@" + page[2..] : page).ToUpperInvariant();
    }

    private static string Bare(string page) => page.Split('(')[0];

    private static bool TryFrame(string name, string[] args, out S.ScriptPanel frame)
    {
        frame = new S.ScriptPanel { Name = name, Open = true, ScreenWidth = written.Width, ScreenHeight = written.Height };
        if (!int.TryParse(args[3], out frame.Image) || frame.Image is < -1 or > 1000000)
        {
            Problem($"图号「{args[3]}」不对，不要底图写 -1");
            return false;
        }
        string library = args[2].Trim();
        if (frame.Image >= 0)
        {
            if (libraries.TryGetValue(library, out string mapped)) library = mapped;
            else if (int.TryParse(library, out _))
            {
                Problem($"图片文件序号 {library} 不知道是哪个图库，在 Configs/ScriptPanels.ini 的 [图库] 里写上 {library}=图库名");
                return false;
            }
            if (!ValidLibrary(library))
            {
                Problem($"图库名「{library}」不对");
                return false;
            }
            frame.Library = library;
        }
        if (!TryPair(args[5], out frame.X, out frame.Y) || !TryPair(args[6], out frame.TextX, out frame.TextY))
        {
            Problem($"坐标要写成 横:竖，现在是「{args[5]}」「{args[6]}」");
            return false;
        }
        if (!byte.TryParse(args[7], out frame.Anchor) || !ScriptPanelPlace.Supported(frame.Anchor))
        {
            Problem($"位置「{args[7]}」还挂不了，能挂的是 {ScriptPanelPlace.Names}");
            return false;
        }
        frame.Movable = args[4] == "1";
        frame.Reset = args.Length > 9 && args[9].Split(':').ElementAtOrDefault(1) == "1";
        return true;
    }

    /// <summary>
    /// 跑一页，把它的字放进这个面板。panel 是空的：面板已经关了，照样跑完，字不弹出来。
    /// 返回有没有这一页。typed：玩家刚填完字，不用再问一遍。nested：别的页正跑到一半，由它的命令开的。
    /// </summary>
    private static bool Run(PlayerObject player, string name, int instance, Panel panel, NPCScript script, string page, bool typed = false, bool nested = false,
        string clicked = null, Target earlier = null)
    {
        var outer = running;
        if (outer.Depth >= Depth)
        {
            Problem($"面板里又开面板，套了超过 {Depth} 层，到此为止");
            return true;
        }

        var around = outer.Player == player ? outer.Panel : null;
        var target = new Target(name, instance, around, clicked ?? earlier?.Clicked ?? around?.Clicked, earlier != null || around?.Later == true);
        if (panel == null) target.Left = [.. earlier?.Left ?? []];
        int changes = panel == null ? 0 : Sessions.GetOrCreateValue(player).Changes;
        var before = nested || panel == null || target.Clicked == null ? null : new Purse(player);
        running = (player, target, outer.Depth + 1);
        bool worked = false;
        try
        {
            if (!Enter(script, page, typed)) return false;
            // 当场跳转的页接着跑完再发，免得先闪一下空面板
            while (NextJump(player, target) is { } jump)
            {
                if (player.Dead && jump.ScriptOrigin != null)
                {
                    jump.Time = Envir.Main.Time + 1000; // 和普通对话一样，先留着，复活以后再跑
                    player.ActionList.Add(jump);
                    continue;
                }
                if (player.Dead && !jump.AllowDeadNpc) continue;
                using var resumed = ScriptRun.Resume(player, jump);
                if (jump.ScriptRun?.Stopped == true || !Envir.Main.Scripts.TryGetValue((int)jump.Params[1], out var home)) continue;
                string next = (string)jump.Params[2];
                if (!Enter(home, next, false))
                    ScriptRun.Write(new ScriptPoint(home.FileName + ".txt", 0, next), $"面板「{name}」里的跳转找不到页面 {next}");
            }
        }
        finally { running = outer; }

        // 点了就给东西，哪个面板都没换内容：这个按钮先算用过了，不然连着点就连着给。一直挂着的图标不会重开，所以过一分钟放开
        if (before != null && Sessions.GetOrCreateValue(player).Changes == changes && before.OnlyGained(player)) panel.Spent[target.Clicked] = Envir.Main.Time + SpentTime;

        // 页里自己把它关了，或者关了又重开，就不归这一次管了
        if (worked && Current() != null) Send(player, panel);
        return true;

        Panel Current() => panel != null && panel.Frame.Instance == instance && Sessions.TryGetValue(player, out var session) &&
            session.Open.GetValueOrDefault(name) == panel ? panel : null;

        bool Enter(NPCScript home, string link, bool answered)
        {
            string bare = link.Trim('[', ']');
            target.Page = PageName(link);
            target.Left?.Add(Bare(target.Page));
            if (Leaves(home, bare))
            {
                if (Current() != null) Close(player, Sessions.GetOrCreateValue(player).Open, name);
                return true;
            }
            bool ask = !answered && bare.StartsWith("@@"), service = panel != null && home.IsPanelService(bare);
            if (nested && panel != null && (ask || service))
            {
                AfterPage(player, target, home, bare);
                return worked = true;
            }
            if (ask)
            {
                worked = true;
                if (panel != null) home.RequestPanelInput(player, target, bare);
                return true;
            }
            if (service && home.OpenPanelService(player, bare)) return worked = true;
            if (!home.RunPanelPage(player, link, out var speech, out var links)) return false;
            worked |= speech != null;
            // 没写 #SAY 的页只做事，面板上原来的字留着
            if (speech is not { Count: > 0 } || Current() == null) return true;
            var lines = Clean(speech, name);
            // 点的当下换的，和普通对话翻到新一页一样。自己定时刷新的，只有数字变了不算换
            if (target.Clicked != null && !target.Later || Words(lines) != Words(panel.Frame.Lines)) Changed(player, panel);
            panel.Frame.Lines = lines;
            panel.Links = links;
            panel.Script = home.ScriptID;
            return true;
        }
    }

    private static void Changed(PlayerObject player, Panel panel)
    {
        Sessions.GetOrCreateValue(player).Changes++;
        panel.Spent.Clear();
    }

    private static string Words(List<string> lines) => string.Concat(string.Join('\n', lines).Where(c => !char.IsDigit(c)));

    /// <summary>玩家身上的东西，跑一页前后各看一次：是不是只多不少。</summary>
    private sealed class Purse(PlayerObject player)
    {
        private readonly (long[] Balances, int Level) held = Count(player);

        internal bool OnlyGained(PlayerObject player)
        {
            var now = Count(player);
            if (now.Level > held.Level) return true; // 升了级，经验从头算
            if (now.Level < held.Level) return false;
            bool gained = false;
            for (int i = 0; i < held.Balances.Length; i++)
            {
                if (now.Balances[i] < held.Balances[i]) return false;
                gained |= now.Balances[i] > held.Balances[i];
            }
            return gained;
        }

        private static (long[] Balances, int Level) Count(PlayerObject player)
        {
            var info = player.Info;
            long items = info.Inventory.Concat(info.Equipment).Concat(info.QuestInventory).Sum(item => (long)(item?.Count ?? 0)) +
                info.Mail.Sum(mail => mail.Gold + mail.Items.Sum(item => (long)item.Count));
            return ([info.AccountInfo.Gold, info.AccountInfo.Credit, info.PearlCount, player.Experience, items, .. info.CurrencyBalances], player.Level);
        }
    }

    /// <summary>@exit 关掉面板；@close 在脚本没自己写 [@CLOSE] 时也是。</summary>
    private static bool Leaves(NPCScript script, string link) =>
        link.Equals("@exit", StringComparison.OrdinalIgnoreCase) || link.Equals("@close", StringComparison.OrdinalIgnoreCase) && !script.HasFlowPage("[@CLOSE]");

    private static DelayedAction NextJump(PlayerObject player, Target target)
    {
        for (int i = 0; i < player.ActionList.Count; i++)
        {
            var action = player.ActionList[i];
            if (action.Type != DelayedType.NPC || action.ScriptPanel != target || action.Time > Envir.Main.Time || action.Params.Length != 3) continue;
            player.ActionList.RemoveAt(i--);
            if (!action.FlaggedToRemove) return action;
        }
        return null;
    }

    private static List<string> Clean(List<string> speech, string name)
    {
        var lines = new List<string>();
        int characters = 0;
        foreach (string raw in speech)
        {
            string line = raw ?? "";
            if (NpcAdvancedLayout.HasWidgets(line))
            {
                var tags = new List<NpcLayoutTag>();
                NpcAdvancedLayout.ExtractWidgets(line, tags);
                foreach (var tag in tags.Where(tag => tag.Type is "INPUTTEXT" or "INPUTNUM" or "ITEMBOX"))
                {
                    line = line.Replace(tag.Raw, "");
                    Problem($"面板「{name}」里放不了输入框和物品框（{tag.Type}），这一格不画。要玩家填字就用 @@InputString 弹窗");
                }
            }
            characters += line.Length;
            if (lines.Count >= S.ScriptPanel.MaxLines || characters > S.ScriptPanel.MaxCharacters)
            {
                Problem($"面板「{name}」的内容太长，只放前 {lines.Count} 行");
                break;
            }
            lines.Add(line);
        }
        return lines;
    }

    private static void Send(PlayerObject player, Panel panel)
    {
        var frame = panel.Frame;
        // 每秒刷新的面板多半没变，不用重发
        if (!frame.Reset && frame.SameLook(panel.Sent)) return;
        var packet = new S.ScriptPanel
        {
            Name = frame.Name, Open = true, Instance = frame.Instance, Library = frame.Library, Image = frame.Image,
            X = frame.X, Y = frame.Y, TextX = frame.TextX, TextY = frame.TextY, ScreenWidth = frame.ScreenWidth, ScreenHeight = frame.ScreenHeight,
            Anchor = frame.Anchor, Movable = frame.Movable, Reset = frame.Reset, Lines = [.. frame.Lines]
        };
        panel.Sent = packet;
        frame.Reset = false;
        player.Enqueue(packet);
    }

    private static void Close(PlayerObject player, Dictionary<string, Panel> open, string name)
    {
        if (!open.Remove(name, out var panel)) return;
        if (panel.Sent != null) player.Enqueue(new S.ScriptPanel { Name = panel.Frame.Name });
    }

    /// <summary>延时到点的页、填完字的页。面板还在就放进去；已经关了照样跑完，只是字不弹出来，也不动玩家开着的对话。</summary>
    internal static bool Resume(PlayerObject player, Target target, NPCScript script, string page, bool typed = false)
    {
        Panel panel = null;
        if (Sessions.TryGetValue(player, out var session) && session.Open.TryGetValue(target.Name, out var open) && open.Frame.Instance == target.Instance) panel = open;
        return Run(player, target.Name, target.Instance, panel, script, page, typed, earlier: target);
    }

    internal static void Click(PlayerObject player, C.ScriptPanelClick packet)
    {
        if (!Enabled || player.Dead || !Sessions.TryGetValue(player, out var session) || packet.Link.Length is < 2 or > 200 ||
            !session.Open.TryGetValue(packet.Name, out var panel) || panel.Frame.Instance != packet.Instance) return;

        string link = packet.Link;
        if (!panel.Links.Any(known => string.Equals(known, link, StringComparison.OrdinalIgnoreCase))) return;
        long now = Envir.Main.Time;
        if (now < session.NextClick) return;
        session.NextClick = now + clickMs;

        if (!Envir.Main.Scripts.TryGetValue(panel.Script, out var script)) return;
        if (panel.Spent.TryGetValue(link.ToUpperInvariant(), out long until) && now < until)
        {
            player.ReceiveChat("刚才已经给过了，过一会儿再点", ChatType.System);
            return;
        }
        ScriptTriggers.ForgetLinks(player); //每次点击，关联物品从头算，和点 NPC 对话一样
        if (!Run(player, panel.Frame.Name, packet.Instance, panel, script, link, clicked: link.ToUpperInvariant()))
        {
            ScriptRun.Write(new ScriptPoint(script.FileName + ".txt", 0, link), $"面板「{packet.Name}」的链接找不到可执行的页面 {link}");
            player.ReceiveChat("这个功能还没开", ChatType.System);
        }
    }

    internal static void Forget(PlayerObject player) => Sessions.Remove(player);
}
