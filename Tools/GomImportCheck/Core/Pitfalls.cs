using System.Globalization;
using System.Text.RegularExpressions;
using Server.MirObjects;

namespace GomImportCheck;

/// <summary>引擎收，也能跑，但容易出事的写法。</summary>
public sealed record Pitfall(string What, string File, string Page, string Text, string Advice);

/// <summary>在改好的脚本里按关键字找，不改动，只提醒。</summary>
internal static class Pitfalls
{
    private static readonly Regex Take = new(@"^(TAKE\w*|REDUCE\w*)\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex GiveItem = new(@"^GIVE\s", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex RestoreVitals = new(@"^GIVE(?:HP|MP)\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex Space = new(@"^(HASBAGSPACE|CHECKBAGSIZE)\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex TooltipWithLiteralButton = new(@"^<Text\|(?:[^|>]*\|)*text=＜[^＜＞|]*｜[^＜＞|]*/(?<target>~?@[^/\s＜＞|]+)＞>$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex Move = new(@"^(MAPMOVE|MOVE|MAP|TELEPORT)\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    /// <summary>GOM 的武器、衣服、头盔、首饰、腰带、鞋子、宝石、勋章。</summary>
    private static readonly HashSet<int> Worn = [5, 6, 10, 11, 15, 19, 20, 21, 22, 23, 24, 26, 30, 52, 53, 54, 62, 63, 64];

    public static List<Pitfall> Find(ScanResult result)
    {
        var found = new List<Pitfall>();
        var worn = result.Database.Items.Where(i => Worn.Contains(i.StdMode)).Select(i => i.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, text) in result.Output.OrderBy(o => o.Key, StringComparer.Ordinal))
        {
            if (!name.StartsWith("Envir/", StringComparison.Ordinal) || !name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) || !text.Contains("[@", StringComparison.Ordinal)) continue;
            string file = name["Envir/".Length..];
            var pages = Pages(text);
            bool input = text.Contains("@@InputString", StringComparison.OrdinalIgnoreCase) || text.Contains("%INPUTSTR", StringComparison.OrdinalIgnoreCase);
            foreach (var (label, lines) in pages) Page(file, label, lines, pages, input);
        }
        return found;

        void Page(string file, string label, List<string> lines, Dictionary<string, List<string>> pages, bool input)
        {
            string self = label.Trim('[', ']');
            string section = "#SAY", login = "[@_Login]";
            bool took = false, space = false, moved = false, listed = false, told = false;
            int talk = 0;
            foreach (string line in lines)
            {
                if (line.StartsWith('#')) { section = Regex.Match(line.ToUpperInvariant(), @"^#[A-Z]+").Value; continue; }
                if (section is "#SAY" or "#ELSESAY")
                {
                    talk++;
                    if (file.StartsWith("NPCs/", StringComparison.OrdinalIgnoreCase) &&
                        TooltipWithLiteralButton.Match(line) is { Success: true } button)
                        Add("提示中的按钮成了文字", button.Groups["target"].Value,
                            "对话行里只剩原按钮字样。请核对原提示与跳转，收费入口先核对扣收和发放");
                    if (moved && Regex.IsMatch(line, @"<[^<>]*/@(?!exit)", RegexOptions.IgnoreCase)) { Add("传送以后还有按钮", line, "人已经不在 NPC 旁边了，按钮点了没反应。把按钮放到传送前面"); moved = false; }
                    continue;
                }
                string name = Regex.Match(line, @"^(NOT\s+)?(\S+)", RegexOptions.IgnoreCase).Groups[2].Value.ToUpperInvariant();
                string[] p = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (section is "#IF" or "#OR")
                {
                    space |= Space.IsMatch(line);
                    listed |= name.Contains("NAMELIST");
                    if (name == "CHECKTIMER") Add("拿定时器当冷却", line, "定时器下线就没了，挡不住重复领。冷却用 U 变量记时间");
                    if (name == "PETLEVEL") Add("查宝宝等级", line, "没带宝宝时不一定挡得住，前面再加一行查宝宝数量");
                    if (name == "RANDOM" && line.Contains("<$")) Add("RANDOM 用了变量", line, "变量必须大于 0，前面先查一下");
                    if (input && name is "EQUAL" or "CHKSTR" && Regex.IsMatch(line, @"\bS\d+\b|%INPUTSTR", RegexOptions.IgnoreCase)) Add("比对玩家填的字", line, "填的字和变量名长得一样时会比错，两边都加引号");
                    continue;
                }
                took |= Take.IsMatch(line);
                if (Take.IsMatch(line) && p.Length > 1 && worn.Contains(p[1])) Add("收装备当材料", line, "玩家强化过的也会被收走。收之前提醒一句，或者改成让玩家自己放进格子");
                if (GiveItem.IsMatch(line) && took && !space && !told) { told = true; Add("先收后给，没查背包", line, "背包满了会寄到邮箱，玩家要自己去领。想当场拿到，条件里加 HASBAGSPACE"); }
                if (GiveItem.IsMatch(line) && listed) { listed = false; Add("用名单防重复领", line, "名单按名字认人，改用 [编号] 标记或 U 变量更稳"); }
                if (name == "LOOPGOTO")
                {
                    if (p.Length > 2 && !int.TryParse(p[2], out _)) Add("循环次数是变量", line, "次数是 0 或负数也会跑一次，前面先查大于 0");
                    if (p.Length > 1 && p[1].Equals(self, StringComparison.OrdinalIgnoreCase)) Add("页面自己套自己", line, "会一直转，全服跟着卡。加一个次数限制，或者改用机器人定时");
                }
                if (name == "GOTO" && p.Length > 1 && p[1].Equals(self, StringComparison.OrdinalIgnoreCase)) Add("页面自己跳自己", line, "会一直转，全服跟着卡。加一个次数限制");
                if (name == "DELAYGOTO" && p.Length > 2 && (took || pages.TryGetValue($"[{p[2]}]", out var later) && later.Any(l => l.StartsWith("GIVE", StringComparison.OrdinalIgnoreCase) && !RestoreVitals.IsMatch(l))))
                    Add("等几秒再发货", line, "等的时候可以再点一次，掉线就白扣。扣和给放在同一段，要等就先记一个标记");
                if (input && name is "MUL" or "DIV" or "INC" or "DEC" && Regex.IsMatch(line, @"<\$STR\([ST]\d+\)>|%INPUTSTR", RegexOptions.IgnoreCase)) Add("拿玩家填的数算钱", line, "先限制最小和最大，再乘单价");
                if (name == "MAPEFFECT" && Regex.Match(line, @"(\d+)\|\d+(\|\d+)?$") is { Success: true } m && int.TryParse(m.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int light) && light > 4) Add("MAPEFFECT 亮度太大", line, "亮度最多写 4，不然天黑时玩家画面会卡住");
                moved |= Move.IsMatch(line);
            }
            if (file == "NPCs/00Default.txt" && label.Equals("[@BUY]", StringComparison.OrdinalIgnoreCase)) Add("全局脚本里的 [@BUY]", label, "随身商店不能这样开，会停服。改用 NPC 或者商城");
            if (talk > (label == login ? 40 : 30)) Add("一页话太长", $"{talk} 行", "太长的客户端收不下，分成几页");
            if (label == "[@_Daily]" && lines.Any(l => l.StartsWith("GIVE", StringComparison.OrdinalIgnoreCase))) Add("只靠“每天”发东西", label, "人不在线那天就漏了，换成上线时按日期查一次");

            void Add(string what, string text, string advice) => found.Add(new(what, file, label, text, advice));
        }
    }

    private static readonly Regex InputButton = new(@"^\[@(?<page>@Input(?:String|Integer)[0-9]{1,2})(?:\([^\r\n]*\))?\]$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // 复用引擎解析到的按钮与页面，按 NPC 分开核对，避免同名回调和日记引用误判。
    internal static IEnumerable<Pitfall> InputCallbacks(string file, List<NPCPage> pages)
    {
        var loaded = pages.Where(page => page.SegmentList.Count > 0).ToList();
        var keys = loaded.Select(page => page.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var page in loaded)
        {
            var warned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var buttons = page.SegmentList.SelectMany(s => s.Buttons.Concat(s.ElseButtons));
            foreach (string button in buttons)
            {
                Match match = InputButton.Match(button);
                if (!match.Success || keys.Contains(button)) continue;
                string callback = match.Groups["page"].Value;
                if (keys.Contains($"[{callback}]") || !warned.Add(callback)) continue;
                yield return new("输入回调未载入", file, page.Key, callback,
                    "当前 NPC 没有对应的输入回调，填写后可能无反应。请核对原脚本和本 NPC 的引用");
            }
        }
    }

    private static Dictionary<string, List<string>> Pages(string text)
    {
        var pages = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        List<string>? current = null;
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line[0] == ';' || line is "{" or "}") continue;
            if (line[0] == '[' && line.EndsWith(']')) { current = line[1] is '@' or '~' ? pages[line] = [] : null; continue; }
            current?.Add(line);
        }
        return pages;
    }
}
