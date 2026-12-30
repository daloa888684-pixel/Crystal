using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1950, "建会输入、人数、称谓和开服区名条件")]
    public static Task<string> GuildRulesAndStartup(string root, string evidence, CancellationToken token) =>
        FeedbackReport(root, evidence, token, nameof(GuildRulesAndStartup), 9);

    internal static void RulesGuildRulesAndStartup(Envir world, string report) => CheckFeedback(world, report, (p, sent, rows) =>
    {
        void Run(string title, Action action) => RecordContinuity(rows, title, action);
        Directory.CreateDirectory(Settings.ConfigPath);
        Directory.CreateDirectory(Settings.NPCPath);
        string file = Path.Combine(Settings.ConfigPath, "GuildSettings.ini");
        File.WriteAllText(file, "[Guilds]\nMinimumLevel=10\nMemberLimit=200\nNameLength=16\nRankNameLength=15\n");
        Settings.Guild_CreationCostList.Clear();
        Settings.Guild_MembercapList.Clear();
        Settings.LoadGuildSettings();
        p.Info.Level = 35;
        p.Account.Gold = 10000;
        Settings.Guild_CreationCostList.Add(new GuildItemVolume { Amount = 2000 });

        Run("内置建会页先输入，会名不合规时不收钱", () =>
        {
            File.WriteAllText(Path.Combine(Settings.NPCPath, "QaGuildEntry.txt"), "[@MAIN]\n#SAY\n<建会/@CREATEGUILD>\n");
            var script = NPCScript.GetOrAdd(863, "QaGuildEntry", NPCScriptType.Normal);
            script.Call(p, 863, NPCScript.MainKey);
            script.Call(p, 863, NPCScript.GuildCreateKey);
            Check.That(p.CanCreateGuild && sent.OfType<S.GuildNameRequest>().Last().NameLength == 16, "没有建会输入或长度不对");
            p.GuildNameReturn(new string('名', 17));
            Check.That(p.Account.Gold == 10000 && p.MyGuild == null && !p.CanCreateGuild, "超长会名或余额");
            script.Call(p, 863, NPCScript.MainKey);
            script.Call(p, 863, NPCScript.GuildCreateKey);
            p.GuildNameReturn(new string('名', 16));
            p.GuildNameReturn("重复提交");
        });
        var guild = p.MyGuild;
        Check.That(guild != null && p.Account.Gold == 8000, "合规会名只扣一次");
        Run("空等级表按全服上限收人并显示相同上限", () =>
        {
            guild.Info.Membercount = 199;
            Check.That(guild.HasRoom(), "第 200 人");
            guild.Info.Membercount = 200;
            guild.SendGuildStatus(p);
            Check.That(!guild.HasRoom() && sent.OfType<S.GuildStatus>().Last().MaxMembers == 200, "超过 200 人");
        });
        Run("等级上限更低时按小的，已有成员保留", () =>
        {
            Settings.Guild_MembercapList.Add(5);
            guild.Info.Membercount = 6;
            Check.That(!guild.HasRoom() && guild.Info.Membercount == 6, "等级上限");
            guild.Info.Membercount = 4;
            Check.That(guild.HasRoom(), "未满不能招人");
            guild.Info.Membercount = 1;
        });
        Run("职位长度与会名分别处理", () =>
        {
            string good = new string('长', 15);
            p.EditGuildMember(p.Name, good, 0, 3);
            p.EditGuildMember(p.Name, good + "甲", 0, 3);
            Check.That(guild.Ranks[0].Name == good, "职位上限");
        });

        Run("旧包保持默认长度，新包只追加一个字节", () =>
        {
            bool server = Packet.IsServer;
            try
            {
                Packet.IsServer = false;
                var oldInput = new S.GuildNameRequest().GetPacketBytes().ToArray();
                var oldStatus = new S.GuildStatus().GetPacketBytes().ToArray();
                var newInput = sent.OfType<S.GuildNameRequest>().Last().GetPacketBytes().ToArray();
                var status = sent.OfType<S.GuildStatus>().Last();
                var newStatus = status.GetPacketBytes().ToArray();
                Check.That(oldInput.Length == Packet.HeaderSize && newInput.Length == oldInput.Length + 1 &&
                    newStatus.Length == new S.GuildStatus { GuildName = status.GuildName, GuildRankName = status.GuildRankName }
                        .GetPacketBytes().Count() + 1, "包长度");
                var wire = oldInput.Concat(oldStatus).Concat(newInput).Concat(newStatus).ToArray();
                Check.That(Packet.ReceivePacket(wire, out wire) is S.GuildNameRequest { NameLength: 20 } &&
                    Packet.ReceivePacket(wire, out wire) is S.GuildStatus { RankNameLength: 20 } &&
                    Packet.ReceivePacket(wire, out wire) is S.GuildNameRequest { NameLength: 16 } &&
                    Packet.ReceivePacket(wire, out wire) is S.GuildStatus { RankNameLength: 15 } &&
                    wire.Length == 0, "长度或粘包");
            }
            finally { Packet.IsServer = server; }
        });

        ScriptZoneName.Save("验收区 Test");
        File.WriteAllLines(Path.Combine(Settings.NPCPath, "QaZoneBoot.txt"),
        [
            "[@MAIN]", "#SAY", "<开服/@Startup>", "[@Startup]",
            "#IF", "CHECKCONTAINSTEXT <$SERVERNAME> 验收区", "#ACT", "MOV G51 50",
            "#IF", "COMPARETEXT <$SERVERNAME> \"验收区 test\"", "#ACT", "MOV G52 1",
            "#IF", "NOT CHECKCONTAINSTEXT <$SERVERNAME> 验收区", "#ACT", "MOV G53 99",
            "#IF", "NOT COMPARETEXT <$SERVERNAME> 另一区", "#ACT", "MOV G54 7",
            "#IF", "CHECKCONTAINSTEXT <$SERVERNAME> 其他", "#ACT", "MOV G55 99"
        ]);
        var boot = NPCScript.GetOrAdd(864, "QaZoneBoot", NPCScriptType.Normal);
        boot.Call("[@Startup]");
        string Count(string key) => ScriptVars.ResolveValue(null, key);
        Run("无玩家按区名部分匹配初始化名额", () => Check.That(Count("G51") == "50", Count("G51")));
        Run("无玩家比较区名保留空格和原命令大小写规则", () => Check.That(Count("G52") == "1", Count("G52")));
        Run("不匹配与取反走各自分支", () => Check.That(Count("G53") == "0" && Count("G54") == "7" &&
            Count("G55") == "0", $"{Count("G53")}/{Count("G54")}/{Count("G55")}"));
        Run("保存设置不丢三项限制", () =>
        {
            Settings.SaveGuildSettings();
            var saved = new InIReader(file);
            Check.That(saved.ReadInt32("Guilds", "NameLength", 0, false) == 16 &&
                       saved.ReadInt32("Guilds", "RankNameLength", 0, false) == 15 &&
                       saved.ReadInt32("Guilds", "MemberLimit", 0, false) == 200, "保存后读回");
        });
    });
}
