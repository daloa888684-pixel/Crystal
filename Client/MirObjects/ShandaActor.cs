using Client.MirGraphics;

namespace Client.MirObjects;

internal sealed class ShandaActor(MLibrary library, FrameSet frames, int length)
{
    internal MLibrary Library => library;
    internal FrameSet Frames => frames;
    internal int Start => frames[MirAction.Standing].Start;

    private bool Present(int index) => (uint)(index - Start) < (uint)length &&
        library.GetSize(index) is { Width: > 0, Height: > 0 };

    private int[] standing;

    // 缺帧只回退到本槽位，优先保留朝向。每只怪首次缺图时才查并记下备用帧。
    internal int Picture(int index, MirDirection direction)
    {
        if (Present(index)) return index;
        standing ??= FindStanding();
        return standing[(uint)direction < 8 ? (int)direction : 0];
    }

    private int[] FindStanding()
    {
        var pose = frames[MirAction.Standing];
        var result = new int[8];
        int first = -1;
        for (int d = 0; d < result.Length; d++)
        {
            result[d] = -1;
            for (int i = 0; i < pose.Count; i++)
            {
                int candidate = pose.Start + d * pose.OffSet + i;
                if (!Present(candidate)) continue;
                result[d] = candidate;
                if (first < 0) first = candidate;
                break;
            }
        }

        if (first < 0)
            for (int i = Start; i < Start + length; i++)
                if (Present(i)) { first = i; break; }

        for (int d = 0; d < result.Length; d++)
            if (result[d] < 0) result[d] = first;
        return result;
    }

    // 普通提示框预览面向左下的站姿。高级标签给的是本只怪的相对帧号。
    internal static bool Preview(int image, bool npc, int? frame, out MLibrary library, out int index)
    {
        var resources = Settings.Originals;
        var actor = npc ? resources?.Npc(image) : resources?.Monster(image);
        if (actor != null)
        {
            library = actor.Library;
            int offset = frame ?? (npc ? 0 : 5 * actor.Frames[MirAction.Standing].OffSet);
            index = actor.Picture(actor.Start + offset, npc ? MirDirection.Up : MirDirection.DownLeft);
            return index >= 0;
        }

        var list = npc ? Libraries.NPCs : Libraries.Monsters;
        library = list != null && (uint)image < (uint)list.Length ? list[image] : null;
        index = frame ?? (npc ? 0 : 20);
        return library != null;
    }
}
