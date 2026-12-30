using System.Globalization;
using System.Text.RegularExpressions;
using Server.MirDatabase;
using Server.MirEnvir;

namespace Server.MirObjects
{
    public partial class NPCSegment
    {
        private bool ParseGuildCastle(string line, List<NPCActions> actions)
        {
            string[] parts = ParseArguments(ScriptLangTokens(line).ToArray());
            if (parts.Length == 0) return false;
            string command = parts[0].ToUpperInvariant();
            if (command == "SUBMITCASTLEWAR" && actions != null)
            {
                if (parts.Length != 4) return InvalidCost(actions, "应写 SUBMITCASTLEWAR 城堡编号 报名天数 物品名");
                actions.Add(new NPCActions(ActionType.GomGuildCastle, command, parts[1], parts[2], parts[3]));
                return true;
            }
            int count = command switch
            {
                "CHECKUNDERWAR" or "CHECKCASTLEWARAREA" or "CHECKINWARAREA" => -1,
                "CHECKCASTLEWAR" => -2,
                "MAPHUMISSAMEGUILD" => -2,
                "CHECKWARGUILD" or "CHECKALLYGUILD" or "CHECKCASTLEDOOR" => -2,
                "CASTLEWARAY" or "CASTLECHANGEDAY" => -3,
                "CHECKGUILDMEMBERMAXLIMITCOUNT" => -4,
                "ADDGUILD" or "CHANGEGUILDMASTER" or "DELGUILDMASTER" or "ADDTOCASTLEWARLIST" => 2,
                "ADDATTACKSABUKALL" => 1,
                "ADDGUILDMEMBERCOUNT" or "SETGUILDWAR" or "ADDWARGUILD" => 3,
                "CHANGEGUILDMEMBERMAXLIMITCOUNT" or "ADDGUILDHUMVAR" or "GUILDSAVETOLIST" or "SORTGUILDTOLIST" => 4,
                _ => 0,
            };
            if (count == 0)
                count = GuildInfo.GetDevelopmentIndex(command, check: true) >= 0 ? -3 :
                    GuildInfo.GetDevelopmentIndex(command, check: false) >= 0 ? 3 : 0;
            if (count == 0) return false;
            bool check = actions == null;
            if (check != (count < 0) || parts.Length < Math.Abs(count))
            {
                GomWarn($"行会攻城脚本用法无效：{line}（{Key}）");
                if (check) CheckList.Add(new NPCChecks(CheckType.GomGuildCastle, "INVALID"));
                return true;
            }
            parts[0] = command;
            if (check) CheckList.Add(new NPCChecks(CheckType.GomGuildCastle, parts));
            else actions.Add(new NPCActions(ActionType.GomGuildCastle, parts));
            return true;
        }

        private bool RunGuildCastleCheck(PlayerObject player, IList<string> p)
        {
            string Get(int i) => i < p.Count ? SLValue(player, p[i]) : string.Empty;

            int development = GuildInfo.GetDevelopmentIndex(p[0], check: true);
            if (development >= 0)
                return player?.MyGuild != null && p.Count == 3 &&
                    TryGuildNumber(Get(2), 0, int.MaxValue, out int expected) &&
                    CompareGuildValue(player.MyGuild.Info.GetDevelopment(development), Get(1), expected);

            switch (p[0])
            {
                case "CHECKGUILDMEMBERMAXLIMITCOUNT":
                    var guild = ScriptGuild(player, Get(1));
                    return guild != null && TryGuildNumber(Get(3), 0, int.MaxValue, out int count) &&
                        CompareGuildValue(guild.Info.MemberCap, Get(2), count);
                case "MAPHUMISSAMEGUILD":
                    Map map = p.Count == 2 ? player?.CurrentMap : VFMap(player, Get(1));
                    if (map == null || !TryGuildNumber(Get(p.Count - 1), 0, 1, out int ignore)) return false;
                    return map.Players.Select(pl => pl.MyGuild).Where(g => g != null || ignore == 0)
                        .Distinct().Take(2).Count() == 1 && map.Players.Any(pl => pl.MyGuild != null);
                case "CHECKWARGUILD":
                case "CHECKALLYGUILD":
                    GuildObject left = p.Count > 2 ? ScriptGuild(player, Get(1)) : player?.MyGuild;
                    GuildObject right = ScriptGuild(player, Get(p.Count - 1));
                    return left != null && right != null && left != right &&
                        (p[0] == "CHECKWARGUILD" ? left.IsEnemy(right) : left.AllyGuilds.Contains(right));
                case "CHECKCASTLEWAR":
                    return p.Count == 2 && TryGuildNumber(Get(1), 0, Envir.Conquests.Count - 1, out int castleIndex) &&
                        Envir.Conquests[castleIndex].WarIsOn;
                case "CHECKINWARAREA":
                    return p.Count == 1 && player != null && Envir.Conquests.Any(conquest => conquest.ContainsScriptWarArea(player));
                case "CHECKUNDERWAR":
                    return ScriptCastle(player, Get(1))?.WarIsOn == true;
                case "CHECKCASTLEWARAREA":
                    var area = ScriptCastle(player, Get(1));
                    return player != null && area != null && area.ContainsScriptWarArea(player);
                case "CASTLEWARAY":
                case "CASTLECHANGEDAY":
                    var castle = ScriptCastle(player, p.Count > 3 ? Get(1) : string.Empty);
                    if (castle == null || !TryGuildNumber(Get(p.Count - 1), 0, int.MaxValue, out int days)) return false;
                    DateTime since = p[0] == "CASTLEWARAY" ? castle.ScriptLastWar : castle.ScriptOwnerSince;
                    return since != default && CompareGuildValue((Envir.Now.Date - since.Date).Days, Get(p.Count - 2), days);
                case "CHECKCASTLEDOOR":
                    return ScriptCastle(player, p.Count > 2 ? Get(1) : string.Empty)?.CheckScriptGate(
                        Get(p.Count > 2 ? 2 : 1), p.Count > 3 ? Get(3) : string.Empty) == true;
                default:
                    return false;
            }
        }

        private static bool SubmitCastleWar(PlayerObject player, IList<string> p)
        {
            if (!TryScriptCastleNumber(p[1], out var castle)) return false;
            if (!TryGuildNumber(p[2], 0, 365, out int days)) return ScriptPoint.Reject("报名天数应在 0 到 365 之间");
            return FindGomItemInfo(p[3]) is { } item && castle.SubmitSiege(player, item, days);
        }

        private void RunGuildCastleAct(PlayerObject player, IList<string> p)
        {
            string Get(int i) => i < p.Count ? SLValue(player, p[i]) : string.Empty;

            int development = GuildInfo.GetDevelopmentIndex(p[0], check: false);
            if (development >= 0)
            {
                if (player?.MyGuild != null && p.Count == 3 && Get(1) is "+" or "-" &&
                    TryGuildNumber(Get(2), 0, int.MaxValue, out int amount))
                    player.MyGuild.Info.AdjustDevelopment(development, Get(1) == "+" ? amount : -amount);
                return;
            }

            switch (p[0])
            {
                case "ADDGUILD":
                    var owner = p.Count > 2 ? Envir.GetPlayer(Get(2)) : player;
                    if (!PlayerObject.TryGuildName(Get(1), out string name))
                    {
                        ScriptPoint.Reject(PlayerObject.GuildNameHint);
                        owner?.ReceiveChat(PlayerObject.GuildNameHint, ChatType.System);
                        break;
                    }
                    if (owner == null) ScriptPoint.Reject("找不到要创建行会的玩家");
                    else owner.CreateGuild(name);
                    break;
                case "CHANGEGUILDMASTER":
                case "DELGUILDMASTER":
                    var ranks = p.Count > 2 ? ScriptGuild(player, Get(1)) : player?.MyGuild;
                    ranks?.SetScriptLeader(Get(p.Count - 1), p[0] == "CHANGEGUILDMASTER");
                    break;
                case "ADDGUILDMEMBERCOUNT":
                    if (player?.MyGuildRank?.Index == 0)
                        AdjustGuildCap(player.MyGuild, Get(1), Get(2));
                    break;
                case "CHANGEGUILDMEMBERMAXLIMITCOUNT":
                    AdjustGuildCap(ScriptGuild(player, Get(1)), Get(2), Get(3));
                    break;
                case "ADDGUILDHUMVAR":
                    var sumGuild = ScriptGuild(player, Get(1));
                    if (!SLVarRef(player, p[2], out var variable) || variable.IsString ||
                        variable.Scope != ScriptVars.VarScope.Player) return;
                    long sum = 0;
                    foreach (PlayerObject member in ScriptGuildMembers(sumGuild))
                    {
                        long next = ScriptVars.GetInt(member, variable);
                        if (next > 0 && sum > long.MaxValue - next) { sum = long.MaxValue; break; }
                        if (next < 0 && sum < long.MinValue - next) { sum = long.MinValue; break; }
                        sum += next;
                    }
                    SLSet(player, p[3], sum);
                    break;
                case "GUILDSAVETOLIST":
                    var exportGuild = ScriptGuild(player, Get(2));
                    if (exportGuild == null) return;
                    string template = string.Join(" ", p.Skip(3));
                    if (template.Length >= 2 && template[0] == '"' && template[^1] == '"')
                        template = template[1..^1];
                    WriteScriptGuildList(player, p[1], ScriptGuildMembers(exportGuild)
                        .OrderBy(member => member.Name, StringComparer.OrdinalIgnoreCase)
                        .Select(member => Regex.Replace(template, @"<\$[^>]+>", token => ReplaceValue(member, token.Value))
                            .Replace("\r", " ").Replace("\n", " ")).ToList());
                    break;
                case "SORTGUILDTOLIST":
                    if (!TryGuildNumber(Get(2), 0, 1, out int order) || !TryGuildNumber(Get(3), 0, 1, out int layout)) return;
                    var rows = Envir.Guilds.Select(g => (g.Name, Online: ScriptGuildMembers(g).Count()));
                    var sorted = order == 0 ? rows.OrderByDescending(row => row.Online) : rows.OrderBy(row => row.Online);
                    WriteScriptGuildList(player, p[1], sorted.ThenBy(row => row.Name, StringComparer.OrdinalIgnoreCase)
                        .Select(row => layout == 0 ? row.Name : $"{row.Name}:{row.Online}").ToList());
                    break;
                case "SETGUILDWAR":
                case "ADDWARGUILD":
                    var guild = ScriptGuild(player, Get(1));
                    var other = ScriptGuild(player, Get(2));
                    if (guild == null || other == null || guild == other) return;
                    string state = p[0] == "SETGUILDWAR" ? Get(3).ToUpperInvariant() : string.Empty;
                    if (state is "ALLY" or "UNALLY")
                    {
                        if (state == "ALLY" && !guild.IsEnemy(other) && !guild.AllyGuilds.Contains(other))
                        {
                            guild.AllyGuilds.Add(other);
                            other.AllyGuilds.Add(guild);
                        }
                        else if (state == "UNALLY")
                        {
                            guild.AllyGuilds.Remove(other);
                            other.AllyGuilds.Remove(guild);
                        }
                        guild.UpdatePlayersColours();
                        other.UpdatePlayersColours();
                        return;
                    }
                    if (state == "0")
                    {
                        var war = Envir.GuildsAtWar.FirstOrDefault(w => (w.GuildA == guild && w.GuildB == other) ||
                            (w.GuildB == guild && w.GuildA == other));
                        if (war != null) { Envir.GuildsAtWar.Remove(war); war.EndWar(); }
                        return;
                    }
                    if (state is not ("" or "1") || guild.AllyGuilds.Contains(other)) return;
                    guild.GoToWar(other);
                    break;
                case "ADDATTACKSABUKALL":
                case "ADDTOCASTLEWARLIST":
                    string target = Get(1);
                    ConquestObject conquest;
                    if (int.TryParse(target, out _))
                    {
                        if (!TryScriptCastleNumber(target, out conquest)) return;
                    }
                    else conquest = ScriptCastle(player, target);
                    if (conquest == null)
                    {
                        ScriptPoint.Reject($"找不到报名城堡「{Get(1)}」");
                        return;
                    }
                    bool all = p[0] == "ADDATTACKSABUKALL" || p.Count < 3 || Get(2) == "*";
                    int dayIndex = p[0] == "ADDATTACKSABUKALL" ? 2 : 3;
                    int delay = 0;
                    if (p.Count > dayIndex && !TryGuildNumber(Get(dayIndex), 0, 365, out delay))
                    {
                        ScriptPoint.Reject("报名天数应在 0 到 365 之间");
                        return;
                    }
                    GuildObject applicant = all ? null : ScriptGuild(player, Get(2));
                    if (all || applicant != null)
                        conquest.RegisterScriptWar(all ? Envir.Guilds : new[] { applicant }.AsEnumerable(), delay);
                    break;
            }
        }

        private static GuildObject ScriptGuild(PlayerObject player, string name) =>
            string.Equals(name, "SELF", StringComparison.OrdinalIgnoreCase) ? player?.MyGuild : Envir.GetGuild(name);

        private static ConquestObject ScriptCastle(PlayerObject player, string name)
        {
            if (name.Length == 0)
                return player?.CurrentMap?.GetConquest(player.CurrentLocation) ?? Envir.Conquests.FirstOrDefault();
            return Envir.Conquests.FirstOrDefault(c => string.Equals(c.Info.Name, name, StringComparison.OrdinalIgnoreCase) ||
                c.Info.Index.ToString(CultureInfo.InvariantCulture) == name);
        }

        private static IEnumerable<PlayerObject> ScriptGuildMembers(GuildObject guild) =>
            guild == null ? Enumerable.Empty<PlayerObject>() : Envir.Players.Where(p => p.MyGuild == guild);

        private static bool CompareGuildValue(long number, string op, long expected) => op switch
        {
            "<" => number < expected,
            ">" => number > expected,
            "<=" => number <= expected,
            ">=" => number >= expected,
            "=" or "==" => number == expected,
            "!=" or "<>" => number != expected,
            _ => false,
        };

        private static bool TryGuildNumber(string text, int min, int max, out int number) =>
            int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out number) && number >= min && number <= max;

        private static void AdjustGuildCap(GuildObject guild, string op, string value)
        {
            if (guild == null || !TryGuildNumber(value, 0, 1000, out int count)) return;
            long cap = op switch
            {
                "+" => (long)guild.Info.MemberCap + count,
                "-" => (long)guild.Info.MemberCap - count,
                "=" => count,
                _ => -1,
            };
            if (cap < 0 || cap > 1000 || cap < guild.Info.Membercount) return;
            guild.Info.MemberCap = (int)cap;
            guild.NeedSave = true;
            foreach (PlayerObject member in ScriptGuildMembers(guild)) guild.SendGuildStatus(member);
        }

        private void WriteScriptGuildList(PlayerObject player, string path, List<string> lines)
        {
            if (GomPath(player, path, out string full) && !GomTextFiles.WriteLines(full, lines, out string error))
                GomWarn(error);
        }
    }
}
