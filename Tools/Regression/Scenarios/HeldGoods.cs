using System.Reflection;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1102, "加强未完成交接的物品与下线处理")]
    public static async Task<string> HeldGoods(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, evidence);
        await lab.Start(port, token, "smith-held");
        using var a = await Join(1, port, false, token);
        using var b = await Join(2, port, false, token);
        await a.Select(await OpenGuide(a, token), "@REFINE", token);
        await a.Ping(token);
        await lab.RequestConfiguration(port, "held-live", "QA-HELD-OK-live", token);
        await Task.WhenAll(a.Ping(token), b.Ping(token));
        await lab.RequestConfiguration(port, "held-leave", "QA-HELD-OK-leave", token);
        a.Dispose();
        await b.Ping(token);
        await lab.RequestConfiguration(port, "held-left", "QA-HELD-OK-left", token);
        b.Dispose();
        await lab.Stop();
        Check.That(lab.ExitCode(port) == 0, "停服异常");
        var rows = File.ReadAllLines(Path.Combine(evidence, "交接核对.txt"));
        int bad = rows.Count(row => !row.StartsWith("通过 "));
        Check.That(bad == 0 && rows.Length >= 13, $"交接核对 {rows.Length} 项，未通过 {bad} 项，详见本机记录");
        Check.That(new FileInfo(Path.Combine(evidence, $"server-{port}-errors.log")).Length == 0,
            "交接和下线时产生了服务端错误，详见本机记录");
        return $"两端在线，{rows.Length} 项退回、存档和下线检查";
    }

    private static UserItem[]? heldAtExit;

    internal static void InspectHeldGoods(Envir world, string report, string step)
    {
        const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Instance;
        var rows = new List<string>();
        void Run(string name, Action action) => RecordContinuity(rows, name, action);
        var one = world.GetCharacterInfo("QaRole001");
        var two = world.GetCharacterInfo("QaRole002");
        ItemInfo info(int index) => world.ItemInfoList.First(i => i.Index == index);
        UserItem Fresh(int index = 34) { var item = world.CreateFreshItem(info(index)); item.CurrentDura = item.MaxDura; return item; }
        bool InBag(CharacterInfo role, UserItem item) => role.Inventory.Contains(item);
        bool Mailed(CharacterInfo role, UserItem item) => role.Mail.Any(mail => mail.Items.Contains(item));
        void Empty(CharacterInfo role) { Array.Clear(role.Inventory); Array.Clear(role.Trade); Array.Clear(role.Refine); role.Mail.Clear(); }
        void Fill(CharacterInfo role) { for (int i = 0; i < role.Inventory.Length; i++) role.Inventory[i] ??= Fresh(35); }

        if (step == "left")
        {
            Check.That(SpinWait.SpinUntil(() => { lock (world.Connections) return world.Players.Count == 1; }, 5000), "等待下线超时");
            lock (world.Connections)
            {
                var stayed = two.Player;
                Run("下线退精炼栏", () => Check.That(heldAtExit != null && one.Refine.All(item => item == null) &&
                    heldAtExit.All(item => InBag(one, item) || Mailed(one, item)), "精炼栏里的东西没有退回"));
                Run("下线退队", () => Check.That(stayed.GroupMembers == null || stayed.GroupMembers.All(member => member.Node != null), "队伍里留下已经下线的人"));
                Run("下线冷却换算", () => Check.That(one.Magics.All(magic => magic.CastTime <= 100_000), "技能冷却没有换算"));
            }
            Save();
            return;
        }

        lock (world.Connections)
        {
            var a = one.Player;
            var b = two.Player;
            if (step == "leave")
            {
                Empty(one);
                heldAtExit = [Fresh(), Fresh(33)];
                one.Refine[0] = heldAtExit[0]; one.Refine[5] = heldAtExit[1];
                var group = new List<PlayerObject> { a, b };
                a.GroupMembers = b.GroupMembers = group;
                one.Magics.Add(new UserMagic(Spell.Slaying) { CastTime = world.Time + 100_000 });
                // 刚召唤、还没有落到地图上
                var pet = MonsterObject.GetMonster(world.MonsterInfoList.First(m => m.AI == 0));
                pet.Master = a;
                a.Pets.Add(pet);
                return;
            }

            void Pair() { a.TradePartner = b; b.TradePartner = a; }
            void Lend() { a.ItemRentalPartner = b; b.ItemRentalPartner = a; }
            Empty(one); Empty(two);

            Run("没有对象不收", () =>
            {
                var item = one.Inventory[0] = Fresh();
                a.DepositTradeItem(0, 0);
                Check.That(InBag(one, item) && one.Trade[0] == null, "没有交易对象也收下了");
                Pair();
                a.DepositTradeItem(0, 0);
                Check.That(one.Trade[0] == item && one.Inventory[0] == null, "有交易对象却没有收下");
                a.TradeCancel();
                Check.That(InBag(one, item) && one.Trade[0] == null && a.TradePartner == null && b.TradePartner == null, "取消后没有退回");
            });
            Run("留在交易格的退回", () =>
            {
                Empty(one);
                UserItem first = one.Trade[2] = Fresh();
                a.TradeCancel();
                Check.That(InBag(one, first) && one.Trade[2] == null, "没有退回背包");
                Fill(one);
                UserItem second = one.Trade[4] = Fresh();
                a.TradeCancel();
                Check.That(Mailed(one, second) && one.Trade[4] == null, "背包满时没有寄邮件");
            });
            Run("背包满退精炼栏", () =>
            {
                Empty(one); Fill(one);
                UserItem item = one.Refine[3] = Fresh();
                a.RefineCancel();
                Check.That(Mailed(one, item) && one.Refine[3] == null, "背包满时东西还留在精炼栏");
            });
            Run("在线存一份", () =>
            {
                Empty(one); Empty(two);
                Pair(); Lend();
                a.Account.Gold = b.Account.Gold = 5_000;
                var goods = Enumerable.Range(0, 7).Select(_ => Fresh()).ToArray();
                for (int i = 0; i < 4; i++) one.Trade[i] = goods[i];
                one.Refine[1] = goods[4]; one.Refine[9] = goods[5];
                a.ItemRentalDepositedItem = goods[6];
                a.TradeGold(700); b.SetItemRentalFee(300);
                world.SaveAccounts();
                Check.That(one.Mail.Count == 0 && two.Mail.Count == 0 && one.Trade[0] == goods[0] && a.TradeGoldAmount == 700, "存盘动了在线的东西");
                var view = new Envir();
                view.LoadDB();
                view.LoadAccounts();
                var saved = view.CharacterList.Single(role => role.Name == one.Name);
                var ids = saved.Mail.SelectMany(mail => mail.Items).Select(item => item.UniqueID).Order();
                Check.That(ids.SequenceEqual(goods.Select(item => item.UniqueID).Order()) && saved.Mail.All(mail => mail.Items.Count <= 5 && !mail.Collected),
                    $"存档里只有 {saved.Mail.Sum(mail => mail.Items.Count)} 件，应该 {goods.Length} 件");
                Check.That(saved.Mail.Sum(mail => mail.Gold) + saved.AccountInfo.Gold == 5_000, "存档里少了押着的金币");
                var other = view.CharacterList.Single(role => role.Name == two.Name);
                Check.That(other.Mail.Sum(mail => mail.Gold) + other.AccountInfo.Gold == 5_000, "存档里少了租金");
                Check.That(saved.Mail.Concat(other.Mail).Select(mail => mail.MailID).Distinct().Count() == saved.Mail.Count + other.Mail.Count, "退回邮件编号重复");
                a.TradeCancel(); a.CancelItemRental(); a.RefineCancel();
                Check.That(goods.All(item => InBag(one, item)) && a.Account.Gold == 5_000 && b.Account.Gold == 5_000, "取消后没有全部退回");
                world.SaveAccounts();
                view.LoadAccounts();
                Check.That(view.CharacterList.All(role => role.Mail.Count == 0), "已经退回的又进了存档邮件");
            });
            Run("金币放不下", () =>
            {
                Empty(one); Empty(two);
                Pair();
                a.TradeGoldAmount = 100;
                a.Account.Gold = uint.MaxValue - 35;
                a.TradeCancel();
                Check.That(a.Account.Gold == uint.MaxValue && one.Mail.Sum(mail => mail.Gold) == 65 && a.TradeGoldAmount == 0, "交易退款少了");
                one.Mail.Clear();
                Lend();
                a.ItemRentalFeeAmount = 80;
                a.Account.Gold = uint.MaxValue - 30;
                b.CancelItemRental();
                Check.That(a.Account.Gold == uint.MaxValue && one.Mail.Sum(mail => mail.Gold) == 50 && a.ItemRentalFeeAmount == 0, "租金退款少了");
                a.Account.Gold = 5_000;
            });
            static void StandAt(PlayerObject player, int x)
            {
                player.CurrentMap.GetCell(player.CurrentLocation).Remove(player);
                player.CurrentLocation = new System.Drawing.Point(x, 10);
                player.CurrentMap.GetCell(player.CurrentLocation).Add(player);
            }
            void Rent(string name, Action spoil) => Run(name, () =>
            {
                Empty(one); Empty(two);
                a.Account.Gold = b.Account.Gold = 5_000;
                Lend();
                StandAt(a, 10);
                StandAt(b, 11);
                a.Direction = MirDirection.Right; b.Direction = MirDirection.Left;
                UserItem item = a.ItemRentalDepositedItem = Fresh();
                a.ItemRentalPeriodLength = 3;
                b.SetItemRentalFee(400);
                b.ItemRentalLockFee(); a.ItemRentalLockItem();
                spoil();
                long before = (long)a.Account.Gold + b.Account.Gold + 400;
                a.ConfirmItemRental();
                Check.That(a.ItemRentalDepositedItem == null && b.ItemRentalFeeAmount == 0 && a.ItemRentalPartner == null && b.ItemRentalPartner == null, "没成交，东西或租金还押着");
                Check.That(InBag(one, item) && (long)a.Account.Gold + b.Account.Gold == before && !two.HasRentedItem, "没成交，东西或租金没退");
                a.Account.Gold = 5_000;
            });
            Rent("对方背包满", () => Fill(two));
            Rent("自己金币满", () => a.Account.Gold = uint.MaxValue - 10);

            Run("精炼材料", () =>
            {
                void Try(string what, bool starts, params UserItem[] materials)
                {
                    Empty(one);
                    one.CurrentRefine = null;
                    a.Account.Gold = 5_000;
                    UserItem weapon = one.Inventory[0] = Fresh(Fixture.Sword);
                    for (int i = 0; i < materials.Length; i++) one.Refine[i * 2] = materials[i];
                    a.RefineItem(weapon.UniqueID);
                    bool kept = a.Account.Gold == 5_000 && InBag(one, weapon) && materials.All(item => one.Refine.Contains(item));
                    Check.That(starts ? !kept && one.Refine.All(item => item == null) : kept, what + (starts ? "：没有开始" : "：钱或材料被收走了"));
                }
                Try("放了药水", false, Fresh(33), Fresh(), Fresh(Fixture.Potion));
                Try("放了另一把武器", false, Fresh(33), Fresh(), Fresh(Fixture.Sword));
                Try("没有矿石", false, Fresh());
                Try("空的", false);
                Try("矿石加首饰", true, Fresh(33), Fresh());
            });
            Run("仓库编号", () => Check.That(!a.Account.IsValidStorageIndex(-1) && a.Account.IsValidStorageIndex(0), "负编号当成有效"));
            Run("解散行会", () =>
            {
                Empty(one);
                a.Account.Gold = 5_000;
                var record = new GuildInfo(a, "交接行会") { GuildIndex = ++world.NextGuildID }; world.GuildList.Add(record);
                var guild = new GuildObject(record);
                a.MyGuild = guild; a.MyGuildRank = guild.Ranks[0]; one.GuildIndex = guild.Guildindex;
                guild.Gold = 9;
                Check.That(!guild.DeleteMember(a, one.Name) && a.MyGuild == guild && guild.Gold == 9 && world.Guilds.Contains(guild), "有金币也解散了");
                guild.Gold = 0;
                guild.StoredItems[7] = new GuildStorageItem { Item = Fresh(), UserId = one.Index };
                Check.That(!guild.DeleteMember(a, one.Name) && guild.StoredItems[7] != null && world.Guilds.Contains(guild), "仓库有东西也解散了");
                guild.StoredItems[7] = null;
                Check.That(guild.DeleteMember(a, one.Name) && !world.Guilds.Contains(guild), "取空以后不能解散");
            });
            Empty(one); Empty(two);
            one.CurrentRefine = null;
        }
        Save();

        void Save() => File.AppendAllLines(Path.Combine(report, "交接核对.txt"), rows);
    }
}
