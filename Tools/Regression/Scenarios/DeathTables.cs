using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(241, "人物死亡整页、部位机率和堆数守恒")]
    public static async Task<string> DeathTables(string root, string evidence, CancellationToken token)
    {
        foreach (string mode in new[] { "red", "white", "stack", "insured" })
        {
            const int port = Lab.FirstPort;
            await using var lab = new Lab(root, Path.Combine(evidence, "死亡掉落-" + mode));
            await lab.Start(port,token,"death-table-" + mode);
            var known = new Dictionary<string,Dictionary<ulong, int>>();
            uint gold = mode == "white" ? 87u : 100u;
            using (var a = await Join(1,port,false,token))
            using (var b = await Join(2,port,false,token))
            {
                foreach (var who in new[] {a,b})
                {
                    var items = who.InitialEquipment.OfType<UserItem>().Concat(who.Bag.Values).ToArray();
                    Check.That(items.Length == 5, mode + " 五个初始物品编号");
                    known.Add(who.Name, items.ToDictionary(item => item.UniqueID, item => (int)item.Count));
                }
                var before = known[a.Name];
                var lost = mode switch
                {
                    "white" => a.InitialEquipment[(int)EquipmentSlot.Weapon]!,
                    "stack" => a.Bag.Values.Single(item => item.Count == 5),
                    _ => a.InitialEquipment[(int)EquipmentSlot.Necklace]!
                };
                var itemName = mode switch { "white" => "验收木剑", "stack" => "验收药水 (5)", _ => "验收项链" };
                var lostCount = lost.Count;
                before.Remove(lost.UniqueID);
                if (mode == "white") await Place(a, 18, 16, token);
                await a.Select(await OpenGuide(a,token),"@TestDeath",token);
                await a.Expect<S.Death>(token);
                await b.Expect<S.ObjectItem>(token,p=>p.Name==itemName);
                await a.Expect<S.DeleteItem>(token,p=>p.UniqueID==lost.UniqueID && p.Count==lostCount);
                if (mode == "insured")
                {
                    await a.Expect<S.Chat>(token,p=>p.Message.Contains("死亡投保已生效", StringComparison.Ordinal));
                    var spent = await a.Expect<S.DeleteItem>(token,p=>before.ContainsKey(p.UniqueID));
                    Check.That(spent.Count == 1 && a.InitialEquipment.OfType<UserItem>().All(i=>i.UniqueID!=spent.UniqueID),
                        "保险物品数量或编号错误");
                    before.Remove(spent.UniqueID);
                }
                if (mode=="white") await b.Expect<S.ObjectGold>(token,p=>p.Gold==13);
                await Task.WhenAll(a.Ping(token),b.Ping(token));
                Check.That(!b.HasBuffered<S.ObjectItem>(p=>p.Name is "验收木剑" or "验收绑定手镯" or "验收项链" || p.Name.StartsWith("验收药水", StringComparison.Ordinal))
                    && !b.HasBuffered<S.ObjectGold>(p=>p.Gold>0) && !a.HasBuffered<S.DeleteItem>(p=>before.ContainsKey(p.UniqueID))
                    && a.Gold==gold && b.Gold==100,mode+" 物品或金币重复结算");
            }
            await lab.Stop();
            var accounts = ReadAccounts(lab);
            Check.That(accounts.Count() == 2, "应有两份角色存档");
            foreach (var account in accounts)
            {
                var who=account.Characters.Single();
                var expected=known[who.Name];
                Check.That(expected.Count==who.Items.Length &&
                    who.Items.All(i=>expected.TryGetValue(i.UniqueID,out int n)&&n==i.Count) &&
                    who.Items.Select(i=>i.UniqueID).Distinct().Count()==expected.Count &&
                    account.Gold==(who.Name=="QaRole001"?gold:100u),mode+" 存档件数、编号或余额不符 "+who.Name);
            }
        }
        return "白名武器 100 和 13 金币、红名倍率及背包保护、五瓶整堆只占一格、保险未占落地限额。双账号停服后编号数量一致";
    }
}
