using System.Text;
using System.Text.RegularExpressions;

namespace Server.MirObjects;

/// <summary>老脚本常用空格和制表符缩进、分隔。读进来先摆齐，后面的解析只认行首和空格。</summary>
internal static class ScriptLayout
{
    private static readonly Regex Directive = new(@"^#(IF|OR|ACT|SAY|ELSEACT|ELSESAY|CALL|CALLEX|INSERT|INCLUDE)(?=[\s(]|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    /// <summary>页名后面跟着说明。不去掉的话引擎不认为上一页到这里结束。</summary>
    private static readonly Regex NotedHeader = new(@"^(\[(?:@[^\[\]]+|TRADE|TYPES|USEDTYPES|QUESTS|RECIPE|SPEECH)\])\s*(?:;|//)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    /// <summary>段落指令和页名前面有空白的，挪到行首；页名后面的说明去掉。别的行原样返回。</summary>
    public static string Head(string line)
    {
        if (line.Length == 0 || line[0] is not (' ' or '\t' or '#' or '[')) return line;
        string text = line.TrimStart(' ', '\t');
        if (Directive.IsMatch(text)) return Spaces(text);
        if (NotedHeader.Match(text) is { Success: true } noted) return noted.Groups[1].Value;
        return text.StartsWith("[@", StringComparison.Ordinal) && text.TrimEnd().EndsWith(']') ? text : line;
    }

    /// <summary>判断和动作里的缩进去掉，引号外的制表符当空格；对话文字一个字都不动。</summary>
    public static void Align(List<string> lines)
    {
        bool command = false;
        for (int i = 0; i < lines.Count; i++)
        {
            string line = lines[i];
            if (line.Length == 0) continue;
            if (Directive.Match(line) is { Success: true } directive)
                command = directive.Groups[1].Value.ToUpperInvariant() is "IF" or "OR" or "ACT" or "ELSEACT" || command && !directive.Groups[1].Value.EndsWith("SAY", StringComparison.OrdinalIgnoreCase);
            else if (line[0] == '[' && line.TrimEnd().EndsWith(']')) command = false;
            else if (command) lines[i] = Spaces(line.TrimStart(' ', '\t'));
        }
    }

    private static string Spaces(string line)
    {
        if (!line.Contains('\t')) return line;
        var text = new StringBuilder(line);
        bool quoted = false;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '"') quoted = !quoted;
            else if (text[i] == '\t' && !quoted) text[i] = ' ';
        }
        return text.ToString().TrimEnd(' ');
    }
}
