using System.Drawing;
using System.Globalization;
using Server.MirEnvir;

namespace Server.MirObjects
{
    public partial class NPCSegment
    {
        private bool ParseCustomTooltipCheck(string[] parts)
        {
            if (!parts[0].Equals("CHECKCUSTOMITEMVALUE", StringComparison.OrdinalIgnoreCase)) return false;
            if (parts.Length is < 5 or > 6 ||
                !CustomTooltipPosition(parts[1]) && !IsCustomTooltipPositionVariable(parts[1]) ||
                !TryCustomTooltipComparison(parts, out _, out _))
            {
                ScriptPoint.Reject("CHECKCUSTOMITEMVALUE 要写 ET 装备位置、自定义行 0–9、比较符 < = >、整数 [0]；只支持首个值");
            }
            CheckList.Add(new NPCChecks(CheckType.CustomTooltipValue, parts));
            return true;
        }

        private static bool CustomTooltipPosition(string text) =>
            int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int position) && position is >= -1 and <= 18;

        private static bool IsCustomTooltipPositionVariable(string text) =>
            IsEtTemporaryVar(text) || ScriptVars.TryParseVar(text, out _) ||
            text.StartsWith("<$STR(", StringComparison.OrdinalIgnoreCase) && text.EndsWith(")>", StringComparison.Ordinal);

        private static bool TryCustomTooltipComparison(IList<string> parts, out int line, out int threshold)
        {
            line = threshold = 0;
            return parts.Count is 5 or 6 &&
                (parts.Count == 5 || parts[5] == "0") &&
                parts[3] is "<" or "=" or ">" &&
                int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out line) &&
                line < CustomItemTooltip.MaxLines &&
                int.TryParse(parts[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out threshold);
        }

        // 空位置、未设置的行和无效参数都没有可比较的值，不能执行任一分支。
        private static bool? CheckCustomTooltipValue(PlayerObject player, IList<string> parts)
        {
            if (!TryCustomTooltipComparison(parts, out int row, out int threshold)) return null;
            string position = EtHumanValue(player, parts[1]);
            if (!CustomTooltipPosition(position))
            {
                ScriptPoint.Reject("CHECKCUSTOMITEMVALUE 的装备位置没有取到 -1 或 0–18");
                return null;
            }
            string slot = EtElementSlot(player, position);
            if (slot == null) return null;
            UserItem item = ItemBoxSystem.GetItem(player, slot, out _);
            if (item?.Info == null || item.Count != 1 || !ItemBoxSystem.IsEquipment(item.Info.Type)) return null;
            CustomEquipmentLine line = ItemTooltipStore.Find(item)?.Lines.Find(value => value.Slot == row);
            return line == null ? null : GomCompare(parts[3], line.Value, threshold);
        }

        private static bool ParseCustomTooltipAct(List<NPCActions> actions, string[] parts)
        {
            switch (parts[0].ToUpperInvariant())
            {
                case "GETHUMCUSTOMITEMVALUE":
                    return ParseEquippedTooltipTotal(actions, parts);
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

        private static bool ParseEquippedTooltipTotal(List<NPCActions> actions, string[] parts)
        {
            int next = 3;
            string fixedTarget = ScriptLangTarget(parts, ref next);
            string percentTarget = ScriptLangTarget(parts, ref next);
            if (parts.Length < 5 || !TryTooltipTotalSelector(parts[1], parts[2], out _, out _, out _) ||
                fixedTarget == null || percentTarget == null || next != parts.Length ||
                string.Equals(fixedTarget, percentTarget, StringComparison.OrdinalIgnoreCase))
            {
                ScriptPoint.Reject("GETHUMCUSTOMITEMVALUE 要写属性行 -1 或 0–9、绑定号 0–17，以及两个不同的输出变量");
                return true;
            }

            actions.Add(new NPCActions(ActionType.CustomItemTooltip, "GETHUMCUSTOMITEMVALUE", parts[1], parts[2],
                fixedTarget, percentTarget));
            return true;
        }

        private static bool TryTooltipTotalSelector(string rowToken, string bindingToken, out int row,
            out Stat? binding, out byte unbound)
        {
            row = -2;
            binding = null;
            unbound = 0;
            if (!int.TryParse(rowToken, NumberStyles.Integer, CultureInfo.InvariantCulture, out row) ||
                row < -1 || row >= CustomItemTooltip.MaxLines ||
                !int.TryParse(bindingToken, NumberStyles.None, CultureInfo.InvariantCulture, out int code) || code > 17)
                return false;

            unbound = ReadUnboundCode(bindingToken);
            return ReadTooltipBinding(code.ToString(CultureInfo.InvariantCulture), out binding);
        }

        private void ReadEquippedTooltipTotal(PlayerObject player, IList<string> args)
        {
            if (args.Count != 5 || !TryTooltipTotalSelector(args[1], args[2], out int row, out Stat? binding, out byte unbound) ||
                !SLTarget(player, args[3], out var fixedTarget) || fixedTarget.IsString ||
                !SLTarget(player, args[4], out var percentTarget) || percentTarget.IsString ||
                fixedTarget.Scope == percentTarget.Scope &&
                string.Equals(fixedTarget.Key, percentTarget.Key, StringComparison.OrdinalIgnoreCase))
            {
                ScriptPoint.Reject("GETHUMCUSTOMITEMVALUE 只能写进两个不同的数字变量");
                return;
            }

            long fixedTotal = 0, percentTotal = 0;
            for (int position = 0; position < player.Info.Equipment.Length; position++)
            {
                if (BagSlotTable.IsBagIndex(position)) continue;
                var tooltip = ItemTooltipStore.Find(player.Info.Equipment[position]);
                if (tooltip == null) continue;

                foreach (var line in tooltip.Lines)
                {
                    if ((row >= 0 && row != line.Slot) || line.Binding != binding ||
                        (binding == null && line.UnboundCode != unbound)) continue;
                    if (line.Percent) percentTotal += line.Value;
                    else fixedTotal += line.Value;
                }
            }
            SetEtQueryNumber(player, args[3], fixedTotal);
            SetEtQueryNumber(player, args[4], percentTotal);
        }

        private void RunCustomTooltipAct(PlayerObject player, List<string> args)
        {
            if (args.Count < 2) return;
            string command = args[0].ToUpperInvariant();
            if (command == "GETHUMCUSTOMITEMVALUE")
            {
                ReadEquippedTooltipTotal(player, args);
                return;
            }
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
