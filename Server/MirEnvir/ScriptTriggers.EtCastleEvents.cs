using System.Globalization;
using Server.MirObjects;

namespace Server.MirEnvir;

public static partial class ScriptTriggers
{
    internal static bool IsEtCastleEventPage(string name) =>
        name.StartsWith("GetCastle", StringComparison.OrdinalIgnoreCase) &&
        int.TryParse(name.AsSpan("GetCastle".Length), NumberStyles.None, CultureInfo.InvariantCulture, out _);

    internal static void EtCastleEvent(ConquestObject castle, string page, int? remainingMinutes = null)
    {
        var pages = GomKeys(page, page);
        int index = Envir.Conquests.IndexOf(castle);
        if (page == "BattleCastle" && index >= 0)
        {
            string perCastle = $"GetCastle{index.ToString(CultureInfo.InvariantCulture)}";
            if (GomKeys(perCastle, perCastle) is { } indexed)
                pages = pages == null ? indexed : pages.Concat(indexed).ToArray();
        }
        if (pages == null) return;

        var guild = castle.Guild;
        string chief = guild?.Ranks.FirstOrDefault()?.Members.FirstOrDefault()?.Name ?? string.Empty;
        var online = Envir.Players.Where(player => player.Node != null);
        var actor = online.FirstOrDefault(player => player.Name == chief)
            ?? online.FirstOrDefault(castle.ContainsScriptWarArea)
            ?? online.FirstOrDefault();
        if (actor == null) return;

        Enqueue(actor, pages, new Dictionary<string, string>
        {
            ["CASTLENAME"] = castle.Info.Name,
            ["GUILDNAME"] = guild?.Name ?? string.Empty,
            ["S0"] = castle.Info.Name,
            ["S1"] = chief,
            ["S2"] = guild?.Name ?? string.Empty,
            ["N0"] = (remainingMinutes ?? guild?.Info.Membercount ?? 0).ToString(CultureInfo.InvariantCulture)
        });
    }
}
