using System.Collections.Concurrent;
using System.Drawing;
using Server.MirObjects;

namespace Server.MirEnvir
{
    internal static class GomMirrorMaps
    {
        private sealed class Mirror(Map map, Map exit, Point exitPoint, long expires)
        {
            public Map Map { get; } = map;
            public Map Exit { get; } = exit;
            public Point ExitPoint { get; } = exitPoint;
            public long Expires { get; set; } = expires;
            public volatile bool Closing;
        }

        private static readonly ConcurrentDictionary<string, Mirror> Active = new(StringComparer.OrdinalIgnoreCase);
        private static readonly ConcurrentDictionary<int, (int MapIndex, Point Location)> ExitLocations = new();
        private static int _nextIndex = -1;
        private static long _nextProcess;
        private static Envir World => Envir.Main;

        public static void Reset()
        {
            Active.Clear();
            ExitLocations.Clear();
            _nextIndex = -1;
            _nextProcess = 0;
        }

        public static Map Find(string name) =>
            !string.IsNullOrEmpty(name) && Active.TryGetValue(name, out var mirror) && !mirror.Closing ? mirror.Map : null;

        private static Map FindFixedMap(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            var map = World.GetMapByNameAndInstance(name) ?? World.GetMap(name);
            return map?.DungeonInstance == false ? map : null;
        }

        public static bool Create(string source, string alias, string title, int seconds, string exitName, ushort miniMap)
        {
            if (alias.Length is 0 or > 64 || alias.Any(c => !char.IsLetterOrDigit(c) && c != '_' && c != '-')
                || string.IsNullOrWhiteSpace(title) || seconds <= 0 || Active.ContainsKey(alias)
                || FindFixedMap(alias) != null || Active.Count >= DungeonSystem.MaxInstances)
                return false;

            Map template = FindFixedMap(source);
            Map exit = FindFixedMap(exitName);
            if (template == null || exit?.WalkableCells == null || exit.WalkableCells.Count == 0) return false;

            Point point = exit.WalkableCells[0];
            foreach (var zone in exit.Info.SafeZones)
            {
                if (!exit.ValidPoint(zone.Location)) continue;
                point = zone.Location;
                break;
            }

            while (World.GetMap(_nextIndex) != null) _nextIndex--;
            var copy = new Map(template.Info.CopyForScriptMirror(_nextIndex--, alias, title, miniMap))
            {
                DungeonInstance = true,
                SpawnOnce = true
            };
            if (!copy.Load()) return false;

            ExitLocations[copy.Info.Index] = (exit.Info.Index, point);
            Active[alias] = new Mirror(copy, exit, point, World.Time + seconds * 1000L);
            World.MapList.Add(copy);
            return true;
        }

        public static long ChangeTime(string alias, int? seconds)
        {
            if (!Active.TryGetValue(alias, out var mirror) || mirror.Closing) return -1;
            if (seconds.HasValue)
            {
                if (seconds.Value <= 0) return -1;
                mirror.Expires = World.Time + seconds.Value * 1000L;
            }
            return Math.Max(0, (mirror.Expires - World.Time + 999) / 1000);
        }

        public static bool Delete(string alias)
        {
            if (!Active.TryGetValue(alias, out var mirror) || mirror.Closing) return false;
            mirror.Closing = true;
            Close(alias, mirror);
            return true;
        }

        public static bool TryGetExit(int mapIndex, out (int MapIndex, Point Location) saved) =>
            ExitLocations.TryGetValue(mapIndex, out saved);

        public static void SaveExitOnLogout(PlayerObject player)
        {
            if (!TryGetExit(player.CurrentMap.Info.Index, out var exit)) return;
            player.Info.CurrentMapIndex = exit.MapIndex;
            player.Info.CurrentLocation = exit.Location;
        }

        public static void Process()
        {
            long now = World.Time;
            if (Active.IsEmpty || now < _nextProcess) return;
            _nextProcess = now + 500;

            foreach (var (alias, mirror) in Active)
            {
                if (!mirror.Closing && mirror.Expires > now) continue;
                mirror.Closing = true;
                Close(alias, mirror);
            }
        }

        private static void Close(string alias, Mirror mirror)
        {
            foreach (var player in mirror.Map.Players.ToArray())
            {
                if (player.Node == null || !ReferenceEquals(player.CurrentMap, mirror.Map)) continue;
                if (player.Teleport(mirror.Exit, mirror.ExitPoint)) continue;

                Map bind = World.GetMap(player.BindMapIndex);
                if (bind != null && !bind.DungeonInstance)
                    player.Teleport(bind, player.BindLocation);
            }

            if (mirror.Map.Players.Any(player => player.Node != null)) return;

            try
            {
                DungeonSystem.ClearTransientMapObjects(mirror.Map);
                World.MapList.Remove(mirror.Map);
                ExitLocations.TryRemove(mirror.Map.Info.Index, out _);
                Active.TryRemove(alias, out _);
            }
            catch (Exception error)
            {
                MessageQueue.Instance.Enqueue($"镜像地图 {alias} 回收失败：{error.Message}");
            }
        }
    }
}
