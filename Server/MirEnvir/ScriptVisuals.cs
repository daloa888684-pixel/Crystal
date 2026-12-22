using System.Drawing;
using System.Text.Json;
using Server.MirObjects;
using S = ServerPackets;

namespace Server.MirEnvir
{
    internal static class ScriptVisuals
    {
        private static Dictionary<string, MonsterDisplay> _monsters = new(StringComparer.OrdinalIgnoreCase);

        private sealed class VisualSettings
        {
            public Dictionary<string, MonsterDisplay> Monsters { get; set; } = new();
        }

        internal sealed class MonsterDisplay
        {
            public string NameColour { get; set; }
            public bool LargeHealthBar { get; set; }
        }

        public static void Load()
        {
            _monsters = new Dictionary<string, MonsterDisplay>(StringComparer.OrdinalIgnoreCase);
            string path = Path.Combine(Settings.ConfigPath, "ScriptVisuals.json");
            if (!File.Exists(path)) return;

            try
            {
                using FileStream file = File.OpenRead(path);
                var loaded = JsonSerializer.Deserialize<VisualSettings>(file);
                if (loaded?.Monsters == null) return;
                foreach (var pair in loaded.Monsters)
                    if (pair.Value != null) _monsters[pair.Key] = pair.Value;
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                MessageQueue.Instance.Enqueue($"ScriptVisuals.json: {ex.Message}");
            }
        }

        public static MonsterDisplay ForMonster(string name) => _monsters.GetValueOrDefault(name);

        public static void Send(HumanObject viewer, S.ScriptVisual packet)
        {
            if (viewer?.Connection?.SupportsScriptVisuals == true)
                viewer.Enqueue(packet);
        }

        public static void SendNearby(Map map, Point origin, S.ScriptVisual packet)
        {
            if (map == null) return;
            for (int i = map.Players.Count - 1; i >= 0; i--)
            {
                if (i >= map.Players.Count) continue;
                PlayerObject viewer = map.Players[i];
                if (Functions.InRange(origin, viewer.CurrentLocation, Globals.DataRange)) Send(viewer, packet);
            }
        }
    }
}
