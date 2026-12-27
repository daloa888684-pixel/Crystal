using System.Drawing;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;

namespace Regression;

/// <summary>
/// 一个验收环境要的配置、数据和脚本。继承它写在自己的场景文件里就行，不用再改 Fixture.cs，
/// 几个人同时加场景也不会撞在一起。
/// </summary>
internal abstract class FixtureProfile
{
    private static readonly Dictionary<string, FixtureProfile> Known = typeof(FixtureProfile).Assembly.GetTypes()
        .Where(type => type.IsSubclassOf(typeof(FixtureProfile)) && !type.IsAbstract)
        .Select(type => (FixtureProfile)Activator.CreateInstance(type)!)
        .ToDictionary(profile => profile.Name, StringComparer.Ordinal);

    public static FixtureProfile? Find(string name) => Known.GetValueOrDefault(name);

    public abstract string Name { get; }
    /// <summary>读配置之前，往 Configs 里写文件。</summary>
    public virtual void Config() { }
    /// <summary>存数据库之前，加物品、怪物、NPC。</summary>
    public virtual void World(Envir world) { }
    /// <summary>基础脚本都写好之后，换成这个场景要的脚本。</summary>
    public virtual void Scripts() { }

    protected static ItemInfo Item(Envir world, string name, ItemType type, Action<ItemInfo>? more = null)
    {
        var item = new ItemInfo { Index = ++world.ItemIndex, Name = name, Type = type, Durability = 3000 };
        more?.Invoke(item);
        world.ItemInfoList.Add(item);
        return item;
    }

    /// <summary>预先建好 QaRole00N，站在复活点，包里带上这些东西。写完记得 world.SaveAccounts()。</summary>
    protected static CharacterInfo Role(Envir world, int id, bool admin, ushort level, params ItemInfo[] bag)
    {
        MapInfo map = world.MapInfoList[0];
        var account = new AccountInfo { Index = ++world.NextAccountID, AccountID = $"QaAccount{id:D3}",
            Password = Lab.Password, Gold = Fixture.StartingGold, AdminAccount = admin };
        var spot = new Point(16, 15);
        var role = new CharacterInfo { Index = ++world.NextCharacterID, Name = $"QaRole{id:D3}", Level = level,
            Class = MirClass.Warrior, AccountInfo = account, Heroes = new HeroInfo[1], CreationDate = DateTime.UtcNow,
            CreationIP = "127.0.0.1", CurrentMapIndex = map.Index, CurrentLocation = spot, BindMapIndex = map.Index, BindLocation = spot };
        for (int i = 0; i < bag.Length; i++) role.Inventory[i] = world.CreateFreshItem(bag[i]);
        account.Characters.Add(role);
        world.AccountList.Add(account);
        return role;
    }

    protected static void GuideScript(string text) => File.WriteAllText(Path.Combine(Settings.NPCPath, "RegressionGuide.txt"), text);
    protected static void DefaultScript(string text) =>
        File.WriteAllText(Path.Combine(Settings.NPCPath, Settings.DefaultNPCFilename + ".txt"), text);
}
