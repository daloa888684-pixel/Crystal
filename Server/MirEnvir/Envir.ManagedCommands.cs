namespace Server.MirEnvir;

public sealed record ManagedGameCommand(string Key, string Name, int MinimumLevel, bool PreservesLegacyAccess, IReadOnlyList<string> EffectiveNames);

public partial class Envir
{
    public IReadOnlyList<ManagedGameCommand> GetConfiguredGameCommands() =>
        GmCommandConfig.GetConfigured(CustomCommands.ToArray());

    public void UpdateGameCommand(string key, string name, int minimumLevel) =>
        GmCommandConfig.Update(key, name, minimumLevel, CustomCommands.ToArray());

    public IReadOnlyList<PlayerCommandSetting> GetPlayerCommandSettings() =>
        GmCommandConfig.GetPlayerSettings(CustomCommands.ToArray());

    public void UpdatePlayerCommand(string name, string alias, ushort level) =>
        GmCommandConfig.UpdatePlayerSetting(name, alias, level, CustomCommands.ToArray());
}
