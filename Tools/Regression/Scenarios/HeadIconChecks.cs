using System.Drawing;
using Client.MirScenes;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal sealed class HeadIconFixture : FixtureProfile
{
    public override string Name => "head-icons";
    public override void World(Envir world)
    {
        world.MapInfoList.Add(new MapInfo { Index = ++world.MapIndex, FileName = "icon-field", Title = "图标验收" });
        Role(world, 1, true, 40);
        Role(world, 2, false, 40).CurrentLocation = new Point(18, 15);
        Role(world, 3, false, 40).CurrentLocation = new Point(19, 15);
        var far = Role(world, 4, false, 40);
        far.CurrentMapIndex = far.BindMapIndex = world.MapIndex;
    }

    public override void Scripts()
    {
        File.Copy(Path.Combine(Settings.MapPath, "regression.map"), Path.Combine(Settings.MapPath, "icon-field.map"), true);
        File.WriteAllLines(Path.Combine(Settings.EnvirPath, HeadIconCommand.ListFile), ["Prguse.wil", "", @"Data\Title.lib", "QaMotion.PAK"]);
        GuideScript(OldGomPages.Script(
            ("挂", "", "SETICON 2 2 7", "好"),
            ("换", "", "SETICON 2 LIB:Prguse 0", "好"),
            ("叠", "", "SETICON 0 2 1", "好"),
            ("动画", "", "SETICON 2 3 40 -4 -35 5 0 150 0", "好"),
            ("清", "", "SETICON 2 -1", "好"),
            ("全清", "", "SETICON 0 -1", "好"),
            ("隐", "", "CHANGEMODE HIDDEN 1", "好"),
            ("显", "", "CHANGEMODE HIDDEN 0", "好"),
            ("无效", "", "SETICON 9 1 0\nSETICON 10 0 1\nSETICON 0 0 65536\nSETICON 0 2 1 0 0 3 1", "好")));
    }
}

internal static partial class Scenarios
{
    [Scenario(1585, "头顶图标按位置更新，旁人、隐身、换图和重登同步")]
    public static async Task<string> HeadIconFlow(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        string folder = Path.Combine(evidence, "头顶图标");
        await using var lab = new Lab(root, folder);
        await lab.Start(port, token, "head-icons");
        using (var a = await Join(1, port, false, token, scriptVisuals: true))
        using (var old = await Join(3, port, false, token))
        using (var far = await Join(4, port, false, token, scriptVisuals: true))
        {
            var first = new HeadIconCommand(2, "Title", 7);
            var replacement = new HeadIconCommand(2, "Prguse", 0);
            var second = new HeadIconCommand(0, "Title", 1);
            async Task Expect(Bot bot, params HeadIconCommand[] icons)
            {
                var state = await bot.Expect<S.ScriptHeadIcons>(token, p => p.ObjectId == a.ObjectId, 4);
                Check.That(state.Icons.SequenceEqual(icons),
                    $"{bot.Name} 头顶图标应为 {string.Join(",", icons.AsEnumerable())}，实际 {string.Join(",", state.Icons.AsEnumerable())}");
            }
            async Task NoUpdate(Bot bot)
            {
                await bot.Ping(token);
                Check.That(!bot.HasBuffered<S.ScriptHeadIcons>(p => p.ObjectId == a.ObjectId), $"{bot.Name} 不应收到图标");
            }
            Task Act(string page) => OldGomPages.Page(a, page, "好", token);

            Check.That(far.MapFile == "icon-field" && a.MapFile == "regression", $"测试角色地图不符，{far.MapFile} 与 {a.MapFile}");
            await Act("挂");
            await Expect(a, first);
            using var b = await Join(2, port, false, token, scriptVisuals: true);
            await b.Expect<S.ObjectPlayer>(token, p => p.ObjectID == a.ObjectId);
            await Expect(b, first);
            await Act("换");
            await Expect(a, replacement);
            await Expect(b, replacement);
            await Act("叠");
            await Expect(a, second, replacement);
            await Expect(b, second, replacement);
            await Act("动画");
            var animation = new HeadIconCommand(2, "QaMotion", 40, -4, -35, 5, 150, true);
            await Expect(a, second, animation);
            await Expect(b, second, animation);
            Check.That(animation.FrameAt(0) == 40 && animation.FrameAt(149) == 40 && animation.FrameAt(150) == 41 &&
                animation.FrameAt(600) == 44 && animation.FrameAt(750) == 40, "帧间隔和循环不符");
            var arranged = new HeadIconLayout().Arrange([second, animation], _ => new Size(8, 8), _ => { });
            Check.That(arranged[0].Offset == new Point(-4, -8) && arranged[1].Offset == new Point(-4, -35),
                "有坐标的动画要保留偏移，静态图仍居中");
            var oldBytes = new S.ScriptHeadIcons { ObjectId = a.ObjectId, Icons = [second, new(2, "QaMotion", 40)] }.GetDeliveryBytes(false);
            var newBytes = new S.ScriptHeadIcons { ObjectId = a.ObjectId, Icons = [second, animation] }.GetDeliveryBytes(false);
            Check.That(newBytes.AsSpan(2, oldBytes.Length - 2).SequenceEqual(oldBytes.AsSpan(2)),
                "动画附加字段不能改变旧端所读的基础图标数据");
            await Act("无效");
            await NoUpdate(a);
            await NoUpdate(b);
            await Act("清");
            await Expect(a, second);
            await Expect(b, second);
            await Act("全清");
            await Expect(a);
            await Expect(b);

            await Act("挂");
            await Expect(a, first);
            await Expect(b, first);
            await Act("隐");
            await b.Expect<S.ObjectHidden>(token, p => p.ObjectID == a.ObjectId && p.Hidden);
            await Expect(a);
            await Expect(b);
            await Act("换");
            await NoUpdate(a);
            await NoUpdate(b);
            await Act("显");
            await b.Expect<S.ObjectHidden>(token, p => p.ObjectID == a.ObjectId && !p.Hidden);
            await Expect(a, replacement);
            await Expect(b, replacement);
            await NoUpdate(old);
            await NoUpdate(far);

            await a.Chat("@MOVE 66 66", token);
            await a.Until(() => a.Location == new Point(66, 66), token);
            await b.Expect<S.ObjectRemove>(token, p => p.ObjectID == a.ObjectId);
            await a.Chat("@MOVE 16 15", token);
            await a.Until(() => a.Location == new Point(16, 15), token);
            await b.Expect<S.ObjectPlayer>(token, p => p.ObjectID == a.ObjectId);
            await Expect(b, replacement);
            await NoUpdate(old);

            await a.Chat("@MAPMOVE icon-field 19 18", token);
            await a.Until(() => a.MapFile == "icon-field", token);
            await b.Expect<S.ObjectRemove>(token, p => p.ObjectID == a.ObjectId);
            await far.Expect<S.ObjectPlayer>(token, p => p.ObjectID == a.ObjectId);
            await Expect(far, replacement);
            await NoUpdate(b);
        }
        await lab.Stop();
        string path = Path.Combine(folder, $"server-{port}.log");
        string[] log = File.ReadAllLines(path);
        string[] source = File.ReadAllLines(Directory.GetFiles(lab.NodeDirectory(port), "RegressionGuide.txt", SearchOption.AllDirectories).Single());
        foreach (string bad in new[] { "SETICON 9 1 0", "SETICON 10 0 1", "SETICON 0 0 65536", "SETICON 0 2 1 0 0 3 1" })
        {
            int line = Array.IndexOf(source, bad) + 1;
            Check.That(line > 0 && log.Count(s => s.Contains("RegressionGuide.txt") && s.Contains($"第 {line} 行") &&
                s.Contains("SETICON")) == 1, $"错误命令应报原文件第 {line} 行一次");
        }
        Check.That(log.Any(s => s.Contains("EffectImageList.txt 第 2 行")), "没有报出顺序表原行");
        await lab.Start(port, token, "resume-node");
        using var back = await Join(1, port, false, token, scriptVisuals: true);
        await back.Ping(token);
        Check.That(!back.HasBuffered<S.ScriptHeadIcons>(_ => true), "临时图标不应写入角色档");
        return "核对人物和后来者、旧端、同位替换、两位独立清除、原行报错、隐身替换、出入视野、换地图与重登";
    }

    [Scenario(1586, "头顶图标协商、连续收包和客户端缺图提示")]
    public static Task<string> HeadIconClient(string root, string evidence, CancellationToken token)
    {
        bool saved = Packet.IsServer;
        try
        {
            Packet.IsServer = true;
            var next = new C.KeepAlive { Time = 81 }.GetDeliveryBytes(false);
            foreach (var enabled in new[] { false, true })
            foreach (var parts in new[] { false, true })
            foreach (var cross in new[] { false, true })
            {
                var version = new C.ClientVersion
                {
                    VersionHash = [], SupportsHeadIcons = enabled, SupportsListParts = parts, SupportsCrossSiege = cross
                };
                var read = (C.ClientVersion)RoundTrip(version, next);
                Check.That(read.SupportsHeadIcons == enabled && read.SupportsListParts == parts &&
                    read.SupportsCrossSiege == cross && read.ScriptUiVersion == 0 && !read.SupportsScriptBodyScale,
                    "新增能力影响了已有字段或旧连接");
            }

            Packet.IsServer = false;
            var icons = new S.ScriptHeadIcons { ObjectId = 132, Icons = [new(0, "Title", 0), new(9, "Prguse", 65535)] };
            var decoded = (S.ScriptHeadIcons)RoundTrip(icons, new S.KeepAlive { Time = 52 }.GetDeliveryBytes(false));
            Check.That(decoded.ObjectId == icons.ObjectId && decoded.Icons.SequenceEqual(icons.Icons) &&
                (int)ServerPacketIds.ListPart == 328 && (int)ServerPacketIds.ScriptHeadIcons == 329, "图标包往返错误或原编号改变");
            var player = new S.ObjectPlayer { ObjectID = 132 };
            var old = player.GetDeliveryBytes(false);
            player.HeadIcons = icons;
            Check.That(old.SequenceEqual(player.GetDeliveryBytes(false)), "图标不应写入原有的角色包");
        }
        finally { Packet.IsServer = saved; }

        var layout = new HeadIconLayout();
        var messages = new List<string>();
        HeadIconCommand[] sample = [new(0, "Title", 7), new(1, "没有库", 0), new(2, "Title", 8), new(3, "Title", 10)];
        static Size Measure(HeadIconCommand icon) => icon.Image switch
        {
            7 => new(18, 20), 8 => new(24, 26), _ => Size.Empty
        };
        var row = layout.Arrange(sample, Measure, messages.Add);
        Check.That(row.Length == 2 && row[0] == (sample[0], new Point(-22, -20)) &&
            row[1] == (sample[2], new Point(-2, -26)), "有效图标应靠下居中，缺图不占位");
        layout.Arrange(sample, Measure, messages.Add);
        Check.That(messages.Count == 2 && messages.Any(s => s.Contains("没有库")) && messages.Any(s => s.Contains("图号 10")) &&
            layout.Arrange([], Measure, messages.Add).Length == 0 && HeadIconLayout.Visible(false, false) &&
            !HeadIconLayout.Visible(true, false) && !HeadIconLayout.Visible(false, true), "缺图日志、清除或显隐判断不符");
        static int Bottom(string[]? lines, bool title = false) =>
            HeadIconLayout.Bottom(200, title, lines, Color.White, static (line, _) => line switch
            {
                "甲" => 12, "乙" => 19, _ => throw new InvalidOperationException("只应测量名字末行上方的文字")
            });
        var one = RankNameFormat.Create("[勇士]", "").Lines("名字");
        var two = RankNameFormat.Create("甲\n\n", "").Lines("名字");
        var three = RankNameFormat.Create("甲\n乙\n", "").Lines("名字");
        Check.That(Bottom(null) == 162 && Bottom(one) == 162 && Bottom(one, true) == 132, "单行名字原有的图标位置改变");
        Check.That(Bottom(two) == 148 && Bottom(two, true) == 118, "图标应为新增的一行保留至少 14 像素");
        Check.That(Bottom(three) == 129 && Bottom(three, true) == 99 && Bottom(null, true) == 132,
            "多行名字应按实际行高上移图标，清掉装饰后恢复原位");
        return Task.FromResult("验证八组协商组合、连续帧、原角色包、居中排布、多行名字与称号、隐身与死亡遮挡、缺图只报一次");
    }
}
