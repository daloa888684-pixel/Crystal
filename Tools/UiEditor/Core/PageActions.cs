// SPDX-License-Identifier: GPL-3.0-only
using PatchConverter;

namespace UiEditor;

/// <summary>按钮点了以后跑的那一页：取出来改、放回去、让引擎看每一行认不认。</summary>
public static class PageActions
{
    /// <summary>一页的内容：从页名下一行到下一个页名之前，结尾的空行不算。找不到返回 null。</summary>
    public static (int Start, int Count)? Find(IReadOnlyList<string> lines, string page)
    {
        string key = "[" + Bare(page) + "]";
        for (int i = 0; i < lines.Count; i++)
        {
            if (!lines[i].TrimEnd().Equals(key, StringComparison.OrdinalIgnoreCase)) continue;
            int end = i + 1;
            while (end < lines.Count && !IsHeader(lines[end])) end++;
            while (end > i + 1 && lines[end - 1].Trim().Length == 0) end--;
            return (i + 1, end - i - 1);
        }
        return null;
    }

    /// <summary>一页的内容，找不到返回 null。</summary>
    public static IReadOnlyList<string>? Body(IReadOnlyList<string> lines, string page) =>
        Find(lines, page) is { } at ? lines.Skip(at.Start).Take(at.Count).ToList() : null;

    private static string Bare(string page) => page.Trim() is ['[', .. var name, ']'] ? name : page.Trim();

    public static bool IsHeader(string line) => line.StartsWith('[') && line.TrimEnd().EndsWith(']');

    public static void Replace(ScriptDocument document, string page, IEnumerable<string> body)
    {
        var (start, count) = Find(document.Lines, page) ?? throw new UserException($"找不到 {page} 这一页");
        document.Lines.RemoveRange(start, count);
        document.Lines.InsertRange(start, body);
    }

    /// <summary>逐行问引擎认不认。Line 是在这一页里的第几行，从 0 数。pages 是能跳过去的页，带 @。</summary>
    public static List<Problem> Check(IReadOnlyList<string> body, IEnumerable<string> pages, Func<string, IReadOnlyList<string>?>? pageOf = null)
    {
        var known = pages.Select(Bare).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var problems = new List<Problem>();
        bool? act = null; // null 是说的话，true 是动作，false 是条件
        for (int i = 0; i < body.Count; i++)
        {
            string line = body[i];
            if (line.Trim().Length == 0 || line.StartsWith(';')) continue;
            if (IsHeader(line)) { problems.Add(new(Level.Error, i, "这里不能写页名，另起一页请用「新建一页」")); continue; }
            if (line.StartsWith('#'))
            {
                if (EngineHost.Instance.BadSection(line)) { problems.Add(BadSection(line, i)); continue; }
                string word = line[1..].Trim().Split(' ', '(')[0].ToUpperInvariant();
                if (word is "IF" or "OR") act = false;
                else if (word is "ACT" or "ELSEACT") act = true;
                else if (word is "SAY" or "ELSESAY") act = null;
                continue;
            }
            if (act == null)
            {
                // 忘了写 #ACT 是最常见的错：整页只会当成 NPC 说的话
                string first = line.Trim().Split(' ')[0];
                if (first.Length > 2 && first.All(char.IsAsciiLetterUpper) && EngineHost.Instance.Understand(line, true) == null)
                    problems.Add(new(Level.Warning, i, $"{first} 上面没有 #ACT，引擎会当成 NPC 说的话"));
                continue;
            }
            if (EngineHost.Instance.Understand(line, act.Value) is { } why) { problems.Add(new(Level.Error, i, why)); continue; }

            var tokens = ScriptDocument.Tokens(line.Trim());
            string command = tokens[0].ToUpperInvariant(), target = tokens.Length > 1 ? ScriptDocument.Unquote(tokens[1]) : "";
            if (command is "GOTO" or "CALLEX" && target.StartsWith('@') && !target.Contains('<') && !target.Contains('(') && !known.Contains(target))
                problems.Add(new(Level.Warning, i, $"这个文件里没有 {target} 这一页。它要是写在别的文件里，就不用管"));
            if (command is not ("GIVEITEM" or "TAKEITEM" or "CHECKITEM") || target.Contains('<')) continue;
            if (!EngineHost.Instance.HasItems) problems.Add(new(Level.Info, i, $"「{target}」没有查对错。点主窗口上面的「物品库」选好 Server.MirDB 才能查"));
            else if (EngineHost.Instance.FindItemImage(target) == null) problems.Add(new(Level.Error, i, $"物品库里没有「{target}」"));
        }
        problems.AddRange(PageGuard.Check(body, pageOf));
        return problems.OrderBy(p => p.Line).ToList();
    }

    public static Problem BadSection(string line, int at) =>
        new(Level.Error, at, $"引擎没有 {line.Trim().Split(' ')[0]} 这种段落，常用的是 #IF、#ACT、#ELSEACT。带着它，服务端读到这个文件就停下，会开不起来") { Fatal = true };

    /// <summary>插入菜单。{物品} 会先弹出挑物品，{窗口} 换成当前窗口号，{记号} 换成这一页「领过了」的名字。</summary>
    public static readonly Snippet[] Snippets =
    [
        new("给东西", "给一件物品", "GIVEITEM {物品} 1", "HASBAGSPACE >= 1"),
        new("给东西", "给金币", "GIVEGOLD 10000"),
        new("给东西", "给元宝", "GIVECREDIT 100"),
        new("给东西", "给经验", "GIVEEXP 10000"),
        new("收东西", "收一件物品", "TAKEITEM {物品} 1", "CHECKITEM {物品} 1") { First = true },
        new("收东西", "扣金币", "TAKEGOLD 10000", "CHECKGOLD >= 10000") { First = true },
        new("收东西", "扣元宝", "TAKECREDIT 100", "CHECKCREDIT >= 100") { First = true },
        new("去哪里", "传送到地图坐标", "MOVE 0 330 330"),
        new("去哪里", "跳到另一页", "GOTO @页名"),
        new("说句话", "屏幕提示", "LOCALMESSAGE \"写你要说的话\" Hint"),
        new("说句话", "聊天框提示", "LOCALMESSAGE \"写你要说的话\" System"),
        new("说句话", "全服公告", "GLOBALMESSAGE \"<$USERNAME> 写你要说的话\" System"),
        new("界面", "关掉这个窗口", "UICLOSE {窗口}"),
        new("界面", "换掉一个控件的字", "UISETTEXT {窗口} 1 \"新的字\""),
        new("条件", "每人只领一次", "CALCVAR HUMAN {记号} = 1", "CHKVAR HUMAN {记号} == 0") { First = true },
        new("条件", "等级够", null, "LEVEL >= 30"),
        new("条件", "金币够（只查不扣）", null, "CHECKGOLD >= 10000"),
        new("条件", "元宝够（只查不扣）", null, "CHECKCREDIT >= 100"),
        new("条件", "身上有物品（只查不收）", null, "CHECKITEM {物品} 1"),
        new("条件", "背包有空格", null, "HASBAGSPACE >= 1"),
    ];

    /// <summary>花金币买东西：和一项一项点「给一件物品」「扣金币」出来的一样。</summary>
    public static readonly string[] BuyExample = ["给一件物品", "扣金币"];
}
