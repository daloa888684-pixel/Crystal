using System.Globalization;

namespace Server.MirObjects;

public partial class NPCSegment
{
    private static bool TryEtDropCount(PlayerObject player, string value, out int count) =>
        int.TryParse(EtHumanValue(player, value), NumberStyles.None, CultureInfo.InvariantCulture, out count);

    private void AdjustEtDropCount(PlayerObject player, string operation, string value)
    {
        if (!TryEtDropCount(player, value, out int amount)) return;
        switch (operation)
        {
            case "=": player.EtDeathEquipmentProtection = amount; break;
            case ">": player.EtDeathEquipmentProtection = (int)Math.Min(int.MaxValue, (long)player.EtDeathEquipmentProtection + amount); break;
            case "<": player.EtDeathEquipmentProtection = Math.Max(0, player.EtDeathEquipmentProtection - amount); break;
        }
    }

    private void RunEtDropEquipped(PlayerObject player, string position, string output)
    {
        string destination = output.Trim().Trim('"');
        if (!(IsEtTemporaryVar(destination) && char.ToUpperInvariant(destination[0]) == 'S') &&
            !TryEtStringDestination(player, destination)) return;

        string value = EtHumanValue(player, position).Trim();
        int slot = value == "-1" ? -1 : GomSlot(player, value);
        SetEtHumanValue(player, destination, value == "-1" || slot >= 0 ? player.DropEtEquippedItem(slot) : string.Empty);
    }

    private static bool TryEtStringDestination(PlayerObject player, string token) =>
        IsPlayerScopeSpec(token) && SLVarRef(player, token, out var variable) && variable.IsString;
}
