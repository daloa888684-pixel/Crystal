using System.Globalization;
using System.Text.RegularExpressions;

/// <summary>ET 的位置式输入框只用数字编号，与旧版的字母字段分开。</summary>
public sealed record EtNpcField(string Id, bool Numeric, long Minimum, long Maximum)
{
    public static bool IsId(string id) => id is { Length: 1 or 2 } && id[0] != '0' && id.All(char.IsAsciiDigit) &&
        byte.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out byte n) && n is >= 1 and <= 40;

    public static bool IsPositional(NpcLayoutTag tag) => tag.Type == "INPUTNUM" ||
        tag.Type == "INPUTTEXT" && !NpcAdvancedLayout.ValidId(tag.Get("id"));

    private static bool Number(string value, out long result) =>
        long.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out result);

    public static bool TryParse(NpcLayoutTag tag, out EtNpcField field)
    {
        field = null;
        bool numeric = tag.Type == "INPUTNUM";
        string id = tag.Get("id");
        if (!IsPositional(tag) || !IsId(id) || !numeric && int.Parse(id, CultureInfo.InvariantCulture) > 20 ||
            !Between("x", 0, 1023) || !Between("y", 0, 767) || !Between("width", 1, 1024) || !Between("height", 1, 768) ||
            !Between("background", -1, 255) || !Between("border", -1, 255) || !Between("color", 0, 255) ||
            !Between("promptColor", 0, 255) || !Number(tag.Get("min"), out long min) || !Number(tag.Get("max"), out long max))
            return false;
        if (numeric ? min > max :
            min is < 0 or > NpcAdvancedLayout.MaxInputLength || max is < 0 or > NpcAdvancedLayout.MaxInputLength ||
            max != 0 && min > max) return false;
        field = new(id, numeric, min, max);
        return true;

        bool Between(string key, int low, int high) =>
            Number(tag.Get(key), out long number) && low <= number && number <= high;
    }

    public int LengthLimit => !Numeric && Maximum != 0 ? (int)Maximum : NpcAdvancedLayout.MaxInputLength;

    public bool Accepts(string value)
    {
        if (value == null || value.Length > LengthLimit || value.Any(char.IsControl)) return false;
        if (!Numeric) return value.Length >= Minimum;
        return Number(value, out long n) && (Minimum == 0 && Maximum == 0 || Minimum <= n && n <= Maximum);
    }

    public string Error => Numeric
        ? Minimum == 0 && Maximum == 0 ? $"第 {Id} 格请输入整数。" : $"第 {Id} 格请输入 {Minimum} 到 {Maximum} 的整数。"
        : $"第 {Id} 格请输入 {Minimum} 到 {LengthLimit} 个字符。";

    // 普通 /@ 链接随页提交。旧 ET 图片编号没有本机对应图片时保留文字入口。
    private static readonly Regex Link = new(@"<(?<label>[^<>]*)/(?<page>@[^@<>\s/\[\]]{1,27})(?:/[^<>]*)?>",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    public static string NormalizeLinks(string line, HashSet<string> pages) => Link.Replace(line, match =>
    {
        string link = match.Groups["page"].Value;
        if (link.Equals("@exit", StringComparison.OrdinalIgnoreCase) ||
            link.Equals("@main", StringComparison.OrdinalIgnoreCase)) return match.Value;
        pages.Add($"[{link}]");
        string label = match.Groups["label"].Value;
        if (label.StartsWith("text:", StringComparison.OrdinalIgnoreCase))
            label = label.Split(':')[1];
        else if (label.StartsWith("img:", StringComparison.OrdinalIgnoreCase))
            label = label.Contains('#') ? label[(label.IndexOf('#') + 1)..] : "提交";
        else return match.Value;
        return $"<{(string.IsNullOrWhiteSpace(label) ? "提交" : label)}/{link}>";
    });
}
