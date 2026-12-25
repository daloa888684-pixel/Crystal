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

            uint oldObjectID = player.NPCObjectID;
            int oldScriptID = player.NPCScriptID;
            NPCPage oldPage = player.NPCPage;
            List<string> oldSpeech = player.NPCSpeech;
            var oldSuccess = new Dictionary<NPCSegment, bool>(player.NPCSuccess);

            NPCPage ran = null;
            player.NPCSpeech = new List<string>();
            player.NPCSuccess.Clear();

            IReadOnlyList<NPCPage> pages = routedPage == null ? NPCPages : [routedPage];
            for (int i = 0; i < pages.Count; i++)
            {
                NPCPage page = pages[i];
                if (!String.Equals(page.Key, key, StringComparison.CurrentCultureIgnoreCase)) continue;

                ran = page;

                bool previousBreak = page.BreakFromSegments;
                page.BreakFromSegments = false;
                try
                {
                    foreach (NPCSegment segment in page.SegmentList)
                    {
                        if (page.BreakFromSegments) break;
                        ProcessSegment(player, page, segment, LoadedObjectID);
                    }
                }
                finally
                {
                    page.BreakFromSegments = previousBreak;
                }
                if (firstOnly) break;
            }

            if (routedPage == null && ran != null && player.NPCSpeech.Count > 0)
            {
                //有文字：当成一次正常的默认 NPC 对话
                Response(player, ran);
                player.Enqueue(new S.NPCUpdate { NPCID = LoadedObjectID });
                return true;
            }

            //没文字：还原状态，玩家感觉不到
            player.NPCObjectID = oldObjectID;
            player.NPCScriptID = oldScriptID;
            player.NPCPage = oldPage;
            player.NPCSpeech = oldSpeech;
            player.NPCSuccess.Clear();
            foreach (var pair in oldSuccess) player.NPCSuccess[pair.Key] = pair.Value;

            return ran != null;
        }
    }
}
