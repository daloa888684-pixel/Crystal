using Server;
using Server.MirEnvir;

namespace Regression;

internal sealed class OldGomMemberProfile : FixtureProfile
{
    public override string Name => "old-gom-member";
    public const string List = "\"QuestDiary/会员名单.txt\"", Joined = "\"QuestDiary/加入名单.txt\"";

    public override void World(Envir world)
    {
        Role(world, 1, false, 30);
        Role(world, 2, false, 30);
        world.SaveAccounts();
    }

    public override void Scripts()
    {
        string folder = Path.Combine(Settings.EnvirPath, "QuestDiary");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "加入名单.txt"), $"; 从别的版本搬来的\nQaRole002\t{ScriptLang.LocalNow.AddDays(-10):yyyy-MM-dd}\n");
        File.WriteAllText(Path.Combine(folder, "过期名单.txt"), "QaRole001|2020-01-01\n别人|2020-01-01\n");
        //别人的角色名恰好是二号的账号；最后一行才是明写按账号
        File.WriteAllText(Path.Combine(folder, "撞名名单.txt"), "QaAccount002|2099-01-01\n");
        File.WriteAllText(Path.Combine(folder, "账号名单.txt"), "账号:QaAccount002|2099-01-01\n");
        File.WriteAllText(Path.Combine(folder, "老加入名单.txt"), "QaRole002|2020-01-01\n");
        const string left = "<$STR(S$到期)>/<$STR(N$天)>/<$STR(N$时)>/<$STR(N$分)>";
        GuideScript(OldGomPages.Script(
            ("查", $"CHECKNAMEDATETIMELIST {List} 1 S$到期 N$天 N$时 N$分", "", ""),
            ("查变量", $"CHECKNAMEDATETIMELIST {List} 0 <$STR(S$到期)> <$STR(N$天)> <$STR(N$时)> <$STR(N$分)>", "", ""),
            ("剩", "", "", "<$STR(N$天)>/<$STR(N$时)>"),
            ("查过期", "CHECKNAMEDATETIMELIST \"QuestDiary/过期名单.txt\" 1 S$到期 N$天 N$时 N$分", "", "/" + left),
            ("查错", $"CHECKNAMEDATETIMELIST {List} 2 S$到期 N$天 N$时 N$分", "", ""),
            ("充", "", $"ADDNAMEDATETIMELIST {List} 30 2 30", "OK"), ("充太久", "", $"ADDNAMEDATETIMELIST {List} 36500 0 0", "OK"), ("充错", "", $"ADDNAMEDATETIMELIST {List} 三十 0 0", "OK"), ("充缺", "", $"ADDNAMEDATETIMELIST {List} 30", "OK"),
            ("删", "", $"DELNAMEDATELIST {List}", "OK"),
            ("老写法", $"CHECKNAMEDATETIMELIST {List} > 50", "", ""),
            ("加入", "", $"ADDUSERDATE {Joined}", "OK"), ("退出", "", $"DELUSERDATE {Joined}", "OK"),
            ("用了", $"CHECKUSERDATE {Joined} < 30 P0 P1", "", ":<$STR(P0)>:<$STR(P1)>"), ("用了短", $"CHECKUSERDATE {Joined} < 30", "", ""), ("用满", $"CHECKUSERDATE {Joined} >= 10 P0 P1", "", ""),
            ("撞名", "CHECKNAMEDATETIMELIST \"QuestDiary/撞名名单.txt\" 1 S$到期 N$天 N$时 N$分", "", ""), ("撞名续", "", "ADDNAMEDATETIMELIST \"QuestDiary/撞名名单.txt\" 1 0 0\nDELNAMEDATELIST \"QuestDiary/撞名名单.txt\"", "OK"),
            ("撞名老", "CHECKNAMEDATETIMELIST \"QuestDiary/撞名名单.txt\" > 1", "", ""), ("撞名加", "", "ADDUSERDATE \"QuestDiary/撞名名单.txt\"\nDELUSERDATE \"QuestDiary/撞名名单.txt\"", "OK"),
            ("账号", "CHECKNAMEDATETIMELIST \"QuestDiary/账号名单.txt\" 1 S$到期 N$天 N$时 N$分", "", ""), ("账号续", "", "ADDNAMEDATETIMELIST \"QuestDiary/账号名单.txt\" 1 0 0", "OK"),
            ("账号老", "CHECKNAMEDATETIMELIST \"QuestDiary/账号名单.txt\" > 1", "", ""), ("老加入", "CHECKUSERDATE \"QuestDiary/老加入名单.txt\" < 30", "", ""),
            ("外面", "", "ADDUSERDATE \"C:/名单.txt\"", "OK"),
            ("类型五", "CHECKMEMBERTYPE = 5", "", ""), ("类型老", "CHECKMEMBERTYPE 5", "", ""), ("类型大", "CHECKMEMBERTYPE > 5", "", ""), ("等级二", "CHECKMEMBERLEVEL = 2", "", ""),
            ("设类型", "", "SETMEMBERTYPE = 5", "OK"), ("加类型", "", "SETMEMBERTYPE + 1", "OK"), ("减类型", "", "SETMEMBERTYPE - 1", "OK"), ("减到底", "", "SETMEMBERTYPE - 60000", "OK"),
            ("设等级", "", "SETMEMBERLEVEL = 2", "OK"), ("设错", "", "SETMEMBERLEVEL = 很高", "OK")));
    }
}

internal static partial class Scenarios
{
    [Scenario(302, "老命令：会员名单累加和到期、已用天数、会员类型等级")]
    public static async Task<string> OldGomMember(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        string folder = Path.Combine(evidence, "老命令会员");
        await using var lab = new Lab(root, folder);
        await lab.Start(port, token, "old-gom-member");
        string diary = Path.Combine(lab.NodeDirectory(port), "Envir", "QuestDiary");
        using (var one = await Join(1, port, false, token))
        using (var two = await Join(2, port, false, token))
        {
            Task Say(Bot bot, string page, string expected = "OK") => OldGomPages.Page(bot, page, expected, token);

            await Say(one, "查", "N");
            await Say(one, "剩", "0/0");
            await Say(one, "充");
            await Say(one, "查", "Y");
            await Say(one, "剩", "30/2");
            await Say(one, "充");
            await Say(one, "查变量", "Y");
            await Say(one, "剩", "60/4");
            await Say(one, "老写法", "Y");
            await Say(one, "查错", "N");
            await Say(one, "充太久");
            await Say(one, "查变量", "Y");
            await Say(one, "剩", "60/4");
            await Say(one, "充错");
            await Say(one, "充缺");
            await Say(two, "查", "N");
            await Say(one, "查过期", "N/2020-01-01 00:00:00/0/0/0");
            Check.That(File.ReadAllText(Path.Combine(diary, "过期名单.txt")).Trim() == "别人|2020-01-01", "过期的那行没有删，或者删了别人的");

            await Say(one, "用了", "N:0:0");
            await Say(one, "加入");
            await Say(one, "用了", "Y:0:30");
            await Say(one, "用了短", "Y");
            await Say(one, "用满", "N");
            await Say(two, "用了", "Y:10:20");
            await Say(two, "用满", "Y");
            await Say(two, "退出");
            await Say(two, "用了", "N:0:0");
            //只认角色名，账号要明写
            await Say(two, "撞名", "N");
            await Say(two, "撞名老", "N");
            await Say(two, "撞名续");
            await Say(two, "撞名加");
            Check.That(File.ReadAllText(Path.Combine(diary, "撞名名单.txt")).Trim() == "QaAccount002|2099-01-01", "账号同名的人动了别人的会员");
            await Say(two, "账号", "Y");
            await Say(two, "账号老", "Y");
            await Say(two, "账号续");
            Check.That(File.ReadAllText(Path.Combine(diary, "账号名单.txt")).StartsWith("账号:QaAccount002|2099-01-02", StringComparison.Ordinal), "按账号写的那行续完变了样");
            await Say(one, "账号", "N");
            await Say(two, "老加入", "Y");
            await Say(one, "外面");
            Check.That(File.ReadAllLines(Path.Combine(diary, "加入名单.txt")).Count(l => l.Length > 0) == 2, "加入名单行数不对，或者注释没了");

            await Say(one, "类型五", "N");
            await Say(one, "设类型");
            await Say(one, "类型五", "Y");
            await Say(one, "类型老", "Y");
            await Say(one, "加类型");
            await Say(one, "类型大", "Y");
            await Say(one, "减类型");
            await Say(one, "设等级");
            await Say(one, "设错");
            await Say(one, "等级二", "Y");
            await Say(two, "等级二", "N");
        }
        await lab.Stop();
        OldGomPages.Logs(Path.Combine(folder, $"server-{port}.log"), "过期是否删除要写 0 或 1", "天、时、分要写不小于 0 的整数", "加完超过 100 年了", "参数不对，应写 ADDNAMEDATETIMELIST 名单 天 时 分", "不能写绝对路径", "数值 0 到 65535", "名单要是写的加入日期");

        await lab.Start(port, token, "resume-node");
        using var again = await Join(1, port, false, token);
        await OldGomPages.Page(again, "查", "Y", token);
        await OldGomPages.Page(again, "剩", "60/4", token);
        await OldGomPages.Page(again, "类型五", "Y", token);
        await OldGomPages.Page(again, "等级二", "Y", token);
        await OldGomPages.Page(again, "减到底", "OK", token);
        await OldGomPages.Page(again, "类型五", "N", token);
        await OldGomPages.Page(again, "删", "OK", token);
        await OldGomPages.Page(again, "查", "N", token);
        return "充值 30 天 2 时 30 分，再充一次往后累加；到期自动删自己那行；加入日期算已用和剩余天数；老写法照旧；会员类型等级加减设；重启后都在；写错和越界路径有中文日志";
    }
}
