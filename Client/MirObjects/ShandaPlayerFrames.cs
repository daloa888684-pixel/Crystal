namespace Client.MirObjects;

/// <summary>普通人形的衣服、发型、武器共用的候选排法，待真图核实。各层独立换算。</summary>
public static class ShandaPlayerFrames
{
    private const int PackedCount = 416;
    private const int OriginalCount = 600;
    private static readonly ushort[] Positions = CreateTable();

    /// <summary>
    /// shape 是分卷内的原编号。drawFrame 是引擎已算好的动作帧，未加男女偏移。
    /// 骑马、钓鱼等没有对应帧，返回 false，由调用方使用引擎的默认衣服。
    /// </summary>
    public static bool TryMap(int shape, MirGender gender, int drawFrame, out int index)
    {
        index = -1;
        if (shape is < 0 or > short.MaxValue - 20000 ||
            gender is not (MirGender.Male or MirGender.Female) ||
            drawFrame is < 0 or >= PackedCount) return false;

        index = (shape * 2 + (int)gender) * OriginalCount + Positions[drawFrame];
        return true;
    }

    private static ushort[] CreateTable()
    {
        var table = new ushort[PackedCount];
        // 引擎起点、每方向实帧、原图起点、原图每方向占位（含留白）。
        Add(0,   4,   0, 8); // 站立
        Add(32,  6,  64, 8); // 走
        Add(80,  6, 128, 8); // 跑
        Add(128, 1, 192, 1); // 战斗站姿
        Add(136, 6, 200, 8); // 攻击 1，冲撞借帧
        Add(184, 6, 264, 8); // 攻击 2，挖矿
        Add(232, 8, 328, 8); // 攻击 3
        Add(296, 6, 392, 8); // 施法
        Add(344, 2, 456, 2); // 挖肉
        Add(360, 3, 472, 8); // 挨打
        Add(384, 4, 536, 8); // 死亡、尸体和倒放复活
        return table;

        void Add(int packed, int count, int original, int stride)
        {
            for (int direction = 0; direction < 8; direction++)
            for (int frame = 0; frame < count; frame++)
                table[packed + direction * count + frame] = (ushort)(original + direction * stride + frame);
        }
    }
}