using System.Globalization;
using Server.MirEnvir;

namespace Server.MirObjects;

/// <summary>定时页没有玩家。时间、全局变量、在线人数这些和谁点的没关系，照样要换成内容。</summary>
public partial class NPCSegment
{
    private static List<string> WorldParams(IEnumerable<string> written) => written.Select(WorldText).ToList();

    /// <summary>要有玩家才知道的标记原样留着，交给后面按人发送的命令去换。</summary>
    private static string WorldText(string text)
    {
        if (!text.Contains("<$", StringComparison.Ordinal)) return text;
        text = ReplaceClassicGomConst(text);
        text = ScriptVars.ReplaceTokens(null, text);
        text = BossTimer.ReplaceTokens(text);
        text = ScriptLang.ReplaceTokens(text);
        return ClassicGomToken.Replace(text, match => match.Groups[1].Value.ToUpperInvariant() switch
        {
            "DATE" => Envir.Now.ToShortDateString(),
            "USERCOUNT" => Envir.PlayerCount.ToString(CultureInfo.InvariantCulture),
            var name when ClassicGomWorldTokens.Contains(name) && ClassicGomTokens.TryGetValue(name, out var read) => read(null, 0) ?? match.Value,
            "YEAR" or "MONTH" or "DAY" or "MINUTE" or "SERVERNAME" => GomScriptValues.ReplaceTokens(null, match.Value),
            _ => match.Value
        });
    }
}
