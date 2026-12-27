using Server.MirObjects;

namespace Server.MirEnvir
{
    public static partial class ScriptTriggers
    {
        //跑的过程中又冒出来的，最多再跑这么多条。脚本写成死循环也不会卡住下线和停服
        private const int MaxFlush = 64;

        /// <summary>
        /// 人要下线了，把他排着队的触发先跑完。不然“脱装备”和“小退”挤在同一帧时，拆散套装、卸装备这些页会被丢掉，
        /// 页里要减掉的属性就一直留在身上。页里用 GOTO 跳去的那一页也当场跑，免得只跑一半。
        /// </summary>
        public static void FlushFor(PlayerObject player)
        {
            if (player?.Node == null) return;
            try
            {
                bool cut = !player.RunDueNpcActions(MaxFlush);
                //下线那一刻已经排着的，有多少跑多少
                foreach (Pending pending in _working.Concat(_queue).Where(p => !p.Done && p.Player == player).ToList())
                {
                    if (player.Node == null) return;
                    Run(pending);
                    //有一页在兜圈子的话，后面每条只多给一点
                    cut |= !player.RunDueNpcActions(cut ? 8 : MaxFlush);
                }
                int extra = 0;
                while (player.Node != null)
                {
                    Pending next = _working.Find(p => !p.Done && p.Player == player) ?? _queue.Find(p => !p.Done && p.Player == player);
                    if (next == null) break;
                    if (extra++ >= MaxFlush) { cut = true; break; }
                    Run(next);
                    cut |= !player.RunDueNpcActions(cut ? 8 : MaxFlush);
                }
                if (cut) MessageQueue.Instance.Enqueue($"脚本触发：{player.Name} 下线时，触发页一直在引出新的触发或者 GOTO，多出来的没有执行。检查一下有没有页面互相跳个不停");
            }
            catch (Exception ex)
            {
                //这里出错不能耽误存档
                MessageQueue.Instance.Enqueue($"脚本触发：{player.Name} 下线前执行出错：" + ex);
            }
        }
    }
}
