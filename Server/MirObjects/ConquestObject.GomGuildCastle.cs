using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Server.MirEnvir;

namespace Server.MirObjects
{
    public partial class ConquestObject
    {
        private sealed record RunningWar(bool Forced, ConquestGame Game, DateTime End);

        private sealed class ScriptWarState
        {
            public DateTime LastWar { get; set; }
            public DateTime OwnerSince { get; set; }
            public int OwnerId { get; set; } = -1;
            public DateTime StartsAt { get; set; }
            public HashSet<int> Applicants { get; set; } = new();

            // 老登记没有这两项，仍然按原来的报名日期开战。
            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
            public RunningWar Ongoing { get; set; }
            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
            public DateTime QuietUntil { get; set; }
        }

        private ScriptWarState _scriptWar = new();
        private bool _scriptWarActive, _scriptWarChanged;
        private string ScriptWarPath => DurableStore.SiegeFile(Info.Index);

        internal DateTime ScriptLastWar => _scriptWar.LastWar;
        internal DateTime ScriptOwnerSince => _scriptWar.OwnerId == GuildInfo.Owner ? _scriptWar.OwnerSince : default;

        internal DateTime? ScriptWarDisplayStart(DateTime now)
        {
            if (WarIsOn) return WarStartTime != default ? WarStartTime : null;
            if (Info.WarLength < 1 || CrossSiegeWar.Manages(this)) return null;

            DateTime? scripted = _scriptWar.Applicants.Count > 0 && _scriptWar.StartsAt != default
                ? _scriptWar.StartsAt < now ? now : _scriptWar.StartsAt
                : null;
            if (Info.Type == ConquestType.Request && GuildInfo.AttackerID == -1) return scripted;

            DateTime? scheduled = NextStandardWar(now);
            return scripted is { } request && (scheduled == null || request < scheduled) ? request : scheduled;
        }

        private DateTime? NextStandardWar(DateTime now)
        {
            DateTime available = _quietUntil > now ? _quietUntil : now;
            DateTime? scheduled = ScheduledWar(available)?.Start;
            for (int days = 0; scheduled == null && days <= 7; days++)
            {
                DateTime next = available.Date.AddDays(days).AddHours(Info.StartHour);
                if (next >= available && CheckDay(next.DayOfWeek)) scheduled = next;
            }
            return scheduled;
        }

        internal string ScriptWarApplicantList(DateTime now)
        {
            const string empty = "当前没有待开战的行会";
            if (WarIsOn || Info.WarLength < 1 || CrossSiegeWar.Manages(this)) return empty;

            var applications = new Dictionary<int, DateTime?>();
            if (_scriptWar.StartsAt != default)
            {
                foreach (int id in _scriptWar.Applicants)
                    applications.Add(id, _scriptWar.StartsAt);
            }

            int standard = GuildInfo.AttackerID;
            if (standard > 0)
            {
                DateTime? scheduled = NextStandardWar(now);
                if (!applications.TryGetValue(standard, out var existing) || scheduled is { } date && date < existing)
                    applications[standard] = scheduled;
            }

            var groups = applications
                .Where(row => row.Key != GuildInfo.Owner)
                .Select(row => (Guild: Envir.GetGuild(row.Key), Date: row.Value?.Date))
                .Where(row => row.Guild != null)
                .GroupBy(row => row.Date, row => row.Guild.Name)
                .OrderBy(group => group.Key ?? DateTime.MaxValue);

            var output = new List<string>();
            foreach (var group in groups)
            {
                output.Add(group.Key?.ToString("yyyy年M月d日", CultureInfo.InvariantCulture) ?? "日期待安排");
                output.AddRange(group.OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                    .Select(name => "“" + PlainGuildName(name) + "”"));
            }
            return output.Count == 0 ? empty : string.Join("\\", output);
        }

        private static string PlainGuildName(string name)
        {
            var text = new StringBuilder(name.Length);
            foreach (char character in name)
                text.Append(character switch
                {
                    '<' => '＜', '>' => '＞', '\\' => '＼',
                    '\r' or '\n' or '\t' => ' ',
                    _ => character,
                });
            return text.ToString();
        }

        private void LoadScriptWar()
        {
            string text = DurableStore.OptionalText(ScriptWarPath);
            try
            {
                if (text != null)
                    _scriptWar = JsonSerializer.Deserialize<ScriptWarState>(text) ?? new ScriptWarState();
                _scriptWar.Applicants ??= new HashSet<int>();
                _quietUntil = _scriptWar.QuietUntil;
            }
            catch (JsonException ex)
            {
                MessageQueue.Instance.Enqueue($"读取攻城脚本记录失败 {ScriptWarPath}：{ex.Message}");
            }
        }

        private void SaveScriptWar(ScriptWarState state)
        {
            _scriptWar = state;
            _scriptWarChanged = true;
        }

        /// <summary>有改动才取，和账号、行会、城堡同一批提交。</summary>
        internal DurableStore.Extra CaptureScriptWar()
        {
            var file = PendingScriptWar();
            _scriptWarChanged = false;
            return file;
        }

        internal DurableStore.Extra PendingScriptWar() => _scriptWarChanged
            ? new DurableStore.Extra($"siege/{Info.Index}", JsonSerializer.SerializeToUtf8Bytes(_scriptWar)) : null;

        internal void RegisterScriptWar(IEnumerable<GuildObject> applicants, int days)
        {
            if (WarIsOn || Info.WarLength < 1) return;
            var ids = applicants.Where(g => g != Guild && !string.Equals(g.Name, Settings.NewbieGuild, StringComparison.OrdinalIgnoreCase))
                .Select(g => g.Guildindex).ToArray();
            if (ids.Length == 0) return;
            var state = new ScriptWarState
            {
                LastWar = _scriptWar.LastWar, OwnerSince = _scriptWar.OwnerSince, OwnerId = _scriptWar.OwnerId,
                QuietUntil = _scriptWar.QuietUntil,
                StartsAt = _scriptWar.StartsAt == default
                    ? Envir.Now.Date.AddDays(days).AddHours(Math.Clamp((int)Info.StartHour, 0, 23)) : _scriptWar.StartsAt,
                Applicants = new HashSet<int>(_scriptWar.Applicants),
            };
            state.Applicants.UnionWith(ids);
            SaveScriptWar(state);
        }

        private void RestoreRunningWar()
        {
            if (_scriptWar.Ongoing is not { } saved || CrossSiegeWar.Manages(this)) return;
            _scriptWarActive = !saved.Forced;
            StartType = saved.Forced ? ConquestType.Forced : ConquestType.Request;
            GameType = saved.Game;
            WarStartTime = _scriptWar.LastWar;
            WarEndTime = saved.End;
            if (Envir.Now >= WarEndTime)
            {
                // 停服期间到点，沿用上次落盘的城主，不重算占旗，也不补发开战或结算事件。
                if (_scriptWarActive && GuildInfo.AttackerID != -1)
                {
                    GuildInfo.AttackerID = -1;
                    GuildInfo.NeedSave = true;
                }
                CloseWar();
                return;
            }

            AtWar = true;
            _nextDefenseSave = Envir.Time + Settings.Minute;
            AtWarChanged(restoring: true);
        }

        private bool ProcessScriptWar()
        {
            if (_scriptWarActive || _scriptWar.Ongoing != null)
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
            if (!_scriptWarActive && _scriptWar.Ongoing == null) return;
            _scriptWar.Ongoing = null;
            if (_scriptWarActive)
            {
                _scriptWarActive = false;
                _scriptWar.Applicants.Clear();
                _scriptWar.StartsAt = default;
                ScheduleTimer = Envir.Time + Settings.Minute;
            }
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
