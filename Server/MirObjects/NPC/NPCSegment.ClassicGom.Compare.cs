using System.Globalization;
using Server.MirEnvir;

namespace Server.MirObjects;

/// <summary>
/// 老 GOM 的 EQUAL、LARGE、SMALL（claude/gom-cmd4-bag）。左边是 U1、T1、HUMAN 名字这些持久变量的，还走引擎原来的代码；
/// 左边是 &lt;$BOXITEM[1].NAME&gt;、&lt;$STR(S1)&gt;、N1 这些的，原来整行扔掉，变成一直成立，这里接过来真的比。
/// 两边都是数字按数字比，不然按文字比（不分大小写）。EQUAL 后面只写一样 = 它是空的。
/// </summary>
public partial class NPCSegment
{
    private static void AddClassicGomCompare(Dictionary<string, ClassicGomCommand> table)
    {
        foreach (string name in new[] { "EQUAL", "LARGE", "SMALL" })
        {
            string usage = $"{name} <$LEVEL> 40，左边写变量或 <$…>";
            table[name] = new(usage, a =>
            {
                if (a.Count > 0 && ScriptVars.TryParseVar(a[0], out _) && a.Count > 1) return ClassicGomPassOn;
                int note = a.Count > 1 ? a.FindIndex(1, word => word.StartsWith(';')) : -1;
                if (note > 0) a.RemoveRange(note, a.Count - note);
                if (a.Count == 0 || a.Count == 1 && name != "EQUAL") return "少写了参数";
                return a.Count == 1 || a[0].Contains("<$") || a[0].Contains('%') || ClassicGomTempVar.IsMatch(a[0]) ? null : $"「{a[0]}」不是变量，这样比永远一个结果";
            }, World: true, FreeText: true, Check: call =>
            {
                string left = ClassicGomOperand(call, 0, call.Text(0));
                if (call.Count == 1) return left.Length == 0;
                string right = ClassicGomOperand(call, 1, call.TextFrom(1));
                bool numbers = ClassicGomValue(left, out decimal first) & ClassicGomValue(right, out decimal second);
                if (name == "EQUAL") return numbers ? first == second : left.Equals(right, StringComparison.OrdinalIgnoreCase);
                if (numbers) return name == "LARGE" ? first > second : first < second;
                call.Fail($"「{left}」和「{right}」要都是数字才能比大小");
                return false;
            });
        }
    }

    private static bool ClassicGomValue(string text, out decimal value) => decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value);

    /// <summary>一边的内容。N1、S1 这种临时变量没写过的，数字的算 0，文字的算空。</summary>
    private static string ClassicGomOperand(ClassicGomCall call, int index, string text)
    {
        text = text.Trim();
        if (text.Length >= 2 && text[0] == '"' && text[^1] == '"') text = text[1..^1];
        string raw = call.Name(index).Trim('"');
        var wrapped = GomStrWrap.Match(raw);
        string name = wrapped.Success ? wrapped.Groups[1].Value.Trim() : raw;
        if (call.Count > index + 1 && index > 0 || !ClassicGomTempVar.IsMatch(name)) return text;
        if (call.Player?.NPCVar.Find(pair => pair.Key.Equals(name, StringComparison.OrdinalIgnoreCase)).Value is { } stored) return stored;
        return ScriptVars.TryParseVar(name, out _) ? text : char.ToUpperInvariant(name[0]) is 'S' or 'T' or 'A' ? string.Empty : "0";
    }
}
