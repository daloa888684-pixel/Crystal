using System.Drawing;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(20, "移动、打怪、捡物与用物")]
    public static async Task<string> CombatAndItems(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "战斗物品"));
        await lab.Start(Lab.FirstPort, token);
        using var bot = await Join(1, Lab.FirstPort, true, token);
        await DefeatFixtureChicken(bot, token);
        await bot.Until(() => bot.Drops.Values.Any(drop => drop.Name == "验收药水"), token);
        var drop = bot.Drops.Values.Single(item => item.Name == "验收药水");
        if (Math.Max(Math.Abs(bot.Location.X - drop.Location.X), Math.Abs(bot.Location.Y - drop.Location.Y)) > 1)
            await Place(bot, drop.Location.X - 1, drop.Location.Y, token);
        if (bot.Location != drop.Location)
            await Step(bot, () => drop.Location, token);
        await bot.PickUp(token);
        var collected = await bot.Expect<S.GainedItem>(token, packet => packet.Item.ItemIndex == Fixture.Potion);
        await bot.Use(collected.Item.UniqueID, token);
        await bot.Expect<S.UseItem>(token, packet => packet.UniqueID == collected.Item.UniqueID && packet.Success);
        Check.That(!bot.Bag.ContainsKey(collected.Item.UniqueID), "用物后背包仍有同一编号药水");
        return "真实移动坐标、怪物死亡、中文掉落、拾取和单次消耗均已回读";
    }

    private static async Task DefeatFixtureChicken(Bot bot, CancellationToken token)
    {
        await Place(bot, 21, 15, token);
        await bot.Until(() => bot.Monsters.Values.Any(mob => mob.Name == "验收鸡" && !mob.Dead), token);
        uint id = bot.Monsters.Values.Single(mob => mob.Name == "验收鸡" && !mob.Dead).ObjectID;
        await WalkAndDefeat(bot, id, new Point(22, 15), token);
    }

    [Scenario(24, "验收怪占格时双端确认走位和击杀")]
    public static async Task<string> OccupiedCombatCell(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "验收怪占格"));
        await lab.Start(Lab.FirstPort, token);
        using var actor = await Join(1, Lab.FirstPort, true, token);
        using var witness = await Join(2, Lab.FirstPort, true, token);
        await actor.Until(() => actor.Monsters.Values.Any(m => m.Name == "验收鸡" && !m.Dead), token);
        var mob = actor.Monsters.Values.Single(m => m.Name == "验收鸡" && !m.Dead);
        var occupied = mob.Location;
        for (int attempt = 0; attempt < 3; attempt++)
        {
            await Place(actor, occupied.X - 1, occupied.Y, token);
            await actor.Ping(token);
            occupied = actor.Monsters[mob.ObjectID].Location;
            if (actor.Location == new Point(occupied.X - 1, occupied.Y)) break;
        }
        Check.That(actor.Location == new Point(occupied.X - 1, occupied.Y), "未到达占格测试起点");
        var walked = await WalkAndDefeat(actor, mob.ObjectID, occupied, token);
        Check.That(walked != occupied, "机器人走到了已被占用的格子");
        await witness.Expect<S.ObjectWalk>(token, p => p.ObjectID == actor.ObjectId && p.Location == walked);
        await witness.Expect<S.ObjectDied>(token, p => p.ObjectID == mob.ObjectID);
        var drop = await actor.Expect<S.ObjectItem>(token, p => p.Name == "验收药水");
        await witness.Expect<S.ObjectItem>(token, p => p.ObjectID == drop.ObjectID && p.Location == drop.Location);
        return $"原目标 {occupied} 被占用，走到 {walked}，双端确认同一怪物死亡和同一瓶药落地";
    }

    private static async Task<Point> WalkAndDefeat(Bot bot, uint id, Point intended, CancellationToken token)
    {
        // 验收鸡会漫游。仍须真实走一格，避开已被同一只鸡占用的落脚点。
        Point Target() => bot.Monsters.TryGetValue(id, out var mob) && !mob.Dead
            ? mob.Location : throw new InvalidDataException($"攻击前验收怪 {id} 已丢失");
        Point walked = await Step(bot, () =>
            Target() == intended ? new Point(intended.X, intended.Y - 1) : intended, token);

        // 等待动作冷却时目标也可能移动。只向实时邻格挥刀一次，必须收到同编号死亡包。
        for (int aim = 0; aim < 3; aim++)
        {
            var target = Target();
            if (Functions.MaxDistance(bot.Location, target) != 1)
                await Place(bot, target.X - 1, target.Y, token);
            await Task.Delay(650, token);
            await bot.Ping(token);
            target = Target();
            if (Functions.MaxDistance(bot.Location, target) != 1) continue;
            await Swing(bot, Functions.DirectionFromPoint(bot.Location, target), token);
            await bot.Expect<S.ObjectDied>(token, packet => packet.ObjectID == id);
            return walked;
        }
        throw new InvalidDataException($"未到达验收怪 {id} 邻格，玩家 {bot.Location}，怪物 {Target()}");
    }

    [Scenario(30, "组队与面对面交易")]
    public static async Task<string> GroupAndTrade(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "组队交易"));
        await lab.Start(Lab.FirstPort, token);
        using var first = await Join(1, Lab.FirstPort, true, token);
        using var second = await Join(2, Lab.FirstPort, true, token);
        await first.Send(new C.SwitchGroup { AllowGroup = true }, token);
        await second.Send(new C.SwitchGroup { AllowGroup = true }, token);
        await second.Expect<S.SwitchGroup>(token, reply => reply.AllowGroup);
        await first.Send(new C.AddMember { Name = second.Name }, token);
        await second.Expect<S.GroupInvite>(token, invite => invite.Name == first.Name);
        await second.Send(new C.GroupInvite { AcceptInvite = true }, token);
        await first.Expect<S.AddMember>(token, member => member.Name == second.Name);
        await first.Chat("!!QA-TEAM", token);
        await second.Expect<S.ObjectChat>(token, text => text.Type == ChatType.Group && text.Text.Contains("QA-TEAM"));

        var weapon = first.Bag.Values.Single(item => item.ItemIndex == Fixture.Sword);
        int slot = Array.FindIndex(first.InitialInventory, item => item?.UniqueID == weapon.UniqueID);
        Check.That(slot >= 0, "背包武器位置未读取");
        await OpenTrade(first, second, token);
        await first.Send(new C.DepositTradeItem { From = slot, To = 0 }, token);
        await second.Expect<S.TradeItem>(token, offered => offered.TradeItems.Any(item => item?.UniqueID == weapon.UniqueID));
        await first.Send(new C.TradeGold { Amount = 20 }, token);
        await second.Expect<S.TradeGold>(token, offer => offer.Amount == 20);
        await first.Send(new C.TradeConfirm { Locked = true }, token);
        await second.Send(new C.TradeConfirm { Locked = true }, token);
        await first.Expect<S.TradeConfirm>(token);
        await second.Expect<S.TradeConfirm>(token);
        await second.Until(() => second.Bag.ContainsKey(weapon.UniqueID) && second.Gold == Fixture.StartingGold + 20, token);
        Check.That(first.Gold == Fixture.StartingGold - 20, "交易双方金币未守恒");
        for (int repeat = 0; repeat < 3; repeat++)
        {
            await first.Send(new C.TradeConfirm { Locked = true }, token);
            await second.Send(new C.TradeConfirm { Locked = true }, token);
        }
        await first.Ping(token);
        await second.Ping(token);
        Check.That(first.Gold == Fixture.StartingGold - 20 && second.Gold == Fixture.StartingGold + 20 &&
            first.Credit == 0 && second.Credit == 0 && second.Bag.ContainsKey(weapon.UniqueID),
            "成交后重复确认改变了结算状态");
        first.Dispose();
        second.Dispose();
        await lab.Stop();
        var state = ReadAccounts(lab);
        Check.That(state.SelectMany(account => account.Characters).SelectMany(role => role.Items)
            .Count(item => item.UniqueID == weapon.UniqueID) == 1, "交易武器的唯一编号没有守恒");
        return "组队与真实交易完成，重复确认后金币、元宝和转手武器编号保持原值";
    }

    [Scenario(80, "交易中断回滚")]
    public static async Task<string> InterruptedTrade(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "交易中断"));
        await lab.Start(Lab.FirstPort, token);
        using var first = await Join(1, Lab.FirstPort, true, token);
        using var second = await Join(2, Lab.FirstPort, true, token);
        await OpenTrade(first, second, token);
        var weapon = first.Bag.Values.Single(item => item.ItemIndex == Fixture.Sword);
        int slot = Array.FindIndex(first.InitialInventory, item => item?.UniqueID == weapon.UniqueID);
        await first.Send(new C.DepositTradeItem { From = slot, To = 0 }, token);
        await second.Expect<S.TradeItem>(token, packet => packet.TradeItems.Any(item => item?.UniqueID == weapon.UniqueID));
        await first.Send(new C.TradeGold { Amount = 20 }, token);
        await second.Expect<S.TradeGold>(token, offer => offer.Amount == 20);
        second.Dispose();
        await first.Expect<S.TradeCancel>(token);
        await first.Until(() => first.Gold == Fixture.StartingGold, token);
        first.Dispose();
        await lab.Stop();
        var saved = ReadAccounts(lab);
        Check.That(saved.Length == 2 && saved.All(account => account.Gold == Fixture.StartingGold && account.Credit == 0),
            "断线后双方存档币余额未守恒");
        Check.That(saved[0].Characters.Single().Items.Count(item => item.UniqueID == weapon.UniqueID) == 1 &&
            saved[1].Characters.Single().Items.All(item => item.UniqueID != weapon.UniqueID), "断线后装备没有退回原归属");
        return "报价后断线，双方金币回原值，唯一武器仅退回原持有人";
    }

    private static async Task OpenTrade(Bot first, Bot second, CancellationToken token)
    {
        await Place(first, 24, 19, token);
        await Place(second, 25, 19, token);
        await first.Send(new C.Turn { Direction = MirDirection.Right }, token);
        await second.Send(new C.Turn { Direction = MirDirection.Left }, token);
        await second.Send(new C.ChangeTrade { AllowTrade = true }, token);
        await second.Ping(token);
        await first.Send(new C.TradeRequest(), token);
        await second.Expect<S.TradeRequest>(token, packet => packet.Name == first.Name);
        await second.Send(new C.TradeReply { AcceptInvite = true }, token);
        await first.Expect<S.TradeAccept>(token);
        await second.Expect<S.TradeAccept>(token);
    }

    private static async Task Place(Bot bot, int x, int y, CancellationToken token)
    {
        await bot.Chat($"@MAPMOVE regression {x} {y}", token);
        await bot.Until(() => bot.Location == new Point(x, y), token);
    }

    private static async Task<Point> Step(Bot bot, Func<Point> resolveDestination, CancellationToken token)
    {
        Point start = bot.Location;
        for (int attempt = 0; attempt < 5; attempt++)
        {
            var destination = resolveDestination();
            Check.That(Functions.MaxDistance(start, destination) == 1, $"行走距离错误 {start} -> {destination}");
            await bot.Walk(Functions.DirectionFromPoint(start, destination), token);
            await bot.Ping(token);
            if (bot.Location == destination) return destination;
            Check.That(bot.Location == start, $"行走落点错误 {bot.Location}，应为 {destination}");
            await Task.Delay(350, token);
            await bot.Ping(token);
            if (bot.Location == destination) return destination;
        }
        throw new InvalidOperationException($"行走未到达 {resolveDestination()}，实际 {bot.Location}");
    }

    private static async Task Swing(Bot bot, MirDirection direction, CancellationToken token)
    {
        await bot.Attack(direction, token);
        await bot.Ping(token);
    }

    private static async Task<uint> OpenGuide(Bot bot, CancellationToken token, string caption = Fixture.Guide)
    {
        await bot.Until(() => bot.Npcs.Values.Any(npc => npc.Name == caption), token);
        uint id = bot.Npcs.Values.Single(npc => npc.Name == caption).ObjectID;
        await bot.Call(id, token);
        await bot.Expect<S.NPCResponse>(token, response => response.Page.Count > 0);
        return id;
    }

    private static async Task ScriptMessage(Bot bot, uint npc, string page, string message, CancellationToken token)
    {
        await bot.Select(npc, page, token);
        await bot.Expect<S.Chat>(token, packet => packet.Message.Contains(message, StringComparison.Ordinal));
    }

    private static SavedAccount[] ReadAccounts(Lab lab, int port = Lab.FirstPort) =>
        System.Text.Json.JsonSerializer.Deserialize<SavedAccount[]>(File.ReadAllText(lab.AccountSnapshot(port))) ??
        throw new InvalidDataException("没有读到隔离服的账户快照");

    private sealed record SavedAccount(string AccountID, uint Gold, uint Credit, SavedCharacter[] Characters, SavedItem[] Storage);
    private sealed record SavedCharacter(string Name, SavedItem[] Items, SavedMail[] Mail);
    private sealed record SavedMail(string Message, bool Collected, uint Gold, SavedItem[] Items);
    private sealed record SavedItem(ulong UniqueID, int ItemIndex, int Count);
}
