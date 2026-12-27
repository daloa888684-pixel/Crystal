using Server.MirObjects;

namespace Server.MirEnvir
{
    public static partial class ScriptTriggers
    {
        private const int MaxFlush = 64;

        /// <summary>
        /// 人要下线了，把他排着队的触发先跑完。不然“脱装备”和“小退”挤在同一帧时，拆散套装、卸装备这些页会被丢掉，
        /// 页里要减掉的属性就一直留在身上。
        /// </summary>
        public static void FlushFor(PlayerObject player)
        {
            if (player?.Node == null) return;
            for (int done = 0; done < MaxFlush; done++)
            {
                //正在执行的那一批在 _working 里，跑过的已经标了 Done
                Pending next = _working.Find(p => !p.Done && p.Player == player) ?? _queue.Find(p => !p.Done && p.Player == player);
                if (next == null) return;
                Run(next);
            }
            MessageQueue.Instance.Enqueue($"脚本触发：{player.Name} 下线时还有没跑完的触发，超过 {MaxFlush} 条的没有执行");
        }
    }
}
