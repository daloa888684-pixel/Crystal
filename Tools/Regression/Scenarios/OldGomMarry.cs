using System.Drawing;
using Server.MirDatabase;
using Server.MirEnvir;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal class OldGomMarryProfile : FixtureProfile
{
    public override string Name => "old-gom-marry";
    protected virtual bool Ceremony => true;

    public override void World(Envir world)
    {
        Place(Role(world, 1, false, 40), MirGender.Male, 13, MirDirection.Right);
        Place(Role(world, 2, false, 40), MirGender.Female, 14, MirDirection.Left);
        Place(Role(world, 3, false, 20), MirGender.Male, 11, MirDirection.Left);
        world.SaveAccounts();

        static void Place(CharacterInfo role, MirGender gender, int x, MirDirection direction)
        {
            role.Gender = gender;
            role.CurrentLocation = role.BindLocation = new Point(x, 16); //新角色没有血，会从复活点进来
            role.Direction = direction;
        }
    }

    public override void Scripts()
    {
        var pages = new List<(string, string, string, string)>
        {
            ("婚", "CHECKMARRY", "", ""), ("对面婚", "CHECKPOSEMARRY", "", ""), ("同性", "CHECKPOSEDIR 1", "", ""), ("异性", "CHECKPOSEDIR 2", "", ""), ("面对", "CHECKPOSEDIR", "", ""), ("面错", "CHECKPOSEDIR 3", "", ""),
            ("有师", "CHECKMASTER", "", ""), ("是师", "CHECKISMASTER", "", ""), ("师徒", "HAVEMASTER", "", ""), ("对面徒", "CHECKPOSEMASTER", "", ""),
            ("求婚", "", "MARRY", "OK"), ("开口", "", "MARRY REQUESTMARRY", "OK"), ("答应", "", "MARRY RESPONSEMARRY OK", "OK"), ("拒绝", "", "MARRY RESPONSEMARRY FAIL", "OK"), ("婚写错", "", "MARRY 乱写", "OK"),
            ("离婚", "", "UNMARRY", "OK"), ("离开口", "", "UNMARRY REQUESTUNMARRY", "OK"), ("离写错", "", "UNMARRY RESPONSEUNMARRY 不要", "OK"), ("离拒绝", "", "UNMARRY RESPONSEUNMARRY FAIL", "OK"), ("强离", "", "UNMARRY REQUESTUNMARRY FORCE", "OK"), ("清婚", "", "DELMARRY", "OK"),
            ("拜师", "", "MASTER", "OK"), ("拜开口", "", "MASTER REQUESTMASTER", "OK"), ("收徒", "", "MASTER RESPONSEMASTER OK", "OK"), ("不收", "", "MASTER RESPONSEMASTER FAIL", "OK"),
            ("出师", "", "UNMASTER", "OK"), ("出开口", "", "UNMASTER REQUESTUNMASTER", "OK"), ("出写错", "", "UNMASTER RESPONSEUNMASTER NO", "OK"), ("强出", "", "UNMASTER REQUESTUNMASTER FORCE", "OK"),
        };
        string ceremony = Ceremony ? string.Concat(("StartMarry WateMarry RevMarry EndMarry EndMarryFail MarryCheckDir MarryDirErr HumanTypeErr MarrySexErr " +
            "StartUnMarry WateUnMarry RevUnMarry UnMarryEnd UnMarryCheckDir ExeMarryFail StartGetMaster StartMaster WateMaster RevMaster EndMaster EndMasterFail " +
            "MasterCheckDir StartUnMaster WateUnMaster RevUnMaster UnMasterEnd UnMasterCheckDir ExeMasterFail UnMasterError").Split(' ')
            .Select(p => $"[@{p}]\n#ACT\nLOCALMESSAGE \"仪式-{p}\" System\n\n")) : "";
        GuideScript(OldGomPages.Script(pages.ToArray()) + ceremony);
    }
}

internal sealed class OldGomMarryPlainProfile : OldGomMarryProfile
{
    public override string Name => "old-gom-marry-plain";
    protected override bool Ceremony => false;
}

internal static partial class Scenarios
{
    [Scenario(303, "老命令：结婚离婚、拜师出师的脚本仪式和重登")]
    public static async Task<string> OldGomMarry(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        string folder = Path.Combine(evidence, "老命令结婚拜师");
        await using var lab = new Lab(root, folder);
        await lab.Start(port, token, "old-gom-marry");
        using (var man = await Join(1, port, false, token))
        using (var woman = await Join(2, port, false, token))
        using (var pupil = await Join(3, port, false, token))
        {
            Check.That(man.Location == new Point(13, 16) && woman.Location == new Point(14, 16) && pupil.Location == new Point(11, 16),
                $"站位不对：{man.Location} {woman.Location} {pupil.Location}");
            await man.Send(new C.Turn { Direction = MirDirection.Right }, token);
            await woman.Send(new C.Turn { Direction = MirDirection.Left }, token);
            await pupil.Send(new C.Turn { Direction = MirDirection.Left }, token);
            await Task.Delay(400, token);
            await Say(man, "婚", "N");
            await Say(man, "对面婚", "N");
            await Say(man, "面对", "Y");
            await Say(man, "异性", "Y");
            await Say(man, "同性", "N");
            await Say(man, "面错", "N");

            //没站好、没人、没结婚就离
            await Say(pupil, "求婚");
            await Shows(pupil, "MarryCheckDir");
            await Say(man, "离婚");
            await Shows(man, "ExeMarryFail");
            await Say(woman, "答应");
            await Say(man, "婚写错");

            //拒绝一次，再答应
            await Say(man, "求婚");
            await Shows(man, "StartMarry");
            await Shows(woman, "StartMarry");
            await Say(man, "开口");
            await Shows(man, "WateMarry");
            await Shows(woman, "RevMarry");
            Check.That(!woman.HasBuffered<S.MarriageRequest>(_ => true), "脚本在问，引擎的弹窗又弹了一次");
            await Say(woman, "拒绝");
            await Shows(man, "EndMarryFail");
            await Shows(woman, "EndMarryFail");
            await Say(woman, "婚", "N");
            //求完婚就走远，不能一直占着：别人可以接着求
            await Say(man, "开口");
            await Shows(woman, "RevMarry");
            await Place(man, 45, 40, token);
            await Place(pupil, 13, 16, token);
            await Task.Delay(300, token);
            await pupil.Send(new C.Turn { Direction = MirDirection.Right }, token);
            await Task.Delay(400, token);
            await Say(pupil, "面对", "Y");
            await Say(pupil, "开口");
            await Shows(woman, "RevMarry");
            await Say(woman, "拒绝");
            await Shows(pupil, "EndMarryFail");
            await Place(pupil, 11, 16, token);
            await Place(man, 13, 16, token);
            await Task.Delay(300, token);
            await man.Send(new C.Turn { Direction = MirDirection.Right }, token);
            await Task.Delay(400, token);
            await Say(man, "面对", "Y");
            //求完婚就走远，答应不算数
            await Say(man, "开口");
            await Place(man, 45, 40, token);
            await Task.Delay(300, token);
            await Say(woman, "答应");
            await Shows(woman, "EndMarryFail");
            await Say(woman, "婚", "N");
            await Place(man, 13, 16, token);
            await Task.Delay(300, token);
            await man.Send(new C.Turn { Direction = MirDirection.Right }, token);
            await Task.Delay(400, token);
            await Say(man, "面对", "Y");
            await Say(man, "开口");
            await Say(woman, "答应");
            await Shows(man, "EndMarry");
            await Shows(woman, "EndMarry");
            await Say(man, "婚", "Y");
            await Say(woman, "对面婚", "Y");

            //已经结了，再点拒绝、答应都不能再开一次成功页
            foreach (string again in new[] { "拒绝", "答应" })
            {
                await Say(man, "开口");
                await Say(woman, again);
            }
            await woman.Ping(token);
            await man.Ping(token);
            Check.That(!woman.HasBuffered<S.Chat>(c => c.Message == "仪式-EndMarry") && !man.HasBuffered<S.Chat>(c => c.Message == "仪式-EndMarry"), "结婚成功页又开了一次");

            //协议离婚：对方点的也是“发出请求”
            await Say(woman, "离婚");
            await Shows(woman, "StartUnMarry");
            await Shows(man, "StartUnMarry");
            await Say(woman, "离开口");
            await Shows(man, "RevUnMarry");
            await Say(man, "离写错"); //写错字不算同意
            await Say(man, "婚", "Y");
            await Say(man, "离拒绝");
            await Say(man, "婚", "Y");
            await Say(woman, "离开口");
            await Say(man, "离开口");
            await Shows(man, "UnMarryEnd");
            await Shows(woman, "UnMarryEnd");
            await Say(woman, "婚", "N");

            //刚离婚有冷却，引擎的条件照旧
            await Say(man, "开口");
            await man.Ping(token);
            await Say(woman, "答应");
            await Say(woman, "婚", "N");

            //拜师：徒弟走到男的背后那格，面对面
            await man.Send(new C.Turn { Direction = MirDirection.Left }, token);
            await pupil.Walk(MirDirection.Right, token);
            await Task.Delay(700, token);
            await pupil.Send(new C.Turn { Direction = MirDirection.Right }, token);
            await Task.Delay(700, token);
            await Say(pupil, "面对", "Y");
            await Say(pupil, "同性", "Y");
            await Say(pupil, "拜师");
            await Shows(pupil, "StartGetMaster");
            await Shows(man, "StartMaster");
            await Say(pupil, "拜开口");
            await Shows(man, "RevMaster");
            await Say(man, "不收");
            await Shows(pupil, "EndMasterFail");
            await Say(pupil, "拜开口");
            await Say(man, "收徒");
            await Shows(pupil, "EndMaster");
            await Say(pupil, "有师", "Y");
            await Say(pupil, "是师", "N");
            await Say(man, "是师", "Y");
            await Say(man, "有师", "N");
            await Say(man, "师徒", "Y");
            await Say(man, "对面徒", "Y");
        }

        await lab.Stop();
        OldGomPages.Logs(Path.Combine(folder, $"server-{port}.log"), "只能写 1（同性别）或 2（不同性别）", "没有人在向这个人求婚", "不认识“乱写”，应写 MARRY", "求婚过了 60 秒，或者对方已经走远", "回应只能写 OK 或 FAIL，现在是“不要”");

        await lab.Start(port, token, "resume-node");
        string rules = Path.Combine(lab.NodeDirectory(port), "Configs", "OldGomMaster.ini");
        using (var man = await Join(1, port, false, token))
        using (var pupil = await Join(3, port, false, token))
        {
            await Say(pupil, "有师", "Y");
            await Say(man, "是师", "Y");
            //徒弟 20 级，默认要 35 级才能出师
            await Say(pupil, "出师");
            await Shows(pupil, "UnMasterError");
            Check.That(File.ReadAllText(rules).Contains("MinLevel=35"), "没有生成出师的配置");
            File.WriteAllText(rules, "[Master]\nMinLevel=20\nCoolDays=3\n");
            await Say(pupil, "出师");
            await Shows(pupil, "StartUnMaster");
            //设置文件正被别的程序占着：沿用刚才的，不能变回默认的 35 级
            using (var busy = new FileStream(rules, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                File.SetLastWriteTimeUtc(busy.SafeFileHandle, DateTime.UtcNow.AddSeconds(5));
                await Say(pupil, "出师");
                await Shows(pupil, "StartUnMaster");
            }
            await Say(pupil, "出开口");
            await Shows(man, "RevUnMaster");
            await Say(man, "出写错");
            await Say(man, "是师", "Y");
            await Say(man, "出开口");
            await Shows(pupil, "UnMasterEnd");
            await Say(pupil, "师徒", "N");
            await Say(man, "是师", "N");

            //出师以后两边都在冷却，不能马上再拜
            await Say(pupil, "拜开口");
            await Say(man, "收徒");
            await Say(pupil, "师徒", "N");
        }
        return "求婚、拒绝、答应、协议离婚、离婚冷却、拜师、拒收、收徒、双方同意出师都走通；仪式页在双方那里都打开，引擎弹窗不重复；没站好和写错有提示；重启后师徒关系还在";

        Task Say(Bot bot, string page, string expected = "OK") => OldGomPages.Page(bot, page, expected, token);
        async Task Shows(Bot bot, string page) => await bot.Expect<S.Chat>(token, c => c.Message == "仪式-" + page);
    }

    [Scenario(304, "老命令：脚本没写仪式页时用引擎自己的求婚窗口")]
    public static async Task<string> OldGomMarryPlain(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "老命令结婚无仪式"));
        await lab.Start(port, token, "old-gom-marry-plain");
        using var man = await Join(1, port, false, token);
        using var woman = await Join(2, port, false, token);
        await man.Send(new C.Turn { Direction = MirDirection.Right }, token);
        await woman.Send(new C.Turn { Direction = MirDirection.Left }, token);
        await Task.Delay(400, token);

        await Say(man, "求婚");
        await man.Ping(token);
        Check.That(!woman.HasBuffered<S.MarriageRequest>(_ => true), "对方没有打开允许求婚，却收到了请求");
        await woman.Send(new C.ChangeMarriage(), token);
        await woman.Ping(token);
        await Say(man, "求婚");
        await woman.Expect<S.MarriageRequest>(token, p => p.Name == "QaRole001");
        await woman.Send(new C.MarriageReply { AcceptInvite = true }, token);
        await Say(man, "婚", "Y");
        await Say(man, "强离");
        await Say(woman, "婚", "N");
        await Say(man, "清婚");
        return "没有仪式页时直接用引擎的求婚窗口，“允许求婚”开关照旧；强行离婚和清除结婚信息可用";

        Task Say(Bot bot, string page, string expected = "OK") => OldGomPages.Page(bot, page, expected, token);
    }
}
