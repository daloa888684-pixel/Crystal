using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Server.MirEnvir;

namespace Server.MirObjects
{
    public partial class NPCScript
    {
        internal sealed record FlowTarget(string Key, string[] Args, string Result);
        private const string FlowFrameKey = "NPCFlowFrames";
        private static readonly Regex FlowValue = new(@"<\$(?:SCRIPT)?PARAM([1-9][0-9]?)>|<\$STR\(([NS]\$[^()<>]{1,64})\)>",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private sealed class FlowFrame
        {
            public string[] Args;
            public string External;
            public bool Returned;
            public string Value = string.Empty;
        }

        internal static bool TryFlowTarget(string input, bool link, out FlowTarget target)
        {
            target = null;
            input = (input ?? string.Empty).Trim();
            if (input.Length is < 2 or > 512) return false;
            if (input[0] == '[' && input[^1] == ']') input = input[1..^1];
            int split = input.IndexOf(link ? ',' : '(');
            string key = split < 0 ? input : input[..split];
            if (key.Length < 2 || key[0] != '@' || key.Skip(1).Any(c =>
                !(char.IsLetterOrDigit(c) || c is '_' or '-' or '@'))) return false;

            string result = string.Empty;
            var args = new List<string>();
            if (split >= 0)
            {
                if (!link && input[^1] != ')') return false;
                string content = link ? input[(split + 1)..] : input[(split + 1)..^1];
                var value = new StringBuilder();
                bool quoted = false, readingResult = false;
                foreach (char c in content)
                {
                    if (c == '"') { quoted = !quoted; continue; }
                    if (!quoted && c == '|' && !link)
                    {
                        if (readingResult) return false;
                        if (value.Length > 0 || args.Count > 0) args.Add(value.ToString().Trim());
                        value.Clear();
                        readingResult = true;
                        continue;
                    }
                    if (!quoted && c == ',')
                    {
                        if (readingResult) return false;
                        args.Add(value.ToString().Trim());
                        value.Clear();
                        continue;
                    }
                    if (char.IsControl(c) || value.Length >= 128 || args.Count >= 16) return false;
                    value.Append(c);
                }
                if (quoted) return false;
                if (readingResult)
                    result = value.ToString().Trim();
                else if (value.Length > 0 || args.Count > 0)
                    args.Add(value.ToString().Trim());
            }
            target = new FlowTarget("[" + key.ToUpperInvariant() + "]", args.ToArray(), result);
            return true;
        }

        internal static bool TryFlowVariable(PlayerObject player, string text, out ScriptVars.VarRef reference)
        {
            if (ScriptVars.TryParseVar(text, out reference)) return true;
            if (text.Length > 2 && text[1] == '$' && char.ToUpperInvariant(text[0]) is 'N' or 'S')
            {
                reference = ScriptVars.Named(player, ScriptVars.VarScope.Player, text[2..], char.ToUpperInvariant(text[0]) == 'S');
                return true;
            }
            return false;
        }

        private static Stack<FlowFrame> FlowFrames(PlayerObject player)
        {
            if (player.NPCData.TryGetValue(FlowFrameKey, out object existing) && existing is Stack<FlowFrame> frames)
                return frames;
            var created = new Stack<FlowFrame>();
            player.NPCData[FlowFrameKey] = created;
            return created;
        }

        internal static string ReplaceFlowTokens(PlayerObject player, string value)
        {
            if (player == null || !value.Contains("<$")) return value;
            return FlowValue.Replace(value, m =>
            {
                if (m.Groups[2].Success && string.Equals(m.Groups[2].Value.Trim(), "S$0", StringComparison.OrdinalIgnoreCase) &&
                    ScriptTriggers.TryGetArg(player, "S0", out string groupMember))
                    return groupMember;
                if (m.Groups[2].Success && string.Equals(m.Groups[2].Value.Trim(), "S$ET购买商品名称", StringComparison.OrdinalIgnoreCase) &&
                    ScriptTriggers.TryGetArg(player, "S$ET购买商品名称", out string shopItem))
                    return shopItem;
                if (m.Groups[2].Success && TryFlowVariable(player, m.Groups[2].Value, out var reference))
                    return ScriptVars.GetString(player, reference);
                if (m.Groups[1].Success && int.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int index) &&
                    player.NPCData.TryGetValue(FlowFrameKey, out object data) && data is Stack<FlowFrame> frames &&
                    frames.TryPeek(out FlowFrame frame) && index <= frame.Args.Length)
                    return frame.Args[index - 1];
                if (m.Groups[1].Success && ScriptTriggers.TryGetArg(player, "PARAM" + m.Groups[1].Value, out string param))
                    return param;
                return string.Empty;
            });
        }

        private static void WithFlowFrame(PlayerObject player, FlowFrame frame, Action run)
        {
            var frames = FlowFrames(player);
            if (frames.Count >= 16)
            {
                MessageQueue.Enqueue($"NPC 脚本调用超过 16 层：{player.Name}");
                return;
            }
            frames.Push(frame);
            try { run(); }
            finally
            {
                frames.Pop();
                if (frames.Count == 0) player.NPCData.Remove(FlowFrameKey);
            }
        }

        internal static bool ReturnFlowValue(PlayerObject player, string value)
        {
            if (player.NPCData.TryGetValue(FlowFrameKey, out object data) && data is Stack<FlowFrame> frames &&
                frames.TryPeek(out FlowFrame frame))
            {
                frame.Value = value;
                frame.Returned = true;
                return true;
            }
            return false;
        }

        /// <summary>现在这一页带进来的参数，CHECKSCRIPTPARAM 用（claude/gom-cmd3-values）。</summary>
        internal static IReadOnlyList<string> CurrentFlowArguments(PlayerObject player) =>
            player.NPCData.TryGetValue(FlowFrameKey, out object data) && data is Stack<FlowFrame> frames &&
            frames.TryPeek(out FlowFrame frame) ? frame.Args : [];

        internal static string CurrentFlowFile(PlayerObject player) =>
            player.NPCData.TryGetValue(FlowFrameKey, out object data) && data is Stack<FlowFrame> frames &&
            frames.TryPeek(out FlowFrame frame) ? frame.External : null;

        internal bool HasFlowPage(string key) => NPCPages.Any(p =>
            p.SegmentList.Count > 0 && string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase));

        internal string RunFlowSubpage(PlayerObject player, FlowTarget target, string external = null)
        {
            NPCPage page;
            if (external != null)
            {
                page = null;
                var lines = GomTextFiles.ReadLines(external, out string error);
                if (lines != null)
                {
                    GomFlowFiles.ExpandDefinitions(lines);
                    page = ParsePage(new ScriptLines(external, lines), target.Key, literalKey: true);
                }
                if (error != null) MessageQueue.Enqueue($"CALLEX：{error}");
            }
            else
            {
                page = NPCPages.FirstOrDefault(p => p.SegmentList.Count > 0 &&
                    string.Equals(p.Key, target.Key, StringComparison.OrdinalIgnoreCase));
            }
            if (page == null || page.SegmentList.Count == 0)
            {
                MessageQueue.Enqueue($"CALLEX：{FileName} 中找不到 {target.Key}");
                return null;
            }

            var savedSpeech = player.NPCSpeech;
            var savedSuccess = player.NPCSuccess;
            var savedPage = player.NPCPage;
            uint savedObject = player.NPCObjectID;
            int savedScript = player.NPCScriptID;
            var frame = new FlowFrame { Args = target.Args, External = external };
            WithFlowFrame(player, frame, () =>
            {
                player.NPCSpeech = new List<string>();
                player.NPCSuccess = new Dictionary<NPCSegment, bool>();
                try
                {
                    foreach (NPCSegment segment in page.SegmentList)
                    {
                        ProcessSegment(player, page, segment, savedObject);
                        if (frame.Returned || page.BreakFromSegments) break;
                    }
                }
                finally
                {
                    page.BreakFromSegments = false;
                    player.NPCSpeech = savedSpeech;
                    player.NPCSuccess = savedSuccess;
                    player.NPCPage = savedPage;
                    player.NPCObjectID = savedObject;
                    player.NPCScriptID = savedScript;
                }
            });
            return frame.Returned ? frame.Value : null;
        }
    }
}
