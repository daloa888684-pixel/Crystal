using System.Globalization;
using Server.MirObjects;

namespace Server.MirEnvir;

public sealed record PlayerCommandSetting(string Name, string Alias, ushort MinimumRoleLevel);

internal static partial class GmCommandConfig
{
    private static string StandardPlayerName(string name) => name.ToUpperInvariant() switch
    {
        "BOSS刷新" or "BOSS时间" or "BOSS窗口" or "BOSSWINDOW" or "BOSS文字" or "BOSSTEXT" => "BOSS",
        "战斗力" or "COMBATPOWER" => "战力",
        "NEWSTATS" => "新属性",
        "PKINFO" => "PK值",
        "RECYCLE" => "回收",
        _ => name
    };

    internal static bool IsStandardPlayerCommand(string name) => PlayerDefinitions.ContainsKey(StandardPlayerName(name));

    private static bool IsPlayerAlias(string name) =>
        name.Length <= 32 && name.All(character => char.IsLetterOrDigit(character) || character == '_');

    private static bool IsReservedPlayerAlias(string name) =>
        IsStandardPlayerCommand(name) || Reserved.Contains(name) || KnownKeys.ContainsKey(name) || KnownNames.ContainsKey(name) ||
        name.ToUpperInvariant() is "PERSONALSTALL" or "摆摊" or "MONDROPS" or "爆率" or
            "RELOADMONDROPLIMITLIST" or "重读限爆" or "MENTORRECALL";

    internal static IReadOnlyList<PlayerCommandSetting> GetPlayerSettings(IEnumerable<string> customNames)
    {
        lock (ConfigurationLock)
        {
            var snapshot = File.Exists(ConfigFile) ? ReadSnapshot(File.ReadLines(ConfigFile), customNames) : _current;
            return snapshot.PlayerCommands.Values.ToArray();
        }
    }

    internal static void UpdatePlayerSetting(string name, string alias, ushort level, IEnumerable<string> customNames)
    {
        lock (ConfigurationLock)
        {
            if (!PlayerDefinitions.TryGetValue(name, out var setting) || !IsPlayerAlias(alias))
                throw new FormatException("玩家命令或别名无效。");
            SaveSetting("PlayerCommands", setting.Name, $"{alias},{level.ToString(CultureInfo.InvariantCulture)}", customNames);
        }
    }

    internal static bool ResolvePlayer(PlayerObject player, string name, out string command)
    {
        command = name;
        var snapshot = _current;
        if (snapshot.PlayerAliases.TryGetValue(name, out var row)) command = row.Name;
        else if (!snapshot.PlayerCommands.TryGetValue(StandardPlayerName(name), out row)) return true;

        if (player.Level >= row.MinimumRoleLevel) return true;
        player.ReceiveChat($"命令 @{name} 需要人物等级 {row.MinimumRoleLevel}。", ChatType.System);
        return false;
    }
}
