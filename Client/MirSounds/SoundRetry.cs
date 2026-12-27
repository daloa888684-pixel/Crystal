namespace Client.MirSounds
{
    // 声卡没了以后隔多久再试。第一次 5 秒，一直不行就慢慢拉长到 1 分钟。
    internal sealed class SoundRetry
    {
        internal const long First = 5000, Longest = 60000;

        private readonly HashSet<string> _reported = new HashSet<string>();
        private long _wait = First, _next;

        internal bool Ready(long now) => now >= _next;

        internal void Failed(long now)
        {
            _next = now + _wait;
            _wait = Math.Min(_wait * 2, Longest);
        }

        internal void Worked()
        {
            _wait = First;
            _next = 0;
        }

        // 同一件事只记一次日志。
        internal bool ReportOnce(string what) => _reported.Count < 500 && _reported.Add(what);
    }
}
