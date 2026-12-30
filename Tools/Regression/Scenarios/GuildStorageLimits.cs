using Server.MirDatabase;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal sealed class ThirdStorageProfile : FixtureProfile
{
    public override string Name => "third-storage";
    public override void Scripts() => GuideScript("""
        [@MAIN]
        #SAY
        <仓库/@Storage> <开二仓/@Second> <开三仓/@Third>
        [@Second]
        #ACT
        SETSTORAGEOPEN 2 1
        [@Third]
        #ACT
        SETSTORAGEOPEN 3 1
        """);
}

internal static partial class Scenarios
{
    [Scenario(1951, "第二和第三仓分开开通、到期和重登")]
    public static async Task<string> ThirdStorage(string root, string evidence, CancellationToken token)
    {
        var account = new AccountInfo();
        Check.That(account.IsValidStorageIndex(79) && !account.IsValidStorageIndex(80), "基础仓边界");
        account.ExpandStorage();
        account.HasExpandedStorage = true;
        account.ExpandedStorageExpiryDate = DateTime.MaxValue;
        Check.That(account.IsValidStorageIndex(159) && !account.IsValidStorageIndex(160), "二仓边界");
        Array.Resize(ref account.Storage, 240);
        account.ExpandedStorageExpiryDate = DateTime.MinValue;
        Check.That(!account.IsValidStorageIndex(80), "租期刚到不能再放入二仓");
        account.HasExpandedStorage = false;
        Check.That(!account.IsValidStorageIndex(-1) && !account.IsValidStorageIndex(80) &&
            !account.IsValidStorageIndex(159) && account.IsValidStorageIndex(160) &&
            account.IsValidStorageIndex(239) && !account.IsValidStorageIndex(240), "二仓到期时的三仓边界");

        await using var lab = new Lab(root, Path.Combine(evidence, "分仓存取"));
        await lab.Start(Lab.FirstPort, token, "third-storage");
        ulong id;
        int slot;
        using (var owner = await Join(1, Lab.FirstPort, true, token))
        {
            id = owner.Bag.Values.Single(item => item.ItemIndex == Fixture.Sword).UniqueID;
            slot = Array.FindIndex(owner.InitialInventory, item => item?.UniqueID == id);
            Check.That(slot >= 0, "木剑位置");
            await Expand(owner, "@Third", false);
            await Store(owner, 239, false); // 仅开通，尚未进入仓库
            var storage = await OpenStorage(owner, token);
            Check.That(storage.Length == 240, "未收到三页仓库");
            await Store(owner, 80, false);
            await Store(owner, 240, false);
            await Store(owner, 239, true);
            await Expand(owner, "@Third", false);
        }
        await lab.Stop();
        var saved = ReadAccounts(lab).Single();
        Check.That(saved.Storage.Count(item => item.UniqueID == id) == 1 &&
                   saved.Characters.Single().Items.All(item => item.UniqueID != id), "首次存入归属");
        await lab.Start(Lab.FirstPort, token, "resume-node");
        using (var owner = await Join(1, Lab.FirstPort, false, token))
        {
            var stored = await OpenStorage(owner, token);
            Check.That(stored.Length == 240 && stored[239]?.UniqueID == id, "三仓末格重登");
            await Take(owner, 239, true);
            await Take(owner, 239, false);
            await Store(owner, 160, true);
            await Expand(owner, "@Second", true);
        }
        await lab.Stop();
        await lab.Start(Lab.FirstPort, token, "resume-node");
        using (var owner = await Join(1, Lab.FirstPort, false, token))
        {
            var stored = await OpenStorage(owner, token);
            Check.That(stored.Length == 240 && stored[160]?.UniqueID == id, "再开第二仓不丢第三仓");
            await Take(owner, 160, true);
            await Store(owner, 80, true);
            await Take(owner, 80, true);
        }
        await lab.Stop();
        var final = ReadAccounts(lab).Single();
        Check.That(final.Storage.All(item => item.UniqueID != id) &&
            final.Characters.Single().Items.Count(item => item.UniqueID == id) == 1 &&
            final.Gold == Fixture.StartingGold && final.Credit == 0, "最终仓库、背包和余额");
        return "三仓单独开、重复开、再开二仓都保留原格，断线两次回读后物品只有一份，余额不变";

        async Task Expand(Bot owner, string page, bool second)
        {
            await owner.Select(await OpenGuide(owner, token), page, token);
            var resize = await owner.Expect<S.ResizeStorage>(token);
            Check.That(resize.Size == 240 && resize.HasExpandedStorage == second &&
                (!second || resize.ExpiryTime.Year == 2999), page + " 开仓结果");
        }
        async Task Store(Bot owner, int index, bool ok)
        {
            await owner.Send(new C.StoreItem { From = slot, To = index }, token);
            var result = await owner.Expect<S.StoreItem>(token);
            Check.That(result.To == index && result.Success == ok, $"存入 {index}，返回 {result.To}/{result.Success}");
        }
        async Task Take(Bot owner, int index, bool ok)
        {
            await owner.Send(new C.TakeBackItem { From = index, To = slot }, token);
            var result = await owner.Expect<S.TakeBackItem>(token);
            Check.That(result.From == index && result.Success == ok, $"取回 {index}，返回 {result.From}/{result.Success}");
        }
    }
}
