using System.IO;
using static System.Net.WebUtility;

namespace UiSkinCheck;

internal static class Report
{
    private static string Label(State status) => status switch
    {
        State.Ok => "放对了", State.Missing => "缺图", State.Size => "尺寸不对", _ => "用不上"
    };

    private static string Pixels(Size size) => $"{size.Width}×{size.Height}";
    private static string Key(State state) => state.ToString().ToLowerInvariant();

    internal static void Write(TextWriter page, SkinFolder scan)
    {
        var groups = scan.Pictures.GroupBy(x => x.Panel).OrderBy(g => g.Key).ToArray();
        int total = InterfaceImageIds.All.Count();
        int ok = scan.Pictures.Count(x => x.State == State.Ok);
        page.WriteLine(Header);
        page.WriteLine($"""
            <header><div><span class="stamp">本机报告　·　{DateTime.Now:yyyy-MM-dd HH:mm}</span>
            <h1>我的界面 <span>体检</span></h1>
            <p>已放对 <b>{ok}</b> / {total} 张。只换部分图片也能用，缺图或不合格的图会沿用自带画面。</p>
            <p class="path">放图目录　<code>{HtmlEncode(scan.Folder)}</code></p></div>
            <div class="ring" style="--p:{100 * ok / total}%"><b>{100 * ok / total}%</b></div></header>
            <nav aria-label="按检查结果筛选">
            <button data-filter="all" aria-pressed="true">全部 <b>{scan.Pictures.Count}</b></button>
            """);
        foreach (State status in Enum.GetValues<State>())
            page.WriteLine($"""<button data-filter="{Key(status)}" aria-pressed="false">{Label(status)} <b>{scan.Pictures.Count(x => x.State == status)}</b></button>""");
        page.WriteLine("""
            </nav>
            <div class="find"><select id="panel" aria-label="选择窗口"><option value="">全部窗口</option>
            """);
        foreach (var group in groups)
            page.WriteLine($"""<option value="{group.Key}">{SkinFolder.Title(group.Key)} · {group.Count()}</option>""");
        page.WriteLine("""
            </select><input id="query" type="search" placeholder="搜编号、文件名或窗口" aria-label="搜索">
            <span id="shown" aria-live="polite"></span></div>
            <p class="hint">宽 × 高按整张画布算，包括透明边。点上方分类可筛选。改图后重新双击体检，网页才会更新。</p>
            <main>
            """);
        foreach (var group in groups)
        {
            page.WriteLine($"""<section data-panel="{group.Key}"><h2>{SkinFolder.Title(group.Key)} <small>{group.Count()} 项</small></h2><div class="grid">""");
            foreach (var item in group.OrderByDescending(x => x.State).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
                Card(page, item);
            page.WriteLine("</div></section>");
        }
        page.WriteLine(Footer);
    }

    private static void Card(TextWriter page, Picture item)
    {
        bool missing = item.State == State.Missing;
        string name = HtmlEncode(item.Name);
        page.Write($"""<article data-kind="{Key(item.State)}" data-name="{name}"><div class="sample">""");
        if (item.Thumb != null)
            page.Write($"""<img loading="lazy" alt="{name} 的缩略图" src="data:image/png;base64,{item.Thumb}">""");
        else if (missing)
            page.Write($"""<span class="empty" style="aspect-ratio:{item.Expected.Width}/{item.Expected.Height}"></span>""");
        else page.Write("<span>无预览</span>");
        page.Write($"</div><div class=\"info\"><strong>{name}</strong><em>{Label(item.State)}</em>");
        if (item.State == State.Size && Far(item.Actual, item.Expected)) page.Write("<em>差很多</em>");
        if (!item.Actual.IsEmpty) page.Write($"<span>实际 {Pixels(item.Actual)}</span>");
        if (item.State != State.Ok && !item.Expected.IsEmpty) page.Write($"<span>应为 {Pixels(item.Expected)}</span>");
        if (missing) page.Write(@"<p>放到 界面\我的界面\图</p>");
        page.Write($"<p>{HtmlEncode(item.Detail)}</p></div></article>\n");
    }

    private static bool Far(Size actual, Size expected)
    {
        // 任一边长相差至少 1.5 倍时突出显示，哪怕只差一个像素也归入尺寸不对。
        static bool Changed(int x, int y) => 2L * Math.Max(x, y) >= 3L * Math.Min(x, y);
        return Changed(actual.Width, expected.Width) || Changed(actual.Height, expected.Height);
    }

    private const string Header = """
        <html lang="zh-CN"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
        <meta http-equiv="Content-Security-Policy" content="default-src 'none';img-src data:;style-src 'unsafe-inline';script-src 'unsafe-inline';base-uri 'none';form-action 'none'">
        <title>我的界面 · 体检</title>
        <style>
        *{box-sizing:border-box} [hidden]{display:none!important}
        body{margin:0 auto;background:#f4f7f8;color:#182d40;max-width:1320px;padding:26px;font:15px/1.55 "Microsoft YaHei UI",system-ui,sans-serif}
        header{display:flex;justify-content:space-between;align-items:center;gap:14px;padding:26px 30px;border-radius:18px;background:#123348;color:#fff}
        h1{font-size:32px;margin:5px 0 6px;letter-spacing:.04em}h1 span,.stamp{color:#8fe8d2}.stamp{font-size:13px}
        p{margin:4px 0}.path{font-size:13px;color:#d4e4ed;overflow-wrap:anywhere}code{font-family:inherit}
        .ring{flex:none;display:grid;place-items:center;background:conic-gradient(#83ebcf var(--p),#315264 0);width:94px;height:94px;border-radius:100%}
        .ring b{display:grid;place-items:center;background:#123348;width:80px;height:80px;border-radius:100%;font-size:23px}
        nav,.find{display:flex;gap:10px;align-items:center;flex-wrap:wrap;margin-top:15px}
        button,input,select{border:1px solid #d4dfe4;border-radius:10px;background:white;color:inherit;padding:10px 14px;font:inherit}
        button{cursor:pointer;flex:1;white-space:nowrap}button b{margin-left:5px;font-variant-numeric:tabular-nums}
        button[aria-pressed=true]{background:#175b61;color:white;border-color:#175b61}button:hover{border-color:#137570}
        :focus-visible{outline:3px solid #378fc2;outline-offset:2px}input{flex:1;min-width:130px}#shown,.hint,small{color:#51697a;font-size:13px}
        .hint{margin-top:12px}h2{font-size:20px;margin:24px 0 10px}small{font-weight:400;margin-left:6px}
        .grid{display:grid;gap:12px;grid-template-columns:repeat(auto-fill,minmax(min(100%,284px),1fr))}
        article{display:flex;align-items:center;background:#fff;border-radius:12px;padding:14px;gap:14px;border:1px solid #dfe7ea;content-visibility:auto;contain-intrinsic-size:auto 146px}
        .sample{display:grid;place-items:center;flex:none;width:86px;height:86px;border-radius:8px;background:repeating-conic-gradient(#e3e9eb 0 25%,#f6f8fa 0 50%) 0/16px 16px;font-size:12px;color:#405969}
        .sample img{max-width:82px;max-height:82px}.empty{display:block;width:56px;max-height:58px;border:1px dashed #657f8e;background:#f4f7f89e}
        .info{min-width:0;overflow-wrap:anywhere;font-size:13px}.info strong{font-size:16px;display:block;margin-bottom:4px}
        .info span{white-space:nowrap;display:inline-block;margin-right:8px}.info p{color:#516679;line-height:1.45}
        em{display:inline-block;font-size:12px;font-style:normal;border-radius:5px;padding:2px 7px;background:#e9eef3;color:#3c5568;margin:1px 5px 4px 0}
        [data-kind=ok] em{color:#08674d;background:#d9f6ea}[data-kind=size] em{color:#804000;background:#fff0cf}[data-kind=unused] em{color:#923544;background:#ffe2e7}
        footer{padding:22px 0;color:#51697a}a{color:#0f6269}
        @media(max-width:600px){body{padding:12px}header{padding:18px}h1{font-size:26px}.ring{display:none}
        button,select,input{font-size:14px;padding:8px}nav,.find{gap:6px}article{padding:12px;gap:12px}.grid{gap:8px}#shown{flex-basis:100%}}
        </style></head><body id="top">
        """;

    private const string Footer = """
        </main>
        <footer><a href="#top">返回顶部 ↑</a>　缩略图已包含在本页，打开时不读取原图。</footer>
        <script>
        const panel = document.querySelector('#panel'), query = document.querySelector('#query');
        const buttons = [...document.querySelectorAll('button')];
        const sections = [...document.querySelectorAll('section')].map(section => ({
          section, title: section.querySelector('h2').firstChild.textContent.toLowerCase(),
          cards: [...section.querySelectorAll('article')]
        }));
        let filter = 'all';
        function apply() {
          const term = query.value.trim().toLowerCase();
          let count = 0;
          for (const {section, title, cards} of sections) {
            let visible = 0;
            const enabled = !panel.value || panel.value === section.dataset.panel;
            for (const card of cards) {
              card.hidden = !enabled || (filter !== 'all' && filter !== card.dataset.kind)
                || !(title.includes(term) || card.dataset.name.toLowerCase().includes(term));
              if (!card.hidden) visible++;
            }
            section.hidden = !visible;
            section.querySelector('small').textContent = visible + ' 项';
            count += visible;
          }
          document.querySelector('#shown').textContent = count ? '显示 ' + count + ' 项' : '没有符合条件的图片';
        }
        for (const b of buttons) b.onclick = () => {
          filter = b.dataset.filter;
          for (const other of buttons) other.setAttribute('aria-pressed', String(other === b));
          apply();
        };
        panel.onchange = query.oninput = apply;
        apply();
        </script></body></html>
        """;
}
