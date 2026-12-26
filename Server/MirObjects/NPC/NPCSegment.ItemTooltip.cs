using System.Drawing;
using System.Globalization;
using Server.MirEnvir;

namespace Server.MirObjects
{
    public partial class NPCSegment
    {
        private static bool ParseCustomTooltipAct(List<NPCActions> actions, string[] parts)
        {
            switch (parts[0].ToUpperInvariant())
            {
                case "SETCUSTOMITEMLINE":
                case "GETCUSTOMITEMVALUE":
                case "CLEARCUSTOMITEMVALUE":
                case "CHANGECUSTOMITEMVALUE":
                case "CHANGECUSTOMITEMABIL":
                case "CHANGECUSTOMITEMTEXT":
                case "CHANGECUSTOMITEMTEXTCOLOR":
                case "SETITEMTOPTEXT":
                case "SETSHOWITEMWINDOWEFFECTINDEX":
                    actions.Add(new NPCActions(ActionType.CustomItemTooltip, parts));
                    return true;
                default:
                    return false;
            }
        }

        private void RunCustomTooltipAct(PlayerObject player, List<string> args)
        {
            if (args.Count < 2) return;
            string command = args[0].ToUpperInvariant();
            UserItem item = ItemBoxSystem.GetItem(player, args[1], out bool equipped);
            if (item?.Info == null || item.UniqueID == 0 || item.Count != 1 ||
                !ItemBoxSystem.IsEquipment(item.Info.Type)) return;

            CustomItemTooltip data = ItemTooltipStore.Find(item) ?? CustomItemTooltip.Empty(item.ItemIndex);
            switch (command)
            {
                case "CHANGECUSTOMITEMTEXT":
                    data = data with { Notes = TooltipText(string.Join(" ", args.Skip(2)), 100) };
                    break;
                case "CHANGECUSTOMITEMTEXTCOLOR":
                    if (args.Count < 3 || NpcLayout.ParseColour(args[2]) is not Color noteColour) return;
                    data = data with { NotesColour = noteColour.ToArgb() };
                    break;
                case "SETITEMTOPTEXT":
                    data = data with { Top = TooltipText(string.Join(" ", args.Skip(2)), 48) };
                    break;
                case "SETSHOWITEMWINDOWEFFECTINDEX":
                    if (args.Count < 3 || !int.TryParse(args[2], out int effect) || effect < 0 || effect > 3) return;
                    int position = 0;
                    if (args.Count > 3 && (!int.TryParse(args[3], out position) || position < 0 ||
                        position >= CustomItemTooltip.MaxBackgrounds)) return;
                    int[] backgrounds = (int[])data.Background.Clone();
                    backgrounds[position] = effect;
                    data = data with { Background = backgrounds };
                    break;
                default:
                    if (args.Count < 3 || !int.TryParse(args[2], out int lineSlot)) return;
                    if (command == "CLEARCUSTOMITEMVALUE" && lineSlot == -1)
                    {
                        data = data with { Lines = new() };
                        break;
                    }

                    if (lineSlot < 0 || lineSlot >= CustomItemTooltip.MaxLines) return;
                    List<CustomEquipmentLine> lines = new(data.Lines);
                    CustomEquipmentLine line = lines.Find(l => l.Slot == lineSlot) ??
                        new CustomEquipmentLine(lineSlot, string.Empty, 0, 0, false, null);

                    if (command == "GETCUSTOMITEMVALUE")
                    {
                        if (args.Count < 4) return;
                        ScriptVars.Act(player, new List<string> { "=", args[3], line.Value.ToString(CultureInfo.InvariantCulture) }, Key);
                        return;
                    }

                    lines.RemoveAll(l => l.Slot == lineSlot);
                    if (command != "CLEARCUSTOMITEMVALUE")
                    {
                        line = UpdateTooltipLine(command, args, line);
                        if (line == null || (line.Binding.HasValue && line.EffectiveStat() == null)) return;
                        lines.Add(line);
                    }
                    data = data with { Lines = lines.OrderBy(l => l.Slot).ToList() };
                    break;
            }

            ItemTooltipStore.Set(player, item, data, equipped);
        }

        private static CustomEquipmentLine UpdateTooltipLine(string command, List<string> args, CustomEquipmentLine line)
        {
            if (command == "SETCUSTOMITEMLINE")
            {
                if (args.Count < 8 || !int.TryParse(args[3], out int value) ||
                    NpcLayout.ParseColour(args[4]) is not Color colour ||
                    (args[5] != "0" && args[5] != "1") || !ReadTooltipBinding(args[6], out Stat? binding))
                    return null;

                return line with { Name = TooltipText(string.Join(" ", args.Skip(7)), 16),
                    Value = Math.Clamp(value, -10000, 10000), Colour = colour.ToArgb(),
                    Percent = args[5] == "1", Binding = binding, UnboundCode = ReadUnboundCode(args[6]) };
            }

            if (args.Count < 5) return null;
            if (command == "CHANGECUSTOMITEMVALUE")
            {
                if (!int.TryParse(args[4], out int value)) return null;
                long changed = args[3] switch
                {
                    "+" => (long)line.Value + value,
                    "-" => (long)line.Value - value,
                    "=" => value,
                    _ => long.MinValue
                };
                return changed == long.MinValue ? null : line with { Value = (int)Math.Clamp(changed, -10000, 10000) };
            }

            return args[3] switch
            {
                "0" when NpcLayout.ParseColour(args[4]) is Color colour => line with { Colour = colour.ToArgb() },
                "1" when ReadTooltipBinding(args[4], out Stat? binding) =>
                    line with { Binding = binding, UnboundCode = ReadUnboundCode(args[4]) },
                "3" when args[4] == "0" || args[4] == "1" => line with { Percent = args[4] == "1" },
                "4" => line with { Name = TooltipText(string.Join(" ", args.Skip(4)), 16) },
                _ => null
            };
        }

        private static string TooltipText(string text, int limit)
        {
            string result = string.Concat(text.Trim().Trim('"').Where(c => !char.IsControl(c)));
            return result.Length <= limit ? result : result[..limit];
        }

        private static byte ReadUnboundCode(string token) =>
            int.TryParse(token, out int code) && code is >= 8 and <= 17 ? (byte)code : (byte)0;

        private static bool ReadTooltipBinding(string text, out Stat? stat)
        {
            stat = null;
            if (text == "0" || text.Equals("None", StringComparison.OrdinalIgnoreCase)) return true;

            if (int.TryParse(text, out int gomValue))
            {
                stat = gomValue switch
                {
                    1 => Stat.MaxAC,
                    2 => Stat.MaxMAC,
                    3 => Stat.MaxDC,
                    4 => Stat.MaxMC,
                    5 => Stat.MaxSC,
                    6 => Stat.HP,
                    7 => Stat.MP,
                    _ => null
                };
                return gomValue >= 1 && gomValue <= 17;
            }

            if (!NewStatInfo.TryParse(text, out Stat value) || value is Stat.Hero or Stat.SkillGainMultiplier) return false;
            stat = value;
            return true;
        }
    }
}
