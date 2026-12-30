using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1496, "NPC 行会招募的提示、名单与脚本来源")]
    public static Task<string> GuildJoinFeedback(string root, string evidence, CancellationToken token) =>
        FeedbackReport(root, evidence, token, nameof(GuildJoinFeedback), 11);

    internal static void RulesGuildJoinFeedback(Envir world, string report) => CheckFeedback(world, report, (p, sent, rows) =>
    {
        const uint id = 829;
        const string target = "验收同盟";
        p.Info.Level = 2;
        Directory.CreateDirectory(Settings.NPCPath);
        Directory.CreateDirectory(Settings.NameListPath);
        string roster = Path.Combine(Settings.NameListPath, "QaRecruits.txt");
        File.WriteAllText(roster, "已有成员\n");
        byte[] original = File.ReadAllBytes(roster);
        string[] source =
        [
            "[@Main]", "#SAY", "<招募/@Recruit> <核对/@Empty> <旁路/@Other> <加入/@Join> <登记/@Extra>",
            "[@Recruit]", "#ACT", "GOTO @Welcome", $"ADDTOGUILD {target}",
            "ADDNAMELIST QaRecruits.txt", "LOCALMESSAGE \"QA-JOIN\" System", "#SAY", "QA-WELCOME",
            "[@Welcome]", "#SAY", "QA-AFTER",
            "[@Empty]", "#ACT", "ADDTOGUILD", "ADDNAMELIST QaRecruits.txt", "#SAY", "QA-WELCOME",
            "[@Other]", "#IF", "LEVEL > 5", "#ELSEACT", $"ADDTOGUILD {target}", "ADDNAMELIST QaRecruits.txt",
            "#ELSESAY", "QA-WELCOME",
            "[@Extra]", "#ACT", $"ADDTOGUILD {target} 多余字段", "ADDNAMELIST QaRecruits.txt", "#SAY", "QA-WELCOME",
            "[@Join]", "#ACT", "ADDTOGUILD \"验收 同盟\"", "ADDNAMELIST QaRecruits.txt", "LOCALMESSAGE \"QA-JOIN\" System"
        ];
        File.WriteAllLines(Path.Combine(Settings.EnvirPath, "QaRecruit.txt"), source);
        File.WriteAllText(Path.Combine(Settings.NPCPath, "QaBoard.txt"), "#INSERT [QaRecruit.txt]");
        var log = MessageQueue.Instance.MessageLog;
        var script = NPCScript.GetOrAdd(id, "QaBoard", NPCScriptType.Normal);
        void Run(string label, Action check) => RecordContinuity(rows, label, check);
        Packet[] Click(string key)
        {
            script.Call(p, id, NPCScript.MainKey);
            int start = sent.Count();
            script.Call(p, id, "[@" + key + "]");
            return sent.Skip(start).ToArray();
        }
        bool Unchanged() => original.SequenceEqual(File.ReadAllBytes(roster));
        bool NotJoined() => p.MyGuild == null && p.MyGuildRank == null && p.Info.GuildIndex == -1;
        static bool Quiet(Packet[] reply) =>
            !reply.OfType<S.Chat>().Any(x => x.Message == "QA-JOIN") &&
            !reply.OfType<S.NPCResponse>().SelectMany(x => x.Page).Any(x => x.StartsWith("QA-"));
        static bool Told(Packet[] reply) =>
            reply.OfType<S.Chat>().Count(x => x.Message.Contains("行会") && x.Message.Contains("未加入")) == 1;
        void Origin(int number, string reason)
        {
            Check.That(log.Count(x => x.Contains($"QaRecruit.txt｜第 {number} 行｜ADDTOGUILD｜") && x.Contains(reason)) == 1,
                string.Join("；", log.Where(x => x.Contains("ADDTOGUILD"))));
        }

        var reply = Click("Recruit");
        Run("空行会库有明确答复", () => Check.That(Told(reply), "没收到未加入提示"));
        Run("按引用文件原行记录行会名", () => Origin(7, target));
        Run("不发成功消息或展示成功选项", () => Check.That(Quiet(reply) && p.NPCSuccess.Count == 0, "仍展示入会结果"));
        Run("不执行本段已安排的跳转", () => Check.That(!p.ActionList.Any(a => !a.FlaggedToRemove &&
            a.Params.Any(x => x?.ToString()?.Contains("Welcome") == true)), "仍有入会后续页"));
        Run("行会、邀请和原名单保持不变", () => Check.That(NotJoined() && p.PendingGuildInvite == null &&
            world.Guilds.Count == 0 && Unchanged(), "行会或名单有变化"));
        Run("空参数保留出错位置并停止该段", () =>
        {
            var bad = Click("Empty");
            Origin(17, "行会名");
            Check.That(Told(bad) && Quiet(bad) && Unchanged(), "空参数仍能登记");
        });
        var owner = new PlayerObject { Info = new CharacterInfo { Name = "验收会长", Index = 52 } };
        var guild = new GuildObject(new GuildInfo(owner, "其他行会") { GuildIndex = 75 });
        guild.Ranks[0].Members[0].Player = null;
        p.PendingGuildInvite = guild;
        Run("另一分支不覆盖已有邀请", () =>
        {
            var other = Click("Other");
            Origin(25, target);
            Check.That(Told(other) && Quiet(other) && NotJoined() && p.PendingGuildInvite == guild && Unchanged(), "邀请或名单改变");
        });
        p.PendingGuildInvite = null;
        guild.Info.Name = target;
        Settings.Guild_MembercapList.Clear();
        Settings.Guild_MembercapList.Add(1);
        Run("满员时沿用原有拒绝并停止登记", () =>
        {
            var full = Click("Recruit");
            Check.That(Quiet(full) && NotJoined() && p.PendingGuildInvite == null && Unchanged() && guild.Info.Membercount == 1,
                "满员仍有成功回显或登记");
        });
        Settings.Guild_MembercapList[0] = 10;
        Run("参数数量不对不按截短的名称入会", () =>
        {
            var bad = Click("Extra");
            Origin(31, "参数");
            Check.That(Told(bad) && Quiet(bad) && Unchanged() && NotJoined(), "多余字段仍然入会");
        });
        Run("带空格的行会名确认入会后才登记", () =>
        {
            var ok = Click("Join");
            Check.That(p.MyGuild == guild && p.Info.GuildIndex == guild.Guildindex && p.MyGuildRank != null &&
                p.PendingGuildInvite == null && guild.Info.Membercount == 2 &&
                File.ReadAllLines(roster).SequenceEqual(["已有成员", p.Name]) &&
                ok.OfType<S.Chat>().Count(x => x.Message == "QA-JOIN") == 1, "正常入会不完整");
        });
        Run("已有行会不重复入会", () =>
        {
            byte[] after = File.ReadAllBytes(roster);
            var again = Click("Recruit");
            Check.That(Quiet(again) && again.OfType<S.Chat>().Any(x => x.Message.Contains("已经有行会")) &&
                p.MyGuild == guild && guild.Info.Membercount == 2 && after.SequenceEqual(File.ReadAllBytes(roster)),
                "重复入会结果不符");
        });
    });
}