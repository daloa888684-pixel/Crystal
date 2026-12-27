using S = ServerPackets;

namespace Server.MirObjects
{
    public partial class NPCScript
    {
        /// <summary>
        /// 执行触发页面（杀怪、捡物品等，见 ScriptTriggers）。
        /// 页面执行后有 #SAY 文字：和普通默认 NPC 页面一样弹出对话框；
        /// 没有文字：不发任何封包，并把玩家原来的 NPC 对话状态还原，不会关掉玩家正开着的商店/仓库。
        /// </summary>
        public bool CallTrigger(PlayerObject player, string key) => CallTriggerCore(player,key,false);

        internal bool CallScriptUiCallback(PlayerObject player,string key) => CallTriggerCore(player,key,true);

        private bool CallTriggerCore(PlayerObject player, string key, bool firstOnly, NPCPage routedPage = null)
        {
            key = key.ToUpper();

            using var run = ScriptRun.Begin();
            var state = new DialogState(player);

            NPCPage ran = null;
            player.NPCSpeech = new List<string>();
            player.NPCSuccess.Clear();

            IReadOnlyList<NPCPage> pages = routedPage == null ? NPCPages : [routedPage];
            for (int i = 0; i < pages.Count; i++)
            {
                NPCPage page = pages[i];
                if (!String.Equals(page.Key, key, StringComparison.CurrentCultureIgnoreCase)) continue;

                ran = page;

                try { RunSegments(page, segment => ProcessSegment(player, page, segment, LoadedObjectID)); }
                catch (Exception error) when (ScriptRun.Locate())
                {
                    ScriptRun.Halt();
                    ScriptRun.Report(error, this, key, "角色 " + player.Name);
                    state.Restore();
                    return true;
                }
                if (firstOnly) break;
            }

            if (routedPage == null && ran != null && player.NPCSpeech.Count > 0)
            {
                //有文字：当成一次正常的默认 NPC 对话
                try { Response(player, ran, true, state); }
                catch (Exception error) when (ScriptRun.Locate()) { ScriptRun.Report(error, this, key, "角色 " + player.Name); }
                player.Enqueue(new S.NPCUpdate { NPCID = LoadedObjectID });
                return true;
            }

            //没文字：还原状态，玩家感觉不到
            state.Restore();

            return ran != null;
        }
    }
}
