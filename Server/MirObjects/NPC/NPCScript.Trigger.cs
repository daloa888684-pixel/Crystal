using S = ServerPackets;

namespace Server.MirObjects
{
    public partial class NPCScript
    {
        /// <summary>
        /// 执行触发页面（杀怪、捡物品等，见 ScriptTriggers）。
        /// 页面执行后有 #SAY 文字：和普通默认 NPC 页面一样弹出对话框；
        /// 没有文字也没有骰子时，还原玩家原来的对话，保留正开着的商店或仓库。
        /// </summary>
        public bool CallTrigger(PlayerObject player, string key) => CallTriggerCore(player,key,false);

        internal bool CallScriptUiCallback(PlayerObject player,string key) => CallTriggerCore(player,key,true);

        internal static void RunTransientDialog(PlayerObject player, Action show)
        {
            var state = new DialogState(player);
            try { show(); }
            finally { state.Restore(); }
        }

        private bool CallTriggerCore(PlayerObject player, string key, bool firstOnly, NPCPage routedPage = null)
        {
            key = key.ToUpper();

            // 自动事件的当场跳转和本页一起执行。界面按钮回调不从这里取得许可。
            bool automatic = !firstOnly || routedPage != null;
            using var run = ScriptRun.Begin(automatic && player.Dead ? player : null);
            var state = new DialogState(player);
            using var rolls = new ClassicGomDice.TriggerRolls(player);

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

            if (ran == null || (!rolls.Any && (routedPage != null || player.NPCSpeech.Count == 0)))
            {
                state.Restore();
                return ran != null;
            }

            // 即使没有文字，动画结束后也要把结果送回这次触发的 NPC。
            if (player.NPCSpeech.Count > 0)
            {
                try { Response(player, ran, true, state); }
                catch (Exception error) when (ScriptRun.Locate())
                {
                    ScriptRun.Report(error, this, key, "角色 " + player.Name);
                    if (!state.Shown) state.Restore();
                    return true;
                }
            }
            player.Enqueue(new S.NPCUpdate { NPCID = LoadedObjectID });
            rolls.Send();
            return true;
        }
    }
}
