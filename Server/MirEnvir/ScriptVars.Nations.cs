using Server.MirObjects;

namespace Server.MirEnvir;

public static partial class ScriptVars
{
    // 数据随角色编号保存和合区。独立于开服者使用的 U、T、@命名变量，不占用固定槽位。
    private const string NationKey = ":National";
    private static volatile string[] _nationNames = new string[101];

    internal static void LoadNationNames(InIReader reader)
    {
        var names = new string[101];
        for (int id = 1; id <= 100; id++)
        {
            string name = reader.ReadString("Names", "NationalNames" + id, "", false).Trim();
            if (name.Length is > 0 and <= 16 && !name.Any(c => char.IsControl(c) || "<>[]".Contains(c))) names[id] = name;
        }
        _nationNames = names;
    }

    internal static int NationOf(PlayerObject player)
    {
        if (player?.Info == null) return 0;
        lock (Lock) return NationByIndex(player.Info.Index);
    }

    private static int NationByIndex(int index)
    {
        var bag = BagByIndex(index, false);
        return bag != null && bag.Int.TryGetValue(NationKey, out long value) && value is >= 1 and <= 100 ? (int)value : 0;
    }

    internal static void JoinNation(PlayerObject player, int id)
    {
        if (id is < 0 or > 100) return;
        lock (Lock)
        {
            var bag = BagByIndex(player.Info.Index, id > 0);
            if (id == 0) bag?.Int.Remove(NationKey);
            else bag.Int[NationKey] = id;
        }
    }

    internal static string NationName(int id) => id is >= 1 and <= 100 ? _nationNames[id] ?? $"国家{id}" : "";

    internal static int NationPeople(PlayerObject player)
    {
        int id = NationOf(player);
        if (id == 0) return 0;
        lock (Lock) return Envir.Main.CharacterList.Count(role => !role.Deleted && NationByIndex(role.Index) == id);
    }
}
