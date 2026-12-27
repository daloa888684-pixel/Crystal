using System.Text.RegularExpressions;
using Server.MirDatabase;
using Server.MirEnvir;

namespace Server.MirObjects
{
    public partial class NPCSegment
    {
        private static readonly Regex MailArguments = new(@"""([^""]*)""|([^\s""]+)", RegexOptions.Compiled);

        private bool ParseMailCheck(string[] parts)
        {
            if (parts[0].ToUpperInvariant() is not ("CHECKUNREADMAIL" or "CHECKMAILCOUNT" or
                "CHECKMAIL" or "CHECKEMAILNOTREADCOUNT"))
                return false;

            CheckList.Add(new NPCChecks(CheckType.ScriptMail, parts[1..]));
            return true;
        }

        private bool ParseMailAction(List<NPCActions> actions, string line, string[] parts)
        {
            switch (parts[0].ToUpperInvariant())
            {
                case "MAILGIVE":
                    actions.Add(new NPCActions(ActionType.ScriptMail,
                        new[] { "ETADD" }.Concat(SplitMailArguments(line).Skip(1)).ToArray()));
                    return true;
                case "SENDMAIL" when parts.Length == 2:
                    actions.Add(new NPCActions(ActionType.ScriptMail, "COMPOSED", parts[1]));
                    return true;
                case "SENDMAIL" when parts.Length > 2:
                    var gom = SplitMailArguments(line);
                    if (gom.Length == 4 && !Regex.IsMatch(line, @"^\s*\S+\s+"""))
                    {
                        actions.Add(new NPCActions(ActionType.ScriptMail, "AUTO", gom[1], gom[2], gom[3]));
                        return true;
                    }
                    if (gom.Length is >= 3 and <= 5)
                        actions.Add(new NPCActions(ActionType.ScriptMail, "GOM", gom[1], gom[2],
                            gom.Length >= 4 ? gom[3] : "0", gom.Length == 5 ? gom[4] : string.Empty));
                    else
                    {
                        actions.Add(new NPCActions(ActionType.ScriptMail, "INVALID"));
                        LogScriptMail("SENDMAIL 需要标题、正文、发送方式和可选角色名");
                    }
                    return true;
                case "SENDEMAIL":
                    var fields = SplitMailArguments(line);
                    if (fields.Length >= 4)
                        actions.Add(new NPCActions(ActionType.ScriptMail, "TEXT", fields[1], fields[2],
                            string.Join(" ", fields.Skip(3))));
                    else
                        LogScriptMail("SENDEMAIL 需要收件人、标题与正文");
                    return true;
                case "GETUNREADMAILCOUNT":
                    if (parts.Length is 2 or 3)
                        actions.Add(new NPCActions(ActionType.ScriptMail, "COUNT", parts[1],
                            parts.Length == 3 ? parts[2] : "SELF"));
                    else
                        LogScriptMail("GETUNREADMAILCOUNT 需要目标变量，可跟收件人");
                    return true;
                default:
                    return false;
            }
        }

        private static string[] SplitMailArguments(string line) =>
            MailArguments.Matches(line).Select(match =>
                match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value).ToArray();

        private IEnumerable<CharacterInfo> MailRecipients(PlayerObject player, string name, bool namedOnly = false)
        {
            if (namedOnly) return NamedMailRecipient(name);

            switch (name.ToUpperInvariant())
            {
                case "SELF":
                    return new[] { player.Info };
                case "ALL":
                    return Envir.CharacterList.Where(info => !info.Deleted);
                case "ONLINE":
                    return Envir.CharacterList.Where(info => !info.Deleted && info.Player?.Node != null &&
                        info.Player.Connection.Connected);
                default:
                    return NamedMailRecipient(name);
            }
        }

        private static CharacterInfo[] NamedMailRecipient(string name)
        {
            var recipient = Envir.GetCharacterInfo(name);
            return recipient == null || recipient.Deleted ? Array.Empty<CharacterInfo>() : new[] { recipient };
        }

        private static long UnreadMailCount(IEnumerable<CharacterInfo> recipients) =>
            recipients.Sum(info => (long)info.Mail.Count(mail => !mail.Opened));

        private bool CheckUnreadMail(PlayerObject player, List<string> parameters)
        {
            if (parameters.Count == 0)
                return UnreadMailCount(MailRecipients(player, "SELF")) > 0;

            int offset = parameters.Count == 3 ? 1 : 0;
            if (parameters.Count != offset + 2 ||
                !long.TryParse(parameters[offset + 1], out long target))
            {
                LogScriptMail("CHECKUNREADMAIL 格式为 [收件人] 比较符 数量");
                return false;
            }

            string op = parameters[offset] switch { "=" => "==", "<>" => "!=", var value => value };
            if (op is not ("==" or "!=" or ">" or ">=" or "<" or "<="))
            {
                LogScriptMail($"不支持的邮件比较符 {op}");
                return false;
            }

            var recipients = MailRecipients(player, offset == 0 ? "SELF" : parameters[0]).ToArray();
            if (recipients.Length == 0 && offset != 0)
                return ScriptPoint.Reject($"查不到邮件收件人「{parameters[0]}」");
            return recipients.Length != 0 && Compare(op, UnreadMailCount(recipients), target);
        }

        private void RunMailAction(PlayerObject player, List<string> parameters, MailInfo draft, ref EtMailDraft et)
        {
            if (parameters[0] == "ETADD")
            {
                (et ??= new EtMailDraft()).Add(parameters);
                return;
            }
            if (parameters[0] == "AUTO")
            {
                // 有附件草稿时绝不把正文中的 1 或 2 误认为在线/全服群发方式。
                if (et != null || parameters[3] is not ("0" or "1" or "2" or "3") && int.TryParse(parameters[1], out _))
                {
                    var current = et;
                    et = null;
                    SendEtMail(player, parameters, current);
                    return;
                }
                parameters[0] = "GOM";
                parameters.Add(string.Empty);
            }
            if (parameters[0] is "COMPOSED" or "GOM" or "INVALID" && et != null)
            {
                et = null;
                SendEtMail(player, new(), null);
                return;
            }
            if (parameters[0] == "INVALID") return;
            if (parameters[0] == "COUNT")
            {
                if (!SLTarget(player, parameters[1], out _))
                {
                    LogScriptMail("未读数须写入有效变量，检查变量类型和编号范围");
                    return;
                }
                var recipients = MailRecipients(player, parameters[2]).ToArray();
                if (recipients.Length == 0)
                {
                    LogScriptMail($"查不到邮件收件人「{parameters[2]}」");
                    return;
                }
                SLSet(player, parameters[1], UnreadMailCount(recipients));
                return;
            }

            bool composed = parameters[0] == "COMPOSED";
            bool gom = parameters[0] == "GOM";
            if (composed && (draft == null || draft.Sent))
            {
                LogScriptMail("SENDMAIL 需要一封尚未发出的 COMPOSEMAIL 草稿");
                return;
            }

            string target = parameters[1];
            if (gom)
            {
                target = parameters[3] switch
                {
                    "0" => "SELF",
                    "1" => "ONLINE",
                    "2" => "ALL",
                    "3" => parameters[4],
                    _ => string.Empty
                };
                if (string.IsNullOrWhiteSpace(target))
                {
                    LogScriptMail("SENDMAIL 发送方式应为 0、1、2 或 3。方式 3 需要填写指定角色名");
                    return;
                }
            }

            string message = composed ? draft.Message :
                (gom ? parameters[1] + "\n" + parameters[2] : parameters[2] + "\n" + parameters[3]).Replace("#10", "\n");
            bool useDraft = composed || gom && draft != null && !draft.Sent;
            if (message.Length > 500)
            {
                LogScriptMail("脚本邮件的标题和正文合计最多 500 字符");
                return;
            }

            bool delivered = false;
            foreach (var recipient in MailRecipients(player, target, namedOnly: gom && parameters[3] == "3"))
            {
                var mail = new MailInfo(recipient.Index)
                {
                    RecipientInfo = recipient,
                    Sender = useDraft ? draft.Sender : "系统",
                    Message = message,
                    Gold = useDraft ? draft.Gold : 0,
                };
                if (useDraft)
                {
                    foreach (UserItem source in draft.Items)
                    {
                        UserItem item = source.Clone();
                        item.UniqueID = Interlocked.Increment(ref Envir.NextUserItemID);
                        mail.Items.Add(item);
                    }
                }
                mail.Send();
                delivered = true;
            }

            if (!delivered)
                LogScriptMail($"找不到邮件收件人 {target}");
            else if (useDraft)
                draft.DateSent = Envir.Now;
        }

        private static bool AppendMailReward(MailInfo draft, IReadOnlyList<string> args, bool addItem)
        {
            if (draft == null || draft.Sent) return ScriptPoint.Reject("添加邮件奖励前须先写 COMPOSEMAIL 建立未投递的草稿");
            if (!addItem)
            {
                if (args.Count != 1 || !uint.TryParse(args[0], out uint amount) || amount > uint.MaxValue - draft.Gold)
                    return ScriptPoint.Reject("金币须为非负整数，单封邮件合计不能超过 4294967295");
                draft.Gold += amount;
                return true;
            }

            if (args.Count != 2 || !ushort.TryParse(args[1], out ushort count) || count == 0)
                return ScriptPoint.Reject("应写 ADDMAILITEM 物品名 数量，数量须为 1 至 65535 的整数");
            var info = FindGomItemInfo(args[0]);
            if (info == null) return false;
            if (info.StackSize == 0 || count > (5 - draft.Items.Count) * (long)info.StackSize)
                return ScriptPoint.Reject("物品不可堆叠或附件拆分后超过 5 格");
            while (count > 0)
            {
                UserItem item = Envir.CreateFreshItem(info);
                if (item == null) return ScriptPoint.Reject("无法创建邮件附件，请核对物品配置");
                item.Count = Math.Min(count, info.StackSize);
                count -= item.Count;
                draft.Items.Add(item);
            }
            return true;
        }

        private static void LogScriptMail(string message) => ScriptPoint.Reject(message);
    }
}
