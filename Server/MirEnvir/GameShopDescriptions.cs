using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;

namespace Server.MirEnvir;

public static class GameShopDescriptions
{
    public const int MaxLength = 240;
    private sealed record Entry(int ItemIndex, long DateTicks, string Text);
    private sealed record Snapshot(bool Enabled, Dictionary<int, Entry> Entries);
    private static readonly object Gate = new();
    private static volatile Snapshot _current = new(false, new());
    private static string Filename => Path.Combine(Settings.ConfigPath, "GameShopDescriptions.json");

    public static bool Enabled => _current.Enabled;

    public static void Load()
    {
        lock (Gate)
        {
            try
            {
                _current = File.Exists(Filename)
                    ? JsonSerializer.Deserialize<Snapshot>(File.ReadAllText(Filename)) ?? new(false, new())
                    : new(false, new());
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
            {
                MessageQueue.Instance.Enqueue($"读取商城商品说明失败。{error.Message}");
            }
        }
    }

    public static string Get(GameShopItem item, bool includeDisabled = false)
    {
        var data = _current;
        if ((!includeDisabled && !data.Enabled) || data.Entries == null || item == null ||
            !data.Entries.TryGetValue(item.GIndex, out var entry) || entry == null ||
            item.ItemIndex != entry.ItemIndex || item.Date.Ticks != entry.DateTicks)
            return "";

        return Normalize(entry.Text) ?? "";
    }

    public static void Update(bool enabled, GameShopItem item, string description)
    {
        string note = Normalize(description);
        if (note == null || item != null && item.GIndex <= 0)
            throw new FormatException($"商品说明最多 {MaxLength} 字，允许换行。");

        lock (Gate)
        {
            var current = File.Exists(Filename)
                ? JsonSerializer.Deserialize<Snapshot>(File.ReadAllText(Filename)) ?? new(false, new())
                : new Snapshot(false, new());
            var entries = new Dictionary<int, Entry>(current.Entries ?? new());
            if (item != null)
            {
                if (note.Length == 0) entries.Remove(item.GIndex);
                else entries[item.GIndex] = new Entry(item.ItemIndex, item.Date.Ticks, note);
            }

            var next = new Snapshot(enabled, entries);
            Directory.CreateDirectory(Settings.ConfigPath);
            string stage = Filename + ".tmp";
            try
            {
                File.WriteAllText(stage, JsonSerializer.Serialize(next, new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.Create(UnicodeRanges.All) }));
                File.Move(stage, Filename, true);
                _current = next;
            }
            finally
            {
                if (File.Exists(stage)) File.Delete(stage);
            }
        }
    }

    private static string Normalize(string text)
    {
        text = (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Trim();
        return text.Length <= MaxLength && !text.Any(value => char.IsControl(value) && value != '\n') ? text : null;
    }
}
