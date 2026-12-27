using Server.MirDatabase;

namespace Server.MirEnvir;

// 与角色、邮件和元宝余额同一次写入账号库，原邮件的二进制记录不变。
// 旧档到礼包码记录即结束。合区时先按区内邮件号读回，再随 MailInfo 一起重编号。
internal static class EtMailStorage
{
    private const int Marker = 0x314D5445; // ETM1
    private const int RowSize = sizeof(ulong) + sizeof(int) * 2 + sizeof(uint);

    internal readonly record struct Row(ulong Mail, int Role, int EtId, uint Credit);

    internal static void Write(BinaryWriter writer, IEnumerable<AccountInfo> accounts,
        IEnumerable<Row> held = null)
    {
        var rows = accounts.SelectMany(account => account.Characters)
            .SelectMany(owner => owner.Mail.Where(mail => mail.EtId.HasValue)
                .Select(mail => new Row(mail.MailID, owner.Index, mail.EtId.Value, mail.Credit)))
            .Concat(held ?? Enumerable.Empty<Row>()).ToArray();
        if (rows.Length == 0) return;
        writer.Write(Marker);
        writer.Write(rows.Length);
        foreach (var row in rows)
        {
            writer.Write(row.Mail);
            writer.Write(row.Role);
            writer.Write(row.EtId);
            writer.Write(row.Credit);
        }
    }

    internal static void Read(BinaryReader reader, IEnumerable<AccountInfo> accounts, List<Row> held = null)
    {
        var stream = reader.BaseStream;
        if (stream.Position == stream.Length) return;
        long start = stream.Position;
        if (reader.ReadInt32() != Marker)
        {
            stream.Position = start;
            return;
        }
        int count = reader.ReadInt32();
        if (count < 0 || (long)count * RowSize != stream.Length - stream.Position)
            throw new InvalidDataException("ET 邮件扩展记录不完整。");

        var pending = new Dictionary<(int Role, ulong Id), (int EtId, uint Credit)>();
        for (int i = 0; i < count; i++)
        {
            ulong mailId = reader.ReadUInt64();
            int role = reader.ReadInt32(), etId = reader.ReadInt32();
            uint credit = reader.ReadUInt32();
            if (etId < 0 || !pending.TryAdd((role, mailId), (etId, credit)))
                throw new InvalidDataException("ET 邮件编号无效或重复。");
        }
        foreach (var owner in accounts.SelectMany(account => account.Characters))
        foreach (var mail in owner.Mail)
        {
            if (!pending.Remove((owner.Index, mail.MailID), out var data)) continue;
            if (mail.RecipientIndex != owner.Index || mail.CanReply || data.Credit > 0 && mail.Collected)
                throw new InvalidDataException("ET 邮件归属或领取状态不一致。");
            mail.EtId = data.EtId;
            mail.Credit = data.Credit;
        }
        if (pending.Count == 0) return;

        // 合区仍要求逐笔对上。开服时仅容许收件角色已不存在，不能忽略在库角色的错账。
        var roles = accounts.SelectMany(account => account.Characters).Select(role => role.Index).ToHashSet();
        if (held == null || pending.Keys.Any(key => key.Role <= 0 || roles.Contains(key.Role)))
            throw new InvalidDataException("ET 邮件缺少对应原件。");
        foreach (var (key, data) in pending)
        {
            held.Add(new Row(key.Id, key.Role, data.EtId, data.Credit));
            MessageQueue.Instance.Enqueue($"【角色资料】奖励邮件 {key.Id} 找不到所属角色 {key.Role}，保留扩展记录，不发放。");
        }
    }
}
