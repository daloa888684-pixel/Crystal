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
        /// <summary>选了版本补丁以后，由选区那边填补丁目录，补丁里的布局优先。空着就只看客户端目录。</summary>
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
            foreach (string root in new[] { PatchDirectory, AppContext.BaseDirectory })
            {
                if (string.IsNullOrEmpty(root)) continue;
                string candidate = Path.Combine(root, DirectoryName, window + ".txt");
                var info = new FileInfo(candidate);
                if (!info.Exists) continue;

                path = candidate;
                if (Files.TryGetValue(candidate, out var cached) && cached.Written == info.LastWriteTimeUtc && cached.Length == info.Length)
                    return cached;
                cached = new Cached { Written = info.LastWriteTimeUtc, Length = info.Length };
                cached.File = LayoutFile.Load(candidate, (line, text) => Report(candidate, line, text));
                Files[candidate] = cached;
                return cached;
            }
            return null;
        }

        private static void Report(string path, int line, string text) =>
            CMain.SaveError($"配置报错｜{DirectoryName}\\{Path.GetFileName(path)}｜{(line > 0 ? $"第 {line} 行｜" : string.Empty)}{text}");

        /// <summary>把上次 Apply 改过的控件放回去。</summary>
        public static void Restore(MirControl window)
        {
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
            var cached = Open(name, out string path);
            if (cached?.File == null) return 0;

            void Problem(int line, string text) => Once(cached, path, line, text);

            int applied = 0;
            string prefix = state + "/";
            Dictionary<string, MirControl> controls = null;
            foreach (var (key, section) in cached.File.Sections)
            {
                if (!key.StartsWith(prefix, StringComparison.Ordinal)) continue;
                string target = key[prefix.Length..];
                bool images = !codeImages.Contains(target);
                if (target == "窗口")
                {
                    // 窗口摆在屏幕哪里由各处代码和玩家拖动决定，文件不管
                    if (section.Location.HasValue) Problem(section.Line, "窗口自己不能写位置，跳过这一项");
                    Set(window, section, null, images, Problem);
                    applied++;
                    continue;
                }

                controls ??= Named(window);
                if (target.EndsWith("[*]"))
                {
                    string array = target[..^3];
                    int count = 0;
                    for (; controls.TryGetValue($"{array}[{count}]", out var cell); count++)
                        Set(cell, section, section.GridOrigin.HasValue ? section.GridCell(pageCells > 0 ? count % pageCells : count) : section.Location, images, Problem);
                    if (count == 0) Problem(section.Line, $"窗口里没有「{array}」这一组，跳过这一段");
                    applied += count;
                }
                else if (controls.TryGetValue(target, out var control))
                {
                    Set(control, section, section.Location, images, Problem);
                    applied++;
                }
                else Problem(section.Line, $"窗口里没有「{target}」，跳过这一段");
            }
            return applied;

            void Set(MirControl control, LayoutSection section, Point? location, bool allowImages, Action<int, string> problem)
            {
                var changes = Changes.GetOrCreateValue(window);
                if (section.Images != null)
                {
                    if (!allowImages || control is MirItemCell) problem(section.ImageLine, "这个控件的图由程序切换，不能在文件里改");
                    else if (control is not MirImageControl image) problem(section.ImageLine, "这个控件不用图，跳过这一项");
                    else if (!FindLibrary(section.Library, out var library)) problem(section.ImageLine, $"没有「{section.Library}」这个图库，这一项用内置的");
                    else if (Missing(library, section.Images) is { } index) problem(section.ImageLine, $"「{section.Library}」里没有 {index} 号图，这一项用内置的。要是新加的图，看看客户端更新了没有");
                    else SetImage(image, library, section.Images, changes);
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
            }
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
                if (library.GetSize(index) is not { Width: > 0, Height: > 0 }) return index;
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

        private static bool FindLibrary(string name, out MLibrary library)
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
            return _libraries.TryGetValue(name, out library) && library != null;
        }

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

            for (var type = window.GetType(); type != null && type.Namespace != typeof(MirControl).Namespace; type = type.BaseType)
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
