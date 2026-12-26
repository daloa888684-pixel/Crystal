using Server.MirDatabase;

namespace Server.MirEnvir;

// 与角色、邮件和元宝余额同一次写入账号库，原邮件的二进制记录不变。
// 旧档到礼包码记录即结束。合区时先按区内邮件号读回，再随 MailInfo 一起重编号。
internal static class EtMailStorage
{
    private const int Marker = 0x314D5445; // ETM1
    private const int RowSize = sizeof(ulong) + sizeof(int) * 2 + sizeof(uint);

    internal static void Write(BinaryWriter writer, IEnumerable<AccountInfo> accounts)
    {
        var rows = accounts.SelectMany(account => account.Characters)
            .SelectMany(owner => owner.Mail.Where(mail => mail.EtId.HasValue)
                .Select(mail => (owner.Index, Mail: mail))).ToArray();
        if (rows.Length == 0) return;
        writer.Write(Marker);
        writer.Write(rows.Length);
        foreach (var row in rows)
        {
            writer.Write(row.Mail.MailID);
            writer.Write(row.Index);
            writer.Write(row.Mail.EtId.Value);
            writer.Write(row.Mail.Credit);
        }
    }

    internal static void Read(BinaryReader reader, IEnumerable<AccountInfo> accounts)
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
        if (pending.Count > 0) throw new InvalidDataException("ET 邮件缺少对应原件。");
    }
}
