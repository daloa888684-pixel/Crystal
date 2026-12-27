using System.Globalization;
using System.Text.Json;
using Server.MirEnvir;

namespace Server.MirObjects
{
    public partial class ConquestObject
    {
        private sealed class ScriptWarState
        {
            public DateTime LastWar { get; set; }
            public DateTime OwnerSince { get; set; }
            public int OwnerId { get; set; } = -1;
            public DateTime StartsAt { get; set; }
            public HashSet<int> Applicants { get; set; } = new();
        }

        private ScriptWarState _scriptWar = new();
        private bool _scriptWarActive;
        private string ScriptWarPath => Path.Combine(Settings.ConquestsPath, $"{Info.Index}.script-war.json");

        internal DateTime ScriptLastWar => _scriptWar.LastWar;
        internal DateTime ScriptOwnerSince => _scriptWar.OwnerId == GuildInfo.Owner ? _scriptWar.OwnerSince : default;

        private void LoadScriptWar()
        {
            try
            {
                if (File.Exists(ScriptWarPath))
                    _scriptWar = JsonSerializer.Deserialize<ScriptWarState>(File.ReadAllText(ScriptWarPath)) ?? new ScriptWarState();
                _scriptWar.Applicants ??= new HashSet<int>();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                MessageQueue.Instance.Enqueue($"读取攻城脚本记录失败 {ScriptWarPath}：{ex.Message}");
            }
        }

        private bool SaveScriptWar(ScriptWarState state)
        {
            string temporary = ScriptWarPath + ".tmp";
            try
            {
                Directory.CreateDirectory(Settings.ConquestsPath);
                File.WriteAllText(temporary, JsonSerializer.Serialize(state));
                File.Move(temporary, ScriptWarPath, overwrite: true);
                _scriptWar = state;
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                MessageQueue.Instance.Enqueue($"保存攻城脚本记录失败 {ScriptWarPath}：{ex.Message}");
                return false;
            }
        }

        internal void RegisterScriptWar(IEnumerable<GuildObject> applicants, int days)
        {
            if (WarIsOn || Info.WarLength < 1) return;
            var ids = applicants.Where(g => g != Guild && !string.Equals(g.Name, Settings.NewbieGuild, StringComparison.OrdinalIgnoreCase))
                .Select(g => g.Guildindex).ToArray();
            if (ids.Length == 0) return;
            var state = new ScriptWarState
            {
                LastWar = _scriptWar.LastWar, OwnerSince = _scriptWar.OwnerSince, OwnerId = _scriptWar.OwnerId,
                StartsAt = _scriptWar.StartsAt == default
                    ? Envir.Now.Date.AddDays(days).AddHours(Math.Clamp((int)Info.StartHour, 0, 23)) : _scriptWar.StartsAt,
                Applicants = new HashSet<int>(_scriptWar.Applicants),
            };
            state.Applicants.UnionWith(ids);
            SaveScriptWar(state);
        }

        private bool ProcessScriptWar()
        {
            if (_scriptWarActive)
            {
                if (WarIsOn && Envir.Now >= WarEndTime) EndWar(GameType);
                return true;
            }
            if (WarIsOn || _scriptWar.Applicants.Count == 0 || Envir.Now < _scriptWar.StartsAt) return false;
            _scriptWarActive = true;
            StartType = ConquestType.Request;
            GameType = Info.Game;
            WarStartTime = Envir.Now;
            WarEndTime = Envir.Now.AddMinutes(Info.WarLength);
            StartWar(GameType);
            return true;
        }

        private bool EligibleScriptAttacker(int guildId) =>
            guildId == GuildInfo.AttackerID || (_scriptWarActive && _scriptWar.Applicants.Contains(guildId));

        private void RecordWarStarted()
        {
            _scriptWar.LastWar = Envir.Now;
            SaveScriptWar(_scriptWar);
        }

        private void RecordScriptOwner()
        {
            if (_scriptWar.OwnerId == GuildInfo.Owner && _scriptWar.OwnerSince != default) return;
            _scriptWar.OwnerId = GuildInfo.Owner;
            _scriptWar.OwnerSince = GuildInfo.Owner >= 0 ? Envir.Now : default;
            SaveScriptWar(_scriptWar);
        }

        private void CompleteScriptWar()
        {
            if (!_scriptWarActive) return;
            _scriptWarActive = false;
            _scriptWar.Applicants.Clear();
            _scriptWar.StartsAt = default;
            ScheduleTimer = Envir.Time + Settings.Minute;
            SaveScriptWar(_scriptWar);
        }

        // 行会解散以后，城堡、报名和积分里都不再留着它。城库的钱留给下一任城主。
        internal void ForgetGuild(GuildObject guild)
        {
            if (Guild == guild || GuildInfo.Owner == guild.Guildindex)
            {
                Guild = null;
                guild.Conquest = null;
                GuildInfo.Owner = -1;
                GuildInfo.NPCRate = 0;
                RecordScriptOwner();
                GuildInfo.NeedSave = true;
            }
            if (GuildInfo.AttackerID == guild.Guildindex)
            {
                GuildInfo.AttackerID = -1;
                GuildInfo.NeedSave = true;
            }
            if (_scriptWar.Applicants.Remove(guild.Guildindex))
            {
                if (_scriptWar.Applicants.Count == 0 && !_scriptWarActive) _scriptWar.StartsAt = default;
                SaveScriptWar(_scriptWar);
            }
            KingPoints.Remove(guild);
            foreach (var (flag, points) in ControlPoints)
            {
                points.Remove(guild);
                if (flag.Guild == guild) flag.Guild = null;
            }
            foreach (var flag in FlagList)
                if (flag.Guild == guild) flag.Guild = null;
        }

        internal bool ContainsScriptWarArea(PlayerObject player) =>
            player.CurrentMap != null &&
            ((player.CurrentMap == ConquestMap &&
              (Info.FullMap || Functions.InRange(Info.Location, player.CurrentLocation, Info.Size))) ||
             player.CurrentMap == PalaceMap || Info.ExtraMaps.Contains(player.CurrentMap.Info.Index));

        internal bool CheckScriptGate(string state, string index)
        {
            int gateId = -1;
            if (index.Length > 0 && !int.TryParse(index, NumberStyles.Integer, CultureInfo.InvariantCulture, out gateId))
                return false;
            return GateList.Where(g => g.Gate != null && (gateId == -1 || g.Index == gateId)).Any(g =>
                state.ToUpperInvariant() switch
                {
                    "损坏" or "0" or "BROKEN" => g.Gate.Dead,
                    "开启" or "1" or "OPEN" => !g.Gate.Dead && !g.Gate.Closed,
                    "关闭" or "2" or "CLOSED" => !g.Gate.Dead && g.Gate.Closed,
                    _ => false,
                });
        }
    }
}
