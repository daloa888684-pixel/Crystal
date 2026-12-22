namespace Server.MirObjects
{
    public partial class PlayerObject
    {
        private List<ScriptHealthTicks> _scriptHealthTicks;

        internal void ScheduleScriptHealth(ScriptHealthTicks effect)
        {
            _scriptHealthTicks ??= new List<ScriptHealthTicks>();
            if (_scriptHealthTicks.Count < 32) _scriptHealthTicks.Add(effect);
        }

        private void ProcessScriptHealth()
        {
            if (_scriptHealthTicks == null) return;

            for (int i = _scriptHealthTicks.Count - 1; i >= 0; i--)
            {
                ScriptHealthTicks effect = _scriptHealthTicks[i];
                if (Envir.Time < effect.NextTick) continue;
                effect.Apply();
                if (effect.Remaining <= 0) _scriptHealthTicks.RemoveAt(i);
            }
            if (_scriptHealthTicks.Count == 0) _scriptHealthTicks = null;
        }
    }
}
