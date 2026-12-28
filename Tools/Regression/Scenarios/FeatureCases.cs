using System.Drawing;
using System.Text.Json;
using Server.WorldMerge;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(40, "决斗拒绝、等待与接受")]
    public static async Task<string> Duel(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "决斗"));
        await lab.Start(Lab.FirstPort, token, "duel");
        using var first = await Join(1, Lab.FirstPort, true, token);
        using var second = await Join(2, Lab.FirstPort, true, token);
        // Test-server logins enable GM invulnerability. The duel must use ordinary combat rules.
        foreach (var player in new[] { first, second })
        {
            await player.Chat("@GAMEMASTER", token);
            await player.Expect<S.Chat>(token, chat => chat.Message == "Normal Mode." || chat.Message == "普通模式。");
        }
        await Place(first, 22, 17, token);
        await Place(second, 23, 17, token);
        await first.Send(new C.ChangeAMode { Mode = AttackMode.All }, token);
        await first.Expect<S.ChangeAMode>(token, packet => packet.Mode == AttackMode.All);
        uint guide = await OpenGuide(first, token);
        uint guestGuide = await OpenGuide(second, token);
        int initial = second.Health;

        await ScriptMessage(first, guide, "@DuelInvite", "已向", token);
        await second.Expect<S.Chat>(token, packet => packet.Message.Contains("邀请你决斗"));
        await NoDuelDamage();
        await second.Select(guestGuide, "@DuelReject", token);
        await first.Expect<S.Chat>(token, packet => packet.Message.Contains("邀请未成立"));
        await NoDuelDamage();
        await Task.Delay(TimeSpan.FromSeconds(3.2), token);
        guide = await OpenGuide(first, token);
        guestGuide = await OpenGuide(second, token);
        await ScriptMessage(first, guide, "@DuelInvite", "已向", token);
        await second.Expect<S.Chat>(token, packet => packet.Message.Contains("邀请你决斗"));
        await second.Select(guestGuide, "@DuelAccept", token);
        await first.Expect<S.Chat>(token, packet => packet.Message.Contains("决斗开始"));
        await second.Expect<S.Chat>(token, packet => packet.Message.Contains("决斗已开始"));
        await second.Ping(token);
        Check.That(second.Health == initial && second.LowestHealth == initial, "接受之前的攻击延迟扣血");
        // A miss or an armour block cannot count as damage. Keep the actual attack cadence
        // and wait for the recipient's HP packet, not just the attack animation.
        var healthUpdate = second.Expect<S.HealthChanged>(token, packet => packet.HP < initial, 44);
        int attacks = 0;
        while (!healthUpdate.IsCompleted)
        {
            attacks++;
            await Swing(first, MirDirection.Right, token);
            await Task.WhenAny(healthUpdate, Task.Delay(TimeSpan.FromSeconds(2), token));
        }
        var damage = await healthUpdate;
        await second.Expect<S.Struck>(token, packet => packet.AttackerID == first.ObjectId);
        await second.Expect<S.ObjectAttack>(token, packet => packet.ObjectID == first.ObjectId);

        guide = await OpenGuide(first, token);
        await ScriptMessage(first, guide, "@DuelEnd", "QA-DUEL-END:1", token);
        await first.Expect<S.Chat>(token, packet => packet.Message == "本场决斗结束。");
        await second.Expect<S.Chat>(token, packet => packet.Message == "本场决斗结束。");
        guestGuide = await OpenGuide(second, token);
        await ScriptMessage(second, guestGuide, "@DuelEnd", "QA-DUEL-END:0", token);

        // Discard only attack animations from the accepted phase. Regeneration after
        // the hit is legal, so reject any new hit or HP decrease from this point on.
        await second.Ping(token);
        while (second.HasBuffered<S.ObjectAttack>(packet => packet.ObjectID == first.ObjectId))
            await second.Expect<S.ObjectAttack>(token, packet => packet.ObjectID == first.ObjectId);
        await Task.Delay(TimeSpan.FromSeconds(2), token);
        for (int i = 0; i < 2; i++)
        {
            int before = second.Health;
            await Swing(first, MirDirection.Right, token);
            await second.Expect<S.ObjectAttack>(token, packet => packet.ObjectID == first.ObjectId);
            await Task.Delay(700, token);
            await second.Ping(token);
            Check.That(second.Health >= before && second.LowestHealth == damage.HP &&
                !second.HasBuffered<S.Struck>(packet => packet.AttackerID == first.ObjectId),
                "决斗结束后仍可攻击扣血");
        }

        guide = await OpenGuide(first, token);
        await ScriptMessage(first, guide, "@DuelInvite", "已向", token);
        await second.Expect<S.Chat>(token, packet => packet.Message.Contains("邀请你决斗"));
        guide = await OpenGuide(first, token);
        await ScriptMessage(first, guide, "@DuelEnd", "QA-DUEL-END:1", token);
        await first.Expect<S.Chat>(token, packet => packet.Message == "决斗邀请已取消。");
        await second.Expect<S.Chat>(token, packet => packet.Message == "决斗邀请已取消。");
        return $"等待和拒绝时血量均为 {initial}，接受后第 {attacks} 次出手读到 {damage.HP}，结束、重复结束和取消均通过";

        async Task NoDuelDamage()
        {
            for (int i = 0; i < 2; i++)
            {
                await Swing(first, MirDirection.Right, token);
                await second.Expect<S.ObjectAttack>(token, packet => packet.ObjectID == first.ObjectId);
                await Task.Delay(700, token);
                await second.Ping(token);
            }
            Check.That(second.Health == initial && second.LowestHealth == initial, "决斗未接受时已扣血");
            Check.That(!second.HasBuffered<S.Struck>(packet => packet.AttackerID == first.ObjectId),
                "未接受决斗时收到了命中回包");
        }
    }

    [Scenario(50, "离线元宝转赠与边界输入")]
    public static async Task<string> OfflineGift(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "离线元宝转赠"));
        await lab.Start(Lab.FirstPort, token);
        using var first = await Join(1, Lab.FirstPort, true, token);
        uint recipientId;
        using (var second = await Join(2, Lab.FirstPort, true, token))
        {
            Check.That(second.Credit == 0, "收款角色的测试初值不是零");
            recipientId = second.ObjectId;
            await first.Expect<S.ObjectPlayer>(token, packet => packet.ObjectID == recipientId);
        }
        await first.Expect<S.ObjectRemove>(token, packet => packet.ObjectID == recipientId);

        uint guide = await OpenGuide(first, token);
        await ScriptMessage(first, guide, "@GiftSeed", "QA-GIFT-SEED", token);
        await first.Until(() => first.Credit == 40, token);
        foreach (var invalid in new[] { "@GiftNegative", "@GiftLarge", "@GiftEmpty", "@GiftNegative" })
        {
            guide = await OpenGuide(first, token);
            await ScriptMessage(first, guide, invalid, "QA-GIFT:0", token);
            Check.That(first.Credit == 40, "无效金额改变了发送者余额");
        }
        guide = await OpenGuide(first, token);
        await ScriptMessage(first, guide, "@GiftSend", "QA-GIFT:1", token);
        await first.Until(() => first.Credit == 25, token);
        using var recipient = await Join(2, Lab.FirstPort, false, token);
        Check.That(recipient.Credit == 15 && recipient.Credit + first.Credit == 40, "离线收款回读未守恒");
        first.Dispose();
        recipient.Dispose();
        await lab.Stop();
        var saved = ReadAccounts(lab);
        Check.That(saved.Length == 2 && saved[0].Credit == 25 && saved[1].Credit == 15,
            "离线转账后的停服存档余额不正确");
        return "负数、越界、空收件人和重复无效请求余额不变；离线转赠 15 元宝后，发送方 25、接收方 15";
    }

    [Scenario(60, "装备鉴定、洗练与物品编号")]
    public static async Task<string> Appraisal(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "鉴定洗练"));
        await lab.Start(Lab.FirstPort, token);
        using var first = await Join(1, Lab.FirstPort, true, token);
        ulong sword = first.Bag.Values.Single(item => item.ItemIndex == Fixture.Sword).UniqueID;
        uint npc = await OpenGuide(first, token, Fixture.Appraiser);
        await first.Select(npc, "@AppraisalOpen", token);
        await first.Expect<S.ItemBox>(token, box => box.Mode == 1);
        await first.Send(new C.ItemBoxPut { UniqueID = sword }, token);
        await first.Expect<S.ItemBox>(token, box => box.Mode == 2 && box.UniqueID == sword);
        await first.Select(npc, "@AppraisalPreview", token);
        await first.Expect<S.NPCResponse>(token, page => page.Page.Any(line => line.Contains("鉴定添加")));
        await ScriptMessage(first, npc, "@AppraisalIdentify", "鉴定完成", token);
        await first.Until(() => first.Bag[sword].Identified && first.Bag[sword].AddedStats[Stat.MaxDC] is >= 1 and <= 3, token);
        var firstValue = first.Bag[sword].AddedStats[Stat.MaxDC];
        await first.Select(npc, "@AppraisalPreview", token);
        await first.Expect<S.NPCResponse>(token, page => page.Page.Any(line => line.Contains("鉴定添加")));
        await ScriptMessage(first, npc, "@AppraisalIdentify", "请放入一件未加", token);
        Check.That(first.Bag[sword].AddedStats[Stat.MaxDC] == firstValue, "重复鉴定改写了属性");
        await first.Select(npc, "@AppraisalPreview", token);
        await first.Expect<S.NPCResponse>(token, page => page.Page.Any(line => line.Contains("鉴定添加")));
        await ScriptMessage(first, npc, "@AppraisalReroll", "洗练完成", token);
        await first.Until(() => first.Bag[sword].AddedStats[Stat.MaxDC] is >= 4 and <= 6, token);
        int improved = first.Bag[sword].AddedStats[Stat.MaxDC];
        await first.Select(npc, "@AppraisalReturn", token);
        await first.Expect<S.ItemBox>(token, box => box.Mode == 0);
        Check.That(first.Bag.Values.Count(item => item.UniqueID == sword) == 1, "原装备的编号没有保留");
        return $"已鉴定的附加上限 {firstValue}，重复鉴定保持原值，洗练后 {improved}，装备编号始终唯一";
    }

    [Scenario(70, "合区预检、改名与数量守恒")]
    public static async Task<string> Merge(string root, string evidence, CancellationToken token)
    {
        string report = Path.Combine(evidence, "合区");
        await using var lab = new Lab(root, report);
        await lab.Start(Lab.FirstPort, token, "merge");
        await lab.Start(Lab.FirstPort + 1, token, "merge");
        ulong mainSword, guestSword, mainPotion, guestPotion;
        using (var main = await Join(1, Lab.FirstPort, true, token))
        using (var secondary = await Join(1, Lab.FirstPort + 1, true, token))
        {
            Check.That(main.Gold == secondary.Gold && main.Bag.Count == secondary.Bag.Count, "合区双方初值不一致");
            mainSword = main.Bag.Values.Single(item => item.ItemIndex == Fixture.Sword).UniqueID;
            guestSword = secondary.Bag.Values.Single(item => item.ItemIndex == Fixture.Sword).UniqueID;
            mainPotion = main.Bag.Values.Single(item => item.ItemIndex == Fixture.Potion).UniqueID;
            guestPotion = secondary.Bag.Values.Single(item => item.ItemIndex == Fixture.Potion).UniqueID;
            Check.That(mainSword == guestSword, "测试需要源区物品编号相同");
            foreach (var member in new[] { main, secondary })
            {
                await member.Chat("@CREATEGUILD QAAlliance", token);
                await member.Expect<S.GuildStatus>(token, packet => packet.GuildName == "QAAlliance");
            }

            await ScriptMessage(main, await OpenGuide(main, token), "@MergeA", "QA-ET-MERGED-A", token);
            await ScriptMessage(secondary, await OpenGuide(secondary, token), "@MergeB", "QA-ET-MERGED-B", token);
            var left = await main.Expect<S.ReceiveMail>(token, p => p.Mail.Any(m => m.Gold == 31));
            var right = await secondary.Expect<S.ReceiveMail>(token, p => p.Mail.Any(m => m.Gold == 32));
            Check.That(left.Mail.Single(m => m.Gold == 31).MailID == right.Mail.Single(m => m.Gold == 32).MailID,
                "合区输入需要同号待领邮件");

            await SaveRecycle(main, 4);
            await SaveRecycle(secondary, 7);
        }
        await lab.Stop();
        string profileFolderA = Path.Combine(lab.NodeDirectory(Lab.FirstPort), "Envir", "RecyclePlayers");
        string profileFolderB = Path.Combine(lab.NodeDirectory(Lab.FirstPort + 1), "Envir", "RecyclePlayers");
        string profileA = Directory.GetFiles(profileFolderA, "*.ini").Single();
        string profileB = Directory.GetFiles(profileFolderB, "*.ini").Single();
        Check.That(Path.GetFileName(profileA) == Path.GetFileName(profileB), "测试需要源区角色编号相同");
        File.AppendAllLines(profileA, ["[EtRecycle]", "Allowed=True", "Presets=0"]);
        File.AppendAllLines(profileB, ["[EtRecycle]", "Allowed=False", "Presets=99"]);
        File.WriteAllText(Path.Combine(profileFolderA, "2147483647.ini"), "[Recycle]\nAuto=False\n");

        byte[] originalProfileA = File.ReadAllBytes(profileA);
        byte[] originalProfileB = File.ReadAllBytes(profileB);
        int originalRoleId = RoleId(profileA);
        const string detailsFile = "Server.MirItemDetails.json";
        string guestDetails = Path.Combine(lab.NodeDirectory(Lab.FirstPort + 1), detailsFile);
        WriteBoundItem(Path.Combine(lab.NodeDirectory(Lab.FirstPort), detailsFile), mainSword, mainPotion, originalRoleId, "主区绑定");
        WriteBoundItem(guestDetails, guestSword, guestPotion, originalRoleId, "副区绑定");
        string originalGuestDetails = File.ReadAllText(guestDetails);

        var request = new MergeRequest(lab.NodeDirectory(Lab.FirstPort), lab.NodeDirectory(Lab.FirstPort + 1),
            lab.NodeDirectory(Lab.LastPort), "QA");
        foreach (string folder in new[] { request.Main, request.Secondary })
        {
            string marker = Path.Combine(folder, "Server.MirADB.pending");
            bool rejected = false;
            using (File.Open(marker, FileMode.CreateNew, FileAccess.Write)) { }
            try { ZoneMergeTool.Preflight(request); }
            catch (InvalidDataException error) when (error.Message.Contains("未完成")) { rejected = true; }
            finally { File.Delete(marker); }
            Check.That(rejected, "合区预检未排除待恢复的输入");
        }
        MergePreview preview = ZoneMergeTool.Preflight(request);
        Check.That(preview.Report.Names.Any(name => name.Before == "QaAccount001") &&
                        preview.Report.Names.Any(name => name.Before == "QaRole001") &&
            preview.Report.Names.Any(name => name.Before == "QAAlliance"), "预检没有发现重名账号、角色和行会");
        Check.That(preview.Report.Counts.Contains(new MergeCount("角色回收设置", 1, 1, 2)) &&
            preview.Report.Decisions.Any(decision => decision.Contains("2147483647", StringComparison.Ordinal)),
            "预检未正确统计归属存在的回收设置和无归属配置");
        MergeReport result = ZoneMergeTool.Merge(preview);
        string[] mergedProfiles = Directory.GetFiles(Path.Combine(request.Output, "Envir", "RecyclePlayers"), "*.ini");
        Check.That(mergedProfiles.Length == 2 && mergedProfiles.Any(path => File.ReadAllBytes(path).SequenceEqual(originalProfileA)) &&
            mergedProfiles.Any(path => File.ReadAllBytes(path).SequenceEqual(originalProfileB)) &&
            File.ReadAllBytes(profileA).SequenceEqual(originalProfileA) && File.ReadAllBytes(profileB).SequenceEqual(originalProfileB),
            "合区后两个角色的回收选项和预设未原样保留");
        int mainOwner = RoleId(mergedProfiles.Single(path => File.ReadAllBytes(path).SequenceEqual(originalProfileA)));
        int guestOwner = RoleId(mergedProfiles.Single(path => File.ReadAllBytes(path).SequenceEqual(originalProfileB)));
        var firstBindings = ReadBindings(request.Output);
        Check.That(firstBindings.Length == 4 && firstBindings.Count(binding => binding.Owner == -1 && binding.Name == "未绑定") == 2 &&
            firstBindings.Single(binding => binding.Name == "主区绑定").Owner == mainOwner &&
            firstBindings.Single(binding => binding.Name == "副区绑定").Owner == guestOwner &&
            firstBindings.Where(binding => binding.Owner > 0).Select(binding => binding.Account).Distinct().Count() == 2,
            $"合区后物品归属应为 {mainOwner}/{guestOwner}，实际为 {string.Join("/", firstBindings.Select(binding => binding.Owner))}");

        var again = request with { Main = request.Output, Output = lab.WorkspacePath("再次合区") };
        MakeAnotherZone(Path.Combine(request.Secondary, "Server.MirADB"));
        var next = ZoneMergeTool.Preflight(again);
        Check.That(next.Report.Counts.Contains(new MergeCount("角色回收设置", 2, 1, 3)),
            "已合区存档不能再次识别两名角色的回收设置");
        var nextReport = ZoneMergeTool.Merge(next);
        Check.That(nextReport.Counts.Contains(new MergeCount("邮件元宝", 33, 22, 55)) &&
            nextReport.Counts.Contains(new MergeCount("邮件金币", 63, 32, 95)) &&
            nextReport.Counts.Contains(new MergeCount("自定义邮件", 2, 1, 3)), "连续合区后待领货币或邮件条目不守恒");
        var secondBindings = ReadBindings(again.Output);
        int[] repeatedRoles = Directory.GetFiles(Path.Combine(again.Output, "Envir", "RecyclePlayers"), "*.ini").Select(RoleId).Order().ToArray();
        Check.That(secondBindings.Length == 6 && secondBindings.Count(entry => entry.Owner == -1) == 3 &&
            secondBindings.Where(entry => entry.Owner > 0).Select(entry => entry.Owner).Order().SequenceEqual(repeatedRoles) &&
            secondBindings.Where(entry => entry.Owner > 0).Select(entry => entry.Account).Distinct().Count() == 3,
            "连续合区后绑定道具与三个角色编号未逐一对应");

        // 同一份副区不能合两次，换掉账号的创建时间当作第三个区。
        static void MakeAnotherZone(string path)
        {
            byte[] data = File.ReadAllBytes(path);
            int address = data.AsSpan().IndexOf("127.0.0."u8); // 第一处是账号的注册地址，创建时间紧跟在后面
            Check.That(address > 0, "没有找到账号的注册地址");
            int at = address + data[address - 1];
            var created = DateTime.FromBinary(BitConverter.ToInt64(data, at));
            Check.That(Math.Abs((DateTime.UtcNow - created).TotalHours) < 24, "没有找到账号的创建时间");
            BitConverter.GetBytes(created.AddDays(1).ToBinary()).CopyTo(data, at);
            File.WriteAllBytes(path, data);
        }

        var orphan = request with { Output = lab.WorkspacePath("无归属预检") };
        try
        {
            WriteBoundItem(guestDetails, guestSword, guestPotion, int.MaxValue, "副区绑定");
            try
            {
                ZoneMergeTool.Preflight(orphan);
                throw new InvalidOperationException("预检接受了不存在的物品绑定角色");
            }
            catch (InvalidDataException error) when (error.Message.Contains(int.MaxValue.ToString(), StringComparison.Ordinal)) { }
            WriteBoundItem(guestDetails, guestSword, guestPotion, originalRoleId, "副区绑定", account: int.MaxValue);
            try
            {
                ZoneMergeTool.Preflight(orphan);
                throw new InvalidOperationException("预检接受了不存在的物品绑定账号");
            }
            catch (InvalidDataException error) when (error.Message.Contains("绑定账号", StringComparison.Ordinal)) { }
        }
        finally { File.WriteAllText(guestDetails, originalGuestDetails); }
        Check.That(!Directory.Exists(orphan.Output), "不存在的绑定归属产生了输出目录");

        await File.WriteAllTextAsync(Path.Combine(report, "合区报告回读.json"),
            JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }), token);
        Check.That(result.LostRecords == 0 && result.Counts.All(count => count.Output == count.Main + count.Secondary),
            "合区前后记录数量未守恒");
        Check.That(result.Names.All(name => name.After != name.Before), "冲突名称未改名");
        string renamedAccount = result.Names.Single(name => name.Before == "QaAccount001").After;
        string renamedRole = result.Names.Single(name => name.Before == "QaRole001").After;
        string renamedGuild = result.Names.Single(name => name.Before == "QAAlliance").After;
        await lab.Start(Lab.LastPort, token, "merge-output");
        using var hostRole = await Join(1, Lab.LastPort, false, token, C.ClientVersion.EtMailVersion);
        using var guestRole = new Bot();
        await guestRole.Open(Lab.LastPort, token, C.ClientVersion.EtMailVersion);
        await guestRole.Enter(renamedAccount, Lab.Password, renamedRole, false, token);
        Check.That(hostRole.Guild == "QAAlliance" && guestRole.Guild == renamedGuild &&
            hostRole.Gold == Fixture.StartingGold && guestRole.Gold == Fixture.StartingGold &&
            !hostRole.Bag.Keys.Intersect(guestRole.Bag.Keys).Any(), "合区结果实际登录的行会、金币或装备编号错误");
        ulong hostMail = await TakeMerged(hostRole, "A", 11, 31, 201);
        ulong guestMail = await TakeMerged(guestRole, "B", 22, 32, 202);
        Check.That(hostMail != guestMail, "合区未重排同号邮件");
        await hostRole.Chat("@RECYCLE", token);
        await guestRole.Chat("@RECYCLE", token);
        var mainRecycle = await hostRole.Expect<S.RecycleInfo>(token, packet => packet.Open);
        var guestRecycle = await guestRole.Expect<S.RecycleInfo>(token, packet => packet.Open);
        Check.That(mainRecycle.Options.MinLevel == 4 && mainRecycle.AutoAllowed && mainRecycle.Options.Auto &&
            guestRecycle.Options.MinLevel == 7 && !guestRecycle.AutoAllowed && !guestRecycle.Options.Auto,
            "合区后角色读到了对方的回收条件或资格");

        foreach (var role in new[] { hostRole, guestRole })
        {
            ulong sword = role.Bag.Values.Single(item => item.ItemIndex == Fixture.Sword).UniqueID;
            var binding = await role.Expect<S.ItemInstanceDetails>(token, packet => packet.ItemId == sword);
            Check.That(binding.BoundTo == role.Name, $"客户端物品绑定显示为 {binding.BoundTo}，实际角色为 {role.Name}");
            await role.Send(new C.EquipItem { Grid = MirGridType.Inventory, To = (int)EquipmentSlot.Weapon, UniqueID = sword }, token);
            await role.Expect<S.EquipItem>(token, packet => packet.Success && packet.UniqueID == sword);
        }

        return $"重名 {result.Names.Count} 条，双账号登录，{result.Counts.Count} 类数量、回收资格、账号及角色绑定、同号奖励邮件、原物装备及连续合区通过";

        async Task<ulong> TakeMerged(Bot recipient, string area, uint credit, uint gold, int customId)
        {
            var snapshot = await recipient.Expect<S.ReceiveMail>(token, p => p.Mail.Any(m => m.Credit == credit));
            var gift = snapshot.Mail.Single(m => m.Credit != 0);
            Check.That(gift.Message == "QA-MERGE\n" + area && gift.Gold == gold, "邮件归属或数量错位");
            await recipient.Send(new C.CollectParcel { MailID = gift.MailID }, token);
            await recipient.Expect<S.ParcelCollected>(token, p => p.Result == 1);
            await recipient.Expect<S.Chat>(token, p => p.Message == $"QA-TAKE:{customId}");
            Check.That(recipient.Gold == Fixture.StartingGold + gold && recipient.Credit == credit, "合区邮件提取金额不符");
            return gift.MailID;
        }

        static int RoleId(string file) => int.Parse(Path.GetFileNameWithoutExtension(file));
        static void WriteBoundItem(string path, ulong id, ulong unbound, int owner, string name, int account = 1) =>
            File.WriteAllText(path, JsonSerializer.Serialize(new Dictionary<ulong, object>
            {
                [id] = new { BoundCharacter = owner, BoundAccount = account, Name = name },
                [unbound] = new { BoundCharacter = -1, Name = "未绑定" }
            }));

        static (int Owner, string Name, int? Account)[] ReadBindings(string directory)
        {
            using var file = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory, detailsFile)));
            return file.RootElement.EnumerateObject().Select(entry =>
                (entry.Value.GetProperty("BoundCharacter").GetInt32(), entry.Value.GetProperty("Name").GetString() ?? "",
                    entry.Value.TryGetProperty("BoundAccount", out var account) ? (int?)account.GetInt32() : null)).ToArray();
        }

        async Task SaveRecycle(Bot client, ushort minimumLevel)
        {
            await client.Send(new C.Recycle { Options = new RecycleOptions { Auto = true, MinLevel = minimumLevel } }, token);
            await client.Expect<S.RecycleInfo>(token, packet => packet.Options.MinLevel == minimumLevel && packet.Options.Auto);
        }
    }

    [Scenario(90, "跨服入场、攻城归属、奖励回写与返回")]
    public static async Task<string> CrossSiege(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "跨服沙城"));
        int home = Lab.FirstPort, other = Lab.FirstPort + 1;
        await lab.Start(Lab.LastPort, token, "cross-center");
        int center = LabPorts.Current(Lab.LastPort);
        await lab.Start(home, token, "cross-origin");
        await lab.Start(other, token, "cross-origin-b");
        using var original = await Join(1, home, true, token);
        using var watcher = await Join(2, other, true, token);
        await original.Chat("@CREATEGUILD QAAlliance", token);
        await original.Expect<S.GuildStatus>(token, packet => packet.GuildName == "QAAlliance");
        var originalIds = original.Bag.Keys.Order().ToArray();
        var originalItems = original.Bag.Values.Select(item => item.ItemIndex).Order().ToArray();

        string notices = Path.Combine(lab.WorkspacePath("cross-ledger"), "war-notice.json");
        await WaitNotice("已开启");
        await watcher.Expect<S.Chat>(token, packet => packet.Message.Contains("跨服沙城已开启"));
        await original.Chat("@ENTERCROSSSIEGE", token);
        var departure = await original.Expect<S.CrossSiegeTravel>(token, route => !route.Returning);
        Check.That(departure.Port == center, "跨服下发的中心服与用例不符");
        original.Dispose();
        using var visiting = new Bot();
        await visiting.Follow(departure, home, token);
        Check.That(visiting.Name == "[A]QaRole001" && visiting.Guild == "[A]QAAlliance" &&
            visiting.Location == new Point(25, 25) &&
            visiting.Bag.Values.Select(item => item.ItemIndex).Order().SequenceEqual(originalItems), "中心服角色、行会区号、坐标或背包错误");

        // The normal portal leads to the palace. Taking it during an active war selects the winning guild.
        await visiting.Walk(MirDirection.Right, token);
        await visiting.Until(() => visiting.MapFile == "regression-palace", token);
        await watcher.Expect<S.Chat>(token, packet => packet.Message.Contains("归属 [A]QAAlliance"));
        await visiting.Chat("@LEAVECROSSSIEGE", token);
        var returning = await visiting.Expect<S.CrossSiegeTravel>(token, route => route.Returning);
        visiting.Dispose();
        using var returned = new Bot();
        await returned.Follow(returning, home, token);
        if (returned.Gold != Fixture.StartingGold + 17 || returned.Credit != 3)
            await returned.Until(() => returned.Gold == Fixture.StartingGold + 17 && returned.Credit == 3, token);
        Check.That(returned.Name == "QaRole001" && returned.Bag.Keys.Order().SequenceEqual(originalIds),
            "返回后原角色或物品编号错误");
        using var result = JsonDocument.Parse(await File.ReadAllTextAsync(
            Path.Combine(lab.WorkspacePath("cross-ledger"), "war-latest.json"), token));
        var winner = result.RootElement.GetProperty("Winner");
        Check.That(winner.GetProperty("Zone").GetString() == "A" && winner.GetProperty("Name").GetString() == "QAAlliance" &&
            result.RootElement.GetProperty("Participants").GetArrayLength() == 1 &&
            watcher.Gold == Fixture.StartingGold && watcher.Credit == 0, "归属、参战人数或副区币余额错误");
        returned.Dispose();
        await Task.Delay(650, token);
        using var rejoined = await Join(1, home, false, token);
        Check.That(rejoined.Gold == Fixture.StartingGold + 17 && rejoined.Credit == 3, "结算重复发放或重登未保存");
        rejoined.Dispose();
        watcher.Dispose();
        await lab.Stop();
        Check.That(ReadAccounts(lab, center).Length == 0 &&
            ReadAccounts(lab, home).Single().Characters.Length == 1, "跨服访客复制到了持久存档");
        return "两源区收到攻城公告；A 区行会真正进入皇宫占领，金币 17、元宝 3 回写，B 区余额和原区装备编号保持原值";

        async Task WaitNotice(string text)
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(TimeSpan.FromSeconds(100));
            while (true)
            {
                if (File.Exists(notices))
                {
                    using var notice = JsonDocument.Parse(await File.ReadAllTextAsync(notices, deadline.Token));
                    if (notice.RootElement.GetProperty("Message").GetString()?.Contains(text, StringComparison.Ordinal) == true)
                        return;
                }
                await Task.WhenAll(original.Ping(deadline.Token), watcher.Ping(deadline.Token));
                await Task.Delay(500, deadline.Token);
            }
        }
    }

    [Scenario(100, "六种脚本比较运算符与旧语义")]
    public static async Task<string> CompareOperators(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "比较运算符"));
        await lab.Start(Lab.FirstPort, token, "compare");
        using var first = await Join(1, Lab.FirstPort, true, token);
        using var second = await Join(2, Lab.FirstPort, true, token);
        string[] expected = [
            "eq_alias_true-true", "eq_alias_false-false", "eq_legacy_true-true", "eq_legacy_false-false",
            "ne_true-true", "ne_false-false", "ne_alias_true-true", "ne_alias_false-false",
            "gt_true-true", "gt_false-false", "lt_true-true", "lt_false-false",
            "ge_true-true", "ge_false-false", "le_true-true", "le_false-false",
            "level_eq_true-true", "level_eq_false-false", "level_legacy-true",
            "level_ne_true-true", "level_ne_false-false", "gold_eq_true-true", "gold_eq_false-false",
            "gold_legacy-true", "string_exact-true", "string_case-false", "string_alias-true",
            "signed-true", "negated-true", "DONE"
        ];
        foreach (var bot in new[] { first, second })
        {
            await bot.Until(() => bot.Npcs.Values.Any(npc => npc.Name == Fixture.Comparator), token);
            await bot.Call(bot.Npcs.Values.Single(npc => npc.Name == Fixture.Comparator).ObjectID, token);
            var dialog = await bot.Expect<S.NPCResponse>(token);
            var actual = System.Text.RegularExpressions.Regex.Matches(string.Join('\n', dialog.Page),
                    "CMP-(DONE|[A-Za-z0-9_]+-(?:true|false))")
                .Select(match => match.Groups[1].Value).ToArray();
            Check.That(actual.SequenceEqual(expected), "对照页的正例、反例或旧规则有变化：" + string.Join(", ", actual));
        }
        return $"同一比较页两端各核对 {expected.Length - 1} 个条件和结束标记";
    }
}