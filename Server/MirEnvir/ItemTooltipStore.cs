using System.Collections.Concurrent;
using System.Text.Json;
using Server.MirObjects;
using S = ServerPackets;

namespace Server.MirEnvir
{
    internal static class ItemTooltipStore
    {
        private const string DataPath = "Server.MirItemTooltip.json";
        private static readonly ConcurrentDictionary<ulong, CustomItemTooltip> Items = new();
        private static int _dirty;

        public static CustomItemTooltip Find(UserItem item) =>
            item != null && item.UniqueID != 0 && Items.TryGetValue(item.UniqueID, out var data) &&
            data.ItemIndex == item.ItemIndex ? data : null;

        public static void Set(PlayerObject player, UserItem item, CustomItemTooltip data, bool equipped)
        {
            if (data.Lines.Count == 0 && data.Top.Length == 0 && data.Notes.Length == 0 &&
                data.NotesColour == 0 && Array.TrueForAll(data.Background, effect => effect == 0))
                Items.TryRemove(item.UniqueID, out _);
            else
                Items[item.UniqueID] = data;

            Interlocked.Exchange(ref _dirty, 1);
            if (equipped) player.RefreshStats();
            Send(player, item);
        }

        public static void Send(PlayerObject player, UserItem item)
        {
            if (player?.Connection?.SupportsCustomItemTooltip != true || item == null || item.UniqueID == 0) return;
            player.Enqueue(new S.CustomItemTooltipInfo
            {
                ItemId = item.UniqueID,
                Tooltip = CustomEquipmentSets.AddTo(EquipmentCaptions.Current.Display(Find(item)) ?? CustomItemTooltip.Empty(item.ItemIndex), player, item)
            });
        }

        public static void Load(ulong issuedItemId)
        {
            Items.Clear();
            _dirty = 0;
            if (!File.Exists(DataPath)) return;

            try
            {
                using FileStream stream = File.OpenRead(DataPath);
                var loaded = JsonSerializer.Deserialize<Dictionary<ulong, CustomItemTooltip>>(stream);
                if (loaded == null) return;
                foreach (var pair in loaded)
                {
                    CustomItemTooltip data = pair.Value;
                    if (pair.Key > 0 && pair.Key <= issuedItemId && data?.Lines != null &&
                        data.Lines.Count <= CustomItemTooltip.MaxLines && data.Top != null && data.Notes != null &&
                        data.Background?.Length == CustomItemTooltip.MaxBackgrounds)
                        Items[pair.Key] = data;
                }
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                MessageQueue.Instance.Enqueue($"物品提示框：加载数据失败 {ex.Message}");
            }
        }

        public static void Save()
        {
            if (Interlocked.Exchange(ref _dirty, 0) == 0) return;
            try
            {
                string next = DataPath + ".tmp";
                using (FileStream stream = File.Create(next))
                {
                    JsonSerializer.Serialize(stream, Items.ToArray().ToDictionary(pair => pair.Key, pair => pair.Value));
                    stream.Flush(true);
                }
                File.Move(next, DataPath, true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Interlocked.Exchange(ref _dirty, 1);
                MessageQueue.Instance.Enqueue($"物品提示框：保存数据失败 {ex.Message}");
            }
        }
    }
}
