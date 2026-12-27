using System.Globalization;
using Server.MirDatabase;
using Server.MirEnvir;
using S = ServerPackets;

namespace Server.MirObjects;

public partial class NPCSegment
{
    // 只在这次 Act 中保留草稿。所有参数通过后才创建有唯一编号的实物。
    private sealed class EtMailDraft
    {
        private readonly List<(ItemInfo Item, int Count, EtMailRule Rules)> _items = new();
        private uint _credit, _gold;
        private int _slots;
        internal bool Invalid { get; private set; }

        private void Error(string reason)
        {
            Invalid = true;
            ScriptPoint.Reject(reason);
        }

        internal void Add(IReadOnlyList<string> args)
        {
            if (args.Count is < 2 or > 5 || !Amount(args.Count < 3 ? "1" : args[2], out var count))
            {
                Error("MAILGIVE 需要物品或币种，数量须为 1 至 4294967295 的整数");
                return;
            }
            if (!ParseRules(args.Count < 4 ? "" : args[3], out var rules))
            {
                Error("附件规则须为 0 至 8，多个规则用 # 连接");
                return;
            }
            string type = args.Count == 5 ? args[4] : "0";
            if (type == "1")
            {
                if (args[1] == "元宝" && count <= uint.MaxValue - _credit) _credit += count;
                else if (args[1] == "金币" && count <= uint.MaxValue - _gold) _gold += count;
                else Error("币种须为元宝或金币，每种累计不能超过 4294967295");
                return;
            }
            if (type != "0")
            {
                Error("附件类型只能写 0（物品）或 1（货币）");
                return;
            }
            var item = FindGomItemInfo(args[1]);
            if (item == null)
            {
                Invalid = true;
                return;
            }
            if (item.StackSize == 0 || count > (uint)((5 - _slots) * item.StackSize))
            {
                Error("物品堆叠上限为 0 或附件拆分后超过 5 格");
                return;
            }
            _slots += ((int)count + item.StackSize - 1) / item.StackSize;
            _items.Add((item, (int)count, rules));
        }

        private static bool Amount(string text, out uint value) =>
            uint.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value > 0;

        private static bool ParseRules(string pattern, out EtMailRule rules)
        {
            rules = EtMailRule.None;
            if (pattern.Length == 0) return true;
            foreach (string part in pattern.Split('#'))
            {
                if (part.Length != 1 || part[0] is < '0' or > '8') return false;
                rules |= (EtMailRule)(1 << (part[0] - '0'));
            }
            return true;
        }

        internal string Send(PlayerObject player, string idText, string title, string body)
        {
            if (Invalid || !int.TryParse(idText, NumberStyles.None, CultureInfo.InvariantCulture, out int id) ||
                string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(body) || title.Length + body.Length >= 500)
                return "编号、标题、正文或附件参数有误";
            var inbox = player.Info.Mail;
            if (inbox.Count >= Settings.MailCapacity || inbox.Count(m => !m.Opened) >= 100)
                return "邮箱已满，请先清理已领取的邮件";
            if (Envir.NextMailID == ulong.MaxValue || Envir.NextUserItemID > ulong.MaxValue - (ulong)_slots)
                return "邮件或物品编号不足";

            var mail = new MailInfo(player.Info.Index)
            {
                Sender = "系统", RecipientInfo = player.Info, EtId = id,
                Message = (title + "\n" + body).Replace("#10", "\n"),
                Gold = _gold, Credit = _credit
            };
            var attachments = new List<(UserItem Item, EtMailRule Rule)>();
            foreach (var line in _items)
            foreach (UserItem item in Envir.CreateFreshItemStacks(line.Item, line.Count))
            {
                attachments.Add((item, line.Rules));
                mail.Items.Add(item);
            }

            // 使用收件人协商的传输能力验证可见邮箱，验证后再登记奖励。
            bool split = player.Connection?.SupportsListParts == true;
            try
            {
                var trial = new S.ReceiveMail { Mail = inbox.Append(mail).Select(m => m.CreateClientMail(true)).ToList() };
                _ = trial.GetDeliveryBytes(split);
                if (trial.Mail.Any(m => m.Credit > 0))
                {
                    trial.Mail = inbox.Append(mail).Select(m => m.CreateClientMail()).ToList();
                    _ = trial.GetDeliveryBytes(split);
                }
            }
            catch (InvalidDataException)
            {
                return "邮箱内容过多，请先清理已领取的邮件";
            }
            foreach (var entry in attachments) ItemInstanceStore.BindMailReward(entry.Item, entry.Rule);
            mail.Send();
            return null;
        }
    }

    private void SendEtMail(PlayerObject player, List<string> args, EtMailDraft draft)
    {
        string error = args.Count == 4 ? (draft ?? new EtMailDraft()).Send(player, args[1], args[2], args[3]) :
            "请在 MAILGIVE 之后用 SENDMAIL 编号 标题 正文投递";
        if (error == null) return;
        player.ReceiveChat("奖励邮件未发送。" + error + "。", ChatType.System);
        if (draft?.Invalid != true) LogScriptMail(error);
    }
}
