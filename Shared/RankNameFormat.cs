using System.Text;

/// <summary>头顶专用。真名始终单独传递，截断或分行只处理两边的文字。</summary>
public readonly record struct RankNameFormat
{
    private readonly string _before, _after;

    private RankNameFormat(string before, string after) => (_before, _after) = (before, after);

    public static RankNameFormat Create(string before, string after)
    {
        int breaks = 2;
        string Limit(string text)
        {
            var result = new StringBuilder();
            int remaining = 24;
            foreach (var rune in text.EnumerateRunes())
            {
                if (rune.Value == '\n')
                {
                    if (breaks == 0) continue;
                    breaks--;
                }
                else if (Rune.IsControl(rune) || rune.Value is 0x2028 or 0x2029) continue;
                result.Append(rune.ToString());
                if (--remaining == 0) break;
            }
            return result.ToString();
        }
        string left = Limit(before), right = Limit(after);
        return left.Length + right.Length == 0 ? default : new RankNameFormat(left, right);
    }

    public string[] Lines(string name) =>
        string.Concat(_before, name, _after).Split('\n', StringSplitOptions.RemoveEmptyEntries);

    // 帧尾附加。没设装饰时完全沿用原帧，包括清除后的更新。
    internal void Write(BinaryWriter writer)
    {
        if (this == default) return;
        writer.Write(_before);
        writer.Write(_after);
    }

    internal static RankNameFormat Read(BinaryReader reader) =>
        reader.BaseStream.Position == reader.BaseStream.Length ? default : Create(reader.ReadString(), reader.ReadString());
}