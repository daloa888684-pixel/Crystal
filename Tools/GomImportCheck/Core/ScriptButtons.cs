using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using GomImportCheck.Import;
using Server.MirEnvir;

namespace GomImportCheck;

public sealed partial class ScriptConverter
{
    internal const string MenuFile = "Configs/MainButtons.ini";
    private sealed record MenuStyle(int Id, string Library, int Image, int Hover, int Press, int X, int Y,
        string Title, string Hint);
    private readonly Dictionary<MenuStyle, string> _buttonNames = [];
    private readonly Dictionary<int, string> _buttonPages = [];
    private readonly HashSet<int> _missingSpace = [];
    private string _menuProblem = "";

    // 只允许主界面按钮条本来就会读取的图库。按钮位置按左上角算，负坐标在两边的含义不同。
    private static readonly HashSet<string> MenuLibraries = new(StringComparer.OrdinalIgnoreCase)
    {
        "Prguse", "Prguse2", "Prguse3", "UI_32bit", "BuffIcon", "Help", "Title", "MagIcon", "MagIcon2",
        "Items", "StateItems", "StateItem", EtMenuLibrary
    };
    private const string EtMenuLibrary = "NewopUI";
    private static readonly Regex ButtonPage = new(@"^\[@ButtonClick([1-9]|1[0-9]|20)\]$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex ButtonNumber = new(@"<\$(LEVEL|REBIRTH|RELEVEL|REBORN|STR\(U[0-9]{1,4}\))>",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static bool MenuId(string raw, out int id) =>
        int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out id) && id is >= 1 and <= 20;

    private string ReadButton(string[] words, out MenuStyle? style)
    {
        style = null;
        if (words.Length is not (10 or 11)) return "ADDBUTTON 要填九项，最后还可以加一段鼠标提示";
        if (!MenuId(words[2], out int id)) return "按钮序号要填 1 到 20";
        if (!_buttonPages.ContainsKey(id)) return $"请核对 QFunction-0.txt 里唯一的 [@ButtonClick{id}]";
        if (!ushort.TryParse(words[1], NumberStyles.None, CultureInfo.InvariantCulture, out ushort library))
            return "图库序号要填整数";
        string name = _result.Pictures.Library(words[1]);
        if (!MenuLibraries.Contains(name))
            return $"{DialogPictures.ListFile} 第 {library + 1} 行没有可用的主界面图库";
        static bool Image(string value, out ushort image) =>
            ushort.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out image);
        if (!Image(words[3], out var normal) || !Image(words[4], out var hover) || !Image(words[5], out var press))
            return "普通、悬停、按下图号都要填 0 到 65535";
        if (!Image(words[6], out var x) || x > 4000 || !Image(words[7], out var y) || y > 4000)
            return "按钮坐标只认从左上角起算的 0 到 4000";
        if (words[8] is not ("0" or "1")) return "按钮移动标志只认 0 和 1";

        string title = words[9] == "-1" ? "" : words[9];
        // 不把玩家输入或文字变量送给 SETMAINBUTTONTEXT。末词为 ALL 或全服会改变作用范围。
        if (title.Length > 48 || title.Any(char.IsControl) || ButtonNumber.Replace(title, "").IndexOfAny(['<', '>', '$', '%', '"', ';', '\\']) >= 0)
            return "标题只认短文字、等级、转生和明确的 U 数字变量";
        string hint = words.Length == 11 ? words[10] : "";
        if (hint.Length > 120 || hint.Any(char.IsControl) || hint.IndexOfAny(['<', '>', '$', '%']) >= 0)
            return "鼠标提示只认不超过 120 个字符的固定文字";
        hint = string.Join("  ", hint.Split('\\').Select(line => Regex.Replace(line, @"^\d{1,3}/", "")));
        style = new(id, name, normal, hover, press, x, y, title, hint);
        return "";
    }

    // 先收齐同一编号的所有外观，这样先写删除、后写添加，或从不同页面切换样式都能处理。
    private void PrepareButtons(string? server)
    {
        IEnumerable<string[]> Additions()
        {
            foreach (var doc in _docs.Values.Where(d => d.Kind != ScriptKind.Robot))
            foreach (var page in doc.Pages)
            {
                if (MenuStartup(page) || !page.Lines.Any(l => l.Text.StartsWith("ADDBUTTON", StringComparison.OrdinalIgnoreCase))) continue;
                bool act = false;
                foreach (var (_, raw) in page.Lines)
                {
                    if (raw.Length == 0 || raw.Length > LongestLine) continue;
                    string line = Constant(raw);
                    if (line.StartsWith('#'))
                    {
                        act = Regex.IsMatch(line, @"^#\s*(ELSE)?ACT\b", RegexOptions.IgnoreCase);
                        continue;
                    }
                    if (act && line.StartsWith("ADDBUTTON", StringComparison.OrdinalIgnoreCase))
                        yield return TextFile.Columns(TextFile.StripComment(line));
                }
            }
        }

        var adds = Additions().Where(parts => parts.Length > 0 && parts[0].Equals("ADDBUTTON", StringComparison.OrdinalIgnoreCase)).ToList();
        if (adds.Count == 0) return;
        var global = _docs.Values.Where(d => d.Kind == ScriptKind.Global).SelectMany(d => d.Pages).ToList();
        var usedPages = global.Select(p => p.Label).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var sections = new HashSet<int>();
        string existing = "", defaults = "";
        if (server != null)
        {
            string path = Path.Combine(server, MenuFile);
            if (File.Exists(path))
            {
                var file = TextFile.Read(path, MenuFile, false);
                if (file.State != FileState.Normal) { _menuProblem = "底板 MainButtons.ini 无法读取，未加按钮"; return; }
                existing = string.Join("\r\n", file.Lines);
            }
            const string script = "Envir/NPCs/00Default.txt";
            string main = Path.Combine(server, script);
            if (File.Exists(main))
            {
                var file = TextFile.Read(main, script);
                if (file.State != FileState.Normal) { _menuProblem = "底板 00Default.txt 无法读取，未加按钮"; return; }
                string text = string.Join("\r\n", file.Lines);
                usedPages.UnionWith(ServerWriter.Pages(text).Pages.Select(p => p.Name));
                foreach (var (_, body) in ServerWriter.Insertions(server, text))
                    usedPages.UnionWith(ServerWriter.Pages(body).Pages.Select(p => p.Name));
            }
        }
        if (server == null || !File.Exists(Path.Combine(server, MenuFile)))
        {
            // 在扫描器自己的空目录里让引擎生成默认菜单，不能让新配置挤掉默认入口。
            if (!Path.GetFullPath(MainButtons.IniPath).Equals(Path.GetFullPath(Path.Combine(_engine.Sandbox, MenuFile)), StringComparison.OrdinalIgnoreCase))
                throw new UserException("无法在导入工具临时目录生成默认按钮");
            MainButtons.Load();
            existing = defaults = File.ReadAllText(MainButtons.IniPath);
        }

        string section = "";
        foreach (string raw in existing.Split('\n'))
        {
            string line = raw.Trim();
            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                section = line[1..^1].Trim().ToUpperInvariant();
                if (section.StartsWith("BUTTON") && int.TryParse(section[6..], out int slot)) sections.Add(slot);
                continue;
            }
            if (line.Split('=', 2, StringSplitOptions.TrimEntries) is not [var key, var value]) continue;
            switch (key.ToUpperInvariant())
            {
                case "NAME": usedNames.Add(value); break;
                case "PAGE": usedPages.Add("[@_" + value.Trim('[', ']', '@', '_') + "]"); break;
                case "ENABLED" when section == "MAINBUTTONS" && value.ToUpperInvariant() is "FALSE" or "0" or "关" or "否":
                    _menuProblem = "底板 MainButtons.ini 已关闭常驻按钮，未改开关";
                    return;
            }
        }
        foreach (var group in global.Where(p => ButtonPage.IsMatch(p.Label)).GroupBy(p => p.Label, StringComparer.OrdinalIgnoreCase))
        {
            if (group.Count() != 1) continue;
            int id = int.Parse(ButtonPage.Match(group.Key).Groups[1].Value, CultureInfo.InvariantCulture);
            string label = $"[@_GomButtonClick{id}]";
            for (int i = 1; !usedPages.Add(label); i++) label = $"[@_GomButtonClick{id}_{i}]";
            _buttonPages.Add(id, label);
        }

        var available = new Queue<int>(Enumerable.Range(1, MainButtons.MaxButtons).Where(n => !sections.Contains(n)));
        var config = new StringBuilder(defaults.TrimEnd());
        var styles = new HashSet<MenuStyle>();
        foreach (var words in adds)
            if (ReadButton(words, out var style) == "" && style != null) styles.Add(style);
        foreach (var group in styles.GroupBy(s => s.Id).OrderBy(g => g.Key))
        {
            if (group.Count() > available.Count) { _missingSpace.Add(group.Key); continue; }
            foreach (var style in group.OrderBy(s => s.Image).ThenBy(s => s.Title, StringComparer.Ordinal))
            {
                int slot = available.Dequeue();
                string name = $"GomMenu{style.Id}_{slot}";
                for (int i = 1; !usedNames.Add(name); i++) name = $"GomMenu{style.Id}_{slot}_{i}";
                _buttonNames.Add(style, name);
                string text = ButtonNumber.IsMatch(style.Title) ? "" : style.Title;
                bool etMenu = style.Library.Equals(EtMenuLibrary, StringComparison.OrdinalIgnoreCase);
                if (etMenu && (text.Length == 0 || text.All(char.IsDigit)) && style.Hint.Length > 0 && !ButtonNumber.IsMatch(style.Title))
                    text = style.Hint[..Math.Min(18, style.Hint.Length)].TrimEnd();
                int width = etMenu ? Math.Max(1, styles.Where(other => other.Y == style.Y && other.X > style.X)
                    .Select(other => other.X - style.X - 2).Prepend(88).Min()) : 0;
                config.Append($"\r\n\r\n[Button{slot}]\r\nName={name}\r\nShow=False\r\nText={text}\r\nHint={style.Hint}")
                    .Append($"\r\nLibrary={style.Library}\r\nImage={style.Image}\r\nHoverImage={style.Hover}\r\nPressImage={style.Press}")
                    .Append($"\r\nX={style.X}\r\nY={style.Y}\r\nPage={_buttonPages[style.Id]}");
                if (etMenu) config.Append($"\r\nWidth={width}");
            }
        }
        if (_buttonNames.Count > 0) _result.Output[MenuFile] = config + "\r\n";
    }

    private string? MenuCallback(string label)
    {
        var match = ButtonPage.Match(label);
        if (!match.Success || !MenuId(match.Groups[1].Value, out int id) || !_buttonNames.Keys.Any(k => k.Id == id))
            return null;
        return _buttonPages[id];
    }

    private static bool MenuStartup(ScriptPage page) =>
        page.Label.Equals("[@_Startup]", StringComparison.OrdinalIgnoreCase) ||
        page.Label.Equals("[@Startup]", StringComparison.OrdinalIgnoreCase);

    private Rewrite? MenuAction(string line, bool noPlayer)
    {
        if (!line.StartsWith("ADDBUTTON", StringComparison.OrdinalIgnoreCase) &&
            !line.StartsWith("DELBUTTON", StringComparison.OrdinalIgnoreCase)) return null;
        string[] words = TextFile.Columns(TextFile.StripComment(line));
        string name = words[0].ToUpperInvariant();
        if (name is not ("ADDBUTTON" or "DELBUTTON")) return null;
        Rewrite No(string why) => new(Outcome.No, name, [], why);
        if (noPlayer) return No("个人按钮需要当前玩家");
        if (_menuProblem != "") return No(_menuProblem);
        int id;
        MenuStyle? style = null;
        if (name == "DELBUTTON")
        {
            if (words.Length is not (2 or 3) || !MenuId(words[1], out id) || words.Length == 3 && words[2] != "0")
                return No("只能删除自己的 1 到 20 号按钮，第二项留空或填 0");
        }
        else
        {
            string reason = ReadButton(words, out style);
            if (style == null) return No(reason);
            id = style.Id;
        }
        if (_missingSpace.Contains(id)) return No($"MainButtons.ini 的空位放不下第 {id} 号按钮的全部样式");
        string[] group = _buttonNames.Where(p => p.Key.Id == id).Select(p => p.Value).ToArray();
        if (group.Length == 0) return No($"没有找到可用的 {id} 号按钮");
        if (style == null)
            return new(Outcome.Auto, name, group.Select(s => $"HIDEMAINBUTTON {s}").ToArray(), "仅隐藏当前角色的这个按钮");
        if (!_buttonNames.TryGetValue(style, out var current)) return No("未能确认这项按钮的样式");
        var lines = group.Where(s => s != current).Select(s => $"HIDEMAINBUTTON {s}").ToList();
        if (ButtonNumber.IsMatch(style.Title)) lines.Add($"SETMAINBUTTONTEXT {current} {style.Title}");
        lines.Add($"SHOWMAINBUTTON {current}");
        bool movable = words[8] == "1";
        return new(Outcome.Auto, name, lines, $"用常驻按钮 {current}，只点到 {_buttonPages[id]}" +
            (movable ? "，原来能拖动，现改用固定位置" : "") + (style.Hint.Length > 0 ? "，提示保留文字" : ""), movable);
    }

    private void ResetMenu(Action<string, List<string>, bool> add)
    {
        if (_buttonNames.Count == 0) return;
        var lines = _buttonNames.Where(pair => !pair.Key.Library.Equals(EtMenuLibrary, StringComparison.OrdinalIgnoreCase))
            .Select(pair => $"RESETMAINBUTTON {pair.Value}").ToList();
        if (lines.Count > 0) add("[@EnterMap]", ["#ACT", .. lines], true);
    }
}