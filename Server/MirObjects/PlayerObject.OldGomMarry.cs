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

        /// <summary>脚本里提出的请求：谁提的、哪一种、到什么时候作废。</summary>
        private readonly Dictionary<string, (PlayerObject From, long Until)> _scriptAsked = new();

        internal void RememberAsk(string kind, PlayerObject from) => _scriptAsked[kind] = (from, Envir.Time + 60 * Settings.Second);

        /// <summary>请求还算不算数：60 秒之内，而且提出的人还在眼前。不是脚本提的只看人在不在眼前。</summary>
        internal bool AskStands(string kind, PlayerObject from) =>
            (!_scriptAsked.TryGetValue(kind, out var ask) || ask.From != from || Envir.Time <= ask.Until) &&
            from.CurrentMap == CurrentMap && Functions.InRange(from.CurrentLocation, CurrentLocation, Globals.DataRange);
    }
}
