using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Server.MirDatabase;
using Server.MirObjects;

namespace Server.MirEnvir
{
    internal static class GomScriptValues
    {
        private sealed class RecentCombat
        {
            public string MonsterName = string.Empty;
            public int MonsterX, MonsterY;
            public string LastKiller = string.Empty;
            public bool KilledByHuman; //LASTKILLBYHUM（claude/gom-cmd4-misc）
        }

        private static readonly ConditionalWeakTable<PlayerObject, RecentCombat> Combat = new();
        private static readonly Regex Tokens = new(@"<\$([A-Z_]+|VALUE[1-9][0-9]?)>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static string _serverName = ScriptZoneName.DefaultName;
        private static long _nextSettingsRead;
        private static long _nextRankUpdate;
        private static string _highestLevel = string.Empty, _highestPk = string.Empty;

        internal static void RememberMonster(PlayerObject player, MonsterObject monster)
        {
            var combat = Combat.GetOrCreateValue(player);
            combat.MonsterName = monster.Info.GameName;
            combat.MonsterX = monster.CurrentLocation.X;
            combat.MonsterY = monster.CurrentLocation.Y;
        }

        internal static void RememberDeath(PlayerObject player)
        {
            var combat = Combat.GetOrCreateValue(player);
            combat.LastKiller = player.LastHitter?.Name ?? string.Empty;
            combat.KilledByHuman = player.LastHitter is HumanObject;
        }

        /// <summary>最近一次是不是死在玩家手里。</summary>
        internal static bool KilledByHuman(PlayerObject player) => Combat.TryGetValue(player, out var combat) && combat.KilledByHuman;

        private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

        private static string ServerName()
        {
            long now = Environment.TickCount64;
            if (_nextSettingsRead > now) return _serverName;
            _nextSettingsRead = now + 5000;
            try
            {
                _serverName = ScriptZoneName.ReadSaved(createIfMissing: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                MessageQueue.Instance.Enqueue($"读取脚本服务器名称失败：{ex.Message}");
            }
            return _serverName;
        }

        private static void RefreshLeaders()
        {
            if (_nextRankUpdate > Envir.Main.Time) return;
            _nextRankUpdate = Envir.Main.Time + 5000;
            CharacterInfo highest = null;
            CharacterInfo mostPk = null;
            foreach (CharacterInfo info in Envir.Main.CharacterList)
            {
                if (info.Deleted || info.AccountInfo?.AdminAccount == true) continue;
                if (highest == null || info.Level > highest.Level ||
                    info.Level == highest.Level && info.Experience > highest.Experience) highest = info;
                if (mostPk == null || info.PKPoints > mostPk.PKPoints ||
                    info.PKPoints == mostPk.PKPoints && info.Level > mostPk.Level) mostPk = info;
            }
            _highestLevel = highest == null ? string.Empty : $"{highest.Name}:{highest.Level}";
            _highestPk = mostPk == null ? string.Empty : $"{mostPk.Name}:{mostPk.PKPoints}";
        }

        internal static ConquestObject Castle(PlayerObject player)
        {
            Map map = player?.CurrentMap;
            return map?.tempConquest ?? map?.Conquest.FirstOrDefault() ?? player?.MyGuild?.Conquest ??
                Envir.Main.Conquests.FirstOrDefault();
        }

        private static string ItemArgument(PlayerObject player, string key)
        {
            if (player != null && ScriptTriggers.TryGetArg(player, key, out string value)) return value;
            return key == "CURITEMNAME" ? string.Empty : "0";
        }

        internal static string ReplaceTokens(PlayerObject player, string input)
        {
            if (string.IsNullOrEmpty(input) || !input.Contains("<$")) return input;
            return Tokens.Replace(input, match =>
            {
                string token = match.Groups[1].Value.ToUpperInvariant();
                if (token.StartsWith("VALUE", StringComparison.Ordinal) && int.TryParse(token.AsSpan(5), out int field))
                {
                    Stat stat = EtElementCatalog.Resolve(field - 1);
                    return stat == Stat.Unknown ? match.Value : Number(player?.Stats?[stat] ?? 0);
                }
                RecentCombat combat = null;
                if (player != null) Combat.TryGetValue(player, out combat);
                return token switch
                {
                    "KILLMONNAME" => combat?.MonsterName ?? string.Empty,
                    "KILLMONX" => Number(combat?.MonsterX ?? 0),
                    "KILLMONY" => Number(combat?.MonsterY ?? 0),
                    "KILLER" => player?.LastHitter?.Name ?? combat?.LastKiller ?? string.Empty,
                    "LASTKILLER" => combat?.LastKiller ?? string.Empty,
                    "LOGINTIME" => player?.Info?.LastLoginDate is DateTime login && login > DateTime.MinValue
                        ? ScriptLang.ToLocal(DateTime.SpecifyKind(login, DateTimeKind.Utc)).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) : string.Empty,
                    "LOGINLONG" => player == null || player.Info.LastLoginDate <= DateTime.MinValue ? "0" :
                        Number(Math.Max(0, (long)(ScriptLang.UtcNow - player.Info.LastLoginDate).TotalSeconds)),
                    "EXP" => Number(player?.Experience ?? 0),
                    "MAXEXP" => Number(player?.MaxExperience ?? 0),
                    "SERVERNAME" => ServerName(),
                    "YEAR" => Number(ScriptLang.LocalNow.Year),
                    "MONTH" => Number(ScriptLang.LocalNow.Month),
                    "DAY" => Number(ScriptLang.LocalNow.Day),
                    "MINUTE" => Number(ScriptLang.LocalNow.Minute),
                    "SLAVECOUNT" => Number(player?.Pets.Count(p => !p.Dead && p.Node != null && p.Race == ObjectType.Monster) ?? 0),
                    "GROUPMEMBERCOUNT" => Number(player?.GroupMembers?.Count ?? 0),
                    "LUCK" => Number(player?.Stats[Stat.Luck] ?? 0),
                    "IPADDR" => player?.Connection?.IPAddress ?? string.Empty,
                    "CASTLENAME" => Castle(player)?.Info.Name ?? string.Empty,
                    "CASTLEGOLD" => Number(Castle(player)?.GuildInfo.GoldStorage ?? 0),
                    "HIGHLEVELINFO" => ReadLeader(pk: false),
                    "HIGHPKINFO" => ReadLeader(pk: true),
                    "RANKNAME" => player?.MyGuildRank?.Name ?? string.Empty,
                    "GUILDBUILDPOINT" or "GUILDAURAEPOINT" or "GUILDSTABILITYPOINT" or "GUILDFLOURISHPOINT" =>
                        Number(player?.MyGuild?.Info.GetDevelopment(GuildInfo.GetDevelopmentIndex(token, false)) ?? 0),
                    "CURITEMNAME" or "CURRTEMNAME" => ItemArgument(player, "CURITEMNAME"),
                    "CURITEMDURA" or "CURRTEMDURA" => ItemArgument(player, "CURITEMDURA"),
                    "CURITEMMAKEINDEX" or "CURRTEMMAKEINDEX" => ItemArgument(player, "CURITEMMAKEINDEX"),
                    "SCREENWIDTH" => Number(player?.Connection?.ScriptViewportWidth ?? 0),
                    "SCREENHEIGHT" => Number(player?.Connection?.ScriptViewportHeight ?? 0),
                    _ => match.Value,
                };
            });
        }

        private static string ReadLeader(bool pk)
        {
            RefreshLeaders();
            return pk ? _highestPk : _highestLevel;
        }
    }
}
