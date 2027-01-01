/// <summary>外观字段仍存原有的数值类型，旧编号不平移。</summary>
public static class ShandaLooks
{
    public const int Offset = 20000;
    public const int PlayerShapesPerVolume = 25;
    public const int MonsterImagesPerVolume = 10;
    public const int DefaultMonsterFrames = 360;
    public const int DefaultMonsterStride = 10;
    public const int DefaultMonsterStruck = 240;
    public const int DefaultMonsterDie = 260;

    public static string PlayerLibrary(string part, int shape)
    {
        int volume = shape / PlayerShapesPerVolume + 1;
        return volume == 1 ? part : FormattableString.Invariant($"{part}{volume}");
    }

    public static bool IsOriginal(int image) => image is >= Offset and <= ushort.MaxValue;

    public static int ScriptNumber(int image) => IsOriginal(image) ? image - Offset : image;

    public static bool TryEncode(int number, out ushort image)
    {
        image = 0;
        if (number is < 0 or > ushort.MaxValue - Offset) return false;

        image = (ushort)(Offset + number);
        return true;
    }

    // 暂按原编号 0..9 放 Mon1，10..19 放 Mon2，以后按实测分卷调整。
    public static string MonsterLibrary(int image) =>
        IsOriginal(image) ? FormattableString.Invariant($"Mon{ScriptNumber(image) / MonsterImagesPerVolume + 1}") : null;
}