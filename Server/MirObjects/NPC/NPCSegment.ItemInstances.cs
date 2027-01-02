using System.Text.RegularExpressions;
using Server.MirEnvir;
using Restriction = ServerPackets.InstanceItemRestrictions;

namespace Server.MirObjects
{
    public partial class NPCSegment
    {
        private static readonly Regex InstanceItemFields = new(@"""([^""]*)""|([^\s""]+)", RegexOptions.Compiled);
        private bool ParseInstanceItemAct(List<NPCActions> actions, string line, string[] parts)
        {
            string command = parts[0].ToUpperInvariant();
            if (command is "GIVEEX" or "ETGIVEEX" or "ETGIVEEXA")
            {
                ParseEtGiveAction(actions, command, line);
                return true;
            }

            if (command is not ("SETITEMBIND" or "SETITEMSTATE" or "SETITEMFLAG" or
                "CHANGEITEMNAME" or "CHANGEITEMNAMECOLOR" or "GETITEMCREATEINFO" or
                "SETTHROWITEMLY" or "CHANGEMAKEITEMINFO")) return false;
            var tokens = InstanceItemFields.Matches(line).Select(match =>
                match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value).ToArray();
            tokens[0] = command;
            actions.Add(new NPCActions(ActionType.ItemInstanceDetails, ParseArguments(tokens)));
            return true;
        }

        private bool ParseInstanceItemCheck(string[] parts)
        {
            string command = parts[0].ToUpperInvariant();
            if (command is not ("CHECKITEMBIND" or "CHECKITEMSTATE" or "CHECKITEMFLAG" or "CHECKITEMNAMECOLOR"))
                return false;
            CheckList.Add(new NPCChecks(CheckType.ItemInstanceDetails, parts));
            return true;
        }

        private static UserItem FindInstanceItem(PlayerObject player, string slot)
        {
            if (slot == "-1" && ScriptTriggers.HasLinkedItemContext(player))
                return ScriptTriggers.GetLinkedItem(player);

            const string bag = "BAG:";
            if (!slot.StartsWith(bag, StringComparison.OrdinalIgnoreCase))
                return ItemBoxSystem.GetItem(player, slot, out _);
            return int.TryParse(slot.AsSpan(bag.Length), out int index) &&
                (uint)index < (uint)player.Info.Inventory.Length ? player.Info.Inventory[index] : null;
        }

        private static Restriction StateRestriction(string code) => code.ToUpperInvariant() switch
        {
            "0" or "DROP" or "丢弃" => Restriction.Drop,
            "1" or "TRADE" or "交易" => Restriction.Trade,
            "2" or "STORE" or "仓库" => Restriction.Store,
            "8" or "RECYCLE" or "回收" => Restriction.Recycle,
            _ => Restriction.None,
        };

        private static int FlagMask(string text) => int.TryParse(text, out int flag) &&
            flag is >= 1 and <= 16 ? 1 << (flag - 1) : 0;

        private static bool CheckInstanceItem(PlayerObject player, List<string> parameters)
        {
            if (parameters.Count < 2) return false;
            UserItem item = FindInstanceItem(player, parameters[1]);
            if (item == null) return false;
            ItemInstanceStore.Details details = ItemInstanceStore.Read(item);
            bool expected = parameters.Count < 4 || parameters[3] == "1";
            string argument = parameters.Count >= 3 ? parameters[2] : string.Empty;
            switch (parameters[0].ToUpperInvariant())
            {
                case "CHECKITEMBIND":
                    return (ItemInstanceStore.IsBound(details) || item.SoulBoundId != -1) == (argument != "0");
                case "CHECKITEMSTATE":
                    if (argument.Equals("KEEPONDEATH", StringComparison.OrdinalIgnoreCase))
                        return ((details.MailRules & EtMailRule.KeepOnDeath) != 0) == expected;
                    Restriction restriction = StateRestriction(argument);
                    return restriction != Restriction.None && ItemInstanceStore.Blocks(item, restriction) == expected;
                case "CHECKITEMFLAG":
                    int mask = FlagMask(argument);
                    return mask != 0 && ((details.Flags & mask) != 0) == expected;
                case "CHECKITEMNAMECOLOR":
                    if (argument == "0") return details.Color == 0;
                    return NpcLayout.ParseColour(argument)?.ToArgb() == details.Color;
                default:
                    return false;
            }
        }

        private void RunInstanceItemAction(PlayerObject player, List<string> parameters)
        {
            if (parameters.Count < 3) return;
            UserItem item = FindInstanceItem(player, parameters[1]);
            if (item == null) return;

            var details = ItemInstanceStore.Read(item);
            string command = parameters[0].ToUpperInvariant();
            string value = parameters[2];
            string extra = parameters.Count > 3 ? parameters[3] : "0";
            if (command == "GETITEMCREATEINFO")
            {
                var source = details.DropOrigin;
                SLSet(player, parameters[2], source?.SourceType ?? 0);
                if (parameters.Count > 3) SLSet(player, parameters[3], source?.ToString() ?? "");
                if (parameters.Count > 4) SLSet(player, parameters[4], source?.Player ?? "");
                if (parameters.Count > 5) SLSet(player, parameters[5], source?.Monster ?? "");
                if (parameters.Count > 6) SLSet(player, parameters[6], source?.Map ?? "");
                if (parameters.Count > 7) SLSet(player, parameters[7], source?.LocalTime ?? "");
                return;
            }

            switch (command)
            {
                case "SETITEMBIND" when value is "0" or "1":
                    if (ItemInstanceStore.BoundElsewhere(item, player)) return;
                    details = details with { BoundCharacter = value == "1" ? player.Info.Index : -1 };
                    break;
                case "SETITEMSTATE" when extra is "0" or "1":
                    Restriction restriction = StateRestriction(value);
                    if (restriction == Restriction.None) return;
                    details = details with
                    {
                        Restrictions = extra == "1" ? details.Restrictions | restriction : details.Restrictions & ~restriction
                    };
                    break;
                case "SETITEMFLAG" when extra is "0" or "1":
                    int mask = FlagMask(value);
                    if (mask == 0) return;
                    details = details with { Flags = (ushort)(extra == "1" ? details.Flags | mask : details.Flags & ~mask) };
                    break;
                case "CHANGEITEMNAME":
                    value = value.Trim();
                    if (value.Any(char.IsControl) || value.Length > 48) return;
                    details = details with { Name = value == "0" ? "" : value };
                    break;
                case "CHANGEITEMNAMECOLOR":
                    var color = NpcLayout.ParseColour(value);
                    if (!color.HasValue) return;
                    details = details with { Color = value == "0" ? 0 : color.Value.ToArgb() };
                    break;
                default:
                    return;
            }

            ItemInstanceStore.Set(item, details);
            player.Connection.SendItemInstanceDetails(item, force: true);
        }
    }
}
