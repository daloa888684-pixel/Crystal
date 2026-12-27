using System.Reflection;
using System.Text.RegularExpressions;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirNetwork;
using Server.MirObjects;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(268, "名称校验与旧资料读回")]
    public static async Task<string> NameContinuity(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        string path = Path.Combine(evidence, "名称核对");
        var results = new List<string>();
        await using (var checks = new Lab(root, path))
            await checks.Start(port, token, "storage-names");
        results.AddRange(File.ReadAllLines(Path.Combine(path, "输入.txt")));
        try
        {
            await using var lab = new Lab(root, path);
            await lab.Start(port, token, "names");
            using (var first = await Join(1, port, true, token))
            using (var second = await Join(2, port, true, token))
            {
                uint before = first.Gold;
                async Task Name(string text)
                {
                    await first.Select(await OpenGuide(first, token), "@CreateGuild", token);
                    await first.Expect<S.GuildNameRequest>(token);
                    await first.Send(new C.GuildNameReturn { Name = text }, token);
                }
                async Task Refused(Bot player) =>
                    await player.Expect<S.Chat>(token, p => p.Message.Contains("行会名") && p.Message.Contains("字符"), 4);
                await Name("  ");
                await Refused(first);
                await Name("甲 乙丙");
                await Refused(first);
                await first.Select(await OpenGuide(first, token), "@QaGuild", token);
                await Refused(first);
                await second.Chat("@CREATEGUILD Qa#会", token);
                await Refused(second);
                await first.Ping(token);
                Check.That(first.Gold == before, "名称拒绝后有扣费");
                await Name("  甲乙会-A_9　");
                await first.Expect<S.GuildStatus>(token, p => p.GuildName == "甲乙会-A_9");
                await second.Chat("@CREATEGUILD Qa蓝会", token);
                await second.Expect<S.GuildStatus>(token, p => p.GuildName == "Qa蓝会");
                await Task.WhenAll(first.Ping(token), second.Ping(token));
                results.Add("通过 建会、管理与脚本入口");
            }
            await lab.Stop();
            Check.That(lab.ExitCode(port) == 0, "首次停服失败");
            await lab.Start(port, token, "resume-node");
            using (var a = await Join(1, port, false, token))
            using (var b = await Join(2, port, false, token))
            {
                await Task.WhenAll(a.Ping(token), b.Ping(token));
                Check.That(a.Guild == "甲乙会-A_9" && b.Guild == "Qa蓝会" &&
                    a.MapTitle == Fixture.Title && b.MapTitle == Fixture.Title, "重启后会名或地图不符");
            }
            await lab.Stop();
            Check.That(lab.ExitCode(port) == 0, "第二次停服失败");
            results.Add("通过 双角色重启进图");
            foreach (string suffix in new[] { "", "-reopen" })
            {
                string[] log = File.ReadAllLines(Path.Combine(path, $"server-{port}{suffix}.log"));
                RecordContinuity(results, "旧资料提示" + suffix, () =>
                {
                    foreach (string text in new[] { @"QaFormer\n", @"老名字\n" })
                        Check.That(log.Count(s => s.Contains("【名称报警】") && s.Contains(text)) == 1,
                            "应按旧名列出且保持整行");
                    Check.That(!log.Any(s => s.Contains("【名称报警】") && s.Contains(Lab.Password)),
                        "名称提醒不应包含凭据");
                });
                RecordContinuity(results, "行会提示" + suffix, () => Check.That(
                    log.Count(s => s.Contains("行会3") && s.Contains("空白")) == (suffix == "" ? 1 : 0),
                    "旧行会没有记录或重启仍重复修复"));
                if (suffix == "")
                    RecordContinuity(results, "脚本定位", () => Check.That(log.Any(s => s.Contains("RegressionGuide.txt") &&
                        s.Contains("ADDGUILD") && s.Contains("行会名") && s.Contains("第 11 行")), "未定位到原脚本行"));
                Check.That(!log.Any(s => s.Contains("运行异常") || s.Contains("【存档报警】")), "服务端日志异常");
            }
            results.AddRange(File.ReadAllLines(Path.Combine(path, "回存.txt")));
        }
        catch (Exception error) when (!token.IsCancellationRequested)
        {
            results.Add("失败 联网与回存 " + error.GetBaseException().Message.ReplaceLineEndings(" "));
        }

        File.WriteAllLines(Path.Combine(path, "汇总.txt"), results);
        int bad = results.Count(x => !x.StartsWith("通过 "));
        Check.That(bad == 0 && results.Count == 30, $"名称检查共 {results.Count} 项，失败 {bad} 项，详见本机汇总");
        return $"核对 {results.Count} 项名称、旧资料提示、行会创建、保存与双角色重登";
    }

    internal static void CheckNameInputs(Envir world, string report)
    {
        var lines = new List<string>();
        var hidden = BindingFlags.NonPublic | BindingFlags.Static;
        foreach (var (field, valid) in new[] { ("AccountIDReg", "QaUser1"), ("CharacterReg", "测试_1") })
        {
            var rule = (Regex)typeof(Envir).GetField(field, hidden)!.GetValue(null)!;
            RecordContinuity(lines, field + " 正常", () => Check.That(rule.IsMatch(valid) &&
                rule.IsMatch(new string('A', 15)) && !rule.IsMatch(new string('A', 16)), "长度或字符范围变化"));
            RecordContinuity(lines, field + " 完整", () => Check.That(!rule.IsMatch(valid + "\n"), "输入未完整校验"));
        }
        RecordContinuity(lines, "凭据", () => Check.That(Envir.IsPasswordValid(Lab.Password) &&
            !Envir.IsPasswordValid(Lab.Password + "\n"), "凭据未完整校验"));
        RecordContinuity(lines, "自定义名称", () => WithRuntimeConnection(connection =>
        {
            var pet = new UserIntelligentCreature(default, 0);
            connection.Player = new PlayerObject { Info = new CharacterInfo { IntelligentCreatures = [pet] } };
            connection.Stage = GameStage.Game;
            try
            {
                var change = typeof(MirConnection).GetMethod("UpdateIntelligentCreature", BindingFlags.NonPublic | BindingFlags.Instance)!;
                void Set(string name, int slot) => change.Invoke(connection, [new C.UpdateIntelligentCreature
                    { Creature = new ClientIntelligentCreature { PetType = pet.PetType, CustomName = name, SlotIndex = slot } }]);
                Set("QaPet", 1);
                Set("Other\n", 2);
                Check.That(pet.CustomName == "QaPet" && pet.SlotIndex == 2, "名称或正常设置不符");
            }
            finally { connection.Player = null!; connection.Stage = GameStage.Login; }
        }));

        var owner = new PlayerObject { Info = new CharacterInfo { Name = "验收会长", Index = 1 } };
        var guild = new GuildObject(new GuildInfo(owner, " 甲乙 会Ab ") { GuildIndex = 9 });
        RecordContinuity(lines, "双向查找", () => Check.That(world.GetGuild(" 甲 乙会 aB") == guild &&
            world.GetGuild("甲乙会AB") == guild && world.GetGuild("甲乙会A") == null, "行会查找不一致"));
        foreach (string name in new[] { "", " \t　", "原 行会" })
            RecordContinuity(lines, "行会读回 " + name.Length, () =>
            {
                using var memory = new MemoryStream();
                using (var writer = new BinaryWriter(memory, System.Text.Encoding.UTF8, true))
                    new GuildInfo(owner, name) { GuildIndex = 10, Gold = 41 }.Save(writer);
                memory.Position = 0;
                using var reader = new BinaryReader(memory);
                var value = new GuildInfo(reader);
                bool missing = string.IsNullOrWhiteSpace(name);
                Check.That(value.GuildIndex == 10 && value.Gold == 41 && value.Name == (missing ? "行会10" : name)
                    && (!missing || value.NeedSave), "旧名、编号或资金有变");
            });
        foreach ((int id, string value) in new[] { "   ", "Q", "  甲 乙丙", "行会#", new string('甲', 21) }.Select((name, i) => (i, name)))
            RecordContinuity(lines, $"建会格式 {id}", () => WithRuntimeConnection(con =>
            {
                var account = new AccountInfo { AdminAccount = true, Gold = 1200 };
                var player = new PlayerObject { Account = account, Connection = con, Info = new CharacterInfo {
                    Index = id + 20, Name = "QaOwner" + id, AccountInfo = account, Level = 50, Heroes = new HeroInfo[1] } };
                int count = world.GuildList.Count;
                Check.That(!player.CreateGuild(value) && player.MyGuild == null && player.Info.GuildIndex == -1 &&
                    world.GuildList.Count == count && account.Gold == 1200, "不符合规则的名称影响了角色或行会");
            }));
        RecordContinuity(lines, "繁忙时保留提示", () =>
        {
            var queue = MessageQueue.Instance.MessageLog;
            queue.Clear();
            try
            {
                for (int i = 0; i < 100; i++) queue.Enqueue("开服信息");
                world.AccountList.Add(new AccountInfo { Index = 99, AccountID = "QaBefore\n" });
                typeof(Envir).GetMethod("ReportLegacyNames", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .Invoke(world, null);
                Check.That(queue.Count(row => row.Contains("【名称报警】") && row.Contains(@"QaBefore\n")) == 1 &&
                    queue.Count(row => row == "开服信息") == 100, "名称提示被忽略或替换了已有提示");
            }
            finally { queue.Clear(); world.AccountList.Clear(); }
        });
        RecordContinuity(lines, "无效编号仍拒绝", () =>
        {
            using var memory = new MemoryStream();
            using (var writer = new BinaryWriter(memory, System.Text.Encoding.UTF8, true))
                new GuildInfo(owner, "") { GuildIndex = -1 }.Save(writer);
            memory.Position = 0;
            using var reader = new BinaryReader(memory);
            try { _ = new GuildInfo(reader); }
            catch (InvalidDataException) { return; }
            throw new InvalidOperationException("无效编号误判为可修复记录");
        });
        File.WriteAllLines(Path.Combine(report, "输入.txt"), lines);
    }

    internal static void PrepareNames(Envir world)
    {
        File.WriteAllText(Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), """
            [@Main]
            #SAY
            Welcome to regression.
            <建会/@CreateGuild> <登记/@QaGuild>

            [@CreateGuild]
            #SAY
            建会
            [@QaGuild]
            #ACT
            ADDGUILD 名称#检查
            """);
        File.WriteAllText("QaNames", "ok");
        world.LoadGuilds();
        for (int id = 3; id <= 5; id++)
        {
            var account = new AccountInfo { AccountID = id == 3 ? "QaFormer\n" : "QaBefore" + id,
                Index = ++world.NextAccountID, Password = Lab.Password };
            var info = new CharacterInfo { AccountInfo = account, Name = id == 3 ? "老名字\n" : "原会长" + id,
                Index = ++world.NextCharacterID, GuildIndex = id, Level = 10, Heroes = new HeroInfo[1],
                Class = MirClass.Warrior, CreationIP = "127.0.0.1", CreationDate = world.Now };
            account.Characters.Add(info);
            world.AccountList.Add(account);
            string name = id == 5 ? "行会4" : "　 ";
            world.GuildList.Add(new GuildInfo(new PlayerObject { Info = info }, name) { GuildIndex = id, Gold = (uint)(id * 100) });
            world.NextGuildID = id;
        }
        world.SaveAccounts();
        Check.That(world.GuildCount == 3, "未生成旧资料样本");
    }

    internal static void InspectNames(Envir world, string report)
    {
        if (!File.Exists("QaNames")) return;
        var lines = new List<string>();
        RecordContinuity(lines, "保留旧名", () => Check.That(world.AccountList.Any(a =>
            a.AccountID == "QaFormer\n" && a.Characters.Single().Name == "老名字\n"), "账号或角色被自动更名"));
        RecordContinuity(lines, "旧行会", () => Check.That(world.GuildList.Any(g =>
            g.GuildIndex == 3 && g.Name == "行会3" && g.Gold == 300), "旧行会信息有变"));
        RecordContinuity(lines, "保留原归属", () => Check.That(world.GuildList.Count == 5 &&
            world.GuildList.Select(g => g.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 5 &&
            world.GetGuild("行 会4")?.Guildindex == 5 && world.GetGuild(4)?.Name.StartsWith("行会4-") == true,
            "不能占用其他行会已有名称"));
        File.AppendAllLines(Path.Combine(report, "回存.txt"), lines);
    }
}
