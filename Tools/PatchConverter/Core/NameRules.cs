using System.Text;
using System.Text.RegularExpressions;

namespace PatchConverter;

/// <summary>从文件名里认出来的东西。Library 为空表示用文件夹名。</summary>
public sealed record NameInfo(string? Library, long Index, int? X, int? Y);

/// <summary>
/// 从图片文件名认编号。只认有把握的写法，拿不准就说认不出，绝不猜。
/// </summary>
public static class NameRules
{
    private const RegexOptions Opt = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    // 坐标不会写成 007 这种补零的样子；补零的多半是编号
    private const string Num = @"[+-]?(?:0|[1-9]\d{0,5})";

    private static readonly Regex Plain = new(@"^\d{1,18}$", Opt);
    private static readonly Regex Tail = new(
        $@"^(?<i>\d{{1,18}})(?:[_\s,，]+x?[=:：]?(?<x>{Num})[_\s,，]+y?[=:：]?(?<y>{Num})|\s*[_]?[\(\[\{{（【]\s*x?[=:：]?\s*(?<x>{Num})\s*[,，_;\s]\s*y?[=:：]?\s*(?<y>{Num})\s*[\)\]\}}）】])$", Opt);
    private static readonly Regex Bracket = new(@"^(?<lib>.*?)\s*[\(\[（【](?<i>\d{1,18})[\)\]）】]$", Opt);
    private static readonly Regex Ordinal = new(@"^第?\s*(?<i>\d{1,18})\s*[张帧号]$", Opt);
    private static readonly Regex Separator = new(@"[\s_\-#]+(?=\d)", Opt);
    private static readonly Regex Generic = new(@"^(?:image|images|img|pic|picture|bitmap|frame|tex|png|bmp|图片|图|帧|编号|序号|no|index|id)$", Opt);
    private static readonly Regex GenericJoined = new(@"^(?:image|img|pic|picture|bitmap|frame|tex|png|bmp|图片|图|帧|编号|序号|no|index|id)(?<i>\d{1,18})$", Opt);

    public static bool TryParse(string stem, string folderName, string template, out NameInfo info, out string reason)
    {
        info = new NameInfo(null, 0, null, null);
        reason = "";
        stem = stem.Trim();

        if (!string.IsNullOrWhiteSpace(template))
        {
            var match = Template(template).Match(stem);
            if (match.Success && long.TryParse(match.Groups["i"].Value, out long index))
            {
                string lib = match.Groups["lib"].Value.Trim();
                info = new NameInfo(lib.Length == 0 ? null : lib, index, Int(match, "x"), Int(match, "y"));
                return true;
            }
            reason = "和你填的文件名模板对不上";
            return false;
        }

        if (TryRest(stem, null, out info)) return true;

        var ordinal = Ordinal.Match(stem);
        if (!ordinal.Success) ordinal = GenericJoined.Match(stem);
        if (ordinal.Success) return Accept(ordinal.Groups["i"].Value, null, out info);

        // 文件名直接是“文件夹名+编号”，中间没有分隔，例如 Hum 文件夹里的 Hum000123
        if (folderName.Length > 0 && !char.IsDigit(folderName[^1]) && stem.StartsWith(folderName, StringComparison.OrdinalIgnoreCase)
            && Plain.IsMatch(stem[folderName.Length..]))
            return Accept(stem[folderName.Length..], null, out info);

        var bracket = Bracket.Match(stem);
        if (bracket.Success)
        {
            string lib = bracket.Groups["lib"].Value.Trim(' ', '_', '-', '#');
            if (lib.Length > 0 && lib.All(char.IsDigit))
            {
                reason = "像是同一张图的重复副本，不知道编号该用哪个数";
                return false;
            }
            return Accept(bracket.Groups["i"].Value, CleanLibrary(lib), out info);
        }

        foreach (Match cut in Separator.Matches(stem))
        {
            string lib = stem[..cut.Index];
            if (lib.Length == 0 || !lib.Any(char.IsLetter)) continue;
            // 分隔符是“-”时它可能是负号，但编号没有负数，所以这里可以放心当分隔
            if (TryRest(stem[(cut.Index + cut.Length)..], CleanLibrary(lib), out info)) return true;
        }

        reason = stem.Any(char.IsDigit) ? "看不出哪个数是编号" : "名字里没有编号";
        return false;
    }

    private static bool TryRest(string text, string? library, out NameInfo info)
    {
        if (Plain.IsMatch(text)) return Accept(text, library, out info);
        var match = Tail.Match(text);
        if (match.Success && long.TryParse(match.Groups["i"].Value, out long index))
        {
            info = new NameInfo(library, index, Int(match, "x"), Int(match, "y"));
            return true;
        }
        info = new NameInfo(null, 0, null, null);
        return false;
    }

    private static bool Accept(string digits, string? library, out NameInfo info)
    {
        info = new NameInfo(library, long.Parse(digits), null, null);
        return true;
    }

    private static int? Int(Match match, string group) =>
        match.Groups[group].Success && int.TryParse(match.Groups[group].Value, out int value) ? value : null;

    private static string? CleanLibrary(string name)
    {
        name = StripLibraryExtension(name.Trim());
        return name.Length == 0 || Generic.IsMatch(name) ? null : name;
    }

    /// <summary>去掉“Prguse.wzl”这种名字后面的素材后缀。</summary>
    public static string StripLibraryExtension(string name) =>
        Regex.Replace(name, @"\.(?:pak|wzl|wzx|wil|wix|lib|data|jpk)$", "", Opt);

    /// <summary>images、图片 这类文件夹名没有意义，库名要往上一层找。</summary>
    public static bool IsGenericFolder(string name) => Generic.IsMatch(name);

    /// <summary>把用户写的模板变成匹配规则。</summary>
    public static Regex Template(string template)
    {
        var pattern = new StringBuilder("^\\s*");
        var used = new HashSet<string>();
        int pos = 0;

        while (pos < template.Length)
        {
            string? token = new[] { "{库}", "{编号}", "{X}", "{Y}", "*" }
                .FirstOrDefault(t => string.Compare(template, pos, t, 0, t.Length, StringComparison.OrdinalIgnoreCase) == 0);
            if (token == null)
            {
                pattern.Append(Regex.Escape(template[pos].ToString()));
                pos++;
                continue;
            }

            if (token != "*" && !used.Add(token)) throw new UserException($"模板里 {token} 写了两次");
            pattern.Append(token switch
            {
                "{库}" => "(?<lib>.+?)",
                "{编号}" => @"(?<i>\d{1,18})",
                "{X}" => @"(?<x>[+-]?\d{1,6})",
                "{Y}" => @"(?<y>[+-]?\d{1,6})",
                _ => ".*?"
            });
            pos += token.Length;
        }

        if (!used.Contains("{编号}")) throw new UserException("模板里必须有 {编号}");
        if (used.Contains("{X}") != used.Contains("{Y}")) throw new UserException("模板里 {X} 和 {Y} 要一起写");
        return new Regex(pattern.Append("\\s*$").ToString(), Opt);
    }
}
