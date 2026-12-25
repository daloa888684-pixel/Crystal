using System.Globalization;
using Server.MirEnvir;

namespace Server.MirObjects;

public partial class NPCSegment
{
    private void ParseEtGiveAction(List<NPCActions> actions, string command, string line)
    {
        string[] fields;
        if (command == "ETGIVEEXA")
        {
            fields = line.TrimStart()[command.Length..].Trim().Split('|', StringSplitOptions.TrimEntries)
                .Select(value => value.Trim('"')).ToArray();
        }
        else
        {
            var values = InstanceItemFields.Matches(line).Skip(1)
                .Select(match => match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value).ToArray();
            if (values.Length is < 4 or > 7)
            {
                LogGiveOption($"{command} 的参数数量无效");
                return;
            }
            fields = [.. values.Take(4), values.Length > 4 ? values[4] : "", string.Join(' ', values.Skip(5)), "0"];
        }
        if (fields.Length != 7)
        {
            LogGiveOption($"{command} 需要七个用 | 分隔的字段");
            return;
        }

        actions.Add(new NPCActions(ActionType.ItemInstanceDetails, ParseArguments([command, .. fields])));
    }

    private void GiveEtItems(PlayerObject player, List<string> parameters)
    {
        if (parameters.Count != 8) return;
        string item = parameters[1];
        var info = Envir.GetItemInfo(item.Replace(" ", ""));
        if (info == null)
        {
            var matches = Envir.ItemInfoList.Where(candidate =>
                string.Equals(candidate.FriendlyName, item, StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
            if (matches.Length == 1) info = matches[0];
        }
        if (info == null || info.StackSize == 0 ||
            !ushort.TryParse(parameters[7], NumberStyles.None, CultureInfo.InvariantCulture, out ushort amount))
        {
            LogGiveOption("来源物品名称、数量或持久无效");
            return;
        }

        string type = parameters[2] switch
        {
            "2" => "2",
            "4" => "5",
            "1" or "3" => parameters[0] == "GIVEEX" ? parameters[2] : "",
            "5" => parameters[0] == "GIVEEX" ? "6" : "",
            "6" => parameters[0] == "GIVEEX" ? "7" : "",
            "7" => parameters[0] == "GIVEEX" ? "8" : "",
            "8" => parameters[0] == "GIVEEX" ? "9" : "",
            _ => ""
        };
        string who = parameters[5] is "" or "%s" ? player.Name : parameters[5];
        DateTime time = ScriptLang.UtcNow;
        if (parameters[6] is not ("" or "%s"))
        {
            if (!DateTime.TryParseExact(parameters[6], "yyyy-M-d H:m:s", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out DateTime local) || local.Year is < 2 or > 9998)
            {
                LogGiveOption("来源时间需要日期加时分秒");
                return;
            }
            time = ScriptLang.ToUtc(local);
        }
        var origin = CreateItemOrigin(type, parameters[3], parameters[4], who, time);
        if (origin == null)
        {
            LogGiveOption("来源类型、地图或人物字段无效");
            return;
        }

        ushort count = info.StackSize > 1 && amount > 0 ? amount : (ushort)1;
        GiveScriptItems(player, [item, count.ToString(CultureInfo.InvariantCulture)], origin,
            info.StackSize == 1 ? amount : (ushort)0, info);
    }
}
