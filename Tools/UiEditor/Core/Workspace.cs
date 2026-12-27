// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing;
using System.Reflection;

namespace UiEditor;

/// <summary>编辑动作。每个动作只改对应的行，改完由界面重新交给引擎读一遍。</summary>
public static class Workspace
{
    private static readonly Dictionary<string, (Size Size, string[] Tail)> Defaults = new()
    {
        ["UITEXT"] = (new(120, 20), ["\"文字\""]),
        ["UIIMAGE"] = (new(64, 64), ["Prguse2/361"]),
        ["UIBUTTON"] = (new(100, 28), ["\"按钮\"", ""]),
        ["UIICON"] = (new(48, 48), ["Prguse2/361", ""]),
        ["UIITEM"] = (new(40, 40), ["WoodenSword"]),
        ["UIPROGRESS"] = (new(160, 20), ["50", "100"]),
        ["UIINPUT"] = (new(160, 24), ["20", "\" \""]),
        ["UICHECK"] = (new(140, 24), ["0", "\"勾选\""]),
        ["UILIST"] = (new(160, 80), ["\"第一条|第二条|第三条\""]),
    };

    /// <summary>放一个新控件。返回它所在的行。</summary>
    public static int AddControl(ScriptDocument document, UiWindow window, string command, Point at, string page, Size? size = null, string? image = null)
    {
        var (wanted, rest) = Defaults[command];
        var box = Fit(new Rectangle(at, size ?? wanted), window);
        rest = rest.ToArray();
        if (image != null) rest[0] = image;
        if (rest[^1].Length == 0) rest[^1] = page;
        return Insert(document, window, $"{command} {window.Tokens[1]} {FreeId(window, [])} {box.X} {box.Y} {box.Width} {box.Height} {string.Join(' ', rest)}");
    }

    /// <summary>复制控件，内容照抄，换新号，往右下错开一点。</summary>
    public static List<int> Duplicate(ScriptDocument document, UiWindow window, IEnumerable<string[]> controls, Point offset)
    {
        var lines = new List<int>();
        var used = new List<int>();
        int at = InsertPoint(window);
        foreach (var tokens in controls)
        {
            var copy = tokens.ToArray();
            int id = FreeId(window, used);
            used.Add(id);
            copy[1] = window.Tokens[1];
            copy[2] = id.ToString();
            if (copy.Skip(3).Take(4).All(t => int.TryParse(t, out _)))
            {
                var box = Fit(new Rectangle(int.Parse(copy[3]) + offset.X, int.Parse(copy[4]) + offset.Y, int.Parse(copy[5]), int.Parse(copy[6])), window);
                (copy[3], copy[4], copy[5], copy[6]) = (box.X.ToString(), box.Y.ToString(), box.Width.ToString(), box.Height.ToString());
            }
            document.Lines.Insert(at, string.Join(' ', copy));
            lines.Add(at++);
        }
        return lines;
    }

    private static int Insert(ScriptDocument document, UiWindow window, string line)
    {
        int at = InsertPoint(window);
        document.Lines.Insert(at, line);
        return at;
    }

    /// <summary>新控件写在最后一个没有条件的控件后面，这样它在最上层，也不会掉进别人的条件里。</summary>
    private static int InsertPoint(UiWindow window)
    {
        int last = window.Line;
        foreach (var style in new[] { window.Options, window.Persist }) if (style != null && style.SameBlock(window.Action)) last = Math.Max(last, style.Line);
        foreach (var control in window.Controls) if (control.Action.SameBlock(window.Action)) last = Math.Max(last, control.Line);
        return last + 1;
    }

    private static int FreeId(UiWindow window, IEnumerable<int> more)
    {
        var used = window.Controls.Select(c => int.TryParse(c.Id, out int id) ? id : 0).Concat(more).ToHashSet();
        int next = used.DefaultIfEmpty(0).Max() + 1;
        if (next > ushort.MaxValue) for (next = 1; used.Contains(next);) next++;
        return next;
    }

    /// <summary>把一个框收进窗口里面，标题栏那一条不能放。</summary>
    public static Rectangle Fit(Rectangle box, UiWindow window)
    {
        int width = Math.Clamp(box.Width, 1, Math.Max(1, window.Width)), height = Math.Clamp(box.Height, 1, Math.Max(1, window.Height - window.Top));
        return new Rectangle(Math.Clamp(box.X, 0, Math.Max(0, window.Width - width)),
            Math.Clamp(box.Y, window.Top, Math.Max(window.Top, window.Height - height)), width, height);
    }

    public static void SetBounds(ScriptDocument document, UiControl control, Rectangle box)
    {
        if (!control.Movable) return;
        box = Fit(box, control.Window);
        document.SetToken(control.Line, 3, box.X.ToString());
        document.SetToken(control.Line, 4, box.Y.ToString());
        document.SetToken(control.Line, 5, box.Width.ToString());
        document.SetToken(control.Line, 6, box.Height.ToString());
    }

    public static void Delete(ScriptDocument document, IEnumerable<int> lines)
    {
        foreach (int line in lines.Distinct().OrderDescending()) document.Lines.RemoveAt(line);
    }

    /// <summary>
    /// 换前后层：先写的在下面，后写的盖上去。只能在同一段 #ACT 里换，跨了条件就等于改了显示条件，不做。
    /// 返回换到了哪一行；动不了返回 -1。
    /// </summary>
    public static int Reorder(ScriptDocument document, UiControl control, int direction, bool toEnd)
    {
        var peers = control.Window.Controls.Where(c => c.Action.SameBlock(control.Action)).OrderBy(c => c.Line).Select(c => c.Line).ToList();
        int from = peers.IndexOf(control.Line), to = toEnd ? (direction > 0 ? peers.Count - 1 : 0) : from + direction;
        if (to < 0 || to >= peers.Count || to == from) return -1;
        string moving = document.Lines[peers[from]];
        for (int i = from; i != to; i += Math.Sign(to - from)) document.Lines[peers[i]] = document.Lines[peers[i + Math.Sign(to - from)]];
        document.Lines[peers[to]] = moving;
        return peers[to];
    }

    /// <summary>UIOPTIONS、UIPERSIST 不是每个窗口都写。没有就补一行，有就只改那一段。</summary>
    public static void SetStyle(ScriptDocument document, UiWindow window, string command, int index, string value)
    {
        var existing = command == "UIOPTIONS" ? window.Options : window.Persist;
        if (existing != null) { document.SetToken(existing.Line, index, value); return; }
        var tokens = LimitFinder.Safe([command, .. new string[UiSchema.Commands[command].Length]], window);
        tokens[index] = value;
        document.Lines.Insert(window.Line + 1, string.Join(' ', tokens));
    }

    /// <summary>在文件末尾加一页。名字被占用时自动换一个，返回真正用的名字（带 @）。</summary>
    public static string AddPage(ScriptDocument document, string name, params string[] body)
    {
        name = "@" + name.TrimStart('@');
        string unique = name;
        for (int n = 2; document.Lines.Any(l => l.Equals("[" + unique + "]", StringComparison.OrdinalIgnoreCase)); n++) unique = name + n;
        if (document.Lines.Count > 0 && document.Lines[^1].Trim().Length > 0) document.Lines.Add("");
        document.Lines.Add($"[{unique}]");
        document.Lines.Add("#ACT");
        document.Lines.AddRange(body);
        return unique;
    }

    public static readonly string[] TemplateNames = Assembly.GetExecutingAssembly().GetManifestResourceNames()
        .Where(n => n.StartsWith("模板/")).Select(n => n[3..]).Order(StringComparer.Ordinal).ToArray();

    public static string Template(string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("模板/" + name)!;
        return new StreamReader(stream).ReadToEnd().Replace("\r\n", "\n").Replace("\n", "\r\n");
    }

    /// <summary>
    /// 这个文件要是在服务端的 NPCs 里，看看 00Default 引用了哪些文件，把里面的页名收集起来。
    /// 按钮指到这些页时不用提醒。
    /// </summary>
    public static HashSet<string> OtherPages(string? path)
    {
        var pages = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var folder = Path.GetDirectoryName(path); !string.IsNullOrEmpty(folder); folder = Path.GetDirectoryName(folder))
        {
            string root = Path.Combine(folder, "00Default.txt");
            if (!File.Exists(root)) continue;
            string envir = Path.GetDirectoryName(folder) ?? folder;
            var queue = new Queue<string>([root]);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool included = false;
            while (queue.TryDequeue(out var file))
            {
                file = Path.GetFullPath(file);
                if (!seen.Add(file) || seen.Count > 500) continue;
                included |= file.Equals(path, StringComparison.OrdinalIgnoreCase);
                try
                {
                    foreach (string line in File.ReadLines(file))
                    {
                        if (line.StartsWith("[@") && line.EndsWith(']')) pages.Add(line);
                        else if (line.StartsWith("#INSERT", StringComparison.OrdinalIgnoreCase) &&
                            line.Split(' ', StringSplitOptions.RemoveEmptyEntries) is [_, { Length: > 2 } target, ..])
                            queue.Enqueue(Path.Combine(envir, target[1..^1].Replace('\\', Path.DirectorySeparatorChar)));
                    }
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            }
            return included ? pages : [];
        }
        return pages;
    }
}
