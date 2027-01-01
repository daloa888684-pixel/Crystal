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
internal static class ScriptPanels
{
    private const string Section = "ScriptPanels", LibrarySection = "图库";
    private const int Depth = 4;
    internal const int MostPanels = 50;
    internal static string IniPath => Path.Combine(Settings.ConfigPath, "ScriptPanels.ini");

    internal sealed record Target(string Name, int Instance);

    private sealed class Panel
    {
        internal S.ScriptPanel Frame;  //现在该是什么样
        internal S.ScriptPanel Sent;   //客户端上是什么样
        internal string Page;
        internal List<string> Links = new();
    }

    private sealed class Session
    {
        internal readonly Dictionary<string, Panel> Open = new(StringComparer.OrdinalIgnoreCase);
        internal long NextClick;
    }

    private static readonly ConditionalWeakTable<PlayerObject, Session> Sessions = new();
    private static int lastInstance;
    [ThreadStatic] private static (PlayerObject Player, Target Panel, int Depth) running;

    internal static bool Enabled { get; private set; }
    private static int limit = 20, clickMs = 200;
    private static (short Width, short Height) written;
    private static Dictionary<string, string> libraries = new(StringComparer.OrdinalIgnoreCase);

    internal static void Load()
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
                else ConfigReport.Bad(IniPath, LibrarySection, i.ToString(), "图库名不能带斜杠、空格，也不能太长", "不用这一条");
            }
            libraries = map;
            Enabled = ini.ReadBoolean(Section, "Enabled", false);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            MessageQueue.Instance.Enqueue($"配置报错｜{IniPath}｜读不出来，脚本面板先关着：{error.Message}");
        }
    }

    private const string Default = """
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
        name.All(c => char.IsLetterOrDigit(c) || c is '_' or '-');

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

        if (command == "REFRESHDLG")
        {
            if (panel == null) return; //没开着就没有可刷新的，不算错
            if (args.Length > 2) panel.Page = args[2];
            Show(player, open, name, panel, panel.Page, isNew: false);
            return;
        }

        if (!TryFrame(name, args, out var frame)) return;
        bool isNew = panel == null;
        if (isNew && open.Count >= limit)
        {
            Problem($"这个玩家已经挂了 {open.Count} 个面板，「{name}」不再开。上限在 Configs/ScriptPanels.ini 的 MaxPanels");
            return;
        }
        panel ??= open[name] = new Panel();
        frame.Instance = panel.Frame?.Instance ?? ++lastInstance;
        frame.Lines = panel.Frame?.Lines ?? frame.Lines;
        panel.Frame = frame;
        panel.Page = args[8];
        Show(player, open, name, panel, panel.Page, isNew);
    }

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

    private static void Show(PlayerObject player, Dictionary<string, Panel> open, string name, Panel panel, string page, bool isNew)
    {
        if (Run(player, open, name, panel, Envir.Main.DefaultNPC, page)) return;
        if (isNew && open.GetValueOrDefault(name) == panel) open.Remove(name);
        Problem($"默认脚本里找不到 {page} 这一页，面板「{name}」没有内容可放");
    }

    /// <summary>跑一页，把它的字放进这个面板。返回有没有这一页。</summary>
    private static bool Run(PlayerObject player, Dictionary<string, Panel> open, string name, Panel panel, NPCScript script, string page)
    {
        var outer = running;
        if (outer.Depth >= Depth)
        {
            Problem($"面板里又开面板，套了超过 {Depth} 层，到此为止。请检查有没有自己开自己");
            return true;
        }

        int instance = panel.Frame.Instance;
        running = (player, new Target(name, instance), outer.Depth + 1);
        try
        {
            if (!script.RunPanelPage(player, page, out var speech, out var links)) return false;
            Take(speech, links);
            // 当场跳转的页接着跑完再发，免得先闪一下空面板
            while (NextJump(player, running.Panel) is { } jump)
            {
                using var resumed = ScriptRun.Resume(player, jump);
                if (jump.ScriptRun?.Stopped == true || !Envir.Main.Scripts.TryGetValue((int)jump.Params[1], out var target)) continue;
                if (target.RunPanelPage(player, (string)jump.Params[2], out speech, out links)) Take(speech, links);
            }
        }
        finally { running = outer; }

        // 页里自己把它关了，或者关了又重开，就不归这一次管了
        if (open.GetValueOrDefault(name) != panel || panel.Frame.Instance != instance) return true;
        Send(player, panel);
        return true;

        void Take(List<string> speech, List<string> links)
        {
            // 没写 #SAY 的页只做事，面板上原来的字留着
            if (speech == null || speech.Count == 0 || open.GetValueOrDefault(name) != panel) return;
            panel.Frame.Lines = Clean(speech, name);
            panel.Links = links;
        }
    }

    private static DelayedAction NextJump(PlayerObject player, Target panel)
    {
        for (int i = 0; i < player.ActionList.Count; i++)
        {
            var action = player.ActionList[i];
            if (action.Type != DelayedType.NPC || action.ScriptPanel != panel || action.Time > Envir.Main.Time || action.Params.Length != 3) continue;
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

    /// <summary>延时到点的页。面板还在就放进去；已经关了，照原来没有面板的规矩跑，但字不弹出来。</summary>
    internal static bool Resume(PlayerObject player, Target target, NPCScript script, string page)
    {
        if (!Sessions.TryGetValue(player, out var session)) return false;
        if (session.Open.TryGetValue(target.Name, out var panel) && panel.Frame.Instance == target.Instance)
            return Run(player, session.Open, target.Name, panel, script, page);
        return script.RunPanelPage(player, page, out _, out _);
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

        if (link.Equals("@exit", StringComparison.OrdinalIgnoreCase) || link.Equals("@close", StringComparison.OrdinalIgnoreCase) && !Envir.Main.DefaultNPC.HasFlowPage("[@CLOSE]"))
        {
            Close(player, session.Open, packet.Name);
            return;
        }

        var script = Envir.Main.DefaultNPC;
        ScriptTriggers.ForgetLinks(player); //每次点击，关联物品从头算，和点 NPC 对话一样
        if (link.StartsWith("@@"))
        {
            script.RequestPanelInput(player, new Target(packet.Name, packet.Instance), link);
            return;
        }
        if (script.OpenPanelService(player, link)) return;
        if (!Run(player, session.Open, packet.Name, panel, script, link))
        {
            ScriptRun.Write(new ScriptPoint(script.FileName + ".txt", 0, link), $"面板「{packet.Name}」的链接找不到可执行的页面 {link}");
            player.ReceiveChat("这个功能还没开", ChatType.System);
        }
    }

    internal static void Forget(PlayerObject player) => Sessions.Remove(player);
}
