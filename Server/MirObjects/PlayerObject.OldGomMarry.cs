namespace Server.MirObjects
{
    public partial class PlayerObject
    {
        /// <summary>
        /// 正在由 NPC 脚本走结婚、离婚、拜师的流程：对方在脚本页面里点同意，不再弹引擎自己的窗口，
        /// 也不要求对方事先打开“允许求婚”“允许拜师”的开关。只在那一次请求里为真。
        /// </summary>
        internal bool ScriptAsks;

        /// <summary>谁向我提出了出师。引擎原来的师徒解除不问对方，这一步只有脚本流程用。</summary>
        internal PlayerObject LeaveMasterAsked;
    }
}
