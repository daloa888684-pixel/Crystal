namespace Client
{
    // 物品格的两种锁。
    // 等服务端回话的锁：回话没来，过一会儿自己解开，不用小退。
    // 东西正放在窗口里的锁：不计时，由放它的窗口解开。
    internal struct ItemCellLock
    {
        internal const long ReplyWait = 5000;

        private bool _on, _held;
        private long _until;

        internal readonly bool On => _on;
        internal readonly bool Expired(long now) => _on && !_held && now >= _until;

        internal void Wait(long now)
        {
            _on = true;
            _held = false;
            _until = now + ReplyWait;
        }

        internal void Hold() => _on = _held = true;

        internal void Release() => _on = _held = false;
    }
}
