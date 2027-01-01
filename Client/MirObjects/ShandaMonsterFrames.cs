namespace Client.MirObjects;

public enum ShandaMonsterLayout
{
    Short280,
    Common360
}

/// <summary>两套候选排法均待真图核实。帧起点已包含库内位置，整只怪使用同一套图。</summary>
public readonly record struct ShandaMonsterFrames(string LibraryName, FrameSet Frames, Monster? EffectSource)
{
    public static bool TryCreate(int image, ShandaMonsterLayout layout, out ShandaMonsterFrames result)
    {
        result = default;
        if (!ShandaLooks.IsOriginal(image)) return false;

        int slot = ShandaLooks.ScriptNumber(image) % ShandaLooks.MonsterImagesPerVolume;
        FrameSet frames = layout switch
        {
            // 短排法从 208 到 279 暂按每方向 9 张，不能借下一只的站立图。
            ShandaMonsterLayout.Short280 => Create(slot * 280, 8, 192, 208, 9),
            ShandaMonsterLayout.Common360 => Create(slot * ShandaLooks.DefaultMonsterFrames, ShandaLooks.DefaultMonsterStride, ShandaLooks.DefaultMonsterStruck, ShandaLooks.DefaultMonsterDie, 10),
            _ => null
        };
        if (frames == null) return false;

        result = new ShandaMonsterFrames(ShandaLooks.MonsterLibrary(image), frames, null);
        return true;
    }

    private static FrameSet Create(int start, int stride, int struck, int die, int deathCount) => new()
    {
        [MirAction.Standing] = new Frame(start, 4, stride - 4, 500),
        [MirAction.Walking] = new Frame(start + 8 * stride, 6, stride - 6, 100),
        [MirAction.Attack1] = new Frame(start + 16 * stride, 6, stride - 6, 100),
        [MirAction.Struck] = new Frame(start + struck, 2, 0, 200),
        [MirAction.Die] = new Frame(start + die, deathCount, 0, 100),
        [MirAction.Dead] = new Frame(start + die + deathCount - 1, 1, deathCount - 1, 1000),
        [MirAction.Revive] = new Frame(start + die, deathCount, 0, 100) { Reverse = true }
    };
}