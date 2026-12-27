namespace Client.MirObjects
{
    // 图库里没有要的动作时，换一个有的来放，不让人和怪消失或停住。
    internal static class FrameFallback
    {
        private static readonly HashSet<string> Reported = new HashSet<string>();

        internal static TFrame Pick<TFrame>(Dictionary<MirAction, TFrame> frames, MirAction wanted, string owner, Action<string> report)
            where TFrame : class
        {
            if (frames == null || frames.Count == 0) return null;
            if (frames.TryGetValue(wanted, out TFrame frame) && frame != null) return frame;

            if (Reported.Count < 200 && Reported.Add(owner + "|" + wanted))
                report?.Invoke($"图库报错｜{owner}｜缺动作 {wanted}，先用别的动作代替");

            bool attack = wanted is MirAction.Attack1 or MirAction.Attack2 or MirAction.Attack3 or MirAction.Attack4 or MirAction.Attack5
                or MirAction.AttackRange1 or MirAction.AttackRange2 or MirAction.AttackRange3;
            if (attack && frames.TryGetValue(MirAction.Attack1, out frame) && frame != null) return frame;
            if (frames.TryGetValue(MirAction.Standing, out frame) && frame != null) return frame;
            return frames.Values.FirstOrDefault(x => x != null);
        }

        // 按朝向或阶段分开的图，超出份数时用最后一份。
        internal static T At<T>(List<T> sets, int index) => sets[Math.Clamp(index, 0, sets.Count - 1)];
    }
}
