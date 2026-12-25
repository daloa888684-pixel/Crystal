using System.Drawing;
using System.Globalization;
using Server.MirDatabase;
using Server.MirObjects;
using S = ServerPackets;

namespace Server.MirEnvir
{
    public static class SmallGameConfigs
    {
        private sealed record Notice(int PeriodSeconds, Color Color, string Message)
        {
            public long Due = Environment.TickCount64 + PeriodSeconds * 1000L;
        }

        public enum SpeechEvent { Spawn, Attack, Death }
        private sealed record StartZone(string Map, int X, int Y, ushort Radius);
        private static volatile Notice[] _notices = Array.Empty<Notice>();
        private static volatile Dictionary<string, string[]> _speech = new(StringComparer.OrdinalIgnoreCase);
        private static readonly object MonsterSpeechLock = new();
        public static string NoticePath => Path.Combine(Settings.EnvirPath, "LineNotice.txt");
        private static string MonsterSpeechPath => Path.Combine(Settings.EnvirPath, "MonsterSay.txt");

        internal static void Start(Envir world)
        {
            try
            {
                ReloadNotices();
                LoadSpeech();
                LoadStartZones(world);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                MessageQueue.Instance.Enqueue($"小配置加载失败：{error.Message}");
            }
        }

        public static string ReadNoticeText() => File.Exists(NoticePath) ? File.ReadAllText(NoticePath) :
            "; 秒数|颜色|公告\n; 60|#FFD700|欢迎进入雄哥引擎\n";

        public static bool TrySaveNotices(string text, out string result)
        {
            try
            {
                Notice[] notices = ParseNotices(text);
                string pending = NoticePath + ".tmp";
                try
                {
                    File.WriteAllText(pending, text);
                    File.Move(pending, NoticePath, true);
                }
                finally
                {
                    if (File.Exists(pending)) File.Delete(pending);
                }

                _notices = notices;
                result = $"已保存并重载 {notices.Length} 条定时公告。";
                return true;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or FormatException)
            {
                result = error.Message;
                return false;
            }
        }

        public static void ReloadNotices()
        {
            try
            {
                _notices = ParseNotices(ReadNoticeText());
            }
            catch (FormatException error)
            {
                MessageQueue.Instance.Enqueue($"LineNotice.txt：{error.Message}");
            }
        }

        private static Notice[] ParseNotices(string text)
        {
            var notices = new List<Notice>();
            foreach (var (line, row) in Records(text))
            {
                string[] values = line.Split('|', 3, StringSplitOptions.TrimEntries);
                if (values.Length != 3 ||
                    !int.TryParse(values[0], out int seconds) || seconds is < 1 or > 86400 ||
                    values[1].Length != 7 || values[1][0] != '#' ||
                    !int.TryParse(values[1].AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int rgb) ||
                    values[2].Length is < 1 or > 160)
                    throw new FormatException($"第 {row} 行应为 秒数|#RRGGBB|公告（1–86400 秒，公告最多 160 字）。");
                if (notices.Count >= 100) throw new FormatException("最多可设 100 条定时公告。");
                notices.Add(new Notice(seconds, Color.FromArgb(rgb | unchecked((int)0xff000000)), values[2]));
            }
            return notices.ToArray();
        }

        internal static void Tick(Envir world)
        {
            long now = Environment.TickCount64;
            foreach (Notice notice in _notices)
            {
                if (notice.Due > now) continue;
                notice.Due = now + notice.PeriodSeconds * 1000L;
                var current = new S.LineNotice { Text = notice.Message, Argb = notice.Color.ToArgb() };
                var previous = new S.Chat { Type = ChatType.LineMessage, Message = notice.Message };
                foreach (PlayerObject player in world.Players)
                    player.Enqueue(player.Connection.SupportsLineNotice ? current : previous);
            }
        }

        private static IEnumerable<(string Line, int Number)> Records(string text)
        {
            using var input = new StringReader(text);
            int row = 0;
            while (input.ReadLine() is string raw)
            {
                row++;
                string line = raw.Trim();
                if (line.Length != 0 && !line.StartsWith(';')) yield return (line, row);
            }
        }

        private static string ReadOptional(string name)
        {
            string path = Path.Combine(Settings.EnvirPath, name);
            return File.Exists(path) ? File.ReadAllText(path) : string.Empty;
        }

        public static string ReadMonsterSpeech() => File.Exists(MonsterSpeechPath) ? File.ReadAllText(MonsterSpeechPath) :
            "; 怪物数据库原名|Spawn/Attack/Death|对白\n; Oma|Spawn|半兽人出现了。\n";

        private static void LoadSpeech()
        {
            lock (MonsterSpeechLock)
                _speech = ParseMonsterSpeech(ReadMonsterSpeech(), strict: false);
        }

        public static bool TryUpdateMonsterSpeech(string textToSave, out string result, out string appliedText)
        {
            appliedText = null;
            lock (MonsterSpeechLock)
            {
                try
                {
                    string text = textToSave ?? ReadMonsterSpeech();
                    var speech = ParseMonsterSpeech(text, strict: true);
                    if (textToSave != null)
                    {
                        var path = MonsterSpeechPath;
                        string pending = path + ".tmp";
                        try
                        {
                            File.WriteAllText(pending, textToSave);
                            File.Move(pending, path, overwrite: true);
                        }
                        finally
                        {
                            if (File.Exists(pending)) File.Delete(pending);
                        }
                    }

                    _speech = speech;
                    appliedText = text;
                    result = $"已重载 {speech.Values.Sum(events => events.Count(text => text != null))} 条怪物对白。";
                    return true;
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or FormatException)
                {
                    result = error.Message;
                    return false;
                }
            }
        }

        private static Dictionary<string, string[]> ParseMonsterSpeech(string text, bool strict)
        {
            var speech = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
            foreach (var (line, row) in Records(text))
            {
                string[] values = line.Split('|', 3, StringSplitOptions.TrimEntries);
                if (values.Length != 3 || values[0].Length == 0 || values[2].Length is < 1 or > 160 ||
                    !Enum.TryParse(values[1], true, out SpeechEvent speechEvent) || !Enum.IsDefined(speechEvent))
                {
                    string error = $"MonsterSay.txt 第 {row} 行应为 怪物英文名|Spawn/Attack/Death|对白，内容 1–160 字。";
                    if (strict) throw new FormatException(error);
                    MessageQueue.Instance.Enqueue(error);
                    continue;
                }
                if (!speech.TryGetValue(values[0], out string[] events))
                    speech[values[0]] = events = new string[3];
                events[(int)speechEvent] = values[2];
            }

            return speech;
        }

        internal static bool GetSpeech(MonsterObject monster, SpeechEvent speechEvent, out string text)
        {
            text = null;
            if (_speech.TryGetValue(monster.Info.Name, out string[] events)) text = events[(int)speechEvent];
            return text != null;
        }

        private static void LoadStartZones(Envir world)
        {
            var starts = new List<SafeZoneInfo>();
            var used = new HashSet<StartZone>();
            foreach (var (line, row) in Records(ReadOptional("StartSafeZones.txt")))
            {
                string[] values = line.Split('|', StringSplitOptions.TrimEntries);
                if (values.Length != 4 || !int.TryParse(values[1], out int x) ||
                    !int.TryParse(values[2], out int y) || !ushort.TryParse(values[3], out ushort radius) || radius > 50)
                {
                    MessageQueue.Instance.Enqueue($"StartSafeZones.txt 第 {row} 行应为 地图文件名|X|Y|半径（0–50）。");
                    continue;
                }

                var map = world.MapList.FirstOrDefault(map => !map.DungeonInstance &&
                    map.Info.FileName.Equals(values[0], StringComparison.OrdinalIgnoreCase));
                var point = new Point(x, y);
                if (map == null || !map.ValidPoint(point))
                {
                    MessageQueue.Instance.Enqueue($"StartSafeZones.txt 第 {row} 行地图不存在或坐标不可行走。");
                    continue;
                }

                var key = new StartZone(map.Info.FileName, x, y, radius);
                if (!used.Add(key)) continue;
                starts.Add(map.AddConfiguredStartZone(point, radius));
            }

            if (starts.Count == 0) return;

            world.StartPoints.Clear();
            world.StartPoints.AddRange(starts);
        }
    }
}
