using System.Net;
using System.Text;
using Server;

namespace GomImportCheck.Import;

/// <summary>搬入报告和明细表。</summary>
public static class ImportReport
{
    public static string DefaultOutput(string version)
    {
        version = GameVersion.Whole(version);
        return Path.Combine(Path.GetDirectoryName(version) ?? Path.GetTempPath(), $"{(Path.GetFileName(version) is { Length: > 0 } last ? last : "版本")}_搬入");
    }

    /// <summary>窗口上的一句话结论。</summary>
    public static (string Title, string Text, bool Good) Conclusion(ImportResult r)
    {
        int added = r.Tallies.Sum(t => t.Added), failed = r.Tallies.Sum(t => t.Failed), unsure = r.Looks.Entries.Count(e => e.Basis == LookBasis.Unsure);
        string counts = string.Join("，", r.Tallies.Where(t => t.InVersion > 0).Select(t => $"{t.Kind} {t.Added + t.Replaced:N0}"));
        string look = unsure > 0 ? $"有 {unsure:N0} 个外观编号拿不准，先用了占位图，在外观对照表里填。" : "";
        if (r.Options.UseShandaNumbers) look = $"盛大编号换算 {r.Looks.Entries.Sum(e => e.ShandaUses):N0} 处。{look}";
        string lost = failed > 0 ? $"{failed:N0} 条搬不了，报告里有原因。" : "";
        if (!r.Checks.CanStart) return (r.Checks.Title, r.Checks.Advice, false);
        if (r.Broken.Count > 0) return (r.Options.Trial ? "先别正式搬：有关键文件没读出来" : "没搬全：有关键文件没读出来", $"{string.Join("；", r.Broken)}。{lost}", false);
        if (added == 0) return ("没有东西可搬", "版本里的东西引擎里都有了，或者都没读出来，看报告。", false);
        if (r.Start is { Started: true, Playable: false }) return ("未通过，试开时没有可用的地图或出生点", r.Checks.Advice, false);
        if (r.Options.Trial) return ("试搬完了，还没写数据", $"正式搬会搬进：{counts}。{lost}{look}", true);
        if (r.Start is { Started: false } bad) return ("搬完了，但是测试服没开起来", bad.Problems.FirstOrDefault(p => !p.StartsWith("Envir Stop")) ?? "看报告里的服务端提示", false);
        return (r.Start == null ? "搬完了" : "搬完了，测试服试开成功", $"搬进：{counts}。{lost}{look}", true);
    }

    public static string Write(ImportResult r) => Write(r, false);

    internal static string Write(ImportResult r, bool quick)
    {
        string output = r.Options.Output, details = Path.Combine(output, "明细");
        try
        {
            GameVersion.Mark(output);
            Directory.CreateDirectory(details);
            Csv.Write(Path.Combine(details, "待核对技能.csv"),
                ["优先顺序", "职业", "技能名", "脚本引用行数", "原表条数", "原因", "原表位置", "前五项建议（未应用）"],
                r.SkillGaps.Select(g => new object[] { g.Priority == 0 ? "" : g.Priority.ToString(), g.Job, g.Name,
                    g.Uses, g.Rows, g.Issue, g.Source, g.Suggestion }));
            Csv.Write(Path.Combine(details, "没搬的字段和放不下的数值.csv"), ["表", "字段", "名字", "GOM 里的值", "原因"], r.Lost.Select(l => new object[] { l.Table, l.Field, l.Name, l.Value, l.Reason }));
            Csv.Write(Path.Combine(details, "没搬进来的和要看一眼的.csv"), ["种类", "名字或原来那一行", "搬了没有", "说明"], r.Remarks.OrderByDescending(m => m.Skipped).Select(m => new object[] { m.Kind, m.Name, m.Skipped ? "没搬" : "搬了", m.Text }));
            Csv.Write(Path.Combine(details, "双击道具.csv"), ["编号", "名字", "原编号", "原表位置", "StdMode", "Shape", "AniCount", "用途", "搬入结果", "核对说明", "获取线索"],
                r.ItemUses.Select(i => new object[] { i.Index, i.Name, i.Original, i.At, i.Mode, i.Shape, i.AniCount, i.Purpose, i.State, i.Why, i.Sources }));
            Csv.Write(Path.Combine(details, "搬进来的物品.csv"), ["编号", "名字", "类型", "图标", "外观或用途", "要求", "要求数值", "重量", "持久", "叠加", "价格", "属性", "名字颜色"],
                r.Items.Select(i => new object[] { i.Index, i.Name, i.Type, i.Image, i.Shape, i.RequiredType, i.RequiredAmount, i.Weight, i.Durability, i.StackSize, i.Price, Stats(i.Stats), r.ItemNameColors.TryGetValue(i.Index, out byte color) ? color.ToString() : "" }));
            Csv.Write(Path.Combine(details, "搬进来的怪物.csv"), ["编号", "名字", "外观", "行为", "等级", "经验", "走路", "攻速", "属性"],
                r.Monsters.Select(m => new object[] { m.Index, m.Name, (int)m.Image, m.AI, m.Level, m.Experience, m.MoveSpeed, m.AttackSpeed, Stats(m.Stats) }));
            if (r.Suits.Count > 0) Csv.Write(Path.Combine(details, "套装.csv"), ["第几行", "认出来的装备", "原来那一行", "已启用的设置", "未启用原因"], r.Suits.Select(s => new object[] { s.Line, string.Join("、", s.Items), s.Text, s.Active, s.Reason }));
            if (!r.Options.Trial && r.Scan.Pictures.Source.Length > 0) r.Scan.Pictures.Write(Path.Combine(output, "客户端也要放的图", "Data", "NpcUI"));
            r.Report = Path.Combine(output, "搬入报告.html");
            File.WriteAllText(r.Report, Html(r, quick), new UTF8Encoding(true));
            return r.Report;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { throw new UserException($"报告写不进去：{output}（{error.Message}）"); }
    }

    private static string Stats(Stats stats) => string.Join(" ", stats.Values.Where(v => v.Value != 0).OrderBy(v => v.Key).Select(v => $"{v.Key}={v.Value}"));
    private static string E(string text) => WebUtility.HtmlEncode(text);

    private static string Html(ImportResult r, bool quick)
    {
        var h = new StringBuilder();
        string name = Path.GetFileName(r.Options.Version);
        var (title, text, good) = Conclusion(r);
        h.Append($"<!DOCTYPE html><html lang=\"zh-CN\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\"><title>{E(name)} 搬入报告</title><style>{Report.Style}</style></head><body><main>");
        h.Append($"<h1>{E(name)} · {(r.Options.Trial ? "试搬" : "搬入")}报告</h1><p class=\"mute\">{DateTime.Now:yyyy-MM-dd HH:mm}　正式服和原来的版本都只读，没有改。</p>");
        h.Append($"<div class=\"card\"><div class=\"verdict {(good ? "green" : "red")}\">{E(title)}</div><div>{E(text)}</div></div>");

        r.Checks.WriteHtml(h);
        h.Append("<h2>接下来</h2><div class=\"card\"><ol>");
        if (quick)
            h.Append("<li>这里只列从空库搬入的数据。请返回“一键转结果”看本机试开和试走的结论。无需操作其他服务端。</li>");
        else if (!r.Checks.CanStart)
            h.Append("<li>先按上面的提示补齐出生点和地图，或选好可用的出生点，再试搬。</li>");
        else if (r.Options.Trial)
            h.Append("<li>看下面的数量对不对，再看“先看这几项”。</li><li>要改的，用 Excel 打开“对照表”文件夹里的表，只填“我填的”“我的选择”那一列，存盘。不改也行。</li><li>回到窗口点“正式搬”。会新建一个测试服，正式服不动。</li>");
        else
            h.Append($"<li>先关掉正式服（两个用同一个端口），再打开“{E(Path.GetFileName(r.TestServer))}”里的服务端程序。</li>")
                .Append(r.MapFiles.Count > 0 ? "<li>把“客户端也要放的地图”里的 .map 复制进测试客户端的 Map 文件夹。有同名的先备份。</li>" : "")
                .Append(r.Scan.LaidPages.Count == 0 ? "" : r.Scan.Pictures.Source.Length > 0 ? "<li>把“客户端也要放的图”里的 Data 文件夹复制进测试客户端，NPC 窗口的底图和按钮就出来了。</li>"
                    : $"<li>有 {r.Scan.LaidPages.Count:N0} 页 NPC 窗口还没有图，先用引擎自己画的框，能点能用。要换成真的图，照第一页检查报告里“要导出的图”导出来，选上“导出的图片”再搬一次。</li>")
                .Append("<li>新建一个账号进去，把主要 NPC 点一遍，打几只怪。</li><li>哪里不对就改“对照表”，再点一次“正式搬”，会另外新建一个，旧的不盖。</li>");
        h.Append("</ol></div>");

        var first = First(r);
        if (first.Count > 0) h.Append("<h2>先看这几项</h2><div class=\"card\"><ol>").Append(string.Concat(first.Select(f => $"<li>{E(f)}</li>"))).Append("</ol></div>");

        h.Append("<h2>数量</h2><div class=\"wrap\"><table><tr><th>内容</th><th>版本里</th><th>新加</th><th>改用 GOM 的</th><th>同名跳过</th><th>搬不了</th><th>引擎原来</th><th>搬完后</th><th>说明</th></tr>");
        foreach (var t in r.Tallies)
            h.Append($"<tr><td>{E(t.Kind)}</td>{N(t.InVersion)}{N(t.Added)}{N(t.Replaced)}{N(t.Skipped)}<td class=\"n{(t.Failed > 0 ? " red" : "")}\">{t.Failed:N0}</td>{N(t.Before)}{N(t.After)}<td>{E(t.Note)}</td></tr>");
        int drops = r.Scan.Output.Keys.Count(k => k.StartsWith("Envir/Drops/", StringComparison.OrdinalIgnoreCase)), scripts = r.Scan.Output.Keys.Count(k => k.StartsWith("Envir/NPCs/", StringComparison.OrdinalIgnoreCase));
        h.Append($"</table></div><p class=\"mute\">另外有 {scripts:N0} 个脚本、{drops:N0} 个怪物的爆率、{r.MapFiles.Count:N0} 个地图文件。脚本支持到什么程度，看“导入检查”那份报告（{r.Scan.Score}%）。数量是存盘以后让引擎重新读回来数的，新加的编号都接在引擎现有的最大编号后面。</p>");

        if (r.Start is { } s)
        {
            h.Append("<h2>测试服试开</h2><div class=\"card\">");
            if (s.Playable) h.Append($"<span class=\"green\">开起来了</span>，用了 {s.Seconds:0.0} 秒。载入 {s.Maps:N0} 张地图、{s.Npcs:N0} 个 NPC、{s.Items:N0} 种物品、{s.StartPoints:N0} 个出生点，刷出 {s.Monsters:N0} 只怪（配置里一共 {s.ExpectedMonsters:N0} 只，位置站不下的会少几只）。商铺 {s.Shop:N0} 件、打造配方 {s.Recipes:N0} 份、城堡 {s.Castles:N0} 座（城门、城墙、弓箭手站好了 {s.CastleUnits:N0} 个）。");
            else if (s.Started) h.Append($"<span class=\"red\">试开未通过。地图 {s.Maps} 张，出生点 {s.StartPoints} 个。</span>");
            else h.Append("<span class=\"red\">没开起来</span>。");
            h.Append("</div>");
            if (s.Problems.Count > 0) h.Append($"<details{(s.Playable ? "" : " open")}><summary>服务端的提示（{s.Problems.Count:N0}）</summary><p>").Append(string.Join("<br>", s.Problems.Take(100).Select(E))).Append("</p></details>");
        }

        if (r.Features.Count > 0)
        {
            h.Append("<h2>商铺、打造、沙城、经验这些</h2><div class=\"wrap\"><table><tr><th>内容</th><th>搬了没有</th><th>说明</th><th>版本里的文件</th></tr>");
            foreach (var f in r.Features) h.Append($"<tr><td>{E(f.Name)}</td><td class=\"{(f.State == Importer.Moved ? "green" : f.State == Importer.Partly ? "" : "red")}\">{E(f.State)}</td><td>{E(f.Text)}</td><td><code>{E(f.Source)}</code></td></tr>");
            h.Append("</table></div>");
        }

        Looks(r, h);
        Names(r, h);
        Fields(r, h);

        if (r.SkillGaps.Count > 0)
        {
            int ranked = r.SkillGaps.Count(g => g.Priority > 0);
            h.Append($"<h2>待核对技能</h2><p>战、法、道有 {ranked:N0} 个名称没找到唯一对应。按学招、检查、修改等脚本引用行数降序排列，不能据此认定缺招或推算玩家使用次数。其余 {r.SkillGaps.Count - ranked:N0} 个名称单列核对。<a href=\"明细/待核对技能.csv\">查看原表位置和全部条目</a></p>");
            if (ranked > 0)
            {
                h.Append("<div class=\"wrap\"><table><tr><th>职业</th><th>名称</th><th>引用行数</th><th>前五项建议（未应用）</th></tr>");
                foreach (var g in r.SkillGaps.Where(g => g.Priority is > 0 and <= 5))
                    h.Append($"<tr><td>{E(g.Job)}</td><td>{E(g.Name)}</td>{N(g.Uses)}<td>{E(g.Suggestion)}</td></tr>");
                h.Append("</table></div>");
            }
        }

        if (r.ItemUses.Count > 0)
        {
            h.Append("<h2>双击道具</h2><p>按实际搬入的物品计数。普通物品只可保管或交给脚本。脚本类按页面里的动作归类，是否能拿到还要看条件。<a href=\"明细/双击道具.csv\">逐件核对原编号和获取线索</a></p>");
            h.Append("<table><tr><th>用途</th><th>件数</th><th>其中普通物品</th><th>获取线索（举例）</th></tr>");
            foreach (var group in r.ItemUses.GroupBy(i => i.Purpose).OrderByDescending(g => g.Count()))
            {
                string found = string.Join("；", group.Select(i => i.Sources).Distinct().Take(3));
                h.Append($"<tr><td>{E(group.Key)}</td><td>{group.Count()}</td><td>{group.Count(i => i.State == "普通物品")}</td><td>{E(found)}</td></tr>");
            }
            h.Append("</table>");
        }

        if (r.MonsterPlaceholders.Count > 0)
        {
            h.Append($"<h2 class=\"red\">{r.MonsterPlaceholders.Count:N0} 种怪物的外观或打法还在占位</h2><p>只统计实际搬入且需要核对的怪物。以下按最终外观和打法列出最多的 20 组。原编号和行号见明细。</p>");
            foreach (var group in r.MonsterPlaceholders.GroupBy(m => (m.Image, m.AI)).OrderByDescending(g => g.Count()).Take(20))
                h.Append($"<p>外观 {(int)group.Key.Image}，行为 {group.Key.AI}，共 {group.Count():N0} 种，{E(string.Join("、", group.Take(6).Select(m => m.Name)))}</p>");
        }

        if (r.Behaviours.Count > 0)
        {
            var unsure = r.Behaviours.Where(b => b.Basis == "拿不准").ToList();
            h.Append("<h2>怪物的打法</h2>").Append(unsure.Count == 0 ? "<div class=\"card\">全部有依据。</div>" : $"<p>GOM 的 Race 和引擎的行为编号不是一套。下面 {unsure.Count} 种拿不准，在“对照表\\{Tables.Races}”里填。</p><div class=\"wrap\"><table><tr><th>Race</th><th>现在用的</th><th>说明</th><th>怪物</th></tr>");
            foreach (var b in unsure.Take(60)) h.Append($"<tr><td>{E(b.Race)}</td><td class=\"n\">{b.Engine}</td><td>{E(b.Detail)}</td><td>{E(string.Join("、", b.Users.Take(6)))}{(b.Users.Count > 6 ? $" 等 {b.Users.Count} 个" : "")}</td></tr>");
            if (unsure.Count > 0) h.Append("</table></div>");
        }

        if (r.Remarks.Count > 0)
        {
            h.Append("<h2>没搬进来的，和要看一眼的</h2>");
            foreach (var group in r.Remarks.GroupBy(m => (m.Kind, m.Skipped)).OrderByDescending(g => g.Key.Skipped))
            {
                h.Append($"<details><summary>{E(group.Key.Kind)} · {(group.Key.Skipped ? "<span class=\"red\">没搬</span>" : "搬了，看一眼")}（{group.Count():N0}）</summary><div class=\"wrap\"><table><tr><th>名字</th><th>说明</th></tr>");
                foreach (var m in group.Take(60)) h.Append($"<tr><td>{E(m.Name)}</td><td>{E(m.Text)}</td></tr>");
                h.Append("</table></div>").Append(More(group.Count(), 60, "明细\\没搬进来的和要看一眼的.csv")).Append("</details>");
            }
        }

        h.Append("<h2>没有搬的内容</h2><div class=\"card\"><p>技能的威力和冷却、!Setup.txt 里上面没列的参数、玩家数据。");
        var left = r.Scan.NotChecked.Distinct().Where(n => !r.Features.Any(f => n.StartsWith(f.Source.Split('/')[0], StringComparison.OrdinalIgnoreCase)) && !n.StartsWith("Exps.ini", StringComparison.OrdinalIgnoreCase)).ToList();
        if (left.Count > 0) h.Append($"这个版本里还看到：{E(string.Join("、", left))}。");
        h.Append("</p>").Append(r.Options.KeepWorld ? "" : "<p>这次选的是开新区：引擎自带的地图、NPC、刷怪、任务、攻城没有放进测试服。物品、怪物、技能都保留着。</p>");
        if (r.SharedPages.Count > 0) h.Append($"<p>全局脚本 00Default 里，{r.SharedPages.Count} 个触发两边都有（{E(string.Join("、", r.SharedPages.Take(8)))}），合在一起了：先执行引擎原来的，再执行版本的。</p>");
        foreach (string warning in r.Warnings) h.Append($"<p>提醒：{E(warning)}。</p>");
        h.Append("</div></main></body></html>");
        return h.ToString();

        static string N(int value) => $"<td class=\"n\">{value:N0}</td>";
    }

    private static string More(int count, int limit, string file) => count > limit ? $"<p class=\"mute\">只列了前 {limit} 项，完整的在“{file}”。</p>" : "";

    internal static List<string> First(ImportResult r)
    {
        var list = r.Broken.Select(b => b + "。").ToList();
        var doors = Report.Doors(r.Scan);
        if (doors.Count > 0) list.Add($"有 {doors.Count} 个 NPC 的第一页就停用了，点开什么都没有：{string.Join("、", doors.Take(12))}{(doors.Count > 12 ? " 等" : "")}。");
        if (r.Scan.Stopped.Count > 0) list.Add($"有 {r.Scan.Stopped.Count} 个脚本页面停用了，玩家点了会看到“{ScriptConverter.StoppedMessage}”。是哪些、为什么，看“导入检查”那份报告。");
        foreach (string warning in r.Warnings.Where(w => w.Contains("没有出生点") || w.Contains("出生点的地图") || w.Contains(".map 文件") || w.Contains("Server.MirDB"))) list.Add(warning + "。");
        var unsure = r.Looks.Entries.Where(e => e.Basis == LookBasis.Unsure).GroupBy(e => e.Kind).OrderByDescending(g => g.Sum(e => e.UserCount)).ToList();
        if (unsure.Count > 0) list.Add($"外观编号有拿不准的：{string.Join("、", unsure.Select(g => $"{g.Key} {g.Count():N0} 个"))}。现在是占位图，能玩，但样子不对，在“对照表\\{Tables.Looks}”里填。");
        var skipped = r.Tallies.Where(t => t.Skipped > 0).ToList();
        if (skipped.Count > 0) list.Add($"和引擎同名跳过了：{string.Join("、", skipped.Select(t => $"{t.Kind} {t.Skipped:N0} 个"))}，用的是引擎原来的。想用版本的，在窗口里勾上，或者在“对照表\\{Tables.Names}”里一个个选。");
        foreach (var field in r.Lost.Where(l => l.Table != "技能" && !l.Reason.Contains("放成了")).GroupBy(l => (l.Table, l.Field)).OrderByDescending(g => g.Count()).Take(4))
            list.Add($"{field.Key.Table}的 {field.Key.Field} 字段没搬，{field.Count():N0} 个用到了它（比如“{field.First().Name}”是 {field.First().Value}）。{field.First().Reason}。");
        int failed = r.Remarks.Count(m => m.Skipped && m.Kind is ("刷怪" or "NPC"));
        if (failed > 0) list.Add($"有 {failed:N0} 行刷怪或 NPC 没搬进来，原因在下面。");
        return list;
    }

    private static void Looks(ImportResult r, StringBuilder h)
    {
        if (r.Options.UseShandaNumbers)
        {
            int changed = r.Looks.Entries.Sum(e => e.ShandaUses);
            h.Append($"<h2>图片外观编号</h2><p>已选用盛大编号，共换算 {changed:N0} 处。按实际搬入的字段计数，同号的记录分别计，跳过的不计。");
            h.Append("物品图标、衣服、武器、怪物、NPC 和小地图用原编号加 20000。手填栏保留，取消勾选后恢复使用。越界或无效的值见明细里的“没搬的字段和放不下的数值”。</p>");
        }
        else
            h.Append($"<h2>图片外观编号</h2><p>两边的图库不是一套编号，不能照抄。只认三种依据：你填的；引擎里有同名的；这一类里对上名字的 20 个以上、而且 95% 以上两边同号。其余的都算拿不准，放占位图，在“对照表\\{Tables.Looks}”里填。</p>");
        string heading = r.Options.UseShandaNumbers ? "<th>盛大编号数</th><th>换算处数</th>" : "";
        h.Append($"<div class=\"wrap\"><table><tr><th>种类</th><th>一共</th>{heading}<th>你填的</th><th>按名字对上</th><th>整批同号</th><th>拿不准</th><th>两边同号的比例</th></tr>");
        foreach (var kind in r.Looks.Entries.GroupBy(e => e.Kind).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            int Has(LookBasis basis) => kind.Count(e => e.Basis == basis);
            var (matched, equal) = r.Looks.Agreement(kind.Key);
            string converted = r.Options.UseShandaNumbers
                ? $"<td class=\"n\">{Has(LookBasis.Shanda):N0}</td><td class=\"n\">{kind.Sum(e => e.ShandaUses):N0}</td>" : "";
            h.Append($"<tr><td>{E(kind.Key)}</td><td class=\"n\">{kind.Count():N0}</td>{converted}<td class=\"n\">{Has(LookBasis.Filled):N0}</td><td class=\"n\">{Has(LookBasis.SameName):N0}</td><td class=\"n\">{Has(LookBasis.SameNumbering):N0}</td><td class=\"n{(Has(LookBasis.Unsure) > 0 ? " red" : "")}\">{Has(LookBasis.Unsure):N0}</td><td>{(matched == 0 ? "没有能比的" : $"{equal} / {matched}")}</td></tr>");
        }
        h.Append("</table></div>");
        var unsure = r.Looks.Entries.Where(e => e.Basis == LookBasis.Unsure).OrderByDescending(e => e.UserCount).ToList();
        if (unsure.Count == 0) return;
        h.Append($"<details{(unsure.Count <= 15 ? " open" : "")}><summary>拿不准的（{unsure.Count:N0}）</summary><div class=\"wrap\"><table><tr><th>种类</th><th>GOM 编号</th><th>先用的引擎编号</th><th>用在哪</th><th>说明</th></tr>");
        foreach (var e in unsure.Take(80)) h.Append($"<tr><td>{E(e.Kind)}</td><td class=\"n\">{E(e.Number)}</td><td class=\"n\">{e.Target}</td><td>{E(string.Join("、", e.Users.Distinct().Take(4)))}{(e.UserCount > 4 ? $" 等 {e.UserCount} 个" : "")}</td><td>{E(e.Detail)}</td></tr>");
        h.Append("</table></div>").Append(More(unsure.Count, 80, "对照表\\" + Tables.Looks)).Append("</details>");
    }

    private static void Names(ImportResult r, StringBuilder h)
    {
        if (r.SameNames.Count == 0) return;
        h.Append("<h2>两边同名的</h2><p>没有选的默认跳过，保留引擎的。</p>");
        foreach (var kind in r.SameNames.GroupBy(s => s.Kind))
        {
            h.Append($"<details><summary>{E(kind.Key)}（{kind.Count():N0}，其中 {kind.Count(s => s.UseGom):N0} 个改用 GOM 的）</summary><div class=\"wrap\"><table><tr><th>名字</th><th>引擎里的</th><th>引擎的→GOM 的</th><th>怎么处理</th></tr>");
            foreach (var s in kind.Take(60)) h.Append($"<tr><td>{E(s.Name)}</td><td>{E(s.Engine)}</td><td>{E(s.Difference)}</td><td>{(s.UseGom ? "用 GOM 的" : "跳过")}</td></tr>");
            h.Append("</table></div>").Append(More(kind.Count(), 60, "对照表\\" + Tables.Names)).Append("</details>");
        }
    }

    private static void Fields(ImportResult r, StringBuilder h)
    {
        h.Append("<h2>没搬的字段和放不下的数值</h2>");
        if (r.Lost.Count == 0) { h.Append("<div class=\"card\">没有。</div>"); return; }
        h.Append("<div class=\"wrap\"><table><tr><th>表</th><th>GOM 字段</th><th>个数</th><th>原因</th><th>例子</th></tr>");
        var groups = r.Lost.GroupBy(l => (l.Table, l.Field, Reason: System.Text.RegularExpressions.Regex.Replace(l.Reason, "，放成了.*$", "，超出的放成了边上的数"))).OrderByDescending(g => g.Count()).ToList();
        foreach (var g in groups.Take(80)) h.Append($"<tr><td>{E(g.Key.Table)}</td><td><code>{E(g.Key.Field)}</code></td><td class=\"n\">{g.Count():N0}</td><td>{E(g.Key.Reason)}</td><td>{E(string.Join("、", g.Take(3).Select(l => $"{l.Name}={l.Value}")))}</td></tr>");
        h.Append("</table></div><p class=\"mute\">每一条在“明细\\没搬的字段和放不下的数值.csv”。</p>");
    }
}
