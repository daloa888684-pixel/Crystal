using GomImportCheck.Import;
using Regression;
using Server.MirEnvir;
using Server.MirObjects;
using S = ServerPackets;

namespace GomImportCheck.Tests;

internal static partial class ItemUseTests
{
    private static void CheckChoices(string work, string version, string target, Action<string, bool, string> check)
    {
        foreach (string choice in new[] { "跳过", "用GOM的" })
        {
            string output = Path.Combine(work, "用物选择" + choice);
            Directory.CreateDirectory(Path.Combine(output, "对照表"));
            Csv.Write(Path.Combine(output, "对照表", Tables.Names), ["种类", "名字", "底板", "差别", "当前", "我的选择"],
                [new object[] { "物品", "储金凭证", "", "", "", choice }]);
            var trial = Importer.Run(new() { Version = version, Server = target, Output = output, Trial = true, KeepWorld = true });
            var picked = trial.SameNames.Single(s => s.Kind == "物品" && s.Name == "储金凭证");
            var item = trial.Items.SingleOrDefault(i => i.Name == "储金凭证");
            check("同名清单优先 " + choice, picked.Chosen == choice &&
                (choice == "跳过" ? !picked.UseGom && item == null :
                    picked.UseGom && item is { Index: 701, Price: 100, Type: ItemType.Script, Shape: 47 }), picked.Difference);
        }
    }

    private static void AddBaseMaterial(string root)
    {
        string old = Environment.CurrentDirectory;
        try
        {
            Environment.CurrentDirectory = root;
            var world = Envir.Main;
            world.MagicInfoList.Clear();
            if (!world.LoadDB()) throw new InvalidDataException("样例底板读取失败");
            world.ItemInfoList.Add(new ItemInfo { Index = world.ItemIndex = 701, Name = "储金凭证", Type = ItemType.Nothing, Price = 73 });
            world.SaveDB();
        }
        finally { Environment.CurrentDirectory = old; }
    }

    private static async Task<string> UseActions(Bot bot, Func<string, Task<string>> request, Action<string, bool, string> test, CancellationToken token)
    {
        async Task<ulong> Set(string action) => ulong.Parse(await request("用物 " + action));
        async Task Read(string what, string expected)
        {
            string actual = await request("用物 核对");
            test(what, actual == expected, $"实际 {actual}，预期 {expected}");
        }
        async Task Use(ulong id, bool consume)
        {
            await bot.Use(id, token);
            var reply = await bot.Expect<S.UseItem>(token, p => p.UniqueID == id);
            test("按原件结算", reply.Success == consume, id.ToString());
        }

        ulong stone = await Set("禁随机");
        string at = await request("用物 位置");
        await Use(stone, false);
        test("地图禁随机时留在原位", await request("用物 位置") == at, at);
        await Read("地图禁随机保留次数", $"{stone},2,0,0,0,0,126");
        string destination = await request("用物 放行");
        await Use(stone, false);
        await bot.Expect<S.DuraChanged>(token, p => p.UniqueID == stone && p.CurrentDura == 1);
        test("本图随机移动到可走格", at != destination && await request("用物 位置") == destination, destination);
        await Read("成功一次留原号和一次余量", $"{stone},1,0,0,0,0,126");
        await Use(stone, true);
        await Read("最后一次才收石头", "0,0,0,0,0,0,126");

        ulong repair = await Set("全身");
        await Use(repair, true);
        await Read("全身特修不减上限，禁修装备和余额不变", "0,0,5000,5000,123,0,126");
        repair = await Set("禁修");
        await Use(repair, false);
        await bot.Expect<S.Chat>(token, p => p.Type == ChatType.System && p.Message == "身上坏的装备都不能在这里特修。");
        await Read("损坏的装备全部禁修时留原件", $"{repair},0,5000,5000,123,0,126");

        await request("用物 完好");
        await Use(repair, false);
        await bot.Ping(token);
        const string notice = "身上没有要修的装备，原物已保留。";
        test("全部完好时给出保留提示", bot.HasBuffered<S.Chat>(p => p.Type == ChatType.System && p.Message == notice), notice);
        if (bot.HasBuffered<S.Chat>(p => p.Message == notice))
            await bot.Expect<S.Chat>(token, p => p.Message == notice);
        test("保留提示只发一次", !bot.HasBuffered<S.Chat>(p => p.Message == notice), notice);
        await Read("全部完好时留同一瓶，耐久和余额不变", $"{repair},0,5000,5000,0,0,126");

        ulong safe = await Set("小上限");
        await Use(safe, false);
        await Read("停止消耗按实际上限保留", $"{safe},0,5000,5000,123,3,126");
        ulong negative = await Set("负值");
        await Use(negative, true);
        await Read("负值只增一点", "0,0,5000,5000,123,-1,126");

        ulong oil = await Set("加运");
        await Use(oil, true);
        await Read("满包给已佩武器增加一点幸运", "0,0,5000,5000,123,9,126");
        oil = await Set("满运");
        await Use(oil, false);
        await Read("达到上限留原号原瓶", $"{oil},0,5000,5000,123,9,126");
        await request("用物 卸下");
        await Use(oil, false);
        await Read("无武器也保留原件", $"{oil},0,0,5000,123,0,126");

        ulong voucher = await Set("余额上限");
        await Use(voucher, false);
        await Read("金币放不下不拆开", $"{voucher},0,5000,5000,123,9,{uint.MaxValue - 5}");
        await request("用物 恢复");
        await Use(voucher, true);
        await bot.Expect<S.GainedGold>(token, p => p.Gold == 37);
        await Use(voucher, false);
        await Read("用满包中的凭证只领一次", "0,0,5000,5000,123,9,163");
        ulong final = await Set("断线");
        await bot.Use(final, token);
        await bot.Expect<S.UseItem>(token, p => p.UniqueID == final && p.Success);
        return "0,0,5000,5000,123,9,200";
    }

    private static string CheckUseAction(Envir world, PlayerObject player, string command)
    {
        var bag = player.Info.Inventory;
        var worn = player.Info.Equipment;
        const int weapon = (int)EquipmentSlot.Weapon, dress = (int)EquipmentSlot.Armour, helmet = (int)EquipmentSlot.Helmet;
        UserItem Make(string name) => world.CreateFreshItem(world.GetItemInfo(name)!);
        string Put(string name) => (bag[0] = Make(name)).UniqueID.ToString();
        switch (command)
        {
            case "保留":
                Array.Clear(worn);
                worn[weapon] = Make("WoodenSword");
                worn[weapon].AddedStats[Stat.Luck] = 9;
                return Put("淬炼液");
            case "禁随机":
                Array.Clear(worn);
                for (int i = 1; i < bag.Length; i++) bag[i] ??= Make("普通材料");
                player.CurrentMap.Info.NoRandom = true;
                return Put("二次行囊");
            case "位置":
                return $"{player.CurrentMapIndex}/{player.CurrentLocation.X}/{player.CurrentLocation.Y}";
            case "放行":
                player.CurrentMap.Info.NoRandom = false;
                var target = player.CurrentMap.WalkableCells.First(p => p != player.CurrentLocation && p.X >= 10 && p.Y >= 10);
                player.CurrentMap.WalkableCells = [target];
                return $"{player.CurrentMapIndex}/{target.X}/{target.Y}";
            case "全身":
                worn[weapon] = Make("WoodenSword");
                worn[dress] = Make("BaseDress(M)");
                worn[helmet] = Make("老装备");
                worn[helmet].Info.Bind |= BindMode.NoSRepair;
                worn[weapon].CurrentDura = 1;
                worn[dress].CurrentDura = 0;
                worn[helmet].CurrentDura = 123;
                player.RefreshStats();
                return Put("全装修理剂");
            case "禁修":
                return Put("全装修理剂");
            case "完好":
                (worn[helmet], bag[1]) = (null, worn[helmet]);
                break;
            case "小上限":
                (worn[helmet], bag[1]) = (bag[1], Make("普通材料"));
                worn[weapon].AddedStats[Stat.Luck] = 3;
                return Put("清泉液");
            case "负值":
                worn[weapon].AddedStats[Stat.Luck] = -2;
                return Put("淬炼液");
            case "加运":
                worn[weapon].AddedStats[Stat.Luck] = 8;
                return Put("淬炼液");
            case "满运":
                return Put("淬炼液");
            case "卸下":
                (worn[weapon], bag[1]) = (null, worn[weapon]);
                break;
            case "余额上限":
                (worn[weapon], bag[1]) = (bag[1], Make("普通材料"));
                player.Account.Gold = uint.MaxValue - 5;
                return Put("储金凭证");
            case "恢复":
                player.Account.Gold = 126;
                break;
            case "断线":
                return Put("储金凭证");
            case "核对":
                return $"{bag[0]?.UniqueID ?? 0},{bag[0]?.CurrentDura ?? 0},{worn[weapon]?.CurrentDura ?? 0},{worn[dress]?.CurrentDura ?? 0}," +
                    $"{worn[helmet]?.CurrentDura ?? 0},{worn[weapon]?.AddedStats[Stat.Luck] ?? 0},{player.Account.Gold}";
        }
        return "好";
    }
}
