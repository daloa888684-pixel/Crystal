using System.Text.RegularExpressions;

public static class NpcAdvancedLayout
{
    private const string EtKeys = "id:x:y:width:height:background:border:color:min:max:hint:prompt:promptColor";
    public const int MaxEtFields = 40;
    public const int MaxFields = 12, MaxItems = 12, MaxInputLength = 120;
    private static readonly Regex Widget = new(@"<(?<type>ProgressBar|Countdown|InputText|InputNum|UserItem|Monster|ItemBox):(?<body>(?:<\$[^<>]*>|[^<>])*)>",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex Rich = new(@"\{(?<content>[^{}|]+)\|(?<style>[^{}|:]+:[^{}|:]+:[01]:[01](?::@[^{}|:\s]+)?)\}",
        RegexOptions.Compiled);
    private static readonly Regex Variable = new(@"<\$[^<>]*>", RegexOptions.Compiled);
    private static readonly Regex Field = new(@"^[A-Za-z][A-Za-z0-9_]{0,19}$", RegexOptions.Compiled);

    public static bool HasWidgets(string line) => !string.IsNullOrEmpty(line) && Widget.IsMatch(line);
    public static bool HasRichText(string line) => !string.IsNullOrEmpty(line) && Rich.IsMatch(line);
    public static bool ValidId(string id) => !string.IsNullOrEmpty(id) && Field.IsMatch(id);

    public static string ExtractWidgets(string line, List<NpcLayoutTag> tags) => Widget.Replace(line, match =>
    {
        var tag = new NpcLayoutTag { Type = match.Groups["type"].Value.ToUpperInvariant(), Raw = match.Value };
        string body = match.Groups["body"].Value;
        string keys = tag.Type switch
        {
            "PROGRESSBAR" => "value:max:x:y:width:height:color",
            "COUNTDOWN" => "seconds:x:y:text:color",
            "INPUTNUM" => EtKeys,
            "INPUTTEXT" when !ValidId(body.Split(':', 2)[0]) => EtKeys,
            "INPUTTEXT" => "id:x:y:width:max:default",
            "USERITEM" => "slot:x:y",
            "MONSTER" => "image:x:y:frame",
            "ITEMBOX" => "id:x:y",
            _ => "",
        };
        string[] names = keys.Split(':');
        string[] values = body.Split(':', names.Length);
        for (int i = 0; i < values.Length; i++) tag.Attr[names[i]] = values[i];
        tags.Add(tag);
        return "";
    });

    public static string ReplaceWidgetVariables(string line, Func<string, string> replace) =>
        Widget.Replace(line, match => Variable.Replace(match.Value, variable =>
            (replace(variable.Value) ?? "").Replace(":", "：").Replace("<", "(").Replace(">", ")")));

    public sealed record RichSpan(string Text, string Foreground = null, string Background = null,
        bool Outline = false, bool Underline = false, string Link = null);

    public static List<RichSpan> RichSpans(string text)
    {
        var spans = new List<RichSpan>();
        int start = 0;
        foreach (Match match in Rich.Matches(text))
        {
            if (match.Index > start) spans.Add(new RichSpan(text[start..match.Index]));
            var style = match.Groups["style"].Value.Split(':', 5);
            spans.Add(new RichSpan(match.Groups["content"].Value, style[0], style[1], style[2] == "1",
                style[3] == "1", style.Length == 5 ? style[4] : null));
            start = match.Index + match.Length;
        }
        if (start < text.Length) spans.Add(new RichSpan(text[start..]));
        return spans;
    }
}
