using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using Client.MirGraphics;

namespace Client.MirControls
{
    /// <summary>
    /// 把布局文件套到窗口上（claude/ui-layout-files）。代码里写的坐标一直是默认值，文件只覆盖写了的项。
    /// 用法：切换状态时先 Restore，代码照常摆，最后 Apply。没有文件时两个都什么也不做。
    /// </summary>
    public static class LayoutStore
    {
        public const string DirectoryName = "布局";
        /// <summary>版本切换时一并更新。整套界面没提供的布局，先查版本补丁，再查客户端目录。</summary>
        public static string PatchDirectory { get; set; }

        private const int MaximumReports = 20;

        private sealed class Cached
        {
            public DateTime Written;
            public long Length;
            public LayoutFile File;
            public readonly HashSet<string> Reported = new();
        }

        private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        private static readonly Dictionary<string, Cached> Files = new(StringComparer.OrdinalIgnoreCase);
        private static readonly ConditionalWeakTable<MirControl, List<Action>> Changes = new();
        private static Dictionary<string, MLibrary> _libraries;

        /// <summary>这个窗口的布局文件；没有、关了开关或整份读坏都返回 null。文件改过会自动重读。</summary>
        public static LayoutFile Find(string window) => Open(window, out _)?.File;

        private static Cached Open(string window, out string path)
        {
            path = null;
            if (!Settings.UseLayoutFiles) return null;
            // 同一处里，给某个屏宽单写的那份（窗口名@1920.txt）排在通用的前面
            string[] files = [$"{window}@{Settings.Resolution}.txt", window + ".txt"];
            if (InterfaceImages.Current?.LayoutDirectory is { } folder)
                foreach (string file in files)
                    if (OpenFile(ResourcePaths.Resolve(folder, file), out path) is { File: not null } selected) return selected;
            if (!string.IsNullOrEmpty(PatchDirectory))
                foreach (string file in files)
                    if (OpenFile(ResourcePaths.Resolve(PatchDirectory, Path.Combine(DirectoryName, file)), out path) is { } patch) return patch;
            foreach (string file in files)
                if (OpenFile(Path.Combine(AppContext.BaseDirectory, DirectoryName, file), out path) is { } own) return own;
            return null;
        }

        private static Cached OpenFile(string candidate, out string path)
        {
            path = null;
            if (candidate == null) return null;
            var info = new FileInfo(candidate);
            if (!info.Exists) return null;
            path = candidate;
            if (Files.TryGetValue(candidate, out var cached) && cached.Written == info.LastWriteTimeUtc && cached.Length == info.Length)
                return cached;
            cached = new Cached { Written = info.LastWriteTimeUtc, Length = info.Length };
            cached.File = LayoutFile.Load(candidate, (line, text) => Report(candidate, line, text));
            Files[candidate] = cached;
            return cached;
        }

        private static void Report(string path, int line, string text) =>
            CMain.SaveError($"配置报错｜{path}｜{(line > 0 ? $"第 {line} 行｜" : string.Empty)}{text}");

        private sealed record Call(string Name, string State, int PageCells, string[] CodeImages);
        private static readonly ConditionalWeakTable<MirControl, Call> Last = new();
        private static long _nextWatch;
        private static string _seen;
        /// <summary>正在因为文件改了而重摆，停靠要照新文件再来一遍。</summary>
        internal static bool Reloading { get; private set; }

        /// <summary>调界面时开 [Layout] Watch：布局文件一保存，开着的窗口马上按新的摆，不用重进游戏。</summary>
        internal static void Watch()
        {
            if (!Settings.WatchLayoutFiles || !Settings.UseLayoutFiles || Environment.TickCount64 < _nextWatch) return;
            _nextWatch = Environment.TickCount64 + 500;
            string seen;
            try
            {
                seen = string.Concat(new[] { InterfaceImages.Current?.LayoutDirectory,
                        string.IsNullOrEmpty(PatchDirectory) ? null : Path.Combine(PatchDirectory, DirectoryName), Path.Combine(AppContext.BaseDirectory, DirectoryName) }
                    .Where(Directory.Exists).SelectMany(folder => new DirectoryInfo(folder).EnumerateFiles("*.txt"))
                    .Select(file => $"{file.FullName}|{file.LastWriteTimeUtc.Ticks}|{file.Length}\n"));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return; }
            bool first = _seen == null;
            if (seen == _seen) return;
            _seen = seen;
            if (!first) ReloadAll();
        }

        internal static void ReloadAll()
        {
            Forget();
            Reloading = true;
            try
            {
                foreach (var (window, call) in Last.ToArray())
                {
                    if (window.IsDisposed) continue;
                    // 背包和对话自己还要算页数、挑底图，走它们自己的那一套
                    if (window is MirScenes.Dialogs.InventoryDialog bag) bag.Relayout();
                    else if (window is MirScenes.Dialogs.NPCDialog talk) talk.Relayout();
                    else Reapply(window);
                    (window as MirScenes.Dialogs.ChatDialog)?.SetTextArea();
                }
            }
            finally { Reloading = false; }
        }

        /// <summary>照上次的状态重套一遍。</summary>
        internal static void Reapply(MirControl window)
        {
            if (!Last.TryGetValue(window, out var call)) return;
            Restore(window);
            Apply(window, call.Name, call.State, call.PageCells, call.CodeImages);
        }

        /// <summary>这一页不用布局文件：改过的放回去，另外加的部件也拿掉。</summary>
        internal static void Clear(MirControl window)
        {
            Restore(window);
            SetHidden(window, false);
            window.LayoutTouched = false;
            LayoutPieces.Arrange(window, [], null, null);
        }

        private static MirControl _hiding;

        /// <summary>藏和放都会让窗口以为自己刚打开，又来重套一遍。这一下不理它，不然会来回转到闪退。</summary>
        private static void SetHidden(MirControl window, bool hidden)
        {
            if (window.LayoutHidden == hidden) return;
            var outer = _hiding;
            _hiding = window;
            try { window.LayoutHidden = hidden; }
            finally { _hiding = outer; }
        }

        /// <summary>把上次 Apply 改过的控件放回去。</summary>
        public static void Restore(MirControl window)
        {
            if (_hiding == window) return;
            if (!Changes.TryGetValue(window, out var changes)) return;
            for (int i = changes.Count - 1; i >= 0; i--) changes[i]();
            changes.Clear();
        }

        /// <summary>
        /// 套用「状态/控件名」这些段，返回套用了几个控件。
        /// codeImages 列出图号由代码随时切换的控件，文件里写了它们的图会报错并忽略。
        /// pageCells 是一页有几格：一组格子分几页轮流显示时，每页都从起点排起；0 表示不分页。
        /// </summary>
        public static int Apply(MirControl window, string name, string state, int pageCells, params string[] codeImages)
        {
            if (_hiding == window) return 0;
            var cached = Open(name, out string path);
            Last.AddOrUpdate(window, new Call(name, state, pageCells, codeImages));
            if (cached?.File == null)
            {
                Clear(window);
                return 0;
            }
            window.LayoutTouched = true;
            LayoutLook dock = null;

            void Problem(int line, string text) => Once(cached, path, line, text);
            // 搬别的版本的整套界面时，自带但对方没有的控件常常落在外面，只提示，不把整个窗口退回去
            bool keep = InterfaceImages.Current?.AnySize == true;

            var states = PanelLayouts.States(name);
            bool panel = states.Count > 0;
            int applied = 0;
            string prefix = state + "/";
            LayoutSection Setting(string target) => cached.File.Find(prefix + target) ?? cached.File.Find(AnyState + target);
            // 整个窗口不要，比如别人的版本没有频道条。场景本身不能关
            if (window is not MirScene) SetHidden(window, Setting("窗口")?.Look.Hidden == true);
            Dictionary<string, MirControl> controls = null;
            var pieces = new List<(string Name, LayoutSection Section)>();
            // 每种状态都一样的先摆，单写了这个状态的后摆，后摆的算数
            foreach (var (key, section) in cached.File.Sections.OrderBy(s => s.Key.StartsWith(AnyState, StringComparison.Ordinal) ? 0 : 1))
            {
                bool any = key.StartsWith(AnyState, StringComparison.Ordinal);
                if (!any && !key.StartsWith(prefix, StringComparison.Ordinal))
                {
                    if (panel && !states.Any(s => key.StartsWith(s + "/", StringComparison.Ordinal)))
                        Problem(section.Line, $"「{key}」的状态要写 {string.Join("、", states)}，或者 {AnyState[..^1]}，跳过这一段");
                    continue;
                }
                string target = key[(any ? AnyState : prefix).Length..];
                if (target.StartsWith(LayoutLook.PiecePrefix, StringComparison.Ordinal))
                {
                    if (target.Length == LayoutLook.PiecePrefix.Length) Problem(section.Line, "加的部件要在 + 后面起个名字，跳过这一段");
                    else
                    {
                        pieces.RemoveAll(p => p.Name == target);
                        pieces.Add((target, section));
                        applied++;
                    }
                    continue;
                }
                if (PanelLayouts.IsArea(name, target))
                {
                    applied++;
                    continue;
                }
                if (target.LastIndexOf('.') is > 0 and var dot)
                {
                    applied += Parts(section, target[..dot], target[(dot + 1)..]);
                    continue;
                }
                if (panel && PanelLayouts.LockedReason(name, target) is { } reason)
                {
                    // 程序自己画的东西不能挪，但可以整个不显示，另外加图和血条顶替
                    if (section.Look.Hidden && target != "窗口" && (controls ??= Named(window)).TryGetValue(target, out var drawn))
                    {
                        LayoutPieces.SetLook(drawn, section.Look, Changes.GetOrCreateValue(window), Problem);
                        applied++;
                        continue;
                    }
                    Problem(section.Line, $"「{target}」{reason}，跳过这一段");
                    continue;
                }
                bool images = !codeImages.Contains(target) && !(panel && PanelLayouts.CodeImage(name, target));
                if (target == "窗口")
                {
                    if (section.Location.HasValue) Problem(section.LocationLine, "窗口自己不能写位置，要用 停靠 和 偏移，跳过这一项");
                    Set(window, section, null, images, Problem);
                    dock = section.Look;
                    applied++;
                    continue;
                }

                controls ??= Named(window);
                if (target.EndsWith("[*]"))
                {
                    if (panel && section.Location.HasValue && !section.GridOrigin.HasValue)
                    {
                        Problem(section.LocationLine, $"「{target}」不能把整组叠在同一位置，请用起点、每行和间距");
                        continue;
                    }
                    string array = target[..^3];
                    int count = 0;
                    for (; controls.TryGetValue($"{array}[{count}]", out var cell); count++)
                        Set(cell, section, section.GridOrigin.HasValue ? section.GridCell(pageCells > 0 ? count % pageCells : CommunityLayout.Order(window, count)) : section.Location, images, Problem);
                    if (count == 0 && CommunityLayouts.PageSlots(name, array) == 0) Problem(section.Line, $"窗口里没有「{array}」这一组，跳过这一段");
                    applied += count;
                }
                else if (controls.TryGetValue(target, out var control))
                {
                    Set(control, section, section.Location, images, Problem);
                    applied++;
                }
                else if (!CommunityLayouts.EmptySlot(name, target) && !(any && name == nameof(MirMessageBox) && target.EndsWith("Button"))) Problem(section.Line, $"窗口里没有「{target}」，跳过这一段");
            }
            // 选人按钮挂在底图下面，底图和当前屏幕不一定等宽，检查实际点击范围。
            if (window is MirScene && applied > 0 && controls != null)
            {
                var screen = new Rectangle(window.DisplayLocation, window.Size);
                foreach (var (target, child) in controls)
                {
                    if (child is not MirButton && !target.StartsWith("CharacterButtons[", StringComparison.Ordinal)) continue;
                    var section = Setting(target);
                    if (section != null && !child.LayoutHidden && !screen.Contains(new Rectangle(child.DisplayLocation, child.Size)))
                        if (Rejected(section, $"「{target}」超出屏幕", location: section.Location.HasValue)) return 0;
                }
            }
            // 整个窗口都不显示，里面摆得对不对就不用查了
            if (panel && applied > 0 && !window.LayoutHidden)
            {
                var frame = Setting("窗口");
                var area = new Rectangle(Point.Empty, window.Size);
                if (area.Width <= 0 || area.Height <= 0 || area.Width > Settings.ScreenWidth || area.Height > Settings.ScreenHeight)
                {
                    // 比屏幕大的窗口整个不画，这一条不能照样摆
                    keep = false;
                    if (Rejected(frame, "窗口尺寸超出屏幕")) return 0;
                }
                bool community = CommunityLayouts.States(name).Count > 0;
                controls ??= Named(window);
                Dictionary<string, List<(string Name, Rectangle Area, LayoutSection Setting)>> slots = null;
                foreach (var (target, child) in controls)
                {
                    int bracket = target.IndexOf('[');
                    if (child.LayoutHidden || PanelLayouts.LockedReason(name, target) != null ||
                        bracket < 0 && !(community ? CommunityLayout.CheckArea(name, target, child) :
                            child.Parent == window && child is MirButton or MirTextBox)) continue;
                    var setting = Setting(target);
                    if (bracket >= 0) setting ??= Setting(target[..bracket] + "[*]");
                    string group = bracket >= 0 ? target[..bracket] : null;
                    string collision = community ? CommunityLayout.CollisionGroup(name, target, group) : null;
                    if (collision != null)
                    {
                        slots ??= new();
                        if (!slots.TryGetValue(collision, out var taken)) slots[collision] = taken = new();
                        var cell = new Rectangle(child.Location, child.Size);
                        foreach (var previous in taken)
                        {
                            if ((setting != null || previous.Setting != null) && cell.IntersectsWith(previous.Area))
                            {
                                var line = setting ?? previous.Setting;
                                // 交易、回收、商城、信件这些点错了会丢东西，随图也不放宽
                                if (Rejected(line, $"「{target}」与「{previous.Name}」重叠", location: true, line: line.GridStepLine, strict: true)) return 0;
                            }
                        }
                        taken.Add((target, cell, setting));
                    }
                    if (setting == null && frame == null) continue;
                    var bounds = child.Parent == window ? area : new Rectangle(Point.Empty, child.Parent.Size);
                    if (child.Size.Width > bounds.Width || child.Size.Height > bounds.Height)
                        if (Rejected(setting?.Size != null || setting?.Images != null ? setting : frame, $"「{target}」比窗口大")) return 0;
                    if (setting?.GridOrigin != null && bracket >= 0 &&
                        (setting.GridColumns > 1 && setting.GridStep.Width < child.Size.Width ||
                         setting.GridStep.Height < child.Size.Height && controls.ContainsKey($"{target[..bracket]}[{setting.GridColumns}]") &&
                         (pageCells == 0 || setting.GridColumns < pageCells)))
                        if (Rejected(setting, $"「{target}」所在的一组间距过小，格子会重叠", line: setting.GridStepLine)) return 0;

                    // 按钮可能贴着外框，格子需要完整容纳图标和点击区。
                    bool guildPage = name == "GuildDialog" && target.EndsWith("Page", StringComparison.Ordinal);
                    if (name == "GameShopDialog" && group == "Grid" && (child.Size.Width < 125 || child.Size.Height < 146))
                        if (Rejected(setting, "商品格至少需要 125×146，才能容纳购买和预览按钮")) return 0;
                    if (guildPage && target == "StoragePage" && (child.Size.Width < 352 || child.Size.Height < 372))
                        if (Rejected(setting, "行会仓库页至少需要 352×372，才能放下滚动格和存取按钮")) return 0;
                    bool inside = bracket >= 0 || guildPage || collision != null ? bounds.Contains(new Rectangle(child.Location, child.Size)) :
                        bounds.Contains(child.Location.X + child.Size.Width / 2, child.Location.Y + child.Size.Height / 2);
                    if (!inside)
                        if (Rejected(setting ?? frame, $"「{target}」超出窗口", location: true)) return 0;
                }
            }
            if (dock != null) LayoutPieces.Dock(window, dock);
            LayoutPieces.Arrange(window, pieces, (section, problem) =>
                !FindLibrary(section.Library, out var library) ? Skip(problem, section.ImageLine, $"没有「{section.Library}」这个图库，跳过这一段") :
                Missing(library, section.Images) is { } index ? Skip(problem, section.ImageLine, $"「{section.Library}」里没有 {index} 号图，跳过这一段") :
                section.Images[0] < 0 ? Skip(problem, section.ImageLine, "加的部件第一张图不能是 -1，跳过这一段") : library, Problem);
            return applied;

            // 一行里面的图标和字、角色卡上的名字等级：「组[*].部件」每行一样摆，「组[0].部件」只动这一行。位置从这一行的左上角算
            int Parts(LayoutSection section, string group, string part)
            {
                string title = $"{group}.{part}";
                bool every = group.EndsWith("[*]", StringComparison.Ordinal);
                if (panel && PanelLayouts.LockedReason(name, every ? group[..^3] + "[0]" : group) is { } locked)
                {
                    Problem(section.Line, $"「{title}」{locked}，跳过这一段");
                    return 0;
                }
                if (section.GridOrigin.HasValue) Problem(section.LocationLine, $"「{title}」只有一个，要写 位置，起点、每行、间距 不算");
                controls ??= Named(window);
                int count = 0;
                MirControl lacking = null;
                for (int i = 0; controls.TryGetValue(every ? $"{group[..^3]}[{i}]" : group, out var row); i++)
                {
                    if (row is MirGoodsCell goods && part == MirGoodsCell.IconPart)
                    {
                        var changes = Changes.GetOrCreateValue(window);
                        var (place, hidden) = (goods.IconLocation, goods.IconHidden);
                        changes.Add(() => (goods.IconLocation, goods.IconHidden) = (place, hidden));
                        goods.IconLocation = section.Location ?? place;
                        goods.IconHidden = section.Look.Hidden;
                        goods.Redraw();
                        if (section.Images != null) Problem(section.ImageLine, "物品图由程序画，只能挪和藏，这一项跳过");
                    }
                    else if (RowPart(row, part) is { } child)
                    {
                        // 技能图标和盖在上面的冷却是一对，一起挪
                        if (row is MirScenes.Dialogs.MagicButton magic && child == magic.SkillButton) Set(magic.CoolDown, new LayoutSection(), section.Location, false, Problem);
                        Set(child, section, section.Location, child is not MirButton && part != nameof(MirScenes.Dialogs.MagicButton.CoolDown), Problem);
                    }
                    else
                    {
                        // 一组里有的行可能没有这个部件，别的行照摆
                        lacking ??= row;
                        if (every) continue;
                        break;
                    }
                    count++;
                    if (!every) break;
                }
                if (count == 0 && lacking == null) Problem(section.Line, $"窗口里没有「{group}」，跳过这一段");
                else if (count == 0)
                {
                    string[] known = [.. RowParts(lacking).Select(p => p.Name), .. lacking is MirGoodsCell ? new[] { MirGoodsCell.IconPart } : []];
                    Problem(section.Line, $"「{group}」里没有「{part}」，" + (known.Length == 0 ? "它里面没有能单独摆的" : "能写的有 " + string.Join("、", known)) + "，跳过这一段");
                }
                return count;
            }

            static MLibrary Skip(Action<int, string> problem, int line, string text)
            {
                problem(line, text);
                return null;
            }

            bool Rejected(LayoutSection section, string reason, bool location = false, int line = 0, bool strict = false)
            {
                if (line == 0)
                    line = location && section?.LocationLine > 0 ? section.LocationLine : section?.SizeLine > 0 ? section.SizeLine :
                        section?.ImageLine > 0 ? section.ImageLine : section?.Line ?? 0;
                if (keep && !strict)
                {
                    Problem(line, $"「{state}」{reason}，照样摆上了；不要它就写 显示=否");
                    return false;
                }
                Problem(line, $"「{state}」{reason}，这一状态用内置排列");
                Clear(window);
                return true;
            }

            void Set(MirControl control, LayoutSection section, Point? location, bool allowImages, Action<int, string> problem)
            {
                var changes = Changes.GetOrCreateValue(window);
                if (section.Images != null)
                {
                    if (!allowImages || control is MirItemCell) problem(section.ImageLine, "这个控件的图由程序切换，不能在文件里改");
                    else if (control is not MirImageControl image) problem(section.ImageLine, "这个控件不用图，跳过这一项");
                    else if (!FindLibrary(section.Library, out var library)) problem(section.ImageLine, $"没有「{section.Library}」这个图库，这一项用内置的");
                    else if (Missing(library, section.Images) is { } index) problem(section.ImageLine, $"「{section.Library}」里没有 {index} 号图，这一项用内置的。要是新加的图，看看客户端更新了没有");
                    else
                    {
                        SetImage(image, library, section.Images, changes);
                        // 自己定了大小的窗口（NPC 对话这类）换底图时跟着新图走，不然新图只露出一角
                        if (control == window && section.Size == null && !image.AutoSize && section.Images[0] >= 0)
                        {
                            var old = image.Size;
                            changes.Add(() => image.Size = old);
                            image.Size = library.GetSize(section.Images[0]);
                        }
                    }
                }
                if (section.Size is { } size)
                {
                    var old = control.Size;
                    if (control is MirImageControl { AutoSize: true } sized)
                    {
                        sized.AutoSize = false;
                        changes.Add(() => sized.AutoSize = true);
                    }
                    else if (control is MirLabel { AutoSize: true } label)
                    {
                        label.AutoSize = false;
                        changes.Add(() => label.AutoSize = true);
                    }
                    // 还原是倒着做的：先放回大小，再改回跟图走。格子没有自己的图，只改回跟图走还是文件里的大小
                    changes.Add(() => control.Size = old);
                    control.Size = size;
                }
                if (location is { } point)
                {
                    var old = control.Location;
                    changes.Add(() => control.Location = old);
                    control.Location = point;
                }
                if (control != window) LayoutPieces.SetLook(control, section.Look, changes, problem);
            }
        }

        private static readonly Dictionary<(string, string, string), (LayoutSection Section, long Until)> Areas = new();

        /// <summary>换了一套界面，记着的作废。</summary>
        internal static void Forget() => Areas.Clear();

        /// <summary>程序画的那块写了「层=顶」，要盖在窗口底图上面。</summary>
        internal static bool AreaOnTop(string name, string state, string target)
        {
            Area(name, state, target, Rectangle.Empty);
            return Areas[(name, state, target)].Section?.Look.Under == false;
        }

        /// <summary>开头写这个的段，窗口的每种状态都用。</summary>
        public const string AnyState = "所有状态/";

        /// <summary>程序自己画内容的那块地方（小地图的地图、聊天的文字、对话的正文）。没写就是 fallback。</summary>
        internal static Rectangle Area(string name, string state, string target, Rectangle fallback)
        {
            // 小地图和人物内观每帧都来问，同一帧附近不反复翻文件
            var key = (name, state, target);
            if (!Areas.TryGetValue(key, out var known) || known.Until <= Environment.TickCount64)
            {
                var file = Find(name);
                known = (file?.Find(state + "/" + target) ?? file?.Find(AnyState + target), Environment.TickCount64 + 500);
                Areas[key] = known;
            }
            var section = known.Section;
            return section == null ? fallback : new Rectangle(section.Location ?? fallback.Location, section.Size ?? fallback.Size);
        }

        /// <summary>
        /// 没有单独分状态的窗口都用「常规」这一种状态，打开时套一遍。
        /// 它们的代码只在创建时摆一次，文件里写了的项以文件为准。
        /// </summary>
        internal static void BindRest(MirControl scene)
        {
            foreach (var window in scene.Controls.ToArray()) Bind(window);
        }

        /// <summary>晚一点才建的窗口（货币板）自己来报到。</summary>
        internal static void Bind(MirControl window)
        {
            string name = window.GetType().Name;
            if (window.GetType().Namespace != typeof(MirScenes.Dialogs.MainDialog).Namespace || name == BagLayouts.File ||
                window is MirScenes.Dialogs.MainButtonBar || PanelLayouts.States(name).Count > 0) return;
            void Reload()
            {
                Restore(window);
                Apply(window, name, PanelLayouts.PlainState, 0);
            }
            Reload();
            window.VisibleChanged += (_, _) =>
            {
                if (window.Visible) Reload();
            };
        }

        /// <summary>确认框、输入框、数量框：弹出来时套一遍，换了大小重新居中。</summary>
        internal static void ApplyBox(MirControl box, string state)
        {
            if (Apply(box, box.GetType().Name, state, 0) > 0)
                box.Location = new Point((Settings.ScreenWidth - box.Size.Width) / 2, (Settings.ScreenHeight - box.Size.Height) / 2);
        }

        /// <summary>供编辑器和验收读取内置排列。只返回文本，游戏运行时不写布局文件。</summary>
        internal static string ExportPanel(MirControl window, string state)
        {
            string name = window.GetType().Name;
            if (!PanelLayouts.States(name).Contains(state)) throw new ArgumentException("窗口状态不匹配", nameof(state));
            var text = new System.Text.StringBuilder();
            var controls = Named(window);
            controls.Add("窗口", window);
            foreach (var (target, control) in controls)
            {
                if (PanelLayouts.LockedReason(name, target) != null) continue;
                text.AppendLine($"[{state}/{target}]");
                if (control != window) text.AppendLine($"位置={control.Location.X},{control.Location.Y}");
                if (control is not (MirLabel { AutoSize: true } or MirImageControl { AutoSize: true }) &&
                    control.Size is { Width: > 0, Height: > 0 } size)
                    text.AppendLine($"大小={size.Width},{size.Height}");
                if (PanelLayouts.CodeImage(name, target) || control is not MirImageControl { Library: not null } image) continue;
                string library = typeof(Libraries).GetFields(BindingFlags.Static | BindingFlags.Public)
                    .FirstOrDefault(f => f.FieldType == typeof(MLibrary) && f.GetValue(null) == image.Library)?.Name;
                int[] indexes = image is MirButton button
                    ? [button.BaseIndex, button.HoverIndex, button.PressedIndex, button.DisabledIndex]
                    : [image.Index];
                if (library != null && indexes[0] >= 0)
                    text.AppendLine($"图={library},{string.Join(",", indexes.TakeWhile(i => i >= 0))}");
            }
            return text.ToString();
        }

        private static void SetImage(MirImageControl image, MLibrary library, int[] indexes, List<Action> changes)
        {
            var oldLibrary = image.Library;
            var button = image as MirButton;
            // 按钮的 Index 会随鼠标和禁用状态变，要存没变过的那个
            int index = button?.BaseIndex ?? image.Index, hover = button?.HoverIndex ?? 0,
                pressed = button?.PressedIndex ?? 0, disabled = button?.DisabledIndex ?? 0;
            changes.Add(() =>
            {
                image.Library = oldLibrary;
                image.Index = index;
                if (button == null) return;
                button.HoverIndex = hover;
                button.PressedIndex = pressed;
                button.DisabledIndex = disabled;
            });
            image.Library = library;
            if (indexes[0] < 0)
            {
                // 平常没有图、鼠标碰到才亮的按钮：点的范围按亮起来那张算
                var old = image.Size;
                var size = indexes.Where(i => i >= 0).Select(library.GetSize).FirstOrDefault(old);
                bool auto = image.AutoSize;
                image.AutoSize = false;
                image.Size = size;
                changes.Add(() =>
                {
                    image.Size = old;
                    image.AutoSize = auto;
                });
            }
            image.Index = indexes[0];
            if (button == null) return;
            if (indexes.Length > 1) button.HoverIndex = indexes[1];
            if (indexes.Length > 2) button.PressedIndex = indexes[2];
            if (indexes.Length > 3) button.DisabledIndex = indexes[3];
        }

        /// <summary>这一段写的图，玩家的客户端里都有。</summary>
        public static bool HasImages(LayoutSection section) =>
            section?.Images != null && FindLibrary(section.Library, out var library) && Missing(library, section.Images) == null;

        private static int? Missing(MLibrary library, int[] indexes)
        {
            foreach (int index in indexes)
                if (index >= 0 && library.GetSize(index) is not { Width: > 0, Height: > 0 }) return index;
            return null;
        }

        /// <summary>窗口自己查出布局不能用时报一次，文件没改就不重复报。</summary>
        public static void Problem(string name, int line, string text)
        {
            if (Open(name, out string path) is { } cached) Once(cached, path, line, text);
        }

        private static void Once(Cached cached, string path, int line, string text)
        {
            if (cached.Reported.Count > MaximumReports || !cached.Reported.Add(line + text)) return;
            if (cached.Reported.Count <= MaximumReports) Report(path, line, text);
            else Report(path, line, "错误太多，后面的不再逐条列出");
        }

        /// <summary>界面套自带的图库先找，同名时顶替引擎的：买来的 Prguse 和引擎的 Prguse 不是一回事。</summary>
        private static bool FindLibrary(string name, out MLibrary library) =>
            (library = InterfaceImages.Current?.Pictures?.Find(name) ?? BuiltInLibrary(name)) != null;

        internal static MLibrary BuiltInLibrary(string name)
        {
            _libraries ??= new Dictionary<string, MLibrary>(typeof(Libraries).GetFields(BindingFlags.Static | BindingFlags.Public)
                .Where(field => field.FieldType == typeof(MLibrary))
                .ToDictionary(field => field.Name, field => (MLibrary)field.GetValue(null)), StringComparer.OrdinalIgnoreCase)
            {
                // 这三个在代码里的名字和 Data 里的文件名不一样，手册写的是文件名
                ["StateItem"] = Libraries.StateItems,
                ["DNItems"] = Libraries.FloorItems,
                ["MMap"] = Libraries.MiniMap,
            };
            return _libraries.GetValueOrDefault(name);
        }

        /// <summary>一行（一个格子、一张角色卡）里面有名字的部件。</summary>
        internal static IEnumerable<(string Name, MirControl Control)> RowParts(MirControl row) =>
            (row is MirItemCell) ? [] : row.GetType().GetFields(Fields)
                .Where(field => field.Name[0] is not ('_' or '<') && field.GetValue(row) is MirControl { IsDisposed: false } child && child.Parent == row)
                .Select(field => (field.Name, (MirControl)field.GetValue(row)));

        private static MirControl RowPart(MirControl row, string part) => RowParts(row).FirstOrDefault(p => p.Name == part).Control;

        /// <summary>窗口里有名字的控件：字段名对应控件，数组写成 Grid[0]。只收真在这个窗口里面的。</summary>
        private static Dictionary<string, MirControl> Named(MirControl window)
        {
            var named = new Dictionary<string, MirControl>(StringComparer.Ordinal);
            void Add(object value, string name)
            {
                if (value is not MirControl control || control.IsDisposed) return;
                for (var parent = control.Parent; parent != null; parent = parent.Parent)
                    if (parent == window) { named.TryAdd(name, control); return; }
            }

            for (var type = window.GetType(); type != null && (type.Namespace != typeof(MirControl).Namespace ||
                 type == typeof(GameShopCell) || type == typeof(GameShopViewer) || type == typeof(MirMessageBox) ||
                 type == typeof(MirInputBox) || type == typeof(MirAmountBox)); type = type.BaseType)
                foreach (var field in type.GetFields(Fields))
                {
                    // 自动属性的字段名是 <名字>k__BackingField
                    string name = field.Name[0] == '<' ? field.Name[1..field.Name.IndexOf('>')] : field.Name;
                    object value = field.GetValue(window);
                    if (value is MirControl) Add(value, name);
                    else if (value is IList list && value is not Array { Rank: > 1 })
                        for (int i = 0; i < list.Count; i++) Add(list[i], $"{name}[{i}]");
                }
            return named;
        }
    }
}
