using S = ServerPackets;

namespace Server.MirObjects
{
    public partial class PlayerObject
    {
        private long _runTrailExpiry;

        internal void SetRunTrail(bool enabled, int seconds)
        {
            _runTrailExpiry = enabled ? seconds == 0 ? long.MaxValue : Envir.Time + seconds * 1000L : 0;
            foreach (PlayerObject viewer in CurrentMap.Players)
            {
                if (Functions.InRange(CurrentLocation, viewer.CurrentLocation, Globals.DataRange))
                    SendRunTrail(viewer, includeDisabled: true);
            }
        }

        internal void SendRunTrail(HumanObject viewer, bool includeDisabled = false)
        {
            if (viewer?.Connection?.SupportsScriptRunTrail != true) return;
            long expiry = _runTrailExpiry;
            bool enabled = expiry > Envir.Time;
            if (!enabled && !includeDisabled) return;
            viewer.Enqueue(new S.ScriptRunTrail
            {
                ObjectId = ObjectID,
                Enabled = enabled,
                RemainingMilliseconds = enabled && expiry != long.MaxValue ? (int)(expiry - Envir.Time) : 0,
            });
        }
    }
}
