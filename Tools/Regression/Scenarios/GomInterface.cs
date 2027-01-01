using System.Drawing;
using System.Text;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1690, "布局文件：隐藏、文字样子、停靠和另外加的部件")]
    public static Task<string> LayoutLooks(string root, string evidence, CancellationToken token)
    {
        var problems = new List<(int Line, string Text)>();
        LayoutFile Read(string text)
        {
            problems.Clear();
            return LayoutFile.Parse(text.Split('\n'), (line, reason) => problems.Add((line, reason)));
        }

        var file = Read("[常规/窗口]\n停靠=右下\n偏移=-10，20\n[常规/GoldLabel]\n显示=否\n颜色=#FF8000\n字体=宋体,10.5,粗\n描边=#102030\n对齐=右\n提示=金币，不够就去打怪\n" +
            "[所有状态/+血球]\n类型=血条\n数值=生命\n图=ui_n,770\n张数=8\n间隔=120\n起头=下\n取图=0,0,50,80\n混合=是\n带偏移=是\n层=底\n" +
            "[所有状态/+活动]\n类型=按钮\n图=MyUI1,-1,31,32,-1\n触发=小地图,14\n打开=背包\n[甲]\n颜色=249\n描边=否");
        Check.That(problems.Count == 0, "正确的写法被报错：" + string.Join("；", problems));
        var window = file.Find("常规/窗口").Look;
        Check.That(window.Dock == LayoutDock.BottomRight && window.Offset == new Point(-10, 20), "停靠或偏移读错");
        var label = file.Find("常规/GoldLabel").Look;
        Check.That(label.Hidden && label.Colour == Color.FromArgb(255, 255, 128, 0) && label is { FontName: "宋体", FontSize: 10.5F, Bold: true, OutLine: true, Align: 2 } &&
            label.OutLineColour == Color.FromArgb(255, 16, 32, 48) && label.Hint == "金币，不够就去打怪", "文字样子读错");
        var ball = file.Find("所有状态/+血球");
        Check.That(ball.Look is { Kind: LayoutPieceKind.Gauge, Value: "生命", Frames: 8, Interval: 120, Grow: '下', Blend: true, UseOffset: true, Under: true } &&
            ball.Look.Part == new Rectangle(0, 0, 50, 80) && ball.Look.Missing(ball) == null, "血条读错");
        var button = file.Find("所有状态/+活动");
        Check.That(button.Look is { Kind: LayoutPieceKind.Button, TriggerGroup: "小地图", TriggerSlot: 14, Opens: "背包" } &&
            button.Images.SequenceEqual([-1, 31, 32, -1]), "按钮读错");
        Check.That(file.Find("甲").Look is { Hidden: false, OutLine: false, Colour: { R: 255, G: 0, B: 0 } }, "传奇颜色号 249 应是红色");

        string[] wrong = ["显示=不", "颜色=红", "颜色=256", "字体=宋体", "字体=宋体,99", "描边=厚", "对齐=居中", "停靠=角落", "偏移=1", "类型=视频", "张数=0",
            "间隔=5", "次数=-1", "混合=开", "层=中", "打开=后门", "触发=左下,6", "触发=右上,1", "数值=战力", "起头=斜", "取图=0,0,0,5", "提示=" + new string('长', 201)];
        foreach (string row in wrong)
        {
            var one = Read("[甲]\n位置=3,4\n" + row);
            Check.That(problems.Count == 1 && one.Find("甲").Location == new Point(3, 4), $"「{row}」应当只丢这一项");
            Check.That(problems[0].Line == 3 && problems[0].Text.Any(c => c > 0x4E00), "报错要有行号，写中文");
        }
        Check.That(new LayoutLook().Missing(new LayoutSection()) != null, "没写类型的部件应当说明缺什么");

        problems.Clear();
        var numbers = ImageNumbers.Parse(("尺寸=随图\n黑底透明=ui_n, Prguse\n31000=ui_n,336 ; 背包\n31017-31019=ui_common，32\n31000=ui_n,1\n99999=ui_n,1\n31001=ui_n\n31001=ui_n,-5\n乱写\n尺寸=原样").Split('\n'),
            (line, reason) => problems.Add((line, reason)));
        Check.That(numbers.AnySize && numbers.BlackIsClear.SetEquals(["UI_N", "prguse"]), "整份选项读错");
        Check.That(numbers.Images.Count == 4 && numbers.Images[31000] == ("ui_n", 336) && numbers.Images[31017] == ("ui_common", 32) &&
            numbers.Images[31019] == ("ui_common", 34), "界面编号和图号没有对上");
        Check.That(problems.Select(p => p.Line).SequenceEqual([5, 6, 7, 8, 9, 10]), "写错的行没有逐条报出来：" + string.Join(",", problems.Select(p => p.Line)));
        return Task.FromResult($"隐藏、颜色、字体、停靠、血条、按钮都读得对；{wrong.Length} 种写错各自只丢那一项；图号对照支持连号，6 种写错逐行报中文");
    }

    [Scenario(1691, "界面上的预留按钮：没放开不算数，放开后触发同名页，脚本藏掉的仍不算")]
    public static async Task<string> LayoutButtons(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "预留按钮"));
        await lab.Start(port, token);
        await lab.Stop();
        string folder = lab.NodeDirectory(port), config = Path.Combine(folder, "Configs", "LayoutButtons.ini");
        Check.That(File.Exists(config) && File.ReadAllText(config).Contains("Enabled=False"), "第一次开服应生成关着的配置");

        (GomPanel Panel, byte Slot, string Page)[] buttons =
        [
            (GomPanel.BottomLeft, 1, "ButtonCustomLeftClick"), (GomPanel.BottomLeft, 5, "ButtonCustomLeftClick5"), (GomPanel.BottomRight, 1, "ButtonCustomClick"),
            (GomPanel.BottomRight, 2, "ButtonCustomClick2"), (GomPanel.Bag, 3, "ItemBagButtonClick3"), (GomPanel.Character, 1, "StateWindowsButtonClick1"),
            (GomPanel.Inspect, 3, "UserStateButtonClick3"), (GomPanel.MiniMap, 14, "MinMapCustomButtonClick14")
        ];
        string script = Path.Combine(folder, "Envir", "NPCs", "00Default.txt");
        var encoding = new UTF8Encoding(false);
        Directory.CreateDirectory(Path.GetDirectoryName(script)!);
        string original = File.Exists(script) ? File.ReadAllText(script) : "";
        File.WriteAllText(script, original + "\r\n" + string.Concat(buttons.Select(b => $"[@{b.Page}]\r\n#ACT\r\nLOCALMESSAGE \"QA-LAYOUT:{b.Page}\" System\r\n\r\n")), encoding);

        bool first = true;
        async Task<List<string>> ClickAll()
        {
            await lab.Start(port, token, "resume-node");
            var heard = new List<string>();
            using (var bot = await Join(1, port, first, token))
            {
                first = false;
                foreach (var (panel, slot, page) in buttons)
                {
                    await bot.Send(new C.GomPanelButtonClick { Panel = panel, Slot = slot }, token);
                    await Task.Delay(600, token);
                    await bot.Ping(token);
                    if (bot.HasBuffered<S.Chat>(chat => chat.Message == "QA-LAYOUT:" + page))
                    {
                        await bot.Expect<S.Chat>(token, chat => chat.Message == "QA-LAYOUT:" + page);
                        heard.Add(page);
                    }
                }
                // 编出来的编号和窗口不能碰到别的页
                foreach (var (panel, slot) in new[] { (GomPanel.BottomLeft, (byte)6), (GomPanel.Character, (byte)0), ((GomPanel)200, (byte)1), (GomPanel.Equipment, (byte)1) })
                {
                    await bot.Send(new C.GomPanelButtonClick { Panel = panel, Slot = slot }, token);
                    await Task.Delay(600, token);
                }
                await bot.Ping(token);
                Check.That(!bot.HasBuffered<S.Chat>(chat => chat.Message.StartsWith("QA-LAYOUT:")), "不存在的预留位触发了脚本");
            }
            await lab.Stop();
            return heard;
        }

        var closed = await ClickAll();
        Check.That(closed.Count == 0, "没放开时按钮也触发了：" + string.Join("、", closed));
        File.WriteAllText(config, File.ReadAllText(config).Replace("Enabled=False", "Enabled=True"), encoding);
        var usual = await ClickAll();
        Check.That(usual.SequenceEqual(buttons.Where(b => b.Panel != GomPanel.Bag).Select(b => b.Page)), "背包这一组默认应当不放：" + string.Join("、", usual));
        File.WriteAllText(config, File.ReadAllText(config).Replace("Bag=0", "Bag=5"), encoding);
        var open = await ClickAll();
        Check.That(open.SequenceEqual(buttons.Select(b => b.Page)), "放开后触发的页不对：" + string.Join("、", open));
        File.WriteAllText(config, File.ReadAllText(config).Replace("Bag=5", "Bag=0").Replace("MiniMap=14", "MiniMap=99"), encoding);
        var part = await ClickAll();
        Check.That(part.SequenceEqual(buttons.Where(b => b.Panel != GomPanel.Bag).Select(b => b.Page)), "单关背包这一组没有生效，或写错的数量没有退回默认：" + string.Join("、", part));
        return $"{buttons.Length} 个预留位放开前都不响，背包那组要单独放，放开后各触发同名页一次；单关一组只影响那一组；编造的窗口号和编号不触发";
    }
}
