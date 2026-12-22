using System.Globalization;
using Server.MirEnvir;

namespace Server.MirObjects;

public partial class NPCSegment
{
    private bool ParseExternalData(List<NPCActions> acts, string[] parts, string line)
    {
        string command = parts[0].ToUpperInvariant();
        bool? valid = command switch
        {
            "HTTPGET" => parts.Length is >= 2 and <= 4,
            "HTTPGETEX" => parts.Length == 4,
            "HTTPPOST" => parts.Length >= 4,
            "HTTPPOSTEX" => parts.Length >= 6,
            "PARSEJSONTOSTR" => parts.Length >= 2,
            "READEXCEL" => parts.Length >= 3,
            _ => null
        };
        if (!valid.HasValue) return false;
        if (valid.Value)
        {
            string callback = command switch
            {
                "HTTPGETEX" => parts[2],
                "HTTPGET" when parts.Length == 4 => parts[2],
                "HTTPPOSTEX" => parts[^2],
                _ => null
            };
            if (callback != null)
            {
                if (!ScriptExternalData.IsCallbackLabel(callback))
                {
                    MessageQueue.Enqueue($"外部数据：页面 {Key} 的 {command} 需要使用字面回调页名。");
                    return true;
                }
                Page.ExternalCallbacks.Add("[" + callback + "]");
            }
            acts.Add(new NPCActions(ActionType.ScriptExternalData, parts));
        }
        else MessageQueue.Enqueue($"外部数据：页面 {Key} 的 {command} 参数数量不正确。");
        return true;
    }

    private void RunExternalData(PlayerObject player, List<string> parts)
    {
        string command = parts[0].ToUpperInvariant();
        bool success = command switch
        {
            "HTTPGET" => ScriptExternalData.StartRequest(player, parts[1].Trim('"'), null, null,
                parts.Count == 4 ? parts[2] : "", parts.Count >= 3 ? parts[^1] : ""),
            "HTTPGETEX" => ScriptExternalData.StartRequest(player, parts[1].Trim('"'), null, null, parts[2], parts[3]),
            "HTTPPOST" => PostExternalData(player, parts, false),
            "HTTPPOSTEX" => PostExternalData(player, parts, true),
            "PARSEJSONTOSTR" => ParseExternalJson(player, parts),
            "READEXCEL" => int.TryParse(parts[^1], NumberStyles.None, CultureInfo.InvariantCulture, out int row) &&
                ScriptExternalData.ReadTable(player, string.Join(' ', parts.Skip(1).SkipLast(1)).Trim('"'), row),
            _ => false
        };
        if (!success) MessageQueue.Enqueue($"外部数据：页面 {Key} 的 {command} 执行失败。");
    }

    private static bool PostExternalData(PlayerObject player, List<string> parts, bool extended)
    {
        string format = extended ? parts[^3] : parts[2];
        string mediaType = format.ToLowerInvariant() switch
        {
            "0" or "text" => "text/plain",
            "1" or "json" => "application/json",
            "form" => "application/x-www-form-urlencoded",
            _ => null
        };
        if (mediaType == null) return false;
        string body = extended
            ? string.Join(' ', parts.Skip(2).SkipLast(3))
            : string.Join(' ', parts.Skip(3));
        return ScriptExternalData.StartRequest(player, parts[1].Trim('"'), ExternalValue(player, body), mediaType,
            extended ? parts[^2] : "", extended ? parts[^1] : "");
    }

    private static bool ParseExternalJson(PlayerObject player, List<string> parts)
    {
        string input = parts[1];
        if (input.StartsWith('{') || input.StartsWith('['))
        {
            int last = parts.FindLastIndex(value => value.EndsWith('}') || value.EndsWith(']'));
            if (last < 1) return false;
            input = string.Join(' ', parts.Skip(1).Take(last));
            return ScriptExternalData.ParseJson(player, input, parts.Skip(last + 1).ToArray());
        }
        return ScriptExternalData.ParseJson(player, ExternalValue(player, input), parts.Skip(2).ToArray());
    }

    private static string ExternalValue(PlayerObject player, string input)
    {
        return ScriptExternalData.TryLegacyValue(player, input, out string value) ? value : ScriptVars.ResolveValue(player, input);
    }
}
