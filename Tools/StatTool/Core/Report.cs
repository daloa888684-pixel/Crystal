// SPDX-License-Identifier: GPL-3.0-only
using System.Net;
using System.Text;

namespace StatTool;

/// <summary>把体检结果写成一张大白话报告（网页）和一份明细表格。</summary>
public static class Report
{
    public const string Page = "数值体检报告.html", Details = "数值体检明细.xlsx";
    private const int Shown = 15;

    private sealed record Line(Finding First, string Indexes, int Count);

    /// <summary>名字和毛病都一样的合成一行（同一只怪、同一件装备在数据库里常有好几个编号）。</summary>
    private static List<Line> Lines(CheckupResult result, string kind) => result.Findings.Where(f => f.Kind == kind).OrderByDescending(f => f.Weight)
        .GroupBy(f => (f.Who, f.Field, f.Now, Rough: f.Table == "物品" ? f.Say : "")).Select(g => new Line(g.First(), string.Join("、", g.Where(f => f.Index > 0).Select(f => f.Index).Distinct().Order()), g.Count())).ToList();

    private static readonly (string Kind, string Lead)[] Kinds =
    [
        (Checkup.Stuck, "同级的人去打，要两分钟以上，或者根本打不死。常见装备到头再往上十级的怪，是按穿拿得到的最好装备算的。建议值是让引擎一档一档试打出来的，照着改完差不多和同级别的怪一样好打。"),
        (Checkup.Free, "打起来轻松，经验却给得多，玩家会只刷它，别的图没人去。"),
        (Checkup.Fierce, "不是 BOSS，可是一两下就能打死同级的人。"),
        (Checkup.Jump, "比低一档最好的装备强太多，拿到的人一下子甩开别人。"),
        (Checkup.Price, "等级更高、哪样都不差的装备，反而比低级的便宜。"),
        (Checkup.Slow, "升级时间突然变长，玩家容易在这里不玩了。"),
        (Checkup.Swapped, "下限和上限写颠倒了。装备上的，等于少给了；怪物的，有的放技能时会让服务端停掉，要先改。"),
        (Checkup.Loop, "从商店买来再卖回去就能赚钱。"),
    ];

    public static List<string> Write(CheckupResult result, string folder)
    {
        Directory.CreateDirectory(folder);
        Table(result, Path.Combine(folder, Details));
        var head = Headlines(result);
        File.WriteAllText(Path.Combine(folder, Page), Html(result, head), new UTF8Encoding(false));
        return head;
    }

    /// <summary>最上面几句话：有没有毛病，先改哪里。</summary>
    public static List<string> Headlines(CheckupResult result)
    {
        var lines = new List<string>();
        foreach (var (kind, _) in Kinds)
        {
            var found = Lines(result, kind);
            if (found.Count == 0) continue;
            lines.Add($"{kind} {found.Count} 处，先看：{string.Join("、", found.Select(l => l.First.Who).Distinct().Take(3))}。");
        }
        if (lines.Count == 0) lines.Add("没有挑出明显的毛病。");
        if (result.CommonTop < result.Top - 10) lines.Add($"常见装备到 {result.CommonTop} 级就到头了，往后到 {result.Top} 级没有更好的常见装备可换，高级怪全靠稀罕装备才打得动。");
        return lines;
    }

    private static string E(string text) => WebUtility.HtmlEncode(text);

    /// <summary>这个职业每次换装备是在哪一级，换了哪几件。</summary>
    private static List<(LevelRow Row, List<string> New)> Changes(List<LevelRow> rows)
    {
        var result = new List<(LevelRow, List<string>)>();
        string[] old = [];
        foreach (var row in rows)
        {
            string[] now = row.Gear.Split('、', StringSplitOptions.RemoveEmptyEntries);
            var fresh = now.Except(old).ToList();
            if (fresh.Count > 0) result.Add((row, fresh));
            old = now;
        }
        return result;
    }

    private static string Html(CheckupResult result, List<string> head)
    {
        var html = new StringBuilder();
        html.Append("""
            <!DOCTYPE html><html lang="zh-CN"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>数值体检报告</title><style>
            body{font:16px/1.7 "Microsoft YaHei","PingFang SC","WenQuanYi Zen Hei",sans-serif;color:#222;background:#f5f6f4;margin:0}main{max-width:1080px;margin:auto;padding:24px 20px 60px;background:#fff}
            h1{font-size:26px;margin:0 0 4px}h2{font-size:20px;margin:34px 0 8px;padding-left:10px;border-left:5px solid #2f5d50}h3{font-size:16px;margin:16px 0 4px}.sub{color:#666;font-size:14px}
            .box{background:#eef4f1;border-radius:8px;padding:10px 18px;margin:14px 0}.box li{margin:4px 0}.wrap{overflow-x:auto}table{border-collapse:collapse;width:100%;font-size:14px;margin:8px 0}
            th{background:#2f5d50;color:#fff;text-align:left;white-space:nowrap}th,td{padding:6px 9px;border-bottom:1px solid #e3e6e4;vertical-align:top}td.n{white-space:nowrap}.new{color:#b03a1e;font-weight:bold}.bad{background:#fdeceb}
            summary{cursor:pointer;color:#2f5d50;padding:4px 0}</style></head><body><main>
            """);
        html.Append($"<h1>数值体检报告</h1><div class=sub>{E(Path.GetFileName(result.Server.TrimEnd('/', '\\')))}，{DateTime.Now:yyyy-MM-dd HH:mm} 查的。只看不改，建议值要不要用你来定。</div>");
        html.Append("<div class=box><b>先看这几句</b><ul>").Append(string.Concat(head.Select(l => $"<li>{E(l)}</li>"))).Append("</ul></div>");

        // 升级要多久
        var slow = result.Findings.Where(f => f.Kind == Checkup.Slow && f.Index > 0).Select(f => f.Index).ToHashSet();
        html.Append($"<h2>升一级要多久</h2><p>按穿常见装备、一个人不停地打、药管够来算，服务器经验倍数 {result.ExpRate:0.##}。红底的是突然变慢的地方。</p><div class=wrap><table><tr><th>等级</th>");
        foreach (var job in Checkup.Jobs) html.Append($"<th>{Names.Class(job)}</th>");
        html.Append("<th>战士打什么最划算</th></tr>");
        foreach (int level in Enumerable.Range(1, result.Top).Where(l => l == 1 || l % 5 == 0 || l == result.Top || slow.Contains(l)))
        {
            var rows = result.Common.Where(r => r.Level == level).ToList();
            var warrior = rows.First(r => r.Job == MirClass.Warrior);
            html.Append(slow.Contains(level) ? "<tr class=bad>" : "<tr>").Append($"<td class=n>{level}</td>");
            foreach (var job in Checkup.Jobs) html.Append($"<td class=n>{Checkup.Hours(rows.First(r => r.Job == job).Hours)}</td>");
            html.Append(warrior.Monster == null ? "<td>没有打得过又给经验的怪</td></tr>"
                : $"<td>{E(Names.Monster(warrior.Monster))}（{warrior.Monster.Level} 级），{warrior.Hits:0} 刀一只，一小时 {warrior.PerHour:N0} 经验，{(double.IsInfinity(warrior.HitsToDie) || warrior.HitsToDie > 999 ? "你基本不掉血" : $"它 {warrior.HitsToDie:0} 下打死你")}</td></tr>");
        }
        html.Append("</table></div>");

        foreach (var (kind, lead) in Kinds)
        {
            var found = Lines(result, kind);
            html.Append($"<h2>{kind}（{found.Count}）</h2>");
            if (found.Count == 0) { html.Append("<p>没有。</p>"); continue; }
            html.Append($"<p>{lead}</p><div class=wrap><table><tr><th>是谁</th><th>编号</th><th>怎么回事</th><th>改哪一列</th><th>现在</th><th>建议</th></tr>");
            foreach (var (f, indexes, _) in found.Take(Shown)) html.Append($"<tr><td>{E(f.Who)}</td><td>{E(indexes)}</td><td>{E(f.Say)}</td><td>{E(f.Field)}</td><td>{E(f.Now)}</td><td class=new>{E(f.Suggest)}</td></tr>");
            html.Append("</table></div>");
            if (found.Count > Shown) html.Append($"<p class=sub>还有 {found.Count - Shown} 处，在「{Details}」的第一页。</p>");
        }

        html.Append("<h2>每个等级穿什么</h2><p>只列换装备的等级。常见装备是商店卖的、任务给的，或者全服的怪一天能掉出 10 件以上的；最好装备是凡是拿得到的都算。</p>");
        foreach (var (title, rows) in new[] { ("常见装备", result.Common), ("拿得到的最好装备", result.Best) })
        {
            html.Append($"<h3>{title}</h3>");
            foreach (var job in Checkup.Jobs)
            {
                html.Append($"<details><summary>{Names.Class(job)}</summary><div class=wrap><table><tr><th>等级</th><th>换上</th><th>身上的属性</th><th>生命</th></tr>");
                foreach (var (row, fresh) in Changes(rows.Where(r => r.Job == job).OrderBy(r => r.Level).ToList())) html.Append($"<tr><td class=n>{row.Level}</td><td>{E(string.Join("、", fresh))}</td><td>{E(row.Stats)}</td><td class=n>{row.Health}</td></tr>");
                html.Append("</table></div></details>");
            }
        }

        html.Append("<h2>怎么算的，哪些没算</h2><ul>");
        foreach (string line in new[]
        {
            "打多少血、中不中、防多少、隔多久出一手，都是让引擎里真的人和真的怪打出来的，没有另抄公式。有运气成分，所以每次查会差一点。",
            "技能按等级够了就学会、练到这一级能练的最高级。只算打单只怪：战士是平砍加攻杀、烈火，法师、道士、弓箭手挑最快的单体技能，刺客用双刀术。",
            "群攻、宝宝、放毒、组队、极品属性、强化、转生都没算。法师和道士实际会比这里快。",
            $"打完一只到打下一只，算 {Checkup.Walk:0} 秒走路找怪。怪刷得慢的图，一小时最多只算它刷出来的那么多。",
            $"练级只算比自己最多高 {Checkup.Above} 级的怪；战士和刺客打一只掉血超过六成的不算，能远打的放宽到打死之前不死。",
            "GM 专用的商店不算“拿得到”。脚本里按条件给的，只算进最好装备。",
        }.Concat(result.Notes.Distinct())) html.Append($"<li>{E(line)}</li>");
        return html.Append("</ul></main></body></html>").ToString();
    }

    private static object? N(double value, int places = 1) => double.IsInfinity(value) || double.IsNaN(value) ? null : Math.Round(value, places);

    private static void Table(CheckupResult result, string path)
    {
        var findings = new Sheet("毛病和建议") { FrozenColumns = 2 };
        findings.Widths.AddRange([14, 30, 8, 9, 80, 24, 20, 24]);
        findings.Rows.Add(["哪一类", "是谁", "哪张表", "编号", "怎么回事", "改哪一列", "现在", "建议"]);
        foreach (var (kind, _) in Kinds)
            foreach (var f in result.Findings.Where(f => f.Kind == kind).OrderByDescending(f => f.Weight))
                findings.Rows.Add([f.Kind, f.Who, f.Table, f.Index > 0 ? (object)f.Index : null, f.Say, f.Field, long.TryParse(f.Now, out long now) ? now : f.Now, long.TryParse(f.Suggest, out long suggest) ? suggest : f.Suggest]);

        var levels = new Sheet("每级练级") { FrozenColumns = 2 };
        levels.Widths.AddRange([8, 6, 7, 40, 24, 18, 8, 8, 9, 12, 13, 14, 60]);
        levels.Rows.Add(["职业", "等级", "生命", "属性", "怎么打", "打什么最划算", "怪等级", "几下打死", "几秒一只", "几下被打死", "一小时经验", "升一级几小时", "穿什么（常见装备）"]);
        foreach (var r in result.Common)
            levels.Rows.Add([Names.Class(r.Job), r.Level, r.Health, r.Stats, r.Style, r.Monster == null ? "没有合适的" : Names.Monster(r.Monster), r.Monster == null ? null : (int)r.Monster.Level, N(r.Hits, 0), N(r.Seconds), N(r.HitsToDie, 0), N(r.PerHour, 0), N(r.Hours, 2), r.Gear]);

        var best = new Sheet("最好装备") { FrozenColumns = 2 };
        best.Widths.AddRange([8, 6, 7, 40, 90]);
        best.Rows.Add(["职业", "等级", "生命", "属性", "穿什么（拿得到的最好装备）"]);
        foreach (var r in result.Best) best.Rows.Add([Names.Class(r.Job), r.Level, r.Health, r.Stats, r.Gear]);

        var monsters = new Sheet("怪物单挑") { FrozenColumns = 2 };
        monsters.Widths.AddRange([7, 18, 7, 7, 8, 10, 18, 11, 9]);
        monsters.Rows.Add(["编号", "怪物", "等级", "BOSS", "生命", "实得经验", "刷得最多的地图", "一小时刷几只", "几张图",
            .. Checkup.Jobs.SelectMany(j => new object?[] { Names.Class(j) + "几下打死", Names.Class(j) + "几秒打死", Names.Class(j) + "命中%", Names.Class(j) + "几下被打死" })]);
        foreach (var m in result.Monsters.OrderBy(m => m.Info.Level).ThenBy(m => m.Info.Index))
            monsters.Rows.Add([m.Info.Index, Names.Monster(m.Info), (int)m.Info.Level, m.Info.IsBoss ? "是" : "", m.Health, m.Experience, m.Spawns.BestMap, N(m.Spawns.PerHour), m.Spawns.Maps,
                .. m.Duels.SelectMany(d => new object?[] { double.IsInfinity(d.Hits) ? "打不死" : N(d.Hits, 0), double.IsInfinity(d.Seconds) || double.IsNaN(d.Seconds) ? "打不死" : N(d.Seconds), N(d.Hit * 100, 0), double.IsInfinity(d.HitsToDie) ? "不掉血" : N(d.HitsToDie, 0) })]);
        Xlsx.Write(path, [findings, levels, monsters, best]);
    }
}
