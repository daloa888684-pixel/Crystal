using Server.MirEnvir;
using S = ServerPackets;

namespace Server.MirObjects
{
    public partial class PlayerObject
    {
        private sealed record NoticeCallback(int Id, uint ObjectId, int ScriptId, Map CancelMap, string Page);
        private int _nextScriptNoticeId;
        internal int NextScriptNoticeId() => --_nextScriptNoticeId;

        internal void DeliverScriptNotice(S.ScriptNotice notice)
        {
            if (Connection.SupportsScriptNotices)
                Enqueue(notice);
            else if (notice.Kind != S.ScriptNoticeKind.Clear)
                ReceiveChat(notice.Text.Replace("%d", notice.Seconds.ToString()), ChatType.Hint);
        }

        internal void ScheduleScriptNotice(S.ScriptNotice notice, string page, bool cancelOnMapChange)
        {
            Map map = cancelOnMapChange ? CurrentMap : null;
            var callback = new NoticeCallback(notice.Id, NPCObjectID, NPCScriptID, map, page);
            var action = new DelayedAction(DelayedType.ScriptNotice, Envir.Time + notice.Seconds * 1000L, callback);
            ScriptRun.Track(action);
            ActionList.Add(action);
        }

        internal void ClearScriptNotices(int id)
        {
            foreach (DelayedAction action in ActionList)
            {
                if (action.Type != DelayedType.ScriptNotice) continue;
                var callback = (NoticeCallback)action.Params[0];
                if (id == 0 || callback.Id == id) action.FlaggedToRemove = true;
            }
            DeliverScriptNotice(new S.ScriptNotice { Kind = S.ScriptNoticeKind.Clear, Id = id });
        }

        private void ClearMapScriptNotices(Map previous)
        {
            if (ReferenceEquals(previous, CurrentMap)) return;
            foreach (DelayedAction action in ActionList)
            {
                if (action.Type != DelayedType.ScriptNotice) continue;
                var callback = (NoticeCallback)action.Params[0];
                if (callback.CancelMap == null || ReferenceEquals(callback.CancelMap, CurrentMap)) continue;
                action.FlaggedToRemove = true;
                DeliverScriptNotice(new S.ScriptNotice { Kind = S.ScriptNoticeKind.Clear, Id = callback.Id });
            }
        }

        private void CompleteScriptNotice(DelayedAction action)
        {
            var callback = (NoticeCallback)action.Params[0];
            if (callback.CancelMap != null && !ReferenceEquals(CurrentMap, callback.CancelMap)) return;
            CompleteNPC(new object[] { callback.ObjectId, callback.ScriptId, callback.Page });
        }
    }
}
