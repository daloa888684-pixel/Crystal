namespace Client.MirObjects
{
    // 用得着就留着，一段时间没人用就放掉。
    internal sealed class TimedCache<TKey, TValue>
    {
        private sealed class Entry
        {
            internal TValue Value;
            internal long Used;
        }

        private readonly Dictionary<TKey, Entry> _entries = new Dictionary<TKey, Entry>();
        private readonly long _keep;
        private readonly Action<TValue> _release;
        private long _nextSweep;

        internal TimedCache(long keep, Action<TValue> release)
        {
            _keep = keep;
            _release = release;
        }

        internal int Count => _entries.Count;

        internal bool TryGet(TKey key, long now, out TValue value)
        {
            Sweep(now);
            if (_entries.TryGetValue(key, out Entry entry))
            {
                entry.Used = now;
                value = entry.Value;
                return true;
            }
            value = default;
            return false;
        }

        internal void Set(TKey key, long now, TValue value) => _entries[key] = new Entry { Value = value, Used = now };

        internal void Clear()
        {
            TValue[] all = _entries.Values.Select(x => x.Value).ToArray();
            _entries.Clear();
            foreach (TValue value in all) _release(value);
        }

        private void Sweep(long now)
        {
            if (now < _nextSweep) return;
            _nextSweep = now + _keep / 6;
            foreach (var old in _entries.Where(x => now - x.Value.Used > _keep).ToArray())
            {
                _entries.Remove(old.Key);
                _release(old.Value.Value);
            }
        }
    }
}
