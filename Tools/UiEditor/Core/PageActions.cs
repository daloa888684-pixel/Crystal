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

    private static string Bare(string page) => page.Trim() is ['[', .. var name, ']'] ? name : page.Trim();

    public static bool IsHeader(string line) => line.StartsWith('[') && line.TrimEnd().EndsWith(']');

    public static void Replace(ScriptDocument document, string page, IEnumerable<string> body)
    {
        var (start, count) = Find(document.Lines, page) ?? throw new UserException($"找不到 {page} 这一页");
        document.Lines.RemoveRange(start, count);
        document.Lines.InsertRange(start, body);
    }

    /// <summary>逐行问引擎认不认。Line 是在这一页里的第几行，从 0 数。pages 是能跳过去的页，带 @。</summary>
    public static List<Problem> Check(IReadOnlyList<string> body, IEnumerable<string> pages)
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
                string word = line[1..].Trim().Split(' ', '(')[0].ToUpperInvariant();
                switch (word)
                {
                    case "IF" or "OR": act = false; break;
                    case "ACT" or "ELSEACT": act = true; break;
                    case "SAY" or "ELSESAY": act = null; break;
                    case "INSERT" or "INCLUDE" or "CALL" or "CALLEX": break;
                    default: problems.Add(new(Level.Error, i, $"引擎没有 #{word} 这种段落，常用的是 #IF、#ACT、#ELSEACT")); break;
                }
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
        return problems;
    }

    /// <summary>插入菜单。{物品} 会先弹出挑物品，{脚本号} 换成当前窗口号。</summary>
    public static readonly (string Group, string Name, string Line)[] Snippets =
    [
        ("给东西", "给一件物品", "GIVEITEM {物品} 1"),
        ("给东西", "给金币", "GIVEGOLD 10000"),
        ("给东西", "给元宝", "GIVECREDIT 100"),
        ("给东西", "给经验", "GIVEEXP 10000"),
        ("收东西", "收一件物品", "TAKEITEM {物品} 1"),
        ("收东西", "扣金币", "TAKEGOLD 10000"),
        ("收东西", "扣元宝", "TAKECREDIT 100"),
        ("去哪里", "传送到地图坐标", "MOVE 0 330 330"),
        ("去哪里", "跳到另一页", "GOTO @页名"),
        ("说句话", "屏幕提示", "LOCALMESSAGE \"写你要说的话\" Hint"),
        ("说句话", "聊天框提示", "LOCALMESSAGE \"写你要说的话\" System"),
        ("说句话", "全服公告", "GLOBALMESSAGE \"<$USERNAME> 写你要说的话\" System"),
        ("界面", "关掉这个窗口", "UICLOSE {窗口}"),
        ("界面", "换掉一个控件的字", "UISETTEXT {窗口} 1 \"新的字\""),
        ("条件", "等级够", "LEVEL >= 30"),
        ("条件", "金币够", "CHECKGOLD >= 10000"),
        ("条件", "元宝够", "CHECKCREDIT >= 100"),
        ("条件", "身上有物品", "CHECKITEM {物品} 1"),
        ("条件", "背包有空格", "HASBAGSPACE >= 1"),
    ];

    /// <summary>先查够不够再扣，再给东西。照着改最不容易写漏。</summary>
    public static readonly string[] BuyExample =
    [
        "#IF", "CHECKGOLD >= 10000", "HASBAGSPACE >= 1",
        "#ACT", "TAKEGOLD 10000", "GIVEITEM {物品} 1", "LOCALMESSAGE \"换到了\" Hint",
        "#ELSEACT", "LOCALMESSAGE \"金币不够 10000，或者背包满了\" System",
    ];
}
