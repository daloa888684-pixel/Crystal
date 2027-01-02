using System.Globalization;
using System.Reflection;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;

namespace Regression;

internal sealed class CastleDateFixture : FixtureProfile
{
    public override string Name => "castle-date-token";

    public override void World(Envir world)
    {
        var info = new ConquestInfo { Index = 47, Name = "验收城", Type = ConquestType.Request,
            StartHour = 20, WarLength = 60, Monday = true, MapIndex = world.MapInfoList[0].Index };
        var data = new ConquestGuildInfo { Info = info, AttackerID = -1, Owner = -1 };
        var castle = new ConquestObject(data);
        var present = new PlayerObject { Info = new CharacterInfo { Name = "验收角色" } };
        var guild = new GuildObject(new GuildInfo(present, "验收行会") { GuildIndex = 43 });
        var script = new NPCSegment(new NPCPage("[@main]"), [], [], [], [], []);
        var register = typeof(ConquestObject).GetMethod("RegisterScriptWar", BindingFlags.Instance | BindingFlags.NonPublic)!;

        world.Conquests.Insert(0, castle);
        try
        {
            string Render() => script.ReplaceValue(present, "<$CASTLEWARDATE>");
            static string Date(DateTime date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var now = world.Now;
            Check.That(Render() == "未安排", "没有报名时显示了开战日");

            data.AttackerID = guild.Guildindex;
            int toMonday = ((int)DayOfWeek.Monday - (int)now.DayOfWeek + 7) % 7;
            if (toMonday == 0 && now.TimeOfDay >= TimeSpan.FromHours(21)) toMonday = 7;
            Check.That(Render() == Date(now.Date.AddDays(toMonday)), "普通报名没有按已有城堡时段显示");

            data.AttackerID = -1;
            register.Invoke(castle, [new[] { guild }, 2]);
            Check.That(Render() == Date(now.Date.AddDays(2)), "脚本报名没有显示真实登记日");
            Check.That(data.AttackerID == -1 && !castle.WarIsOn, "读取日期改变了攻城状态");
            File.WriteAllText("QA-CastleDate.txt", "未排期、普通报名和脚本报名均按原排期读回");
        }
        finally { world.Conquests.Remove(castle); }
    }
}

internal static partial class Scenarios
{
    [Scenario(1620, "ET 攻城日期变量读真实排期")]
    public static async Task<string> EtCastleDate(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "攻城日期变量"));
        await lab.Start(Lab.FirstPort, token, "castle-date-token");
        return File.ReadAllText(Path.Combine(lab.NodeDirectory(Lab.FirstPort), "QA-CastleDate.txt"));
    }
}
