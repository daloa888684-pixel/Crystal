using System.Text.Json;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.WorldMerge;
using S = ServerPackets;

namespace Regression;

/// <summary>同一份底板开出来的区：各自跑过一段时间，刷怪计数不同，账号也各是各的。</summary>
internal abstract class ZoneProfile(string name, ulong ticks, uint price = 1) : FixtureProfile
{
    public override string Name => name;
    public override void World(Envir world)
    {
        world.RespawnTick.CurrentTickcounter = ticks;
        world.ItemInfoList[0].Price += price;
        for (int id = 1; id <= 3; id++)
        {
            var account = new AccountInfo { Index = ++world.NextAccountID, AccountID = $"QaAccount{id:D3}", Password = Lab.Password,
                CreationIP = "127.0.0.1", CreationDate = new DateTime(2026, 12, 1).AddTicks((long)ticks * 1000 + id) };
            var role = new CharacterInfo { Index = ++world.NextCharacterID, Name = $"QaRole{id:D3}", Class = MirClass.Warrior,
                AccountInfo = account, CreationIP = "127.0.0.1", CreationDate = DateTime.UtcNow, Level = 10, Heroes = new HeroInfo[1] };
            // 指向一个已经归档的角色：绑定还留着旧编号。
            role.Inventory[0] = world.CreateFreshItem(world.ItemInfoList[0]);
            role.Inventory[0].SoulBoundId = 900;
            account.Characters.Add(role);
            world.AccountList.Add(account);
        }
    }
}
internal sealed class ZoneOne() : ZoneProfile("zone-one", 100);
internal sealed class ZoneTwo() : ZoneProfile("zone-two", 2345);
internal sealed class ZoneOther() : ZoneProfile("zone-other", 100, 2);

internal static partial class Scenarios
{
    [Scenario(1410, "合区和跨服核对同一份底板")]
    public static async Task<string> ZoneTemplates(string root, string evidence, CancellationToken token)
    {
        string report = Path.Combine(evidence, "合区底板");
        await using (var lab = new Lab(root, report))
        {
            await lab.Start(Lab.FirstPort, token, "zone-one");
            await lab.Start(Lab.FirstPort + 1, token, "zone-two");
            await lab.Start(Lab.FirstPort + 2, token, "zone-other");
            await lab.Stop();
            string one = lab.NodeDirectory(Lab.FirstPort), two = lab.NodeDirectory(Lab.FirstPort + 1), other = lab.NodeDirectory(Lab.FirstPort + 2);

            var request = new MergeRequest(one, two, lab.WorkspacePath("合区结果"), "B");
            var result = ZoneMergeTool.Merge(ZoneMergeTool.Preflight(request));
            Check.That(result.Counts.Single(count => count.Kind == "账号") is { Main: 3, Secondary: 3, Output: 6 }, "合区账号数不符");
            Check.That(result.Decisions.Any(text => text.StartsWith("副区有角色已经归档") && text.Contains("物品绑定 3 条")) &&
                result.Counts.Single(count => count.Kind == "物品实例") is { Main: 3, Secondary: 3, Output: 6 }, "归档角色留下的记录处理不符");
            Refused(new MergeRequest(one, other, lab.WorkspacePath("底板不同"), "B"), "不一致");
            Refused(new MergeRequest(request.Output, two, lab.WorkspacePath("再合一次"), "B"), "已在主区里");
        }

        await using var cross = new Lab(root, Path.Combine(evidence, "跨服底板"));
        int home = Lab.FirstPort, center = Lab.FirstPort + 2;
        await cross.Start(home, token, "cross-origin");
        using var player = await Join(1, home, true, token);
        await Stays("中心服还没有开");

        // 用占住节点锁的假中心服核对底板不同的提示，再换成真的中心服。
        string ledger = cross.WorkspacePath("cross-ledger");
        await File.WriteAllTextAsync(Path.Combine(ledger, "center.json"),
            JsonSerializer.Serialize(new { Zone = "C", Catalog = "0" }), token);
        await Stays("中心服还没有开");
        using (new FileStream(Path.Combine(ledger, "C.node"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
            await Stays("底板与本区不一致");
        await cross.Start(center, token, "cross-center");
        await player.Chat("@ENTERCROSSSIEGE", token);
        var departure = await player.Expect<S.CrossSiegeTravel>(token, route => !route.Returning);
        player.Dispose();
        using var visiting = new Bot();
        await visiting.Follow(departure, home, token);
        Check.That(visiting.Name == "[A]QaRole001", "没有进入中心服");
        return "刷怪计数不同的两区可以合，底板不同和重复合同一个区会拒绝；中心服没开或底板不同时角色留在本区，开着时照常进入";

        async Task Stays(string text)
        {
            await player.Chat("@ENTERCROSSSIEGE", token);
            await player.Expect<S.Chat>(token, packet => packet.Message.Contains(text));
            await player.Chat("@ENTERCROSSSIEGE", token);
            await player.Expect<S.Chat>(token, packet => packet.Message.Contains(text));
        }

        static void Refused(MergeRequest request, string text)
        {
            try { ZoneMergeTool.Preflight(request); }
            catch (InvalidDataException error) when (error.Message.Contains(text)) { return; }
            throw new InvalidOperationException("预检应当拒绝：" + text);
        }
    }
}
