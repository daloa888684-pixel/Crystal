using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(264, "双角色在线与日志复核")]
    public static async Task<string> SessionAgreement(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        string path = Path.Combine(evidence, "双角色回执");
        await using var lab = new Lab(root, path);
        const string profile = "merchant-pricing-default";
        await lab.Start(port, token, profile);
        using var first = await Join(1, port, true, token);
        using var second = await Join(2, port, true, token);
        uint a = first.ObjectId, b = second.ObjectId;
        Check.That(a != 0 && b != 0 && a != b, "角色标识无效");
        int steps = 0;
        async Task Confirm(string name)
        {
            var times = await Task.WhenAll(first.Ping(token), second.Ping(token));
            Check.That(first.ObjectId == a && second.ObjectId == b &&
                first.MapTitle == Fixture.Title && second.MapTitle == Fixture.Title &&
                first.Health > 0 && second.Health > 0, $"{name} 后角色或地图状态异常");
            File.AppendAllText(Path.Combine(path, "双端回执.tsv"),
                $"{name}\t{a}\t{times[0]:F2}\t{b}\t{times[1]:F2}" + Environment.NewLine);
            steps++;
        }

        await Confirm("登录进图");
        uint npc = await OpenGuide(first, token);
        await Confirm("NPC 对话");
        await first.Select(npc, "@BUYSELL", token);
        var goods = await first.Expect<S.NPCGoods>(token);
        var potion = goods.List.Single(item => item.ItemIndex == Fixture.Potion);
        await Confirm("商店货单");
        await first.Send(new C.BuyItem { Count = 1, ItemIndex = potion.UniqueID, Type = PanelType.Buy }, token);
        await first.Expect<S.LoseGold>(token, item => item.Gold == 2);
        var bought = await first.Expect<S.GainedItem>(token, item => item.Item.ItemIndex == Fixture.Potion);
        await Confirm("购买");
        await first.Use(bought.Item.UniqueID, token);
        await first.Expect<S.UseItem>(token, item => item.UniqueID == bought.Item.UniqueID && item.Success);
        await Confirm("使用");
        Check.That(first.Gold == Fixture.StartingGold - 2 && second.Gold == Fixture.StartingGold &&
            !first.Bag.ContainsKey(bought.Item.UniqueID) && !second.Bag.ContainsKey(bought.Item.UniqueID),
            "交易余额或消耗结果不符");
        foreach (var bot in new[] { first, second })
        {
            await bot.Send(new C.SwitchGroup { AllowGroup = true }, token);
            await bot.Expect<S.SwitchGroup>(token, reply => reply.AllowGroup);
            await Confirm($"{bot.Name} 开启组队");
        }
        await first.Send(new C.AddMember { Name = second.Name }, token);
        await second.Expect<S.GroupInvite>(token, x => x.Name == first.Name);
        await Confirm("邀请组队");
        await second.Send(new C.GroupInvite { AcceptInvite = true }, token);
        await first.Expect<S.AddMember>(token, x => x.Name == second.Name);
        await Confirm("入队");
        await first.Chat("!!QA-SESSION", token);
        await second.Expect<S.ObjectChat>(token, x => x.Type == ChatType.Group && x.Text.Contains("QA-SESSION"));
        await Confirm("组队消息");
        await second.Send(new C.SwitchGroup { AllowGroup = false }, token);
        await second.Expect<S.SwitchGroup>(token, reply => !reply.AllowGroup);
        await first.Expect<S.DeleteGroup>(token);
        await second.Expect<S.DeleteGroup>(token);
        await Confirm("退队");
        await lab.Stop();
        Check.That(lab.ExitCode(port) == 0, "隔离服没有正常结束");
        string audit = Path.Combine(path, "请求核对.tsv");
        Check.That(File.Exists(audit) && File.ReadAllLines(audit).SequenceEqual([$"{port}\t{profile}\t0\t0"]),
            "未取得本次服务的独立请求日志核对结果");
        const string marker = "运行异常｜处理客户端请求｜";
        const string internalTest = marker + "封包 RuntimeFault｜原因 QaInbound";
        Check.That(Lab.CountRequestErrors([internalTest], profile) == (0, 1) &&
            Lab.CountRequestErrors([internalTest, internalTest, marker + "其他"], "runtime-checks") == (1, 2),
            "请求日志核对时遗漏普通记录或重复记录");
        return $"两名原角色正常联网，{steps} 步均收到双端新回执，未记录请求处理异常。协议往返另做离线检查";
    }
}
