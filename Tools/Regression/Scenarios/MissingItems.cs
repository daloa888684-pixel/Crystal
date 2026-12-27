using System.Reflection;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1409, "存档物品和数据库核对")]
    public static async Task<string> MissingItems(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        string path = Path.Combine(evidence, "物品核对");
        await using (var sample = new Lab(root, path))
            await sample.Start(port, token, "storage-MissingItems");
        var rows = File.ReadAllLines(Path.Combine(path, "核对.txt"));
        var failed = rows.Where(row => row.StartsWith("失败 ")).ToArray();
        Check.That(rows.Length > 0 && failed.Length == 0, string.Join("；", failed));
        return "数据库里少了物品时不开服、不改存档，并报出编号和数量；加回来照常读，写进允许名单的才清掉";
    }

    internal static void RulesMissingItems(Envir world, string report)
    {
        var rows = new List<string>();
        void Run(string label, Action run) => RecordContinuity(rows, label, run);
        void Read() => typeof(Envir).GetMethod("ReadAccounts", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(world, [false]);
        string Refused()
        {
            try { Read(); }
            catch (TargetInvocationException error) { return error.InnerException!.Message; }
            throw new InvalidOperationException("少了物品照样读完");
        }
        int[] Held() => world.AccountList.Single(entry => entry.AccountID == "QaMissing").Characters.Single().Inventory
            .Where(item => item != null).SelectMany(item => item.Slots.Append(item)).Where(item => item != null).Select(item => item.ItemIndex).Order().ToArray();

        string Notes() => Path.Combine(Settings.ConfigPath, "MissingItems-名单.txt");

        var lost = new ItemInfo { Index = 981, Name = "QaLost", Type = ItemType.Potion, StackSize = 50, Durability = 1 };
        var gem = new ItemInfo { Index = 982, Name = "QaLostGem", Type = ItemType.Gem, StackSize = 1, Durability = 1000 };
        var blade = new ItemInfo { Index = 983, Name = "QaBlade", Type = ItemType.Weapon, StackSize = 1, Durability = 5000, Slots = 1 };
        world.ItemInfoList.AddRange([lost, gem, blade]);
        var account = new AccountInfo { Index = ++world.NextAccountID, AccountID = "QaMissing", Password = Lab.Password };
        var role = new CharacterInfo { Index = ++world.NextCharacterID, Name = "QaMissing", Level = 10, Heroes = new HeroInfo[1],
            CreationIP = "127.0.0.1", CreationDate = world.Now, AccountInfo = account };
        role.Inventory[0] = world.CreateFreshItem(lost);
        role.Inventory[1] = world.CreateFreshItem(lost);
        var sword = world.CreateFreshItem(blade);
        sword.SetSlotSize(1);
        sword.Slots[0] = world.CreateFreshItem(gem);
        role.Inventory[2] = sword;
        account.Characters.Add(role);
        world.AccountList.Add(account);
        world.SaveAccounts();
        byte[] before = File.ReadAllBytes(Envir.AccountPath);

        Run("都在时照常读", () =>
        {
            Read();
            Check.That(Held().SequenceEqual([981, 981, 982, 983]), "物品不符");
        });
        Run("少了就停下", () =>
        {
            world.ItemInfoList.Remove(lost);
            world.ItemInfoList.Remove(gem);
            string message = Refused();
            Check.That(message.Contains("3 件") && message.Contains("编号 981 有 2 件") && message.Contains("编号 982 有 1 件"), "提示不符 " + message);
            Check.That(message.Contains("Server.MirDB 备份换回来") && !message.Contains("加回数据库"), "提示教的办法做不到 " + message);
            Check.That(File.ReadAllLines(Notes()).Contains("Ids=981,982"), "没有写出能直接拷的名单");
            Check.That(Server.MessageQueue.Instance.MessageLog.All(line => !line.Contains("编号 981") || !line.Contains("恢复同批备份")), "还在叫人恢复账号存档");
            world.SaveAccounts();
            Check.That(File.ReadAllBytes(Envir.AccountPath).SequenceEqual(before), "存档被改了");
        });
        Run("加回来照常读", () =>
        {
            world.ItemInfoList.AddRange([lost, gem]);
            Read();
            Check.That(Held().SequenceEqual([981, 981, 982, 983]), "物品没有回来");
            Check.That(!File.Exists(Notes()), "读好以后名单还留着");
        });
        Run("允许名单", () =>
        {
            world.ItemInfoList.Remove(lost);
            File.WriteAllText(Path.Combine(Settings.ConfigPath, "MissingItems.ini"), "[Allow]\nIds=981\n");
            Read();
            Check.That(Held().SequenceEqual([982, 983]), "允许名单不符");
        });
        File.WriteAllLines(Path.Combine(report, "核对.txt"), rows);
    }
}
