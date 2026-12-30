using Client.MirObjects;

internal static class Program
{
    private static int checks;

    private static int Main()
    {
        try
        {
            var baseline = FrameSet.Player.ToDictionary(x => x.Key, x => (x.Value.Start, x.Value.Count,
                x.Value.OffSet, x.Value.Reverse, x.Value.EffectStart, x.Value.EffectOffSet));
            var expected = CreateMarkers();
            foreach (var gender in new[] { MirGender.Male, MirGender.Female })
            {
                foreach (int shape in new[] { 0, 1, 24, 25, 49, 50, 100, 12767 })
                    VerifyFrames(expected, shape, gender);
                VerifyBorrowed(gender);
                VerifyMissing(gender);
            }
            VerifyMixedLayers(expected);
            VerifyLimits();
            Check(FrameSet.Player.Count == baseline.Count && FrameSet.Player.All(x =>
                baseline[x.Key] == (x.Value.Start, x.Value.Count, x.Value.OffSet, x.Value.Reverse,
                    x.Value.EffectStart, x.Value.EffectOffSet)), "unchanged default frames and effects");
            VerifyAllocations();
            Console.WriteLine($"PASS {checks}/{checks}");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine($"Failed after {checks}: {error}");
            return 1;
        }
    }

    private static void Check(bool condition, string name)
    {
        if (!condition) throw new InvalidOperationException(name);
        checks++;
    }

    // 用引擎真实动作表给假图着色。只有实帧写入编号，留白维持 -1。
    private static int[] CreateMarkers()
    {
        (MirAction Action, int First, int Step)[] runs =
        [
            (MirAction.Standing, 0, 8), (MirAction.Walking, 64, 8), (MirAction.Running, 128, 8),
            (MirAction.Stance, 192, 1), (MirAction.Attack1, 200, 8), (MirAction.Attack2, 264, 8),
            (MirAction.Attack3, 328, 8), (MirAction.Spell, 392, 8), (MirAction.Harvest, 456, 2),
            (MirAction.Struck, 472, 8), (MirAction.Die, 536, 8)
        ];
        var slots = Enumerable.Repeat(-1, 600).ToArray();
        foreach (var (action, first, step) in runs)
        {
            var frame = FrameSet.Player[action];
            for (int d = 0; d < 8; d++)
            for (int k = 0; k < frame.Count; k++)
            {
                int position = first + d * step + k;
                Check(slots[position] == -1, $"collision {action} {d} {k}");
                slots[position] = frame.Start + frame.OffSet * d + k;
            }
        }
        Check(slots.Where(p => p >= 0).Order().SequenceEqual(Enumerable.Range(0, 416)), "all packed frames");
        Check(slots.Count(p => p == -1) == 184, "gaps");
        return slots;
    }

    private static void VerifyFrames(int[] slots, int shape, MirGender gender)
    {
        int first = shape * 1200 + (gender == MirGender.Female ? 600 : 0);
        for (int packed = 0; packed < 416; packed++)
        {
            Check(ShandaPlayerFrames.TryMap(shape, gender, packed, out int index) &&
                  index >= first && index < first + 600 && slots[index - first] == packed,
                $"shape {shape}, gender {gender}, frame {packed}");
        }
    }

    private static void VerifyBorrowed(MirGender gender)
    {
        foreach (var (action, start) in new[] { (MirAction.Lunge, 203), (MirAction.Mine, 264),
                     (MirAction.Stance2, 396), (MirAction.Dead, 539), (MirAction.Revive, 536) })
        {
            var frame = FrameSet.Player[action];
            for (int d = 0; d < 8; d++)
            for (int k = 0; k < frame.Count; k++)
            {
                int f = frame.Reverse ? frame.Count - 1 - k : k;
                int packed = frame.Start + d * frame.OffSet + f;
                int wanted = (gender == MirGender.Female ? 600 : 0) + start + 8 * d + f;
                Check(ShandaPlayerFrames.TryMap(0, gender, packed, out int index) && index == wanted,
                    $"borrowed {action} direction {d} frame {k}");
            }
        }
    }

    private static void VerifyMissing(MirGender gender)
    {
        for (int packed = 416; packed < 808; packed++)
            Check(!ShandaPlayerFrames.TryMap(0, gender, packed, out int index) && index == -1,
                $"mount or fishing {packed}");
    }

    private static void VerifyMixedLayers(int[] slots)
    {
        // 各层只传入同一个 DrawFrame。未选原图的层保留现有男女偏移。
        using var pixels = new Bitmap(600, 3);
        using var packedPixels = new Bitmap(1616, 3);
        for (int layer = 0; layer < 3; layer++)
        for (int i = 0; i < slots.Length; i++)
            if (slots[i] >= 0) pixels.SetPixel(i, layer, Color.FromArgb(layer + 1, slots[i] >> 8, slots[i] & 255));

        for (int layer = 0; layer < 3; layer++)
        for (int i = 0; i < 416; i++)
        {
            packedPixels.SetPixel(i, layer, Color.FromArgb(layer + 1, i >> 8, i & 255));
            packedPixels.SetPixel(i + (layer == 2 ? 416 : 808), layer, Color.FromArgb(layer + 4, i >> 8, i & 255));
        }

        int[] shapes = [12, 3, 50];
        foreach (var gender in new[] { MirGender.Male, MirGender.Female })
        for (int mask = 0; mask < 8; mask++)
        for (int packed = 0; packed < 416; packed++)
        {
            for (int layer = 0; layer < 3; layer++)
            {
                Color color;
                int red = layer + 1;
                if ((mask & (1 << layer)) != 0)
                {
                    if (!ShandaPlayerFrames.TryMap(shapes[layer], gender, packed, out int result))
                        throw new InvalidOperationException("missing layer");
                    int x = result - shapes[layer] * 1200 - (gender == MirGender.Female ? 600 : 0);
                    color = pixels.GetPixel(x, layer);
                }
                else
                {
                    int offset = gender == MirGender.Male ? 0 : layer == 2 ? 416 : 808;
                    color = packedPixels.GetPixel(packed + offset, layer);
                    if (gender == MirGender.Female) red += 3;
                }
                if (color.ToArgb() != Color.FromArgb(red, packed >> 8, packed & 255).ToArgb())
                    throw new InvalidOperationException($"layer {layer}, mask {mask}, frame {packed}");
            }
            checks++;
        }
        Console.WriteLine("Two genders, eleven actions, eight directions, eight layer combinations.");
    }

    private static void VerifyLimits()
    {
        foreach (int bad in new[] { int.MinValue, -1, 12768, 20000, int.MaxValue })
            Check(!ShandaPlayerFrames.TryMap(bad, MirGender.Male, 0, out int i) && i == -1, "shape bounds");
        foreach (int bad in new[] { int.MinValue, -1, 808, 1615, int.MaxValue })
            Check(!ShandaPlayerFrames.TryMap(0, MirGender.Female, bad, out int i) && i == -1, "frame bounds");
        Check(!ShandaPlayerFrames.TryMap(0, (MirGender)2, 31, out _), "gender bounds");
    }

    private static void VerifyAllocations()
    {
        long before = GC.GetAllocatedBytesForCurrentThread();
        int sum = 0;
        for (int i = 0; i < 100000; i++)
        {
            ShandaPlayerFrames.TryMap(0, MirGender.Male, 32, out int index);
            sum += index;
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Check(sum == 6400000 && allocated == 0, $"walking lookup allocated {allocated} bytes");
    }
}