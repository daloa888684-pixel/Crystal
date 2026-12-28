using Server.MirObjects;
using Server.MirObjects.Monsters;

namespace Server.MirEnvir;

internal static class EtSpawnControl
{
    internal static bool PauseNatural { get; private set; }
    internal static bool PauseScript { get; private set; }

    internal static void SetPaused(bool natural, bool script)
    {
        PauseNatural = natural;
        PauseScript = script;
    }

    internal static void Clear(Map map, ushort? protectLevel)
    {
        var protectedMonsters = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            string path = Path.Combine(Settings.ConfigPath, "MonClearProtectList.txt");
            if (File.Exists(path))
                foreach (string raw in File.ReadLines(path))
                {
                    string name = raw.Split(';', 2)[0].Trim();
                    if (name.Length != 0) protectedMonsters.Add(name);
                }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageQueue.Instance.Enqueue($"读取清怪保护名单失败：{ex.Message}");
            return;
        }

        var monsters = Envir.Main.Objects.OfType<MonsterObject>().Where(monster =>
            monster.Node != null && !monster.Dead && CanWithdraw(monster) &&
            (map == null || monster.CurrentMap == map) &&
            (!protectLevel.HasValue || monster.Level < protectLevel.Value) &&
            !protectedMonsters.Contains(monster.Info.Name) && !protectedMonsters.Contains(monster.Info.GameName) &&
            !protectedMonsters.Contains(monster.Info.LegacyGameName)).ToArray();
        foreach (var monster in monsters) Withdraw(monster);
    }

    internal static bool CanWithdraw(MonsterObject monster) =>
        monster.Race == ObjectType.Monster && monster.Master == null && monster.Pets.Count == 0 &&
        monster is not (Guard or Trainer or TownArcher or CastleGate or Wall or Siege);

    // A withdrawal does not run the death script, hand out XP, advance a quest, or drop loot.
    internal static void Withdraw(MonsterObject monster)
    {
        if (monster.Node == null || monster.Dead || !CanWithdraw(monster) || monster.CurrentMap is not { } map)
            return;
        if (monster.Respawn != null && monster.Respawn.Count > 0) monster.Respawn.Count--;
        map.RemoveObject(monster);
        map.MonsterCount--;
        Envir.Main.MonsterCount--;
        monster.Despawn();
    }
}
