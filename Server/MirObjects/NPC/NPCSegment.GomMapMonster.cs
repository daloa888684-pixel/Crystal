using System.Drawing;
using System.Globalization;
using Server.MirEnvir;

namespace Server.MirObjects
{
    public partial class NPCSegment
    {
        private const int ScriptMonsterLimit = 255;

        private bool ParseMapMonster(string line, List<NPCActions> actions)
        {
            string[] parts = ParseArguments(ScriptLangTokens(line).ToArray());
            if (parts.Length == 0) return false;
            string command = parts[0].ToUpperInvariant();
            int minimum = command switch
            {
                "FINDMONPOINT" or "FINDMAPMONSTERHEALTH" => 5,
                "PROBEMON" => 7,
                "CHECKMAPMOVE" => 4,
                "CHECKMONADDBYTE" => 2,
                "CHECKRANGEMONADDBYTE" or "SETRANGEMONADDBYTE" => 7,
                "ETMONESC" => 9,
                "MOVEMONSTERS" => 8,
                "MONGENEX" or "MOVEMONTOPOS" or "DELMONHPEX" => 7,
                "RANDOMKILLMON" or "SETWEATHEREFFECT" => 4,
                "DELMONHP" => 2,
                _ => 0,
            };
            if (minimum == 0) return false;

            bool condition = actions == null;
            if (parts.Length < minimum || ((command is "MOVEMONSTERS" or "ETMONESC") && parts.Length > 9) ||
                (command == "SETWEATHEREFFECT" && parts.Length != 4) || (condition
                ? command is not ("CHECKMAPMOVE" or "CHECKMONADDBYTE" or "CHECKRANGEMONADDBYTE" or "FINDMONPOINT")
                : command is "CHECKMAPMOVE" or "CHECKMONADDBYTE" or "CHECKRANGEMONADDBYTE"))
            {
                MessageQueue.Enqueue($"地图怪物脚本参数或用法无效：{line}（{Key}）");
                if (condition) CheckList.Add(new NPCChecks(CheckType.GomMapMonster, "INVALID"));
                return true;
            }
            parts[0] = command;
            if (condition) CheckList.Add(new NPCChecks(CheckType.GomMapMonster, parts));
            else actions.Add(new NPCActions(ActionType.GomMapMonster, parts));
            return true;
        }

        private bool RunMapMonsterCheck(PlayerObject player, List<string> p)
        {
            switch (p[0])
            {
                case "CHECKMAPMOVE":
                    var map = VFMap(player, SLValue(player, p[1]));
                    return map != null && TryPoint(player, p[2], p[3], out Point pos) && IsScriptWalkable(map, pos);
                case "CHECKMONADDBYTE" when p.Count == 2:
                    return player?.Target is MonsterObject target && IsScriptMonster(target, player.CurrentMap, "*") &&
                        TryScriptInt(player, p[1], 0, 255, out int targetMark) && target.ScriptMapMarker == targetMark;
                case "CHECKMONADDBYTE" when p.Count < 7:
                    return false;
                case "CHECKMONADDBYTE":
                case "CHECKRANGEMONADDBYTE":
                    var rangeMap = VFMap(player, SLValue(player, p[1]));
                    return rangeMap != null && TryScriptArea(player, p, 3, out Point center, out int radius) &&
                        TryScriptInt(player, p[6], 0, 255, out int mark) &&
                        MatchingMonsters(rangeMap, SLValue(player, p[2]), center, radius).Any(m => m.ScriptMapMarker == mark);
                case "FINDMONPOINT":
                    return FindScriptMonster(player, p, health: false);
                default:
                    return false;
            }
        }

        private void RunMapMonsterAct(PlayerObject player, List<string> p)
        {
            switch (p[0])
            {
                case "FINDMONPOINT":
                case "FINDMAPMONSTERHEALTH":
                    FindScriptMonster(player, p, health: p[0] == "FINDMAPMONSTERHEALTH");
                    return;
                case "ETMONESC":
                    SpawnEscapingMonsters(player, p);
                    return;
                case "MONGENEX":
                    SpawnScriptMonsters(player, p);
                    return;
                case "PROBEMON":
                    ProbeScriptMonsters(player, p);
                    return;
                case "MOVEMONSTERS":
                    MoveEtTargets(player, p);
                    return;
                case "MOVEMONTOPOS":
                    MoveScriptMonster(player, p);
                    return;
                case "DELMONHP" when p.Count < 4:
                    if (player?.Target is MonsterObject target && IsScriptMonster(target, player.CurrentMap, "*") &&
                        TryScriptInt(player, p[1], 1, int.MaxValue, out int amount))
                    {
                        int targetMode = 1;
                        if (p.Count == 2 || TryScriptInt(player, p[2], 0, 2, out targetMode))
                            CutScriptHealth(target, amount, targetMode);
                    }
                    return;
            }

            Map map = VFMap(player, SLValue(player, p[1]));
            if (map == null) return;
            string name = SLValue(player, p[2]);
            switch (p[0])
            {
                case "SETWEATHEREFFECT":
                    if (TryScriptInt(player, p[2], 0, 3, out int weather) &&
                        TryScriptInt(player, p[3], 0, int.MaxValue, out int seconds))
                        map.ApplyScriptWeather(weather, seconds);
                    else
                        GomParseError("SETWEATHEREFFECT 需要天气编号 0 至 3 和非负秒数");
                    break;
                case "RANDOMKILLMON":
                    int drop = 0;
                    if (!TryScriptInt(player, p[3], 1, ScriptMonsterLimit, out int count) ||
                        (p.Count > 4 && !TryScriptInt(player, p[4], 0, 1, out drop))) return;
                    foreach (MonsterObject monster in MatchingMonsters(map, name).OrderBy(_ => Envir.Random.Next()).Take(count).ToArray())
                        monster.KillByMapScript(player, drop != 0);
                    break;
                case "SETRANGEMONADDBYTE":
                    if (!TryScriptArea(player, p, 3, out Point markerCenter, out int markerRadius) ||
                        !TryScriptInt(player, p[6], 0, 255, out int marker)) return;
                    foreach (MonsterObject monster in MatchingMonsters(map, name, markerCenter, markerRadius))
                        monster.ScriptMapMarker = (byte)marker;
                    break;
                case "DELMONHP":
                    if (!TryScriptInt(player, p[3], 1, int.MaxValue, out int damage)) return;
                    MonsterObject selected = MatchingMonsters(map, name).OrderBy(m => m.ObjectID).FirstOrDefault();
                    if (selected != null) CutScriptHealth(selected, damage, 1);
                    break;
                case "DELMONHPEX":
                    if (!TryScriptArea(player, p, 3, out Point damageCenter, out int damageRadius) ||
                        !TryScriptInt(player, p[6], 1, int.MaxValue, out int areaDamage)) return;
                    int mode = 1;
                    if (p.Count > 7 && !TryScriptInt(player, p[7], 0, 2, out mode)) return;
                    foreach (MonsterObject monster in MatchingMonsters(map, name, damageCenter, damageRadius).ToArray())
                        CutScriptHealth(monster, areaDamage, mode);
                    break;
            }
        }

        private bool FindScriptMonster(PlayerObject player, List<string> p, bool health)
        {
            Map map = VFMap(player, SLValue(player, p[1]));
            MonsterObject[] matches = map == null ? Array.Empty<MonsterObject>()
                : MatchingMonsters(map, SLValue(player, p[2])).OrderBy(m => m.ObjectID).ToArray();
            MonsterObject found = matches.FirstOrDefault();
            if (health)
            {
                SLSet(player, p[3], found?.HP ?? 0);
                SLSet(player, p[4], found?.MaxHealth ?? 0);
            }
            else
            {
                SLSet(player, p[3], found?.CurrentLocation.X ?? -1);
                SLSet(player, p[4], found?.CurrentLocation.Y ?? -1);
                if (p.Count > 5) SLSet(player, p[5], matches.Length);
            }
            return found != null;
        }

        private void ProbeScriptMonsters(PlayerObject player, List<string> p)
        {
            if (player == null || !TryScriptInt(player, p[^1], 1, ScriptMonsterLimit, out int count)) return;
            Map map = VFMap(player, SLValue(player, p[1]));
            if (map == null) return;
            string phrase = string.Join(" ", p.Skip(5).Take(p.Count - 6)).Trim('"');
            if (!phrase.Contains("%X") || !phrase.Contains("%Y")) return;
            foreach (MonsterObject monster in MatchingMonsters(map, SLValue(player, p[2])).OrderBy(m => m.ObjectID).Take(count))
            {
                string message = phrase.Replace("%X", monster.CurrentLocation.X.ToString(CultureInfo.InvariantCulture))
                    .Replace("%Y", monster.CurrentLocation.Y.ToString(CultureInfo.InvariantCulture));
                player.ReceiveChat(message, ChatType.Hint);
            }
        }

        private static void SpawnEscapingMonsters(PlayerObject player, List<string> p)
        {
            if (EtSpawnControl.PauseScript || p.Count != 9) return;
            var map = VFMap(player, SLValue(player, p[1]));
            var info = Envir.GetMonsterInfo(SLValue(player, p[2]));
            string alias = SLValue(player, p[3])?.Trim();
            if (map == null || info == null || string.IsNullOrEmpty(alias) || alias.Length > 48 ||
                alias == "*" || alias.Any(char.IsControl) ||
                !TryScriptInt(player, p[4], 1, ScriptMonsterLimit, out int count) ||
                !TryPoint(player, p[5], p[6], out var from) || !TryPoint(player, p[7], p[8], out var to) ||
                from == to || !IsScriptWalkable(map, from) || !IsScriptWalkable(map, to)) return;

            var route = FindEscapeRoute(map, from, to);
            if (route == null) return;
            for (int i = 0; i < count; i++)
            {
                var monster = MonsterObject.GetMonster(info);
                if (monster is null or Monsters.Tree or Monsters.BlockingObject or Monsters.CargoBox or Monsters.CaveStatue ||
                    !EtSpawnControl.CanWithdraw(monster)) return;
                monster.StartEscape(map, alias, route);
                if (!monster.Spawn(map, from)) return;
            }
        }

        // Eight directions cost one walk each. Limit the search so an unreachable NPC destination
        // cannot scan a whole large map. Wait for temporary blockers after the route is accepted.
        private static Point[] FindEscapeRoute(Map map, Point from, Point to)
        {
            const int maxVisited = 8192;
            var open = new PriorityQueue<Point, (int Total, int Remaining)>();
            var via = new Dictionary<Point, (Point Previous, int Cost)> { [from] = (from, 0) };
            var visited = new HashSet<Point>();
            open.Enqueue(from, (0, 0));
            while (visited.Count < maxVisited && open.TryDequeue(out Point point, out _))
            {
                if (!visited.Add(point)) continue;
                if (point == to)
                {
                    var result = new Point[via[to].Cost];
                    for (int i = result.Length - 1; i >= 0; i--)
                    {
                        result[i] = point;
                        point = via[point].Previous;
                    }
                    return result;
                }

                int cost = via[point].Cost + 1;
                for (int i = 0; i < 8; i++)
                {
                    var next = Functions.PointMove(point, (MirDirection)i, 1);
                    if (visited.Contains(next) || (via.TryGetValue(next, out var seen) && seen.Cost <= cost) ||
                        !IsScriptWalkable(map, next)) continue;
                    int left = Functions.MaxDistance(next, to);
                    via[next] = (point, cost);
                    open.Enqueue(next, (cost + left, left));
                }
            }
            return null;
        }

        private void SpawnScriptMonsters(PlayerObject player, List<string> p)
        {
            if (EtSpawnControl.PauseScript) return;

            Map map = VFMap(player, SLValue(player, p[1]));
            var info = Envir.GetMonsterInfo(SLValue(player, p[4]));
            if (map == null || info == null || !TryPoint(player, p[2], p[3], out Point pos) ||
                !TryScriptInt(player, p[5], 0, 100, out int radius) ||
                !TryScriptInt(player, p[6], 1, ScriptMonsterLimit, out int count)) return;
            int marker = 0;
            if (p.Count > 7 && !TryScriptInt(player, p[7], 0, 255, out marker)) return;
            Color? colour = null;
            if (p.Count > 8)
            {
                if (!TryScriptColour(SLValue(player, p[8]), out Color parsed)) return;
                colour = parsed;
            }

            List<Point> spare = null;
            for (int i = 0; i < count; i++)
            {
                if (RandomSpot(map, pos, radius, ref spare) is not { } location)
                {
                    if (spare.Count == 0 && i == 0) GomParseError($"MONGENEX 在 {map.Info.FileName} 的 {pos.X},{pos.Y} 周围 {radius} 格没有能站的地方，一只也没刷出来");
                    return;
                }
                MonsterObject monster = MonsterObject.GetMonster(info);
                if (monster == null) return;
                monster.ScriptMapMarker = (byte)marker;
                monster.ScriptMapNameColour = colour;
                if (colour.HasValue) monster.NameColour = colour.Value;
                monster.Spawn(map, location);
            }
        }

        /// <summary>范围里随机一个空格子。多半是墙的地方随机碰不到，就把能站的全找出来再挑，免得少刷。</summary>
        private static Point? RandomSpot(Map map, Point centre, int radius, ref List<Point> spare)
        {
            for (int attempt = 0; attempt < 16; attempt++)
            {
                var point = new Point(centre.X + Envir.Random.Next(-radius, radius + 1), centre.Y + Envir.Random.Next(-radius, radius + 1));
                if (IsScriptWalkable(map, point)) return point;
            }
            if (spare == null)
            {
                spare = [];
                for (int x = centre.X - radius; x <= centre.X + radius; x++)
                    for (int y = centre.Y - radius; y <= centre.Y + radius; y++)
                        if (map.ValidPoint(x, y)) spare.Add(new Point(x, y));
            }
            var free = spare.Where(point => IsScriptWalkable(map, point)).ToList();
            return free.Count == 0 ? null : free[Envir.Random.Next(free.Count)];
        }

        private static void MoveScriptMonster(PlayerObject player, List<string> p)
        {
            Map map = VFMap(player, SLValue(player, p[2]));
            if (map == null || !TryPoint(player, p[3], p[4], out Point from) ||
                !TryPoint(player, p[5], p[6], out Point to) || !IsScriptWalkable(map, to)) return;

            MatchingMonsters(map, SLValue(player, p[1]), from).OrderBy(m => m.ObjectID).FirstOrDefault()?.Teleport(map, to, false);
        }

        private static bool IsScriptWalkable(Map map, Point point) =>
            map.ValidPoint(point) && !map.GetCell(point).Objects.Any(o => o.Blocking);

        private static IEnumerable<MonsterObject> MatchingMonsters(Map map, string name, Point? point = null, int radius = 0)
        {
            for (var node = Envir.Objects.First; node != null; node = node.Next)
            {
                if (node.Value is MonsterObject monster && IsScriptMonster(monster, map, name) &&
                    (!point.HasValue || Functions.InRange(monster.CurrentLocation, point.Value, radius)))
                    yield return monster;
            }
        }

        private static bool IsScriptMonster(MonsterObject monster, Map map, string name) =>
            monster.CurrentMap == map && !monster.Dead && monster.Node != null && monster.Master == null &&
            (name == "*" || VFMonsterMatch(monster, name, false));

        private static void CutScriptHealth(MonsterObject monster, int value, int mode)
        {
            long damage = mode switch
            {
                0 => (long)monster.HP * value / 100,
                2 => (long)monster.MaxHealth * value / 100,
                _ => value,
            };
            monster.ChangeHP(-(int)Math.Min(monster.HP, damage));
        }

        private static bool TryPoint(PlayerObject player, string x, string y, out Point point)
        {
            point = Point.Empty;
            if (!TryScriptInt(player, x, 0, short.MaxValue, out int px) ||
                !TryScriptInt(player, y, 0, short.MaxValue, out int py)) return false;
            point = new Point(px, py);
            return true;
        }

        private static bool TryScriptArea(PlayerObject player, List<string> p, int i, out Point center, out int radius)
        {
            radius = 0;
            return TryPoint(player, p[i], p[i + 1], out center) && TryScriptInt(player, p[i + 2], 0, 100, out radius);
        }

        private static bool TryScriptInt(PlayerObject player, string token, int min, int max, out int value) =>
            int.TryParse(SLValue(player, token), NumberStyles.Integer, CultureInfo.InvariantCulture, out value) && value >= min && value <= max;

        private static bool TryScriptColour(string token, out Color color)
        {
            if (token.Length == 7 && token[0] == '#' &&
                int.TryParse(token.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int rgb))
            {
                color = Color.FromArgb(unchecked((int)0xFF000000) | rgb);
                return true;
            }
            if (byte.TryParse(token, out byte shade))
            {
                color = Color.FromArgb(shade, shade, shade);
                return true;
            }
            color = Color.FromName(token);
            return color.IsKnownColor;
        }
    }
}
