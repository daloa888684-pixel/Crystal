using System.Globalization;
using System.Text.RegularExpressions;
using Server.MirEnvir;

namespace Server.MirObjects
{
    public partial class NPCSegment
    {
        internal static List<string> FlowCallTokens(string line) => ScriptLangTokens(line);

        internal string ReplaceFlowLink(PlayerObject player, string link) =>
            Regex.Replace(link, @"<\$[^>]+>", m => ReplaceValue(player, m.Value));

        private bool ParseFlowFiles(string line, List<NPCActions> actions)
        {
            string[] fields = ParseArguments(ScriptLangTokens(line).ToArray());
            if (fields.Length == 0) return false;
            string command = fields[0].TrimStart('#').ToUpperInvariant();
            int minimum = command switch
            {
                "RANDOMEX" => -3,
                "FILEEXISTS" => -2,
                "CREATEFILE" or "FORCEDIRECTORIES" or "CALLEX" => 2,
                "COPYFILE" => 3,
                "GETRANDOMNUMBERS" or "GETRANDOMTEXTS" => 5,
                "RETURN" => 1,
                _ => 0,
            };
            if (minimum == 0) return false;
            fields[0] = command;
            bool check = actions == null;
            if (check != (minimum < 0) || fields.Length < Math.Abs(minimum))
            {
                GomWarn($"流程脚本参数或用法无效：{line}（{Key}）");
                if (check) CheckList.Add(new NPCChecks(CheckType.GomFlowFiles, "INVALID"));
                return true;
            }
            if (command == "CALLEX" && (fields.Length > 3 ||
                (fields.Length == 3 && fields[1].IndexOfAny(new[] { '$', '%', '<', '>' }) >= 0)))
            {
                GomWarn($"CALLEX 外部文件必须写固定的 Envir 文本路径（{Key}）");
                return true;
            }
            if (check) CheckList.Add(new NPCChecks(CheckType.GomFlowFiles, fields));
            else actions.Add(new NPCActions(ActionType.GomFlowFiles, fields));
            return true;
        }

        private string FlowParam(PlayerObject player, string input) =>
            SLValue(player, ReplaceValue(player, input)).Trim().Trim('"');

        private bool RunFlowFileCheck(PlayerObject player, IList<string> p)
        {
            switch (p[0])
            {
                case "RANDOMEX":
                    return long.TryParse(FlowParam(player, p[1]), out long part) &&
                        long.TryParse(FlowParam(player, p[2]), out long whole) &&
                        part > 0 && whole > 0 && (part >= whole || Random.Shared.NextInt64(whole) < part);
                case "FILEEXISTS":
                    return FlowPath(player, p[1], false, out string path) && File.Exists(path);
                default:
                    return false;
            }
        }

        private bool RunFlowFileAct(PlayerObject player, IList<string> p)
        {
            switch (p[0])
            {
                case "RETURN":
                    return player != null && NPCScript.ReturnFlowValue(player, FlowParam(player, string.Join(" ", p.Skip(1))));
                case "CALLEX":
                    if (player == null) return false;
                    string location = null;
                    if (p.Count > 2 && (!FlowPath(player, p[1], false, out location) ||
                        !string.Equals(Path.GetExtension(location), ".txt", StringComparison.OrdinalIgnoreCase))) return false;
                    if (NPCScript.TryFlowTarget(p[^1], false, out var call))
                        InvokeFlowSubpage(player, call, location);
                    return false;
                case "GETRANDOMNUMBERS":
                    if (!int.TryParse(FlowParam(player, p[1]), NumberStyles.Integer, CultureInfo.InvariantCulture, out int min) ||
                        !int.TryParse(FlowParam(player, p[2]), NumberStyles.Integer, CultureInfo.InvariantCulture, out int max) || min > max)
                        return false;
                    var numbers = GomFlowFiles.Draw((long)max - min + 1, GomFlowFiles.ParseCount(FlowParam(player, p[3])))
                        .Select(n => (n + min).ToString(CultureInfo.InvariantCulture)).ToArray();
                    WriteFlowDraw(player, p[4], p.Count > 5 ? p[5] : null, numbers, false);
                    return false;
                case "GETRANDOMTEXTS":
                    if (!FlowPath(player, p[1], false, out string source)) return false;
                    var lines = GomTextFiles.ReadLines(source, out string readError);
                    if (lines == null) { GomWarn(readError); return false; }
                    var texts = lines.Where(line => !string.IsNullOrWhiteSpace(line)).Distinct(StringComparer.Ordinal).ToArray();
                    var draw = GomFlowFiles.Draw(texts.Length, GomFlowFiles.ParseCount(FlowParam(player, p[2])))
                        .Select(index => texts[(int)index]).ToArray();
                    WriteFlowDraw(player, p[3], p[4], draw, true);
                    return false;
            }

            bool directory = p[0] == "FORCEDIRECTORIES";
            if (!FlowPath(player, p[1], directory, out string path)) return false;
            try
            {
                switch (p[0])
                {
                    case "CREATEFILE":
                        GomFlowFiles.CreateText(path);
                        break;
                    case "FORCEDIRECTORIES":
                        Directory.CreateDirectory(path);
                        break;
                    case "COPYFILE":
                        if (FlowPath(player, p[2], false, out string destination))
                            GomFlowFiles.CopyText(path, destination, p.Count > 3 && FlowParam(player, p[3]) == "1");
                        break;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                GomWarn($"{p[0]}：{ex.Message}");
            }
            return false;
        }

        private bool FlowPath(PlayerObject player, string raw, bool isDirectory, out string path)
        {
            if (GomFlowFiles.TryPath(FlowParam(player, raw), isDirectory, out path, out string error)) return true;
            GomWarn($"脚本路径被拒绝：{error}");
            return false;
        }

        private void InvokeFlowSubpage(PlayerObject player, NPCScript.FlowTarget call, string external)
        {
            ScriptVars.VarRef result = default;
            if (call.Result.Length > 0 && !NPCScript.TryFlowVariable(player, call.Result, out result))
            {
                GomWarn($"CALLEX 无效的返回变量：{call.Result}");
                return;
            }
            var script = NPCScript.Get(player.NPCScriptID);
            if (script == null) return;
            var evaluated = call with { Args = call.Args.Select(x => FlowParam(player, x)).ToArray() };
            string value = script.RunFlowSubpage(player, evaluated, external ?? NPCScript.CurrentFlowFile(player));
            if (result.Key != null && value != null &&
                (result.IsString || long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _)))
                ScriptVars.SetString(player, result, value);
        }

        private static void WriteFlowDraw(PlayerObject player, string start, string countSlot, IReadOnlyList<string> values, bool text)
        {
            if (!NPCScript.TryFlowVariable(player, start, out var slot) || slot.IsString != text ||
                slot.Key.Length < 2 || !int.TryParse(slot.Key.AsSpan(1), out int number)) return;
            int written = 0;
            foreach (string value in values)
            {
                if (!ScriptVars.TryParseVar($"{slot.Key[0]}{number + written}", out var access) || access.IsString != text) break;
                ScriptVars.SetString(player, access, value);
                written++;
            }
            if (countSlot != null && NPCScript.TryFlowVariable(player, countSlot, out var result) && !result.IsString)
                ScriptVars.SetInt(player, result, written);
        }
    }
}
