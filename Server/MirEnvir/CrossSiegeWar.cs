using System.Globalization;
using System.Text.Json;
using Server.MirDatabase;
using Server.MirObjects;
using S = ServerPackets;

namespace Server.MirEnvir;

internal sealed record CrossSiegeGuild(string Zone, int Index, string Name)
{
    internal string DisplayName => $"[{Zone}]{Name}";
}

internal sealed record CrossSiegeParticipant(string Zone, int Character, string Name, int GuildIndex);

internal sealed record CrossSiegeResult(string Id, DateTimeOffset StartsAt, DateTimeOffset EndsAt,
    CrossSiegeGuild Winner, CrossSiegeParticipant[] Participants);

internal static class CrossSiegeWar
{
    private sealed record Notice(string Id, string Message);
    private sealed record Battle(string Id, DateTimeOffset StartsAt, DateTimeOffset EndsAt);

    private static readonly Dictionary<(string Zone, int Index), GuildObject> Guilds = new();
    private static readonly Dictionary<int, CrossSiegeGuild> GuildKeys = new();
    private static readonly Dictionary<(string Zone, int Character), GuildMember> Members = new();
    private static readonly Dictionary<(string Zone, int Character), CrossSiegeParticipant> Participants = new();
    private static string directory;
    private static string node;
    private static bool schedulesBattle;
    private static int conquestIndex;
    private static DayOfWeek day;
    private static TimeOnly startTime;
    private static int minutes;
    private static Battle active;
    private static string previousNotice;
    private static CrossSiegeGuild previousWinner;

    internal static void Unload()
    {
        foreach (GuildObject guild in Guilds.Values) Envir.Main.Guilds.Remove(guild);
        directory = null;
        schedulesBattle = false;
    }

    internal static void Load(InIReader ini, string shared, string nodeId, bool center)
    {
        directory = shared;
        node = nodeId;
        Guilds.Clear();
        GuildKeys.Clear();
        Members.Clear();
        Participants.Clear();
        active = null;
        previousNotice = null;
        previousWinner = null;
        const string section = "CrossSiegeWar";
        schedulesBattle = center && ini.ReadBoolean(section, "Enabled", false);
        if (!schedulesBattle) return;
        conquestIndex = ini.ReadInt32(section, "ConquestIndex", 1);
        minutes = ini.ReadInt32(section, "DurationMinutes", 60);
        if (conquestIndex < 1 || minutes is < 1 or > 360 ||
            !Enum.TryParse(ini.ReadString(section, "Day", "Saturday"), true, out day) || !Enum.IsDefined(day) ||
            !TimeOnly.TryParseExact(ini.ReadString(section, "StartTime", "20:00"), "HH:mm",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out startTime))
        {
            schedulesBattle = false;
            MessageQueue.Instance.Enqueue("跨服沙城：攻城编号、日期、时间或时长不符合配置格式。");
            return;
        }
        previousWinner = Read<CrossSiegeResult>("war-latest.json")?.Winner;
    }

    internal static bool Manages(ConquestObject castle) =>
        schedulesBattle && castle.Info.Index == conquestIndex;

    internal static bool CanFight(PlayerObject player) =>
        active != null && player?.MyGuild != null && FindCastle() is { WarIsOn: true } castle &&
        castle.ContainsScriptWarArea(player);

    internal static bool IsBattleMap(int index) =>
        FindCastle() is { } castle && (index == castle.Info.MapIndex || index == castle.Info.PalaceIndex ||
            castle.Info.ExtraMaps.Contains(index));

    internal static void Register(PlayerObject player, CrossSiegeVisit visit)
    {
        if (!schedulesBattle || visit.GuildIndex < 1 || string.IsNullOrWhiteSpace(visit.GuildName)) return;
        var key = (visit.Zone, visit.GuildIndex);
        if (!Guilds.TryGetValue(key, out GuildObject guild))
        {
            var identity = new CrossSiegeGuild(visit.Zone, visit.GuildIndex, visit.GuildName);
            guild = new GuildObject(new GuildInfo(player, identity.DisplayName)
            {
                GuildIndex = ++Envir.Main.NextGuildID, NeedSave = false
            });
            Guilds.Add(key, guild);
            GuildKeys.Add(guild.Guildindex, identity);
            Envir.Main.Guilds.Add(guild);
            Members.Add((visit.Zone, visit.Character), guild.Ranks[0].Members[0]);
        }

        if (!Members.TryGetValue((visit.Zone, visit.Character), out GuildMember member) ||
            !guild.Ranks[0].Members.Contains(member))
        {
            member = new GuildMember();
            guild.Ranks[0].Members.Add(member);
            Members[(visit.Zone, visit.Character)] = member;
        }
        member.Id = player.Info.Index;
        member.Name = player.Info.Name;
        member.Player = player;
        member.Online = true;
        member.LastLogin = Envir.Main.Now;
        guild.Info.Membercount = guild.Ranks[0].Members.Count;
        player.MyGuild = guild;
        player.MyGuildRank = guild.Ranks[0];
        player.Info.GuildIndex = guild.Guildindex;
        player.Info.AMode = AttackMode.Guild;
    }

    internal static void Tick()
    {
        if (directory == null) return;
        try
        {
            if (schedulesBattle && FindCastle() is { } castle)
                ProcessBattle(castle, DateTimeOffset.Now);
            Notice notice = Read<Notice>("war-notice.json");
            if (notice == null || notice.Id == previousNotice) return;
            previousNotice = notice.Id;
            Envir.Main.Broadcast(new S.Chat { Message = notice.Message, Type = ChatType.System });
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            MessageQueue.Instance.Enqueue($"跨服攻城同步失败：{error.Message}");
        }
    }

    private static ConquestObject FindCastle() => Envir.Main.Conquests.FirstOrDefault(Manages);

    private static void ProcessBattle(ConquestObject castle, DateTimeOffset now)
    {
        if (active == null)
        {
            DateTime date = now.LocalDateTime.Date.AddDays(-((7 + (int)now.DayOfWeek - (int)day) % 7));
            DateTimeOffset starts = new(date + startTime.ToTimeSpan());
            DateTimeOffset ends = starts.AddMinutes(minutes);
            if (now < starts || now >= ends || castle.WarIsOn) return;
            string id = node + "-" + starts.UtcDateTime.ToString("yyyyMMddHHmm", CultureInfo.InvariantCulture);
            if (File.Exists(Path.Combine(directory, $"war-{id}.json"))) return;

            if (castle.Guild != null) castle.Guild.Conquest = null;
            castle.Guild = null;
            castle.GuildInfo.Owner = -1;
            if (previousWinner != null && Guilds.TryGetValue((previousWinner.Zone, previousWinner.Index), out GuildObject defender))
            {
                castle.Guild = defender;
                castle.GuildInfo.Owner = defender.Guildindex;
                defender.Conquest = castle;
            }
            Participants.Clear();
            active = new Battle(id, starts, ends);
            castle.StartType = ConquestType.Forced;
            castle.GameType = castle.Info.Game;
            castle.StartWar(castle.GameType);
            castle.WarEndTime = Envir.Main.Now.Add(ends - now);
            Write("war-notice.json", new Notice(id + ":open", $"跨服沙城已开启，预计 {ends:HH:mm} 结束。"));
        }

        foreach (PlayerObject player in Envir.Main.Players)
        {
            CrossSiegeVisit visit = player.Connection.CrossSiegeSession?.Visit;
            if (visit == null || player.MyGuild == null || !castle.ContainsScriptWarArea(player)) continue;
            Participants[(visit.Zone, visit.Character)] =
                new CrossSiegeParticipant(visit.Zone, visit.Character, visit.Name, visit.GuildIndex);
        }

        if (castle.WarIsOn && now < active.EndsAt) return;
        if (castle.WarIsOn) castle.EndWar(castle.GameType);
        CrossSiegeGuild winner = castle.Guild == null ? null : GuildKeys.GetValueOrDefault(castle.Guild.Guildindex);
        var result = new CrossSiegeResult(active.Id, active.StartsAt, now, winner, Participants.Values.ToArray());
        Write($"war-{active.Id}.json", result);
        Write("war-latest.json", result);
        Write("war-notice.json", new Notice(active.Id + ":end", winner == null
            ? "跨服沙城已结束，本场无人占领。"
            : $"跨服沙城已结束，归属 {winner.DisplayName}。"));
        previousWinner = winner;
        active = null;
    }

    private static T Read<T>(string file) where T : class
    {
        string path = Path.Combine(directory, file);
        return File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllText(path)) : null;
    }

    private static void Write<T>(string file, T item)
    {
        string path = Path.Combine(directory, file);
        string pending = path + ".tmp";
        File.WriteAllText(pending, JsonSerializer.Serialize(item));
        File.Move(pending, path, overwrite: true);
    }
}
