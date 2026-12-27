using Server.MirEnvir;

namespace Server.MirObjects
{
    public partial class PlayerObject
    {
        /// <summary>
        /// 把已经到点的 NPC 动作（GOTO 跳页这些）当场跑掉，DELAYGOTO 还没到时间的不动。下线前用。
        /// 只打上“已处理”的记号，不从列表里拿走：外面可能正在遍历这个列表。
        /// </summary>
        /// <returns>跑满次数还没完，返回 false。</returns>
        internal bool RunDueNpcActions(int limit)
        {
            for (int done = 0; Node != null; done++)
            {
                DelayedAction action = ActionList.Find(a => a.Type == DelayedType.NPC && !a.FlaggedToRemove && a.Time <= Envir.Time);
                if (action == null) return true;
                if (done >= limit) return false;
                try { Process(action); }
                catch (Exception ex) { MessageQueue.Enqueue($"{Name} 下线前跳转脚本页出错：" + ex); }
            }
            return true;
        }
    }
}
