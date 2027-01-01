using System.Buffers.Binary;
using System.Text;

namespace ArrivalCheck;

/// <summary>程序文件“属性 → 详细信息”里写的产品名、公司名。只读这一段说明文字，不运行程序，也不看里面的代码。</summary>
public static class ProgramInfo
{
    private static readonly string[] Keys = ["ProductName", "FileDescription", "CompanyName", "LegalCopyright", "InternalName", "OriginalFilename", "Comments"];

    public sealed record Info(bool Is64, string Text);

    public static Info? Read(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var head = new byte[0x400];
            int got = stream.ReadAtLeast(head, head.Length, false);
            if (got < 0x40 || head[0] != 'M' || head[1] != 'Z') return null;
            int pe = BinaryPrimitives.ReadInt32LittleEndian(head.AsSpan(0x3C));
            if (pe < 0x40 || pe + 24 > stream.Length) return null;
            var coff = new byte[24];
            stream.Position = pe;
            stream.ReadExactly(coff);
            if (coff[0] != 'P' || coff[1] != 'E') return null;
            bool is64 = BinaryPrimitives.ReadUInt16LittleEndian(coff.AsSpan(4)) is 0x8664 or 0xAA64;
            int sections = BinaryPrimitives.ReadUInt16LittleEndian(coff.AsSpan(6)), optional = BinaryPrimitives.ReadUInt16LittleEndian(coff.AsSpan(20));
            var table = new byte[sections * 40];
            stream.Position = pe + 24 + optional;
            if (stream.Position + table.Length > stream.Length) return new(is64, "");
            stream.ReadExactly(table);
            // 说明文字都在资源段里
            for (int i = 0; i < sections; i++)
            {
                var section = table.AsSpan(i * 40, 40);
                if (!Encoding.ASCII.GetString(section[..8]).TrimEnd('\0').Equals(".rsrc", StringComparison.OrdinalIgnoreCase)) continue;
                long size = BinaryPrimitives.ReadUInt32LittleEndian(section[16..]), at = BinaryPrimitives.ReadUInt32LittleEndian(section[20..]);
                size = Math.Min(Math.Min(size, stream.Length - at), 96L * 1024 * 1024);
                if (size <= 0) break;
                var data = new byte[size];
                stream.Position = at;
                stream.ReadExactly(data);
                return new(is64, Strings(data));
            }
            return new(is64, "");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }

    private static string Strings(byte[] data)
    {
        int start = data.AsSpan().IndexOf(Encoding.Unicode.GetBytes("VS_VERSION_INFO"));
        if (start < 0) return "";
        var block = data.AsSpan(start, Math.Min(8192, data.Length - start));
        var found = new List<string>();
        foreach (string key in Keys)
        {
            int at = block.IndexOf(Encoding.Unicode.GetBytes(key + "\0"));
            if (at < 0) continue;
            at += (key.Length + 1) * 2;
            while (at + 1 < block.Length && block[at] == 0 && block[at + 1] == 0) at += 2;
            int end = at;
            while (end + 1 < block.Length && (block[end] != 0 || block[end + 1] != 0)) end += 2;
            string value = Encoding.Unicode.GetString(block[at..end]).Trim();
            // 这一项是空的时候，会读到下一项的长度上
            if (value.Length is > 1 and < 200 && !Keys.Contains(value) && !value.Any(char.IsControl)) found.Add(value);
        }
        return string.Join(" | ", found.Distinct());
    }
}
