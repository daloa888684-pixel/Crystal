using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Server.MirEnvir;

namespace Server.MirObjects;

/// <summary>只读玩家的公开称号、等级、转生和明确指定的个人数字，绝不把展开的文字再当脚本执行。</summary>
internal sealed class RankNameTemplate
{
    private readonly List<Func<PlayerObject, string>> _before = new(), _after = new();

    internal static void Parse(List<NPCActions> acts, string[] parts)
    {
        if (parts.Length != 2 || parts[1].Any(char.IsWhiteSpace))
        {
            ScriptPoint.Reject("SETRANKLEVELNAME 只填一段名字格式，例如 [王者]%s");
            return;
        }

        var format = new RankNameTemplate();
        var target = format._before;
        foreach (string part in Regex.Split(parts[1], @"(%[sS]|<\$[^<>]*>|[<>%$])"))
        {
            if (part.Length == 0) continue;
            switch (part.ToUpperInvariant())
            {
                case "%S":
                    if (target == format._after)
                    {
                        ScriptPoint.Reject("SETRANKLEVELNAME 只能放一个 %s 表示角色名");
                        return;
                    }
                    target = format._after;
                    break;
                case "<$LEVEL>":
                    target.Add(p => p.Level.ToString(CultureInfo.InvariantCulture));
                    break;
                case "<$KILLMONBURSTRATE>":
                    target.Add(p => GomAdminRates.GetRate(p, GomAdminRates.RateKind.Burst).ToString(CultureInfo.InvariantCulture));
                    break;
                case "<$RELEVEL>": case "<$REBIRTH>": case "<$REBORN>":
                    target.Add(p => p.RebirthLevel.ToString(CultureInfo.InvariantCulture));
                    break;
                case "<$TITLE>":
                    target.Add(p => p.ExtraTitleName.Replace("\r", "").Replace("\n", ""));
                    break;
                default:
                    if (part[0] is '<' or '>' or '$' or '%')
                    {
                        if (!Regex.IsMatch(part, @"^<\$STR\(U[0-9]{1,4}\)>$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase) ||
                            !ScriptVars.TryParseVar(part[6..^2], out var number) || number.Scope != ScriptVars.VarScope.Player || number.IsString)
                        {
                            ScriptPoint.Reject($"SETRANKLEVELNAME 不认识这个格式或个人数字变量不可用：{part}");
                            return;
                        }
                        target.Add(p => ScriptVars.GetString(p, number));
                        break;
                    }
                    string literal = part.Replace('\\', '\n');
                    target.Add(_ => literal);
                    break;
            }
        }
        if (target == format._before)
        {
            ScriptPoint.Reject("SETRANKLEVELNAME 缺少表示角色名的 %s");
            return;
        }
        acts.Add(new NPCActions(ActionType.SetRankLevelName)
        {
            RankTemplate = parts[1].Length == 2 ? null : format
        });
    }

    public RankNameFormat Render(PlayerObject player)
    {
        string Expand(List<Func<PlayerObject, string>> fields)
        {
            var text = new StringBuilder();
            foreach (var part in fields) text.Append(part(player));
            return text.ToString();
        }
        return RankNameFormat.Create(Expand(_before), Expand(_after));
    }
}

public partial class PlayerObject
{
    private RankNameTemplate _rankTemplate;
    private ushort _rankLevel;

    internal void SetRankName(RankNameTemplate template)
    {
        _rankTemplate = template;
        _rankLevel = Level;
        var update = GetExtraUpdate();
        Enqueue(update);
        Broadcast(update);
    }

    private RankNameFormat RankNameForDisplay(bool hideNames) =>
        hideNames || _rankTemplate == null ? default : _rankTemplate.Render(this);
}