using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(250, "个人仓库脚本、背包逐件回调和装备模板")]
    public static async Task<string> PersonalStoreScripts(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "个人仓库脚本"));
        await lab.Start(port, token, "personal-store");
        const string password = "QaStore019";
        UserItem sword, potion, other, meal;
        using (var a = await Join(1, port, true, token))
        using (var b = await Join(2, port, true, token))
        {
            (sword, potion) = Pair(a);
            (other, meal) = Pair(b);
            Check.That(new [] { sword, potion, other, meal }.Select(t => t.UniqueID).Distinct().Count() == 4,
                "初始唯一编号重复");
            await Page(a, "@List", $"I:{sword.UniqueID}:验收木剑:1", $"I:{potion.UniqueID}:验收药水:1", "L");
            await Page(b, "@Data", "D::0:0:0::验收鸡:1::");
            await Page(b, "@BadMeal", "BAD");
            Check.That(!b.HasBuffered<S.UseItem>(q => q.Success) && b.Bag.Count == 2, "错误数量或非药品被使用");
            await b.Send(new C.EquipItem { UniqueID = other.UniqueID, Grid = MirGridType.Inventory, To = (int)EquipmentSlot.Weapon }, token);
            await b.Expect<S.EquipItem>(token, q => q.UniqueID == other.UniqueID && q.Success);
            await Page(b, "@Data", "D:RegressionSword:5:30:0::验收鸡:1::");
            await Page(b, "@List", $"I:{meal.UniqueID}:验收药水:1", "L");
            await Page(b, "@Meal", "MEAL");
            await b.Expect<S.UseItem>(token, q => q.UniqueID == meal.UniqueID && q.Success);
            await Page(b, "@List", "L");

            await OpenStorage(a, token);
            foreach (var (item, slot) in new[] { (potion,0), (sword,1) })
            {
                int index = Array.FindIndex(a.InitialInventory, i => i?.UniqueID == item.UniqueID);
                await a.Send(new C.StoreItem { From = index, To = slot }, token);
                await a.Expect<S.StoreItem>(token, p => p.Success && p.To == slot);
            }
            await Page(a, "@Read", Full());
            await Page(a, "@Invalid", "N:0::51", "X:::::0");
            await Page(a, "@Read", Full());
            Check.That(!a.HasBuffered<S.UserStorage>(_ => true), "非法扣除仍触发仓库变动");
            await Page(b, "@Read", "R:0:0:::::");
            await a.Send(new C.SetStoragePassword { NewPassword = password }, token);
            var away = await a.Expect<S.StoragePasswordResult>(token);
            Check.That(!away.HasPassword && away.Result == 0, "离开仓库页仍能修改密码");
            await PasswordPage(a);
            await a.Send(new C.SetStoragePassword { NewPassword = password }, token);
            var changed = await a.Expect<S.StoragePasswordResult>(token);
            Check.That(changed.HasPassword && changed.Result == 4, $"仓库页设置失败 {changed.Result}");
        }
        await lab.Stop();
        Validate(false);
        var source = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Fixtures", "PersonalStore.txt"));
        var logs = File.ReadAllLines(Path.Combine(evidence, "个人仓库脚本", $"server-{port}.log"));
        void Error(string command, string why, int count = 1)
        {
            int index = Array.IndexOf(source, command) + 1;
            var hits = logs.Where(row => row.Contains($"脚本报错｜") &&
                row.Contains($"RegressionGuide.txt｜第 {index} 行｜")).ToList();
            Check.That(index > 0 && hits.Count == count && hits.All(row => row.Contains(why)), $"{command} 应有 {count} 条 {why}，实报 {hits.Count}");
        }
        foreach (string row in new[] { "TAKESTORAGEITEM 验收木剑 -1",
            "TAKESTORAGEITEM RegressionSword abc", "TAKESTORAGEITEM RegressionSword 2147483648",
            "EATITEM 验收药水 -1", "EATITEM RegressionPotion 0", "EATITEM 验收药水 101", "EATITEM RegressionPotion abc" })
            Error(row, "越界");
        Error("TAKESTORAGEITEM 验收木剑 0", "越界", 0); // 收 0 件就是不收，不算写错
        Error("EATITEM RegressionSword 1", "药水");
        Error("TAKESTORAGEITEM RegressionPot* 1", "通配符");
        Error("GETSTORAGEITEMINFO -1 Name T351", "格号");
        Error("GETSTORAGEITEMINFO 999999999999 Name T352", "格号");
        Error("GETSTORAGEITEMINFO 1 no_field T353", "字段");
        Error("GETSTORAGEITEMINFO 99999 MakeIndex T354", "格号");
        Error("GETSTORAGEITEMCOUNT _NoItem_ U351", "找不到物品");
        Error("GETSTORAGEITEMCOUNT 同名药水 U356", "重名");
        Error("GETDBITEMFIELDVALUE 同名药水 Index T356", "重名");
        Error("GETDBITEMFIELDVALUE QaDuplicateB Index T357", "", 0);
        Error("TAKESTORAGEITEM 同名药水 1", "重名");
        Error("GETSTORAGEITEMINFO 1 Name", "数量");
        Error("GETDBMONSTERFIELDVALUE 验收鸡 NORMALNONE T366", "怪物字段", 2);
        Error("GETDBMONSTERFIELDVALUE 不存在的怪 Name T368", "找不到怪物", 2);
        Error("GETUSERITEMNAME 9999999 T369", "装备格", 2);
        Error("GETUSERITEMNAME Weapon T364", "", 0);
        Error("GETALLDBITEMFIELDVALUE InvalidField U367", "物品字段", 2);
        Error("GETEQUIPITEMINFO Weapon NoField T370", "物品字段", 2);
        await lab.Start(port, token, "resume-node");
        using (var a = await Join(1, port, false, token))
        using (var b = await Join(2, port, false, token))
        {
            await Page(a, "@Read", "R:0:0:::::");
            await Page(a, "@Take", "T");
            await PasswordPage(a);
            await a.Send(new C.UnlockStorage { Password = "QaStore018" }, token);
            await a.Expect<S.StorageUnlockResult>(token, p => p.HasPassword && p.Result == 2);
            await Page(a, "@Read", "R:0:0:::::");
            await Page(a, "@Take", "T");
            Check.That(!a.HasBuffered<S.UserStorage>(_ => true), "未解锁泄漏内容");
            await PasswordPage(a);
            await a.Send(new C.UnlockStorage { Password = password }, token);
            await a.Expect<S.StorageUnlockResult>(token, p => p.HasPassword && p.Result == 0);
            var stock = await a.Expect<S.UserStorage>(token);
            Check.That(stock.Storage[1]?.UniqueID == sword.UniqueID && stock.Storage[0]?.UniqueID == potion.UniqueID,
                "解锁前发生扣取");
            await Page(a, "@Read", Full());
            await Page(a, "@Take", "T");
            var next = await a.Expect<S.UserStorage>(token);
            Check.That(next.Storage[1] == null && next.Storage[0]?.UniqueID == potion.UniqueID,
                "正常扣除未刷新原格");
            await Page(a, "@Take", "T");
            await Page(a, "@Read", "R:0:1:::1:RegressionPotion:");
            Check.That(!a.HasBuffered<S.UserStorage>(_ => true), "重复扣取仍刷新仓库");
            await Page(b, "@Read", "R:0:0:::::");
            await Page(b, "@Data", "D:RegressionSword:5:30:0::验收鸡:1::");
        }
        await lab.Stop();
        Validate(true);
        return "双账号各两件，入库、锁定、输错、解锁、扣一、重复扣和两次停服守恒，逐件遍历、装备模板、怪物中英文、吃药与拒绝无效数量";

        static (UserItem sword, UserItem potion) Pair(Bot bot)
        {
            Check.That(bot.Bag.Count == 2 && bot.Bag.Values.All(i => i.Count == 1), "初始物品");
            return (bot.Bag.Values.Single(i => i.ItemIndex == Fixture.Sword),
                bot.Bag.Values.Single(i => i.ItemIndex == Fixture.Potion));
        }
        async Task PasswordPage(Bot actor)
        {
            await Task.Delay(200, token);
            await actor.Select(await OpenGuide(actor, token), "@Storage", token);
            await actor.Expect<S.NPCStorage>(token);
        }
        string Full() => $"R:1:1:{sword.UniqueID}:验收木剑:1:RegressionPotion:{sword.MaxDura}";
        async Task Page(Bot actor, string key, params string[] expected)
        {
            await Task.Delay(200, token);
            await actor.Select(await OpenGuide(actor, token), key, token);
            var list = expected.ToList();
            for (int i = 0; i < expected.Length; i++)
            {
                var message = await actor.Expect<S.Chat>(token, x => x.Message.StartsWith("QA-STORE:", StringComparison.Ordinal));
                var text = message.Message["QA-STORE:".Length..];
                Check.That(list.Remove(text) && (text != "L" || list.Count == 0),
                    $"{key} 错误返回 {text}，尚需 {string.Join(" / ", list)}");
            }
            await actor.Ping(token);
            Check.That(!actor.HasBuffered<S.Chat>(q => q.Message.StartsWith("QA-STORE:", StringComparison.Ordinal)),
                key + " 重复回调");
        }
        void Validate(bool taken)
        {
            var db = ReadAccounts(lab);
            var a = db.Single(x => x.AccountID == "QaAccount001");
            var b = db.Single(x => x.AccountID == "QaAccount002");
            Check.That(db.Length == 2 && db.All(x => x.Gold == Fixture.StartingGold && x.Credit == 0) &&
                a.Characters.Single().Items.Length == 0 && b.Storage.Length == 0 &&
                b.Characters.Single().Items.Single().UniqueID == other.UniqueID &&
                a.Storage.Length == (taken ? 1 : 2) && a.Storage.All(i => i.Count == 1) &&
                a.Storage.Any(t => t.UniqueID == potion.UniqueID) &&
                a.Storage.Count(t => t.UniqueID == sword.UniqueID) == (taken ? 0 : 1), "仓库、穿戴、背包或账号存档不一致");
        }
    }
}