using System.Drawing;
using System.Globalization;

public enum CombatNumber : byte { Normal, Critical, Cut, Drain, Miss }

/// <summary>战斗外观独立编号，不复用窗口空号。体检、打包和绘制均读取同一张表。</summary>
public static class CombatImages
{
    public const int DigitWidth = 12, DigitHeight = 18;
    public static InterfaceImageId Digit(CombatNumber kind, int digit)
    {
        if (kind > CombatNumber.Miss || (uint)digit > 9) throw new ArgumentOutOfRangeException();
        return new(50000 + 10 * (int)kind + digit, new Size(DigitWidth, DigitHeight));
    }

    public static readonly InterfaceImageId Background = new(50100, new Size(32, 4));
    public static readonly InterfaceImageId Fill = new(50101, new Size(32, 4));
    public static readonly InterfaceImageId Frame = new(50102, new Size(32, 4));
    public static readonly InterfaceImageId BossBackground = new(50110, new Size(110, 12));
    public static readonly InterfaceImageId BossFill = new(50111, new Size(108, 8));
    public static readonly InterfaceImageId BossFrame = new(50112, new Size(110, 12));

    internal static IEnumerable<InterfaceImageId> All
    {
        get
        {
            for (int kind = 0; kind < 5; kind++)
                for (int n = 0; n < 10; n++) yield return Digit((CombatNumber)kind, n);
            yield return Background;
            yield return Fill;
            yield return Frame;
            yield return BossBackground;
            yield return BossFill;
            yield return BossFrame;
        }
    }
}

public sealed class CombatNames
{
    public const string Window = "战斗显示", Section = "战斗";
    public const int DefaultHeight = 14;
    public Color? Player { get; private set; }
    public Color? Monster { get; private set; }
    public int TitleHeight { get; private set; } = DefaultHeight;

    internal string Set(string key, string value)
    {
        switch (key)
        {
            case "玩家名字颜色":
            case "怪物名字颜色":
                if (value.Length != 7 || value[0] != '#' || !int.TryParse(value.AsSpan(1),
                    NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int rgb))
                    return "名字颜色请写 #RRGGBB，这一项用原色";
                var colour = Color.FromArgb(255, Color.FromArgb(rgb));
                if (key == "玩家名字颜色") Player = colour;
                else Monster = colour;
                return null;
            case "称号高度":
                if (!int.TryParse(value, out int height) || height is < 0 or > 120)
                    return "称号高度请填 0 到 120 的整数，沿用原高度";
                TitleHeight = height;
                return null;
            default:
                return $"战斗显示不支持「{key}」，跳过";
        }
    }
}
