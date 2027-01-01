using System.Drawing;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using S = ServerPackets;

namespace Regression;

internal sealed class RankNameFixture : FixtureProfile
{
    public override string Name => "rank-name";
    public override void Config() => File.WriteAllText("Configs/Titles.txt", "11|边城卫士|Gold|生命:3\n");

    public override void World(Envir world)
    {
        world.MapInfoList.Add(new MapInfo { Index = ++world.MapIndex, FileName = "no-names", Title = "匿名", NoNames = true });
        Role(world, 1, true, 40);
        Role(world, 2, false, 40).BindLocation = new Point(18, 15);
        var other = Role(world, 3, false, 40);
        other.CurrentMapIndex = other.BindMapIndex = world.MapIndex;
    }

    internal static async Task<bool> SetAnonymity(Envir world, string action)
    {
        if (action is not ("rank-hide" or "rank-show")) return false;
        await world.RunOnMainLoop(() =>
        {
            var rules = MapParameters.ReadConfig();
            if (action == "rank-hide") rules["regression"] = new MapParameterRule { HideNames = true };
            else rules.Remove("regression");
            MapParameters.SaveConfig(rules);
        });
        Console.WriteLine("QA-" + action);
        return true;
    }

    public override void Scripts()
    {
        File.Copy(Path.Combine(Settings.MapPath, "regression.map"), Path.Combine(Settings.MapPath, "no-names.map"), true);
        GuideScript(OldGomPages.Script(
            ("显示", "", "MOV U7 5\n" + @"SETRANKLEVELNAME <$LEVEL>级%S\<$RELEVEL>转·<$TITLE>\战绩:<$STR(U7)>", "好"),
            ("原爆率", "", @"SETRANKLEVELNAME %s\爆率:<$KILLMONBURSTRATE>", "好"),
            ("改爆率", "", "KILLMONBURSTRATE 250 60\n" + @"SETRANKLEVELNAME %s\爆率:<$KILLMONBURSTRATE>", "好"),
            ("改级", "", "CHANGELEVEL 42", "好"),
            ("降级", "", "CHANGELEVEL 39", "好"),
            ("称号", "", "CONFERTITLE 11", "好"),
            ("清掉", "", "SETRANKLEVELNAME %s", "好"),
            ("拒绝", "", "SETRANKLEVELNAME %s%S\nSETRANKLEVELNAME %s<$不明>\nSETRANKLEVELNAME 甲 乙", "好")));
    }
}

internal static partial class Scenarios
{
    [Scenario(1589, "名字装饰读取个人杀怪爆率")]
    public static async Task<string> RankNameBurstRate(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "名字装饰爆率"));
        await lab.Start(port, token, "rank-name");
        using var player = await Join(1, port, false, token);

        static RankNameFormat Display(int rate) => RankNameFormat.Create("", $"\n爆率:{rate}");
        async Task Show(string page, int rate)
        {
            await OldGomPages.Page(player, page, "好", token);
            await player.Expect<S.ObjectExtraUpdate>(token, p => p.ObjectID == player.ObjectId &&
                p.RankName == Display(rate), 4);
        }
        await Show("原爆率", 100);
        await Show("改爆率", 250);

        using var nearby = await Join(2, port, false, token);
        var view = await nearby.Expect<S.ObjectPlayer>(token, p => p.ObjectID == player.ObjectId);
        Check.That(view.Name == player.Name && view.TitleIndex == 0 && view.RankName == Display(250),
            "应保留角色名并显示当前个人爆率");
        return "默认 100、设置后 250，本人和邻近玩家读到相同的爆率装饰";
    }


    [Scenario(1587, "角色名字装饰按等级转生称号刷新，匿名、换图、清除和重登")]
    public static async Task<string> RankNameFlow(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        string folder = Path.Combine(evidence, "名字装饰");
        await using var lab = new Lab(root, folder);
        await lab.Start(port, token, "rank-name");
        using (var a = await Join(1, port, false, token))
        using (var hidden = await Join(3, port, false, token))
        {
            Task Act(string page) => OldGomPages.Page(a, page, "好", token);
            static RankNameFormat Rank(int level, int rebirth = 0, string title = "") =>
                RankNameFormat.Create($"{level}级", $"\n{rebirth}转·{title}\n战绩:5");
            async Task Expect(Bot bot, RankNameFormat name)
            {
                await bot.Expect<S.ObjectExtraUpdate>(token, p => p.ObjectID == a.ObjectId && p.RankName == name, 4);
            }
            await Act("显示");
            await Expect(a, Rank(40));
            using var b = await Join(2, port, false, token);
            var first = await b.Expect<S.ObjectPlayer>(token, p => p.ObjectID == a.ObjectId);
            Check.That(first.Name == a.Name && first.RankName == Rank(40) && first.TitleIndex == 0,
                "初见应保留真名和装饰，不应赠送称号");
            await Act("改级");
            await Expect(a, Rank(42));
            await Expect(b, Rank(42));
            await a.Chat($"@SETREBIRTH {a.Name} 2", token);
            await Expect(a, Rank(42, 2));
            await Expect(b, Rank(42, 2));
            await Act("称号");
            await Expect(a, Rank(42, 2, "边城卫士"));
            await Expect(b, Rank(42, 2, "边城卫士"));
            await Act("拒绝");
            await Act("降级");
            var lower = Rank(39, 2, "边城卫士");
            await Expect(a, lower);
            await Expect(b, lower);
            await a.Chat("@MAPMOVE no-names 19 18", token);
            await a.Until(() => a.MapFile == "no-names", token);
            await Expect(a, default);
            var masked = await hidden.Expect<S.ObjectPlayer>(token, p => p.ObjectID == a.ObjectId);
            Check.That(masked.RankName == default && masked.TitleName.Length == 0, "匿名地图仍显示了装饰或称号");
            await a.Chat("@MAPMOVE regression 16 15", token);
            await a.Until(() => a.MapFile == "regression", token);
            await Expect(a, lower);
            await b.Expect<S.ObjectPlayer>(token, p => p.ObjectID == a.ObjectId && p.RankName == lower);
            await Act("清掉");
            await Expect(a, default);
            await b.Expect<S.ObjectExtraUpdate>(token, p => p.ObjectID == a.ObjectId &&
                p.RankName == default && p.TitleName == "边城卫士" && p.TitleIndex == 11);
            // 不设置名字装饰也要同步自己的称号。改变转生次数，避免之前的包满足断言。
            await a.Chat("@MAPMOVE no-names 19 18", token);
            await a.Until(() => a.MapFile == "no-names", token);
            await a.Chat($"@SETREBIRTH {a.Name} 3", token);
            await a.Expect<S.ObjectExtraUpdate>(token, p => p.ObjectID == a.ObjectId && p.RankName == default &&
                p.TitleIndex == 0 && p.TitleName.Length == 0 && p.RebirthLevel == 3, 4);
            await a.Chat("@MAPMOVE regression 16 15", token);
            await a.Until(() => a.MapFile == "regression", token);
            await a.Expect<S.ObjectExtraUpdate>(token, p => p.ObjectID == a.ObjectId && p.RankName == default &&
                p.TitleIndex == 11 && p.TitleName == "边城卫士" && p.RebirthLevel == 3, 4);
            // 原地切换匿名乱斗规则时，称号和转生都要更新，不靠换图触发。
            while (a.HasBuffered<S.ObjectExtraUpdate>(p => p.ObjectID == a.ObjectId))
                await a.Expect<S.ObjectExtraUpdate>(token, p => p.ObjectID == a.ObjectId);
            await lab.RequestConfiguration(port, "rank-hide", "QA-rank-hide", token);
            await a.Expect<S.ObjectExtraUpdate>(token, p => p.ObjectID == a.ObjectId && p.RankName == default &&
                p.TitleIndex == 0 && p.TitleName.Length == 0 && p.RebirthLevel == 0, 4);
            await lab.RequestConfiguration(port, "rank-show", "QA-rank-show", token);
            await a.Expect<S.ObjectExtraUpdate>(token, p => p.ObjectID == a.ObjectId && p.RankName == default &&
                p.TitleIndex == 11 && p.TitleName == "边城卫士" && p.RebirthLevel == 3, 4);
            await Act("显示");
            await Expect(a, Rank(39, 3, "边城卫士"));
        }

        await lab.Stop();
        string[] log = File.ReadAllLines(Path.Combine(folder, $"server-{port}.log"));
        string[] source = File.ReadAllLines(Directory.GetFiles(lab.NodeDirectory(port), "RegressionGuide.txt", SearchOption.AllDirectories).Single());
        foreach (string bad in new[] { "SETRANKLEVELNAME %s%S", "SETRANKLEVELNAME %s<$不明>", "SETRANKLEVELNAME 甲 乙" })
        {
            int line = Array.IndexOf(source, bad) + 1;
            Check.That(line > 0 && log.Count(s => s.Contains("RegressionGuide.txt") && s.Contains($"第 {line} 行") &&
                s.Contains("SETRANKLEVELNAME")) == 1, $"应报原文件第 {line} 行一次");
        }

        await lab.Start(port, token, "resume-node");
        using var back = await Join(1, port, false, token);
        using var nearby = await Join(2, port, false, token);
        var restored = await nearby.Expect<S.ObjectPlayer>(token, p => p.ObjectID == back.ObjectId);
        Check.That(restored.Name == back.Name && restored.TitleName == "边城卫士" && restored.RankName == default,
            "存档中的真名、称号应保留，名字装饰应消失");
        return "本人、旁人初见和更新，升级降级、转生、称号、无装饰换图和原地匿名与恢复、清除、原行报错、重登不带装饰";
    }

    [Scenario(1588, "名字装饰限长分行，旧帧、连续帧及英雄主人名兼容")]
    public static Task<string> RankNameFrames(string root, string evidence, CancellationToken token)
    {
        var full = RankNameFormat.Create(new string('甲', 23) + "🌙多余", new string('乙', 27));
        Check.That(full.Lines("名字").Single() == new string('甲', 23) + "🌙名字" + new string('乙', 24), "长文字截断伤到了名字或字符");
        var label = RankNameFormat.Create("甲\n乙\n", "\n丙\t丁");
        Check.That(label.Lines("名字").SequenceEqual(["甲", "乙", "名字丙丁"]), "超过三行或漏过控制字符");
        bool server = Packet.IsServer;
        try
        {
            Packet.IsServer = false;
            var next = new S.KeepAlive { Time = 12 }.GetDeliveryBytes(false);
            var view = new S.ObjectPlayer { Name = "名字", TitleName = "旧称号" };
            var update = new S.ObjectExtraUpdate { TitleName = "原称号" };
            var oldView = view.GetDeliveryBytes(false);
            var oldUpdate = update.GetDeliveryBytes(false);
            Check.That(((S.ObjectPlayer)RoundTrip(view, next)).RankName == default &&
                ((S.ObjectExtraUpdate)RoundTrip(update, next)).RankName == default, "旧帧应没有装饰");
            view.RankName = update.RankName = label;
            Check.That(((S.ObjectPlayer)RoundTrip(view, next)).RankName == label &&
                ((S.ObjectExtraUpdate)RoundTrip(update, next)).RankName == label, "装饰消息未往返");
            // 旧端读到称号色就停止，以帧长定位下一条。
            foreach (var (old, now) in new[] { (oldView, view.GetDeliveryBytes(false)), (oldUpdate, update.GetDeliveryBytes(false)) })
            {
                byte[] joined = [.. now, .. next];
                Check.That(now.Length > old.Length && joined.AsSpan(2, old.Length - 2).SequenceEqual(old.AsSpan(2)) &&
                    joined.AsSpan(BitConverter.ToUInt16(joined)).SequenceEqual(next), "改变了旧端读到的字段或后续帧");
            }
            var hero = new S.ObjectHero { OwnerName = "主人", RankName = label };
            var read = (S.ObjectHero)RoundTrip(hero, next);
            Check.That(read.OwnerName == hero.OwnerName && read.RankName == default, "英雄包误吞主人名");
        }
        finally { Packet.IsServer = server; }
        return Task.FromResult("每侧 24 个字符，最多三行，完整真名与 Unicode 字符，原包体前缀、帧边界和英雄主人名");
    }
}