#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Client.MirScenes;

internal static class ClientPageLayout
{
    internal enum Page { Npc, Notice, Quest }
    internal enum Kind { Command, Web, Colour, Monster, Npc, Item }
    internal readonly record struct Part(int Start, Kind Kind, string Text, string Target);
    internal readonly record struct Line(string Text, IReadOnlyList<Part> Parts);

    private const RegexOptions Options = RegexOptions.NonBacktracking | RegexOptions.CultureInvariant;
    private static readonly Regex Command = new(@"<(?<text>[^<>\r\n]*?)/(?<value>@[^<>\r\n]*)>", Options);
    private static readonly Regex Colour = new(@"\{(?<text>[^{}\r\n]*?)/(?<value>[^{}\r\n]*)\}", Options);
    private static readonly Regex Web = new(@"\((?<text>[^()\r\n]*?)/(?<value>https?://[^()\s<>]+)\)", Options | RegexOptions.IgnoreCase);
    private static readonly Regex Reference = new(
        @"\[(?<type>MONSTER|NPC|ITEM):(?<value>\d+)(?:\|(?<text>[^\]\r\n]+))?\]|<\$(?<type>MONSTER|NPC|ITEM):(?<value>\d+)>",
        Options | RegexOptions.IgnoreCase);

    internal static bool IsWebAddress(string value) =>
        (value.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
         value.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) &&
        Uri.TryCreate(value, UriKind.Absolute, out Uri? address) && address.Host.Length > 0;

    // 按源行定位，向输出追加显示文字。控件只使用输出下标，内层标签不能再次占用同一段。
    internal static Line Compose(Page page, string source, Func<string, string, string?, string?> resolve)
    {
        List<(Match Match, Kind Kind)> tags = new();
        void Find(Regex pattern, Kind kind)
        {
            foreach (Match match in pattern.Matches(source))
                tags.Add((match, kind));
        }

        if (page == Page.Npc) Find(Command, Kind.Command);
        Find(Colour, Kind.Colour);
        if (page != Page.Quest) Find(Web, Kind.Web);
        if (page != Page.Notice)
        {
            foreach (Match match in Reference.Matches(source))
                tags.Add((match, match.Groups["type"].Value.ToUpperInvariant() switch
                {
                    "ITEM" => Kind.Item,
                    "NPC" => Kind.Npc,
                    _ => Kind.Monster
                }));
        }
        if (tags.Count == 0) return new(source, Array.Empty<Part>());

        int cursor = 0;
        StringBuilder output = new(source.Length);
        List<Part> parts = new();
        foreach (var (match, kind) in tags.OrderBy(entry => entry.Match.Index))
        {
            if (match.Index < cursor) continue;
            string value = match.Groups["value"].Value;
            if (kind == Kind.Web && !IsWebAddress(value)) continue;
            string caption = match.Groups["text"].Value;
            if (kind is Kind.Item or Kind.Monster or Kind.Npc)
            {
                string? name = resolve(kind.ToString().ToUpperInvariant(), value, caption.Length != 0 ? caption : null);
                caption = string.IsNullOrEmpty(name) ? "LINK_" + value : name;
            }
            if (kind != Kind.Colour && caption.Contains('{'))
                caption = Colour.Replace(caption, m => m.Groups["text"].Value);

            output.Append(source, cursor, match.Index - cursor);
            parts.Add(new Part(output.Length, kind, caption, value));
            output.Append(caption);
            cursor = match.Index + match.Length;
        }
        output.Append(source, cursor, source.Length - cursor);
        return new(output.ToString(), parts);
    }
}
