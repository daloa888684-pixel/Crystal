using System.Drawing;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(921, "NPC 窗口排版：提示、物品、窗口位置、动画、滚动区、进度条、九宫格")]
    public static async Task<string> NpcLayoutMore(string root, string evidence, CancellationToken token)
    {
        LayoutRules();

        await using var lab = new Lab(root, Path.Combine(evidence, "NPC窗口排版补充"));
        await lab.Start(Lab.FirstPort, token, "npc-layout-more");
        using var bot = await Join(1, Lab.FirstPort, true, token);
        uint guide = await OpenGuide(bot, token);

        Check.That(bot.Items.Values.All(info => info.Name != "验收灵符"), "测试物品一开始就在客户端里，换一样来测");
        await bot.Select(guide, "@All", token);
        var page = await bot.Expect<S.NPCResponse>(token, packet => packet.Page.Any(line => line.Contains("货架")));
        string text = string.Join("\n", page.Page);
        int index = bot.Items.Values.SingleOrDefault(info => info.Name == "验收灵符")?.Index ?? 0;
        Check.That(index > 0, "物品资料没有先发给客户端：" + text);
        Check.That(text.Contains($"<Img|x=1|y=1|item={index}>") && text.Contains($"item={index}|tips=你好 {bot.Name}>"), "物品名没有换成编号：" + text);
        Check.That(text.Contains("|item=0>") && text.Contains("写成 item=验收灵符 的字"), "找不到的物品或普通文字换错了：" + text);
        Check.That(text.Contains("pos=center|move=1|close=520,10"), "窗口属性没有原样发给客户端");
        // 先做事再 GOTO 回本页：中间那页空的，客户端靠它认出「没关过」，记着滚到哪里、窗口在哪里
        await bot.Select(guide, "@Give", token);
        await bot.Expect<S.NPCResponse>(token, packet => packet.Page.Count == 0);
        await bot.Expect<S.NPCResponse>(token, packet => packet.Page.Any(line => line.Contains("货架")));

        await bot.Select(guide, "@Take", token);
        await bot.Expect<S.NPCResponse>(token, packet => packet.Page.Contains("领到了。"));

        // 老写法一个字都不变
        guide = await OpenGuide(bot, token);
        await bot.Select(guide, "@Old", token);
        var old = await bot.Expect<S.NPCResponse>(token, packet => packet.Page.Any(line => line.Contains("老写法")));
        Check.That(old.Page[0] == "<Text|x=20|y=90|color=250|text=老写法><Button|x=20|y=120|text=确定|link=@Take> 普通字 <返回/@Main>", "老页面发出来的内容变了：" + string.Join("\n", old.Page));

        // 玩家自己写的标签不能变成图片、按钮、大窗口
        foreach (string words in new[]
        {
            "<Panel|width=1000|height=700>", "<Img|x=0|y=0|bg=1|img=Prguse/1>", "<button|text=点我|link=@Take>", "<Text|text=半截",
            "<ProgressBar:1:2:3:4>", "<InputText:a:1:1:100:20:>", "{红字|249:0:0:0:@Take}"
        })
        {
            var shown = await Say(words);
            var tags = new List<NpcLayoutTag>();
            foreach (string line in shown) NpcAdvancedLayout.ExtractWidgets(NpcLayout.Extract(line, tags), tags);
            Check.That(tags.Count == 1 && tags[0].Type == "TEXT", $"玩家写的 {words} 起作用了：" + string.Join("\n", shown));
            Check.That(!shown.Any(NpcAdvancedLayout.HasRichText), $"玩家写的 {words} 变成了带链接的字");
        }
        foreach (string words in new[] { "你好", "a<b>c", "1|2", "<", "<Text>", "{}", "价格<100" })
            Check.That((await Say(words))[0] == $"你写的是 {words} 对吗", $"普通输入 {words} 被改了");

        await bot.Ping(token);
        return "物品名和变量换编号、资料先到、找不到的不报错，点滚动区里的按钮，老页面一字不变，玩家输入的标签不生效，乱写的参数都夹在范围里";

        async Task<List<string>> Say(string words)
        {
            await Task.Delay(500, token); // 每秒收包有上限，一口气填十几次会被当成刷包
            await bot.Select(guide, "@Main", token);
            await bot.Expect<S.NPCResponse>(token, packet => packet.Page.Any(line => line.Contains("看全部")));
            await bot.Select(guide, "@@Words", token);
            var ask = await bot.Expect<S.NPCRequestInput>(token);
            await bot.Send(new C.NPCConfirmInput { NPCID = ask.NPCID, PageName = ask.PageName, Value = words }, token);
            return (await bot.Expect<S.NPCResponse>(token, packet => packet.Page.Any(line => line.StartsWith("你写的是")))).Page;
        }
    }

    /// <summary>不用开服的部分：换算和乱写的参数。</summary>
    private static void LayoutRules()
    {
        static string tip(string words) { var got = new List<NpcLayoutTag>(); NpcLayout.Extract($"<Text|x=1|y=1|text=a|tips={words}>", got); return got[0].Tip(); }
        Check.That(tip("一^二") == "一\n二" && tip(new string('字', 40)) == new string('字', 40), "短提示被改了");
        var rows = tip(new string('字', 120)).Split('\n');
        Check.That(rows.Length == 3 && rows.All(row => row.Length == 40), "长提示没有按 40 个字换行：" + string.Join("/", rows));
        Check.That(tip(string.Join(' ', Enumerable.Repeat("sword", 40))).Split('\n').All(row => row.Length <= 80 && !row.StartsWith("word")), "英文提示换行拆了单词");
        Check.That(tip(string.Concat(Enumerable.Repeat("字^", 200))).Split('\n').Length <= 20, "提示行数没有封顶");
        var full = Enumerable.Range(1, NpcLayoutExtras.MaxItems).ToList();
        Check.That(NpcLayoutExtras.ResolveItems("<Img|x=1|item=7><Img|x=1|item=900>", int.Parse, full) == "<Img|x=1|item=7><Img|x=1|item=0>" &&
            full.Count == NpcLayoutExtras.MaxItems, "物品满 60 种以后，用过的要留着，新的才变成没有");

        static NpcLayoutTag Tag(string text)
        {
            var tags = new List<NpcLayoutTag>();
            NpcLayout.Extract(text, tags);
            return tags.Single();
        }
        var screen = new Size(1024, 768);
        var window = new Size(560, 400);

        Check.That(Tag("<Panel|pos=center>").WindowPosition(window, screen) == new Point(232, 184) &&
            Tag("<Panel|pos=100，50>").WindowPosition(window, screen) == new Point(100, 50) &&
            Tag("<Panel|pos=-20,-30>").WindowPosition(window, screen) == new Point(444, 338) &&
            Tag("<Panel|pos=4000,4000>").WindowPosition(window, screen) == new Point(464, 368) &&
            Tag("<Panel|pos=5>").WindowPosition(window, screen) == null && Tag("<Panel|width=1>").WindowPosition(window, screen) == null, "窗口位置算错");
        Check.That(Tag("<Panel|close=0>").CloseButton(window) == (false, null) && Tag("<Panel|close=900,-5>").CloseButton(window) == (true, new Point(536, 0)) &&
            Tag("<Panel|x=1>").CloseButton(window) == (true, null), "关闭按钮算错");

        var fire = Tag("<Img|img=火01.png|frames=8|speed=100|loop=2>");
        Check.That(fire.FrameAt(0) == 0 && fire.FrameAt(799) == 7 && fire.FrameAt(800) == 0 && fire.FrameAt(1600) == 7 && fire.FrameAt(long.MaxValue) == 7, "动画张数算错");
        Check.That(NpcImageRef.Parse("特效/火09.png").Next(3).File == @"特效\火12.png" && NpcImageRef.Parse("火.png").Next(3).File == "火.png" &&
            NpcImageRef.Parse("Magic/100").Next(7).Index == 107, "下一张图算错");

        var bar = new Size(200, 14);
        Check.That(Tag("<Img|value=65|max=100>").BarPart(bar) == new Rectangle(0, 0, 130, 14) && Tag("<Img|value=65|max=100|dir=left>").BarPart(bar) == new Rectangle(70, 0, 130, 14) &&
            Tag("<Img|value=50|max=100|dir=up>").BarPart(bar) == new Rectangle(0, 7, 200, 7) && Tag("<Img|value=9223372036854775807|max=3>").BarPart(bar).Width == 200 &&
            Tag("<Img|value=-1|max=3>").BarPart(bar).Width == 0 && Tag("<Img|value=5|max=0>").BarPart(bar).Width == 0, "进度条长度算错");

        var pieces = NpcGrid.Parse("16")!.Value.Pieces(new Size(60, 60), new Size(560, 400)).ToList();
        Check.That(pieces.Count == 9 && pieces[0].To == new Rectangle(0, 0, 16, 16) && pieces[4].To == new Rectangle(16, 16, 528, 368) &&
            pieces[8].To == new Rectangle(544, 384, 16, 16) && pieces.Sum(p => p.To.Width * p.To.Height) == 560 * 400, "九宫格拆错");
        Check.That(NpcGrid.Parse("1,2,3") == null && NpcGrid.Parse("-1") == null && NpcGrid.Parse("a") == null, "写错的九宫格没有拦住");

        Check.That(NpcLayoutExtras.Thumb(200, 100, 100, 0) == (0, 200) && NpcLayoutExtras.Thumb(200, 100, 400, 300) == (150, 50) &&
            NpcLayoutExtras.Thumb(200, 100, 400, int.MaxValue) == (150, 50), "滑块算错");
        Check.That(Tag("<Layout|list=a|in=b>").InList() == null && Tag("<Img|in=a|bg=1>").InList() == null && Tag("<Text|in=a>").InList() == "a" &&
            Tag("<Text|list=a>").ListName() == null, "滚动区归属算错");

        // 随便乱写：不报错，画的地方不出框
        var random = new Random(921);
        string[] junk = ["", "0", "-1", "1", "7", "99999", "2147483647", "-2147483648", "9223372036854775807", "abc", "1,2", "1,2,3,4", "999,999,999,999", "，", "^", "center", "1.5", " 3 ", "0x10"];
        string[] keys = ["frames", "speed", "loop", "value", "max", "dir", "grid", "pos", "close", "move", "tips", "item", "list", "in", "x", "y", "width", "height"];
        for (int i = 0; i < 20000; i++)
        {
            string type = new[] { "Text", "Img", "Button", "Layout", "Panel" }[random.Next(5)];
            var tag = Tag($"<{type}|{string.Join('|', keys.Where(_ => random.Next(2) == 0).Select(key => key + "=" + junk[random.Next(junk.Length)]))}|img=火{random.Next(20)}.png>");
            var size = new Size(random.Next(-3, 300), random.Next(-3, 300));
            var box = new Size(Math.Max(0, size.Width), Math.Max(0, size.Height));
            Check.That(tag.FrameAt(random.NextInt64()) is >= 0 and < NpcLayoutExtras.MaxFrames, "动画越界：" + tag.Raw);
            Check.That(new Rectangle(Point.Empty, box).Contains(tag.BarPart(box)), "进度条越界：" + tag.Raw);
            if (tag.WindowPosition(window, screen) is { } at) Check.That(new Rectangle(Point.Empty, screen).Contains(new Rectangle(at, window)), "窗口出了屏幕：" + tag.Raw);
            if (tag.CloseButton(window).At is { } close) Check.That(new Rectangle(Point.Empty, window).Contains(new Rectangle(close, new Size(24, 24))), "关闭按钮出了窗口：" + tag.Raw);
            var image = new Size(random.Next(1, 80), random.Next(1, 80));
            if (NpcGrid.Parse(tag.Get("grid")) is { } grid)
            {
                long area = 0;
                foreach (var (from, to) in grid.Pieces(image, size))
                {
                    Check.That(new Rectangle(Point.Empty, image).Contains(from) && new Rectangle(Point.Empty, size).Contains(to), "九宫格越界：" + tag.Raw);
                    area += (long)to.Width * to.Height;
                }
            }
            _ = (tag.Tip(), tag.ItemIndex(), tag.InList(), tag.ListName(), NpcImageRef.Parse(tag.Get("img")).Next(tag.Frames()));
        }
    }
}
