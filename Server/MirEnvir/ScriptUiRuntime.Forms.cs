using System.Text.RegularExpressions;
using Server.MirObjects;
using S = ServerPackets;

namespace Server.MirEnvir;

internal static partial class ScriptUiRuntime
{
    private static readonly Regex FieldToken = new(@"<\$UIFIELD\((\d{1,5})\)>",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    internal static string ReplaceFormValues(PlayerObject player,string text)
    {
        if (player == null || string.IsNullOrEmpty(text) ||
            text.IndexOf("<$UIFIELD(",StringComparison.OrdinalIgnoreCase)<0 ||
            !Sessions.TryGetValue(player,out var state) || state.Submitted == null) return text;
        return FieldToken.Replace(text,match =>
            ushort.TryParse(match.Groups[1].Value,out ushort id) &&
            state.Submitted.TryGetValue(id,out string value) ? value : "");
    }

    private static bool CreateFormValue(PlayerObject player, Window window, ushort id, ScriptUiKind kind,
        List<string> args, IReadOnlyList<string> original, Func<string,string> render,out string value)
    {
        value = render(original[7]);
        switch (kind)
        {
            case ScriptUiForm.Item:
                ItemInfo item = Envir.Main.GetItemInfo(value);
                if (item == null) return false;
                value = item.Image.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + item.FriendlyName;
                return value.Length <= S.ScriptUiFrame.MaxText;
            case ScriptUiForm.Progress:
                return ReadProgress(player,args[7],args[8],out value);
            case ScriptUiForm.List:
                return value.Length <= S.ScriptUiFrame.MaxText && value.Split('|').Length <= 24;
            case ScriptUiForm.Input:
            case ScriptUiForm.Check:
                if (window.Fields.Count >= ScriptUiForm.MaxFields) return false;
                bool check = kind == ScriptUiForm.Check;
                if (!Number(player,args[7],check ? 0 : 1,check ? 1 : ScriptUiForm.MaxFieldLength,out int limit))
                    return false;
                string caption = render(original[8]);
                if (!check) caption = ScriptUiForm.CleanInput(caption);
                if (caption.Length > (check ? 80 : limit)) return false;
                window.Fields[id] = check ? 0 : limit;
                value = limit.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + caption;
                return true;
            default: return false;
        }
    }

    private static bool ReadProgress(PlayerObject player,string amount,string maximum,out string value)
    {
        value = "";
        if (!Number(player,maximum,1,100000000,out int limit) ||
            !Number(player,amount,0,limit,out int current)) return false;
        value = FormattableString.Invariant($"{current}/{limit}");
        return true;
    }

    private static bool TryCleanForm(Window window, IReadOnlyDictionary<ushort,string> values,
        out IReadOnlyDictionary<ushort,string> cleaned)
    {
        cleaned = null;
        if (window.Fields.Count == 0) return values == null || values.Count == 0;
        if (values == null || values.Count != window.Fields.Count) return false;

        var result = new Dictionary<ushort,string>(window.Fields.Count);
        foreach (var field in window.Fields)
        {
            if (!values.TryGetValue(field.Key, out string text) || text == null) return false;
            if (field.Value == 0)
            {
                if (text is not ("0" or "1")) return false;
            }
            else
            {
                text = ScriptUiForm.CleanInput(text);
                if (text.Length > field.Value) return false;
            }
            result.Add(field.Key, text);
        }
        cleaned = result;
        return true;
    }
}
