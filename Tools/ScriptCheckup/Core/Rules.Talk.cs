// SPDX-License-Identifier: GPL-3.0-only
using System.Text.RegularExpressions;

namespace ScriptCheckup;

public sealed partial class Rules
{
    // ---------------- 对话 ----------------

    // 和客户端 NPCDialogs.cs 开头那三条、RegexFunctions.ChatItemLinks 一样。客户端是窗口程序，这里引用不了，只能照样写一份
    private static readonly Regex Button = new(@"<((.*?)\/(\@.*?))>"), Colour = new(@"{((.*?)\/(.*?))}"), Bracket = new(@"\(((.*?)\/(.*?))\)");

    /// <summary>照客户端的办法把标签一个个换成文字，位置算错了就是客户端会卡住。</summary>
    internal static bool ClientChokes(string line)
    {
        line = Regex.Replace(NpcLayout.Extract(line, null), @"<\$[^<>]*>", "1");
        int length = line.Length;
        var matches = Button.Matches(line).Concat(Colour.Matches(line)).Concat(Bracket.Matches(line)).OrderBy(m => m.Index).ToList();
        foreach (var match in matches)
        {
            if (match.Groups.Count <= 3 || match.Groups[2].Captures.Count == 0 || match.Groups[3].Captures.Count == 0) continue;
            int offset = length - line.Length;
            var capture = match.Groups[1].Captures[0];
            int start = capture.Index - 1 - offset;
            if (start < 0 || start + capture.Length + 2 > line.Length) return true;
            line = line.Remove(start, capture.Length + 2).Insert(start, match.Groups[2].Captures[0].Value);
        }
        return false;
    }

    private void Talk(Page page)
    {
        var told = new HashSet<string>();
        foreach (var line in page.Segments.SelectMany(s => s.Say.Concat(s.ElseSay)))
        {
            string text = line.Text;
            if (ClientChokes(text))
                Report(Severity.重要, "703", "按钮、颜色、括号套着写，玩家一点开就卡住", line, "<…/@…>、{…/颜色}、(…/…) 这三种不能一个套一个。客户端会算错位置，点开的人画面定住，只能关掉重开。", "外面要加括号就用中文的（ ）。颜色和按钮分开写。按钮上的 3/10 换成中文括号（3/10），或者写到按钮外面。", page);
            else if (Regex.IsMatch(Regex.Replace(text, @"<[^<>]*>", ""), @"\([^()/]*\d/\d+[^()]*\)"))
                Report(Severity.一般, "704", "(3/10) 会变成一个点不动的链接", line, "英文括号里带斜杠，客户端当成链接，只显示斜杠前面的字。", "换成中文括号（3/10）。", page);
            if (MentionsInput(text) && told.Add("input"))
                Report(Severity.一般, "517", "对话里不能直接写 %INPUTSTR", line, "这里不会换成玩家填的内容，玩家看到的就是 %INPUTSTR 这几个字。", "先在 #ACT 里 MOV T1 \"%INPUTSTR\"，对话里写 <$STR(T1)>。", page);
            if (text.Contains("元宝") && text.Contains("<$GAMEGOLD>", StringComparison.OrdinalIgnoreCase) && !text.Contains("金币"))
                Report(Severity.一般, "518", "<$GAMEGOLD> 是金币，不是元宝", line, "玩家看到的元宝数其实是他的金币。", "元宝写 <$CREDIT>。", page);
            foreach (Match token in Regex.Matches(text, @"<\$[^<>]+>")) Token(page, line, token.Value);
            foreach (Match tag in NpcLayout.TagRegex.Matches(text))
            {
                var parsed = NpcLayout.ParseTag(tag);
                foreach (string side in new[] { "width", "height" })
                    if (parsed.Attr.TryGetValue(side, out string? size) && int.TryParse(size, out int pixels) && (pixels < 0 || pixels == 0 && parsed.Type is "BUTTON" or "LAYOUT") && !(pixels == 0 && parsed.Attr.ContainsKey("img")))
                        Report(Severity.重要, "705", "排版标签的宽高不能是 0 或负数", line, $"{side}={pixels} 会让玩家的画面定住。", $"把 {side}= 这一段删掉，让它自己算；要写就写 1 以上。", page);
            }
        }

        // 一页最多能显示多少行：没有条件的一定显示，有条件的取短的那一边
        int least = page.Segments.Sum(s => s.Checks.Count == 0 ? s.Say.Count : Math.Min(s.Say.Count, s.ElseSay.Count));
        if (least > 30 && !page.Segments.Any(s => s.Say.Any(l => NpcLayout.HasTag(l.Text))))
            Report(Severity.重要, "706", "一页的话太多", page.Header, $"这一页至少有 {least} 行。客户端只留了 30 行的位置，往下翻到第 31 行就看不到，有时整个窗口会卡住。", "每页留在 25 行以内，多的分成几页，用 <下一页/@第二页>。", page);
    }

    private readonly HashSet<string> _toldTokens = new(StringComparer.OrdinalIgnoreCase);

    private void Token(Page page, SourceLine line, string token)
    {
        string name = Regex.Match(token, @"^<\$([^(>]*)").Groups[1].Value;
        // 带参数点进来的页，第几个参数都认
        if (Regex.IsMatch(name, @"^(SCRIPT)?PARAM[1-9]\d?$", RegexOptions.IgnoreCase)) return;
        if (name.Length == 0 || _engine.SupportsToken(token) || !_toldTokens.Add(line.File + line.Number + token)) return;
        if (Later.Token(name) is { } later)
        {
            Report(Severity.一般, "519", "这个标记要等引擎更新才认得", line, $"这一版引擎还不认得 {token}，玩家看到的就是这几个字。要等{later}合进来。", Upcoming.Fix(later, null), page);
            return;
        }
        Report(Severity.一般, "519", "引擎不认识这个标记", line, $"{token} 不会换成内容，玩家看到的就是这几个字。", name.ToUpperInvariant() switch
        {
            "GOLDCOUNT" => "金币写 <$GAMEGOLD>。",
            "GAMEDIAMOND" or "GAMEPOINT" => "元宝写 <$CREDIT>。",
            _ => "照手册核对标记的名字。自己存的变量写成 <$STR(U1)>。",
        }, page);
    }

    // ---------------- 发到聊天栏的话 ----------------

    private void Message(Step step)
    {
        var act = step.Command;
        string text = Regex.Match(act.Line.Text, "\"([^\"]*)\"").Groups[1].Value;
        string shown = Regex.Replace(text, @"<\$[^<>]*>", "1");
        foreach (Match link in RegexFunctions.ChatItemLinks.Matches(shown))
            if (link.Groups[1].Value.Split('/') is var parts && !ulong.TryParse(parts[1], out _))
            {
                Report(act.Name == "GLOBALMESSAGE" ? Severity.严重 : Severity.重要, "707", "聊天栏的话里不能写 <…/…>", act.Line, $"客户端把 {link.Value} 当成物品链接，认不出就卡住。" + (act.Name == "GLOBALMESSAGE" ? "这是全服公告，在线的人会一起卡住。" : "看到这句话的人画面会定住。"), "聊天栏里没有能点的按钮，把尖括号去掉。要按钮就放到 NPC 对话里。", step.Page);
                break;
            }
        foreach (Match raw in Regex.Matches(text, @"%[A-Za-z]\d+"))
            if (text.Trim() != raw.Value)
            {
                Report(Severity.一般, "520", "提示里的变量不会换成数", act.Line, $"玩家看到的就是 {raw.Value} 这几个字。", $"写成 <$STR({raw.Value[1..]})>。", step.Page);
                break;
            }
        if (act.Args.LastOrDefault()?.Equals("LineMessage", StringComparison.OrdinalIgnoreCase) == true && text.Length > 50)
            Report(Severity.一般, "708", "滚动公告太长", act.Line, $"这一条有 {text.Length} 个字。1024 宽的窗口里超过大约 50 个字，整条都不显示，后面的公告也跟着等。", "控制在 45 个字以内，或者分成两条。", step.Page);
    }

    // ---------------- 机器人定时 ----------------

    private static readonly Regex Schedule = new(@"\(([0-9#]{1,2}),([0-9#]{1,2}),([0-9#]{1,2}),([0-9#]{1,2}),([^\s]+)\)");

    private void Robots()
    {
        if (_script.File.EndsWith("RobotManage.txt", StringComparison.OrdinalIgnoreCase) && _script.Lines.FirstOrDefault(l => l.Text.TrimStart().StartsWith("#AutoRun", StringComparison.OrdinalIgnoreCase)) is { } first)
        {
            var (enabled, problem, _) = _engine.ReadRobotSchedules();
            if (problem.Length > 0)
                Report(Severity.重要, "605", "定时的写法不对，永远不会跑", Regex.Match(problem, @"第 (\d+) 行") is { Success: true } at && _script.Lines.FirstOrDefault(l => l.Number == int.Parse(at.Groups[1].Value)) is { } wrong ? wrong : first,
                    $"引擎说：{problem.TrimEnd('。')}。这个文件里的定时一条都不会跑。", "每 5 分钟写成 #AutoRun NPC MIN 5 @页名，每周六 20:00 写成 #AutoRun NPC RUNONWEEK 6:20:00 @页名，页要写在同一个文件里。");
            else if (!enabled)
                Report(Severity.重要, "609", "机器人定时的总开关没有打开", first, "定时都写好了，但是总开关是关的，一条都不会跑。", "M2 里「控制」→「重新加载」→「Robot 机器人脚本」，打开开关再保存；或者把这个文件第一行写成 ;!RobotSchedulesEnabled=True。");
        }
        var times = _script.Pages.Where(p => p.Key.Contains("TIME", StringComparison.OrdinalIgnoreCase)).Select(p => (Page: p, Match: Schedule.Match(p.Key))).ToList();
        bool minutes = times.Any(t => t.Match.Success && t.Match.Groups[4].Value != "#");
        bool told = false;
        foreach (var (page, match) in times)
        {
            if (!match.Success)
            {
                Report(Severity.重要, "605", "定时的写法不对，永远不会跑", page.Header, "引擎读不懂这个时间。", "写成 [@_TIME(月,日,时,分,星期)]，都是半角逗号，中间不要空格，不限制的写 #。比如每天世界时 12 点整：[@_TIME(#,#,12,0,#)]。", page);
                continue;
            }
            string hour = match.Groups[3].Value, minute = match.Groups[4].Value;
            if (hour != "#" && minute == "#")
                Report(!_now.HourMatchesEveryMinute ? Severity.提醒 : minutes ? Severity.严重 : Severity.重要, "606", "定时只写了小时，没写分钟", page.Header, !_now.HourMatchesEveryMinute ? $"没写分钟按 0 分算，只在 {hour}:00 跑一次。" : minutes ? $"这个文件里别的定时写了分钟，这一页就会从 {hour}:00 到 {hour}:59 每分钟跑一次，一共 60 次。" : "现在正好一小时只跑一次；以后只要在这个文件里加一条写了分钟的定时，它就会变成每分钟跑一次。", $"分钟也写上：[@_TIME({match.Groups[1]},{match.Groups[2]},{hour},0,{match.Groups[5]})]。", page);
            if (hour != "#" && !told && int.TryParse(hour, out int utc))
            {
                told = true;
                Report(Severity.提醒, "607", "定时按世界时算", page.Header, $"这里写的 {hour} 点是世界时，等于北京时间 {(utc + 8) % 24} 点{(utc + 8 >= 24 ? "（第二天）" : "")}。这个文件里别的定时也一样。", "已经按减 8 小时写的就不用管。没有的话，把北京时间减 8 再写。", page);
            }
        }
        foreach (var step in _flow.Steps)
            if (Regex.Match(step.Command.Line.Text, @"<\$TIME[(>]", RegexOptions.IgnoreCase).Success)
                Report(Severity.重要, "608", "定时脚本里 <$TIME()> 不会换成时间", step.Command.Line, "定时脚本没有玩家，这种标记原样留着，拿它判断日期挡不住。", "先 GETTIME G51 yyyyMMdd 存进变量，再拿 G51 去比。", step.Page);
        foreach (var page in _script.Pages)
            foreach (var check in page.AllChecks.Where(c => c.Line.Text.Contains("<$TIME", StringComparison.OrdinalIgnoreCase)))
                Report(Severity.重要, "608", "定时脚本里 <$TIME()> 不会换成时间", check.Line, "定时脚本没有玩家，这种标记原样留着，拿它判断日期挡不住。", "先 GETTIME G51 yyyyMMdd 存进变量，再拿 G51 去比。", page);
    }
}
