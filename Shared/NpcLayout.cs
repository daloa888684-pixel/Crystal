using System.Drawing;
using System.Globalization;
using System.Text.RegularExpressions;

//NPC 对话框排版标签（feature: claude/npc-text-layout）。服务端（收集可点的页面名、替换标签里的变量）和客户端（画出来）共用这一份解析。
//写法照 996：<Text|x=10|y=20|color=251|size=14|text=文字|link=@页面>  <Img|x=0|y=0|img=Prguse2/361>  <Button|x=..|y=..|nimg=..|pimg=..|mimg=..|text=..|link=@页面>
//另外：<Layout|x|y|width|height|link=@页面> 透明点击区；<Panel|width=600|height=400> 把对话框改成自定大小（雄哥引擎自己加的）。
//标签名、属性名不分大小写；属性之间用 | 隔开；属性值里不能有 | 和 >；值里可以写 <$变量>，服务端先换成值再发给客户端。

public sealed class NpcLayoutTag
{
    public string Type;                 //TEXT / IMG / BUTTON / LAYOUT / PANEL（大写）
    public Dictionary<string, string> Attr = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    public string Raw;

    public string Get(string key, string def = null)
    {
        return Attr.TryGetValue(key, out string v) ? v : def;
    }

    public int GetInt(string key, int def = 0)
    {
        string v = Get(key);
        if (string.IsNullOrWhiteSpace(v)) return def;
        return int.TryParse(v.Trim(), out int n) ? n : def;
    }

    public bool GetBool(string key, bool def = false)
    {
        string v = Get(key);
        if (string.IsNullOrWhiteSpace(v)) return def;
        v = v.Trim();
        if (v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase) || v == "是") return true;
        if (v == "0" || v.Equals("false", StringComparison.OrdinalIgnoreCase) || v == "否") return false;
        return def;
    }

    /// <summary>link 属性。返回 null = 没写或写的不是 @页面。</summary>
    public string Link
    {
        get
        {
            string v = Get("link");
            if (string.IsNullOrWhiteSpace(v)) return null;
            v = v.Trim();
            return v.StartsWith("@") && v.Length > 1 ? v : null;
        }
    }
}

/// <summary>图片写法：库名/编号（也认 库名:编号、库名,编号），或者 PNG/JPG/BMP 文件路径（客户端 Data\NpcUI\ 下）。</summary>
public sealed class NpcImageRef
{
    public string Library;
    public int Index = -1;
    public string File;
    public bool SkinFirst; //脚本面板里的图：界面套自带的图库先找

    public bool IsFile => !string.IsNullOrEmpty(File);

    public static NpcImageRef Parse(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        value = value.Trim();

        string lower = value.ToLowerInvariant();
        if (lower.EndsWith(".png") || lower.EndsWith(".jpg") || lower.EndsWith(".jpeg") || lower.EndsWith(".bmp"))
        {
            string path = value.Replace('/', '\\');
            //只许相对路径，不许跑出客户端目录
            if (path.Contains("..") || path.Contains(":") || path.StartsWith("\\")) return null;
            return new NpcImageRef { File = path };
        }

        int sep = value.LastIndexOfAny(new[] { '/', ':', ',', '\\' });
        if (sep <= 0 || sep >= value.Length - 1) return null;

        string lib = value.Substring(0, sep).Trim();
        if (lib.Length == 0) return null;
        if (!int.TryParse(value.Substring(sep + 1).Trim(), out int index) || index < 0) return null;

        return new NpcImageRef { Library = lib, Index = index };
    }

    public override string ToString() => IsFile ? File : Library + "/" + Index;
}

public static class NpcLayout
{
    public const string TagNames = "Text|Img|Button|Layout|Panel";

    //标签本体里允许嵌一层 <$变量>，例如 <Text|text=你好<$USERNAME>|x=10>
    public static readonly Regex TagRegex = new Regex(@"<(?<type>" + TagNames + @")\|(?<body>(?:<\$[^<>]*>|[^<>])*)>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex VarRegex = new Regex(@"<\$[^<>]*>", RegexOptions.Compiled);

    public const int MinPanelWidth = 200, MaxPanelWidth = 1024, MinPanelHeight = 100, MaxPanelHeight = 768;

    public static bool HasTag(string line)
    {
        return !string.IsNullOrEmpty(line) && line.IndexOf('<') >= 0 && TagRegex.IsMatch(line);
    }

    public static NpcLayoutTag ParseTag(Match match)
    {
        NpcLayoutTag tag = new NpcLayoutTag { Type = match.Groups["type"].Value.ToUpperInvariant(), Raw = match.Value };

        string body = match.Groups["body"].Value;
        foreach (string part in body.Split('|'))
        {
            int eq = part.IndexOf('=');
            if (eq <= 0) continue;
            string key = part.Substring(0, eq).Trim();
            if (key.Length == 0) continue;
            tag.Attr[key] = part.Substring(eq + 1); //值不去空格（text 里可能故意留空格），数字类读的时候再 Trim
        }

        return tag;
    }

    /// <summary>把一行里的排版标签全拿出来（按出现顺序放进 tags），返回去掉标签后剩下的文字。</summary>
    public static string Extract(string line, List<NpcLayoutTag> tags)
    {
        if (!HasTag(line)) return line;

        return TagRegex.Replace(line, m =>
        {
            tags?.Add(ParseTag(m));
            return string.Empty;
        });
    }

    /// <summary>服务端：这一行里排版标签可以点去的页面（[@页面] 形式），给 NPC 页面的“允许点击”名单用。</summary>
    public static List<string> GetLinks(string line)
    {
        List<string> list = new List<string>();
        if (!HasTag(line)) return list;

        foreach (Match m in TagRegex.Matches(line))
        {
            string link = ParseTag(m).Link;
            if (link == null) continue;
            list.Add(string.Format("[{0}]", link));
        }

        return list;
    }

    /// <summary>服务端：只替换排版标签里面的 &lt;$变量&gt;（每个变量单独换），标签外面的照旧走原来的替换。</summary>
    public static string ReplaceVarsInTags(string line, Func<string, string> replace)
    {
        if (replace == null || !HasTag(line) || line.IndexOf("<$", StringComparison.Ordinal) < 0) return line;

        return TagRegex.Replace(line, m =>
        {
            string body = m.Groups["body"].Value;
            if (body.IndexOf("<$", StringComparison.Ordinal) < 0) return m.Value;

            body = VarRegex.Replace(body, v =>
            {
                string value;
                try { value = replace(v.Value); }
                catch { value = v.Value; }
                if (value == null) return string.Empty;
                //换出来的值不能把标签弄坏
                return value.Replace("|", "/").Replace("<", "(").Replace(">", ")");
            });

            return "<" + m.Groups["type"].Value + "|" + body + ">";
        });
    }

    /// <summary>996 的 size 是像素字号；换成 Windows 的磅数（像素 × 0.75）。没写返回 def。</summary>
    public static float FontPoints(string size, float def)
    {
        if (string.IsNullOrWhiteSpace(size)) return def;
        if (!float.TryParse(size.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float px) || px <= 0) return def;
        float pt = px * 0.75F;
        if (pt < 6F) pt = 6F;
        if (pt > 48F) pt = 48F;
        return pt;
    }

    /// <summary>颜色：0-255 = 传奇调色板编号（和 GOM/996 的 color=、FCOLOR= 一样，249 红 250 绿 251 黄 252 蓝 253 紫 254 青 255 白）；#RRGGBB / #AARRGGBB；或英文颜色名。认不出返回 null。</summary>
    public static Color? ParseColour(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        value = value.Trim();

        if (int.TryParse(value, out int idx))
        {
            if (idx < 0 || idx > 255) return null;
            return Color.FromArgb(Palette[idx]);
        }

        string hex = null;
        if (value.StartsWith("#")) hex = value.Substring(1);
        else if (value.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) hex = value.Substring(2);

        if (hex != null)
        {
            if (hex.Length == 6 && int.TryParse(hex, NumberStyles.HexNumber, null, out int rgb))
                return Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
            if (hex.Length == 8 && uint.TryParse(hex, NumberStyles.HexNumber, null, out uint argb))
                return Color.FromArgb(unchecked((int)argb));
            return null;
        }

        Color named = Color.FromName(value);
        if (named.IsKnownColor) return named;
        return null;
    }

    /// <summary>传奇 256 色调色板（和 LibraryEditor 转 WIL 用的同一份）。</summary>
    public static readonly int[] Palette = new int[256] { -16777216, -8388608, -16744448, -8355840, -16777088, -8388480, -16744320, -4144960, -11173737, -6440504, -8686733, -13817559, -10857902, -10266022, -12437191, -14870504, -15200240, -14084072, -15726584, -886415, -2005153, -42406, -52943, -2729390, -7073792, -7067368, -13039616, -9236480, -4909056, -4365486, -12445680, -21863, -10874880, -9225943, -5944783, -7046285, -4369871, -11394800, -8703720, -13821936, -7583183, -7067392, -4378368, -3771566, -9752296, -3773630, -3257856, -5938375, -10866408, -14020608, -15398912, -12969984, -16252928, -14090240, -11927552, -6488064, -2359296, -2228224, -327680, -6524078, -7050422, -9221591, -11390696, -7583208, -7846895, -11919104, -14608368, -2714534, -3773663, -1086720, -35072, -5925756, -12439263, -15200248, -14084088, -14610432, -13031144, -7576775, -12441328, -9747944, -8697320, -7058944, -7568261, -9739430, -11910599, -14081768, -12175063, -4872812, -8688806, -3231340, -5927821, -7572646, -4877197, -2710157, -1071798, -1063284, -8690878, -9742791, -4352934, -10274560, -2701651, -11386327, -7052520, -1059155, -5927837, -10266038, -4348549, -10862056, -4355023, -13291223, -7043997, -8688822, -5927846, -10859991, -6522055, -12439280, -1069791, -15200256, -14081792, -6526208, -7044006, -11386344, -9741783, -8690911, -6522079, -2185984, -10857927, -13555440, -3228293, -10266055, -7044022, -3758807, -15688680, -12415926, -13530046, -15690711, -16246768, -16246760, -16242416, -15187415, -5917267, -9735309, -15193815, -15187382, -13548982, -10238242, -12263937, -7547153, -9213127, -532935, -528500, -530688, -9737382, -10842971, -12995089, -11887410, -13531979, -13544853, -2171178, -4342347, -7566204, -526370, -16775144, -16246727, -16248791, -16246784, -16242432, -16756059, -16745506, -15718070, -15713941, -15707508, -14591323, -15716006, -15711612, -13544828, -15195855, -11904389, -11375707, -14075549, -15709474, -14079711, -11908551, -14079720, -11908567, -8684734, -6513590, -10855895, -12434924, -13027072, -10921728, -3525332, -9735391, -14077696, -13551344, -13551336, -12432896, -11377896, -10849495, -13546984, -15195904, -15191808, -15189744, -10255286, -9716406, -10242742, -10240694, -10838966, -11891655, -10238390, -10234294, -11369398, -13536471, -10238374, -11354806, -15663360, -15193832, -11892662, -11868342, -16754176, -16742400, -16739328, -16720384, -16716288, -16712960, -11904364, -10259531, -8680234, -9733162, -8943361, -3750194, -7039844, -6515514, -13553351, -14083964, -15204220, -11910574, -11386245, -10265997, -3230217, -7570532, -8969524, -2249985, -1002454, -2162529, -1894477, -1040, -6250332, -8355712, -65536, -16711936, -256, -16776961, -65281, -16711681, -1 };
}
