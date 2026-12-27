using System.Globalization;
using System.Text.RegularExpressions;

public static class RegexFunctions
{
    // 限定为同一对尖括号之间的文字，不能跨到另一个标记上。
    public static readonly Regex ChatTags = new(@"<([^<>\r\n]*)>", RegexOptions.NonBacktracking);
    public static readonly Regex ChatItemLinks = new(@"<([^<>\r\n]*/[^<>\r\n]*)>", RegexOptions.NonBacktracking);

    public static string SeperateCamelCase(this string value)
    {
        return Regex.Replace(value, "((?<=[a-z])[A-Z]|[A-Z](?=[a-z]))", " $1").Trim();
    }

    public readonly record struct ChatLink(int Start, int Length, string Name, ulong Id);

    public static IEnumerable<ChatLink> ItemLinks(string text)
    {
        if (string.IsNullOrEmpty(text) || !text.Contains('<')) yield break;
        foreach (Match match in ChatItemLinks.Matches(text))
        {
            string body = match.Groups[1].Value;
            int slash = body.LastIndexOf('/');
            if (slash < 1 || body.AsSpan(0, slash).Trim().IsEmpty ||
                !ulong.TryParse(body.AsSpan(slash + 1), NumberStyles.None, CultureInfo.InvariantCulture, out ulong id) ||
                id == 0) continue;
            yield return new ChatLink(match.Index, match.Length, body[..slash], id);
        }
    }

    public static string CleanChatString(string text, Action<ChatLink, string> place = null)
    {
        if (string.IsNullOrEmpty(text) || !text.Contains('<')) return text ?? string.Empty;
        var visible = new System.Text.StringBuilder(text.Length);
        int start = 0;
        foreach (var link in ItemLinks(text))
        {
            visible.Append(text, start, link.Start - start);
            place?.Invoke(link, visible.ToString());
            visible.Append(link.Name);
            start = link.Start + link.Length;
        }
        return visible.Append(text, start, text.Length - start).ToString();
    }

    // 在可见文本上量宽，返回的每行保留原始标记，物品和完整字符都不从中间拆开。
    public static IEnumerable<string> ChatRows(string text, Func<string, bool> fits)
    {
        text ??= "";
        using var links = ItemLinks(text).GetEnumerator();
        bool hasLink = links.MoveNext();
        var visible = new System.Text.StringBuilder();
        int start = 0;
        for (int i = 0; i < text.Length;)
        {
            bool isLink = hasLink && links.Current.Start == i;
            int size = isLink ? links.Current.Length : StringInfo.GetNextTextElementLength(text, i);
            string part = isLink ? links.Current.Name : text.Substring(i, size);
            visible.Append(part);
            if (i > start && !fits(visible.ToString()))
            {
                yield return text[start..i];
                start = i;
                visible.Clear().Append(part);
            }
            i += size;
            if (isLink) hasLink = links.MoveNext();
        }
        yield return text[start..];
    }
}
