using System.Drawing;

/// <summary>背包怎么排（claude/bag-layouts）。编号写进配置和封包，只能往后加。</summary>
public enum BagLayoutKind : byte
{
    TwoPages = 0,
    Tall = 1,
    Square = 2,
    Wide = 3,
    /// <summary>用客户端或版本补丁里的布局文件。</summary>
    Patch = 4,
}

/// <summary>一种排列的尺寸。M2 的示意图和客户端用同一份数，免得画的和实际不一样。</summary>
public readonly record struct BagShape(int Columns, int Rows)
{
    public const int StepX = 37, StepY = 33, OriginX = 9, OriginY = 37;

    /// <summary>比原来 8 列宽出来多少，右边的控件跟着挪。</summary>
    public int ExtraWidth => (Columns - 8) * StepX;
    /// <summary>比原来 5 行高出来多少，下面的控件跟着挪。</summary>
    public int ExtraHeight => (Rows - 5) * StepY;
    public Size Size => new(312 + ExtraWidth, 236 + ExtraHeight);
    public Point Cell(int index) => new(OriginX + index % Columns * StepX, OriginY + index / Columns * StepY);
}

public static class BagLayouts
{
    public const int Cells = 80;
    public const string File = "InventoryDialog", QuestState = "任务", PatchState = "自带";

    private static readonly (string Caption, string State, BagShape Shape)[] All =
    {
        ("两页，每页 8 × 5", "两页", new BagShape(8, 5)),
        ("单页 8 × 10", "单页8x10", new BagShape(8, 10)),
        ("单页 10 × 8", "单页10x8", new BagShape(10, 8)),
        ("单页横排 16 × 5", "单页16x5", new BagShape(16, 5)),
        ("用版本补丁自带的布局", PatchState, new BagShape(8, 10)),
    };

    public static int Count => All.Length;
    public static bool IsKnown(int value) => value >= 0 && value < All.Length;
    public static string Caption(BagLayoutKind kind) => All[(int)kind].Caption;
    /// <summary>布局文件里斜杠前面那个名字。</summary>
    public static string State(BagLayoutKind kind) => All[(int)kind].State;
    public static BagShape Shape(BagLayoutKind kind) => All[(int)kind].Shape;
}
