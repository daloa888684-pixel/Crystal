using System.Text.RegularExpressions;
using Server.MirEnvir;

namespace Server.MirObjects
{
    /// <summary>
    /// 996/GOM 风格的持久变量命令（见 ScriptVars.cs）。
    /// 只接管被配置成持久变量的字母（默认 U/T/G/A）和 HUMAN/GLOBAL 命名变量，其余写法照旧走原版代码。
    /// </summary>
    public partial class NPCSegment
    {
        private static readonly Regex ScriptVarQuote = new Regex("\"([^\"]*)\"");

        private static string QuotedOr(string line, string fallback)
        {
            Match m = ScriptVarQuote.Match(line);
            return m.Success ? "\"" + m.Groups[1].Value + "\"" : fallback;
        }

        /// <summary>#IF 里的变量检查。认出来就加进 CheckList 并返回 true。</summary>
        private bool ParseScriptVarCheck(string[] parts, string line)
        {
            if (!ScriptVars.Enabled) return false;

            string cmd = parts[0].ToUpper();
            string op = null, spec = null, value = null;

            switch (cmd)
            {
                case "EQUAL":
                case "LARGE":
                case "SMALL":
                    //EQUAL U1 5   LARGE G1 100   SMALL U1 3
                    if (parts.Length < 3 || !ScriptVars.TryParseVar(parts[1], out _)) return false;
                    op = cmd == "EQUAL" ? "=" : cmd == "LARGE" ? ">" : "<";
                    spec = parts[1];
                    value = QuotedOr(line, parts[2]);
                    break;

                case "CHKVAR":
                case "CHECKVAR":
                    //CHKVAR U1 >= 5      CHKVAR HUMAN 杀怪数 > 10      CHKVAR GLOBAL 活动开关 = 1
                    if (parts.Length >= 5 && ScriptVars.TryParseScope(parts[1], out _))
                    {
                        spec = parts[1].ToUpper() + " " + parts[2];
                        op = parts[3];
                        value = QuotedOr(line, parts[4]);
                    }
                    else if (parts.Length >= 4 && ScriptVars.TryParseVar(parts[1], out _))
                    {
                        spec = parts[1];
                        op = parts[2];
                        value = QuotedOr(line, parts[3]);
                    }
                    else
                    {
                        MessageQueue.Enqueue(string.Format("脚本变量：看不懂的写法 \"{0}\"", line));
                        return true;
                    }

                    if (!ScriptVars.IsCompareOp(op))
                    {
                        MessageQueue.Enqueue(string.Format("脚本变量：比较符 {0} 不对，只能用 = != > < >= <=（{1}）", op, line));
                        return true;
                    }
                    break;

                default:
                    return false;
            }

            CheckList.Add(new NPCChecks(CheckType.ScriptVar, op, spec, value));
            return true;
        }

        /// <summary>#ACT/#ELSEACT 里的变量命令。认出来就加进 acts 并返回 true。</summary>
        private bool ParseScriptVarAct(List<NPCActions> acts, string[] parts, string line)
        {
            if (!ScriptVars.Enabled) return false;

            string cmd = parts[0].ToUpper();

            switch (cmd)
            {
                case "MOV":
                    //MOV U1 100   MOV T1 "一段 文字"   MOV A1 <$USERNAME>   MOV U2 U1
                    if (parts.Length < 3 || !ScriptVars.TryParseVar(parts[1], out _)) return false;
                    acts.Add(new NPCActions(ActionType.ScriptVar, "=", parts[1], QuotedOr(line, parts[2])));
                    return true;

                case "INC":
                case "DEC":
                    //INC U1 / INC U1 5 / DEC G1 2（字符串变量 INC 是在后面接文字）
                    if (parts.Length < 2 || !ScriptVars.TryParseVar(parts[1], out _)) return false;
                    acts.Add(new NPCActions(ActionType.ScriptVar, cmd == "INC" ? "+" : "-", parts[1], parts.Length >= 3 ? QuotedOr(line, parts[2]) : "1"));
                    return true;

                case "CALC":
                    //CALC U1 + 5（原版写法，U1 = U1 + 5）
                    if (parts.Length < 4 || !ScriptVars.TryParseVar(parts[1], out _)) return false;
                    if (!IsCalcOp(parts[2]))
                    {
                        MessageQueue.Enqueue(string.Format("脚本变量：运算符 {0} 不对，只能用 + - * / % =（{1}）", parts[2], line));
                        return true;
                    }
                    acts.Add(new NPCActions(ActionType.ScriptVar, parts[2], parts[1], QuotedOr(line, parts[3])));
                    return true;

                case "VAR":
                    //VAR Integer HUMAN 杀怪数 [默认值]   VAR String GLOBAL 城主名
                    {
                        if (parts.Length < 4 || !ScriptVars.TryParseScope(parts[2], out _))
                        {
                            MessageQueue.Enqueue(string.Format("脚本变量：VAR 写法是 VAR Integer|String HUMAN|GLOBAL 名字（{0}）", line));
                            return true;
                        }
                        string type = parts[1].ToUpper();
                        bool isString = type == "STRING" || type == "STR" || type == "字符串";
                        acts.Add(new NPCActions(ActionType.ScriptVar, isString ? "DECLARE:STR" : "DECLARE:INT",
                            parts[2].ToUpper() + " " + parts[3], parts.Length >= 5 ? QuotedOr(line, parts[4]) : string.Empty));
                        return true;
                    }

                case "CALCVAR":
                    //CALCVAR HUMAN 杀怪数 + 1   CALCVAR GLOBAL 城主名 = <$USERNAME>
                    if (parts.Length < 5 || !ScriptVars.TryParseScope(parts[1], out _) || !IsCalcOp(parts[3]))
                    {
                        MessageQueue.Enqueue(string.Format("脚本变量：CALCVAR 写法是 CALCVAR HUMAN|GLOBAL 名字 运算符 值（{0}）", line));
                        return true;
                    }
                    acts.Add(new NPCActions(ActionType.ScriptVar, parts[3], parts[1].ToUpper() + " " + parts[2], QuotedOr(line, parts[4])));
                    return true;

                case "SAVEVAR":
                case "LOADVAR":
                    //GOM 要手动存/读，这里变量改了就自动存，留着这两句不报错
                    return parts.Length >= 2 && ScriptVars.TryParseScope(parts[1], out _);
            }

            return false;
        }

        private static bool IsCalcOp(string op)
        {
            switch (op)
            {
                case "+": case "-": case "*": case "/": case "%": case "=":
                    return true;
            }
            return false;
        }
    }
}
