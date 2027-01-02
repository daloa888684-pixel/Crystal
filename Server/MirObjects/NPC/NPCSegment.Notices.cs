using System.Drawing;
using System.Text.RegularExpressions;
using Server.MirEnvir;
using S = ServerPackets;

namespace Server.MirObjects
{
    public partial class NPCSegment
    {
        private static readonly Regex NoticeFields = new(@"""([^""]*)""|([^\s""]+)", RegexOptions.Compiled);
        private static readonly Regex NoticeMarkup = new(@"\{([^{}|]+)(?:\|[^{}]*|/FCOLOR=[^{}]*)\}",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        internal static string StaticNoticePage(string line, string command)
        {
            int position = command == "SENDCENTERMSG" ? 6 : 5;
            var fields = NoticeFields.Matches(line);
            if (fields.Count <= position) return null;
            var field = fields[position];
            string page = field.Groups[1].Success ? field.Groups[1].Value : field.Groups[2].Value;
            if (!page.StartsWith('@') || page.Length < 2 || page.Contains('[') || page.Contains(']')) return null;
            return "[" + page + "]";
        }

        private bool ParseNoticeAction(List<NPCActions> actions, string line, string[] parts)
        {
            string kind = parts[0].ToUpperInvariant();
            if (kind == "CLEARDELAYGOTO")
            {
                if (parts.Length == 1)
                {
                    actions.Add(new NPCActions(ActionType.ScriptNotice, "CLEARDELAYGOTO"));
                    return true;
                }
                if (parts[1] != "1") return false;
                actions.Add(new NPCActions(ActionType.ScriptNotice, "CLEARSENDCENTERMSG"));
                return true;
            }
            else if (kind is not ("SENDCENTERMSG" or "SENDMOVEMSG" or "SENDMOVECENTERMSG" or
                         "SENDVERTICALMOVEMSG" or "SENDTOPCHATBOARDMSG" or "SENDDELAYMSG" or
                         "SENDMOVEHINTMSG" or "SENDMULTILINEMSG" or "CLEARSENDCENTERMSG"))
                return false;

            var arguments = NoticeFields.Matches(line).Skip(1).Select(token =>
                token.Groups[1].Success ? token.Groups[1].Value : token.Groups[2].Value);
            string[] values = ParseArguments(arguments.Prepend(kind).ToArray());
            actions.Add(new NPCActions(IsWorldNotice(values) ? ActionType.WorldScriptNotice : ActionType.ScriptNotice, values));
            return true;
        }

        private static bool IsWorldNotice(string[] values)
        {
            return values switch
            {
                ["SENDCENTERMSG", _, _, var text, "1", _] => IsStandaloneNoticeText(text),
                ["SENDMOVEMSG", "0", _, _, _, _, var text] => IsStandaloneNoticeText(text),
                _ => false
            };
        }

        private static bool IsStandaloneNoticeText(string text) =>
            !text.Contains("<$", StringComparison.Ordinal) && !text.Contains("$(", StringComparison.Ordinal);

        private void RunNoticeAction(PlayerObject player, List<string> parameters)
        {
            string command = parameters[0];
            try
            {
                if (command == "CLEARDELAYGOTO")
                {
                    foreach (DelayedAction action in player.ActionList)
                        if (action.Type == DelayedType.NPC && action.Params.Length == 4 && action.Params[3] is NPCScript.EtDelay)
                            action.FlaggedToRemove = true;
                    return;
                }
                if (command == "CLEARSENDCENTERMSG")
                {
                    player.ClearScriptNotices(Number(parameters, 1, 0, 0, int.MaxValue));
                    return;
                }

                var notice = new S.ScriptNotice { Seconds = 6, Repetitions = 1 };
                int recipientMode = 0;
                string page = string.Empty;
                bool discardOnMove = false, replace = false;
                switch (command)
                {
                    case "SENDCENTERMSG":
                    case "SENDMOVECENTERMSG":
                    case "SENDMULTILINEMSG":
                        notice.Kind = command switch
                        {
                            "SENDCENTERMSG" => S.ScriptNoticeKind.Center,
                            "SENDMOVECENTERMSG" => S.ScriptNoticeKind.Horizontal,
                            _ => S.ScriptNoticeKind.MultiLine
                        };
                        ReadColors(notice, Parameter(parameters, 1), Parameter(parameters, 2));
                        notice.Text = Parameter(parameters, 3);
                        recipientMode = Number(parameters, 4, 0, 0, 6);
                        notice.Seconds = Number(parameters, 5, 6, 1, 86400);
                        if (notice.Kind == S.ScriptNoticeKind.Center)
                        {
                            page = PageLabel(Parameter(parameters, 6, string.Empty));
                            notice.Placement = (byte)Number(parameters, 7, 0, 0, 2);
                            notice.ScreenY = Number(parameters, 8, 0, 0, 4096);
                            if (Number(parameters, 9, 0, 0, 1) == 0) notice.BackArgb = 0;
                            replace = recipientMode == 5;
                            if (replace) recipientMode = 0;
                        }
                        else
                        {
                            notice.LeftToRight = notice.Kind == S.ScriptNoticeKind.Horizontal;
                            notice.Placement = (byte)Number(parameters, 6, 0, 0, 4);
                            notice.ScreenY = Number(parameters, 7, 0, 0, 4096);
                            var background = Parameter(parameters, 8, "0").Split('|');
                            if (background[0] == "0")
                                notice.BackArgb = 0;
                            else
                            {
                                int alpha = notice.Kind == S.ScriptNoticeKind.MultiLine
                                    ? Number(parameters, 9, 200, 0, 255)
                                    : Number(background, 1, 200, 0, 255);
                                notice.BackArgb = Color.FromArgb(alpha, Color.FromArgb(notice.BackArgb)).ToArgb();
                            }
                            notice.Id = Number(parameters, 10, 0, 0, int.MaxValue);
                        }
                        break;
                    case "SENDMOVEMSG":
                        notice.Kind = S.ScriptNoticeKind.Horizontal;
                        recipientMode = LegacyAudience(Number(parameters, 1, 0, 0, 2));
                        ReadColors(notice, Parameter(parameters, 2), Parameter(parameters, 3));
                        notice.ScreenY = Number(parameters, 4, 0, 0, 4096);
                        notice.Repetitions = (byte)Number(parameters, 5, 1, 1, 20);
                        notice.Text = string.Join(" ", parameters.Skip(6));
                        break;
                    case "SENDVERTICALMOVEMSG":
                        notice.Kind = S.ScriptNoticeKind.Vertical;
                        notice.Text = Parameter(parameters, 1);
                        ReadColors(notice, Parameter(parameters, 2), Parameter(parameters, 3));
                        notice.ScreenY = Number(parameters, 4, 0, 0, 4096);
                        notice.Repetitions = (byte)Number(parameters, 5, 1, 1, 20);
                        recipientMode = LegacyAudience(Number(parameters, 6, 0, 0, 2));
                        break;
                    case "SENDTOPCHATBOARDMSG":
                        notice.Kind = S.ScriptNoticeKind.TopChat;
                        recipientMode = LegacyAudience(Number(parameters, 1, 0, 0, 2));
                        ReadColors(notice, Parameter(parameters, 2), Parameter(parameters, 3));
                        notice.Seconds = Number(parameters, 4, 6, 1, 86400);
                        notice.Text = Parameter(parameters, 5);
                        notice.Text = notice.Text.Replace("%s", Number(parameters, 6, 0, 0, 1) == 0 ? player.Name : "");
                        break;
                    case "SENDDELAYMSG":
                        notice.Kind = S.ScriptNoticeKind.Delay;
                        notice.Text = Parameter(parameters, 1).Replace("%s", "%d");
                        notice.Seconds = Number(parameters, 2, 6, 1, 86400);
                        ReadColors(notice, Parameter(parameters, 3), "transparent");
                        discardOnMove = Number(parameters, 4, 0, 0, 1) == 1;
                        page = PageLabel(Parameter(parameters, 5));
                        notice.Id = player.NextScriptNoticeId();
                        break;
                    case "SENDMOVEHINTMSG":
                        notice.Kind = S.ScriptNoticeKind.Floating;
                        notice.Text = Parameter(parameters, 1);
                        ReadColors(notice, Parameter(parameters, 2), Parameter(parameters, 3));
                        notice.ScreenX = Number(parameters, 4, 0, -4096, 4096);
                        notice.ScreenY = Number(parameters, 5, 0, -4096, 4096);
                        notice.AtCursor = Number(parameters, 6, 0, 0, 1) == 0;
                        break;
                }

                notice.Text = NoticeMarkup.Replace(notice.Text, "$1").Replace('\\', '\n')
                    .Replace("%ServerName", Globals.ProductDisplayName, StringComparison.OrdinalIgnoreCase);
                if (string.IsNullOrWhiteSpace(notice.Text) || notice.Text.Length > 250)
                    throw new FormatException("消息文字应为 1–250 个字符");

                notice.Countdown = page.Length > 0 || notice.Text.Contains("%d", StringComparison.Ordinal);
                if (page.Length > 0 && replace) player.ClearScriptNotices(0);
                foreach (PlayerObject recipient in NoticeRecipients(player, recipientMode))
                    recipient.DeliverScriptNotice(notice);

                if (page.Length > 0)
                    player.ScheduleScriptNotice(notice, page, discardOnMove);
            }
            catch (FormatException error)
            {
                if (player == null) ScriptPoint.Reject(error.Message);
                else MessageQueue.Enqueue($"公告脚本 [{Key}] {command}：{error.Message}");
            }
        }

        private static string Parameter(IReadOnlyList<string> arguments, int position, string fallback = null) =>
            position < arguments.Count ? arguments[position] : fallback ?? throw new FormatException($"缺少参数 {position}");

        private static int Number(IReadOnlyList<string> arguments, int position, int fallback, int min, int max)
        {
            if (position >= arguments.Count) return fallback;
            if (!int.TryParse(arguments[position], out int value) || value < min || value > max)
                throw new FormatException($"参数 {position} 必须在 {min} 到 {max} 之间");
            return value;
        }

        private static string PageLabel(string value)
        {
            if (value.Length == 0) return value;
            if (!value.StartsWith('@') || value is "@" || value.Contains('[') || value.Contains(']'))
                throw new FormatException("倒计时标签应从 @ 开头");
            return "[" + value + "]";
        }

        private static void ReadColors(S.ScriptNotice notice, string foreground, string background)
        {
            Color? fore = NpcLayout.ParseColour(foreground);
            Color? back = NpcLayout.ParseColour(background);
            if (!fore.HasValue || !back.HasValue) throw new FormatException("颜色应为传奇调色板编号或 #RRGGBB");
            notice.ForeArgb = fore.Value.ToArgb();
            notice.BackArgb = back.Value.ToArgb();
        }

        private static int LegacyAudience(int mode) => mode switch { 0 => 1, 1 => 0, _ => mode + 4 };

        private static IEnumerable<PlayerObject> NoticeRecipients(PlayerObject player, int mode) => mode switch
        {
            0 => new[] { player },
            1 => Envir.Main.Players,
            2 => player.MyGuild == null ? Enumerable.Empty<PlayerObject>() :
                Envir.Main.Players.Where(candidate => candidate.MyGuild == player.MyGuild),
            4 => player.CurrentMap.Players,
            _ => throw new FormatException("发送模式应为自己、全服、行会或当前地图"),
        };
    }
}
