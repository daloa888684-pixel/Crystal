using System.Drawing;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Server.MirDatabase;
using Server.MirObjects;
using S = ServerPackets;

namespace Server.MirEnvir
{
    internal static class DropVisibility
    {
        internal enum DropResult { Skipped, Failed, Dropped }

        private const string StatePath = "Server.MirMonDropLimits.json";
        private static readonly object QuotaLock = new();
        private static readonly Dictionary<string, int> Used = new(StringComparer.OrdinalIgnoreCase);

        private static volatile Dictionary<string, int> _limits = new(StringComparer.OrdinalIgnoreCase);
        private static DateTime _today;
        private static bool _quotaUnavailable;
        // 计数先记在内存，后台最多每秒写一次。连续写不进去就停掉这些物品，宁可不掉也不超额。
        private const int WriteFailureLimit = 3;
        private static readonly object WriteLock = new();
        private static bool _usageDirty, _writerRunning;
        private static int _writeFailures;
        private static DropDisplaySettings _settings = new();
        private static readonly Regex MonsterNoticeTokens = new(
            @"%(ShowDBItem|ShowItem|DBItem|Item|Name|Map|X|Y)(?![A-Za-z0-9_])",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private sealed class DropDisplaySettings
        {
            public bool PreviewEnabled { get; init; }
            public bool EquipmentDeathHint { get; init; } = true;
            public bool LinkRareAnnouncements { get; init; } = true;
            public string DropItemHint { get; init; } = string.Empty;
            public string[] HiddenItems { get; init; } = Array.Empty<string>();
            public string[] AllowedMonsters { get; init; } = Array.Empty<string>();
        }

        private sealed record DailyUsage(DateTime Date, Dictionary<string, int> Counts);

        public static void Load()
        {
            _settings = new DropDisplaySettings();
            string display = Path.Combine(Settings.ConfigPath, "DropVisibility.json");
            if (File.Exists(display))
            {
                try
                {
                    using var reader = File.OpenRead(display);
                    _settings = JsonSerializer.Deserialize<DropDisplaySettings>(reader) ?? new DropDisplaySettings();
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
                {
                    MessageQueue.Instance.Enqueue($"掉落显示配置读取失败：{ex.Message}");
                }
            }

            SaveUsage(); //上一轮还没写完的先写完，再重新读
            lock (QuotaLock)
            {
                Used.Clear();
                _usageDirty = false;
                _writeFailures = 0;
                _today = DateTime.Now.Date;
                _quotaUnavailable = false;
                if (File.Exists(StatePath))
                {
                    try
                    {
                        using var reader = File.OpenRead(StatePath);
                        var data = JsonSerializer.Deserialize<DailyUsage>(reader);
                        if (data?.Counts == null) throw new InvalidDataException("缺少限爆计数。");
                        if (data.Date.Date == _today)
                            foreach (var pair in data.Counts)
                                if (pair.Value > 0) Used[pair.Key] = pair.Value;
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
                    {
                        _quotaUnavailable = true;
                        MessageQueue.Instance.Enqueue($"每日限爆计数读取失败：{ex.Message}");
                    }
                }
            }

            ReloadLimits();
        }

        private static bool ReloadLimits()
        {
            var updated = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            string path = Path.Combine(Settings.ConfigPath, "MonDropLimitList.txt");
            try
            {
                if (File.Exists(path))
                {
                    int lineNumber = 0;
                    foreach (string line in File.ReadLines(path))
                    {
                        lineNumber++;
                        string row = line.Split(';', 2)[0].Trim();
                        if (row.Length == 0 || row.StartsWith('#')) continue;
                        int separator = row.LastIndexOfAny(new[] { ' ', '\t', '=' });
                        if (separator <= 0 || !int.TryParse(row[(separator + 1)..], NumberStyles.None,
                            CultureInfo.InvariantCulture, out int total) || total < 0)
                            throw new InvalidDataException($"第 {lineNumber} 行需要物品英文内部名和非负数量。");

                        string name = row[..separator].TrimEnd(' ', '\t', '=').Trim();
                        if (name.Length == 0 || !updated.TryAdd(name, total))
                            throw new InvalidDataException($"第 {lineNumber} 行物品名为空或重复。");
                    }
                }
                lock (QuotaLock) _limits = updated;
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                MessageQueue.Instance.Enqueue($"重读 MonDropLimitList.txt 失败：{ex.Message}");
                return false;
            }
        }

        public static DropResult TryMonsterDrop(UserItem item, Func<DropResult> drop)
        {
            string name = item.Info.Name;
            if (!_limits.ContainsKey(name)) return drop();

            int amount = item.Count;
            bool reserved;
            DateTime date = DateTime.Now.Date;

            lock (QuotaLock)
            {
                if (_today != date)
                {
                    _today = date;
                    Used.Clear();
                    _quotaUnavailable = false;
                }

                reserved = _limits.TryGetValue(name, out int limit);
                if (reserved)
                {
                    int before = Used.GetValueOrDefault(name);
                    if (_quotaUnavailable || _writeFailures >= WriteFailureLimit || amount <= 0 || amount > limit - before) return DropResult.Skipped;

                    Used[name] = before + amount;
                    QueueSave();
                }
            }

            DropResult result = DropResult.Failed;
            try
            {
                result = drop();
                return result;
            }
            finally
            {
                if (reserved && result != DropResult.Dropped)
                {
                    lock (QuotaLock)
                    {
                        if (_today == date)
                        {
                            Used[name] -= amount;
                            if (Used[name] <= 0) Used.Remove(name);
                            QueueSave();
                        }
                    }
                }
            }
        }

        // 调用时已经拿着 QuotaLock
        private static void QueueSave()
        {
            _usageDirty = true;
            if (_writerRunning) return;
            _writerRunning = true;
            _ = Task.Run(async () =>
            {
                while (true)
                {
                    SaveUsage();
                    await Task.Delay(1000);
                    lock (QuotaLock)
                    {
                        if (_usageDirty) continue;
                        _writerRunning = false;
                        return;
                    }
                }
            });
        }

        /// <summary>把还没落盘的计数写下去，停服时也调用一次。</summary>
        internal static bool SaveUsage()
        {
            lock (WriteLock)
            {
                DailyUsage usage;
                lock (QuotaLock)
                {
                    if (!_usageDirty) return true;
                    _usageDirty = false;
                    usage = new DailyUsage(_today, new Dictionary<string, int>(Used));
                }
                try
                {
                    string next = StatePath + ".tmp";
                    using (var writer = File.Create(next))
                    {
                        JsonSerializer.Serialize(writer, usage);
                        writer.Flush(true);
                    }
                    File.Move(next, StatePath, true);
                    lock (QuotaLock)
                    {
                        if (_writeFailures >= WriteFailureLimit) MessageQueue.Instance.Enqueue("每日限爆计数又能写入了，限额物品恢复掉落。");
                        _writeFailures = 0;
                    }
                    return true;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    lock (QuotaLock)
                    {
                        _usageDirty = true;
                        _writeFailures++;
                        if (_writeFailures == 1) MessageQueue.Instance.Enqueue($"保存每日限爆计数失败：{ex.Message}");
                        if (_writeFailures == WriteFailureLimit) MessageQueue.Instance.Enqueue("每日限爆计数连续写不进去，限额物品先停止掉落，写进去以后自动恢复。");
                    }
                    return false;
                }
            }
        }

        public static void EquipmentLost(HumanObject owner, UserItem item)
        {
            PlayerObject player = owner as PlayerObject ?? (owner as HeroObject)?.Owner;
            if (player == null || !_settings.EquipmentDeathHint) return;

            string who = owner == player ? "你身上" : "你的英雄身上";
            if (player.Connection != null && _settings.LinkRareAnnouncements)
                SendLink(player, item.Clone(), link => $"{who}掉落了 {link}。", ChatType.System2);
            else
                ChatColours.SendDropNotice(player, $"{who}掉落了 {item.FriendlyName}。", ChatType.System2);
        }

        public static void RareMonsterDrop(MapObject source, UserItem item, Point? ground = null)
        {
            if (!item.Info.GlobalDropNotify) return;

            bool linked = _settings.LinkRareAnnouncements;
            string template = _settings.DropItemHint;
            bool sendItem = linked;
            string message;
            if (ground is Point location && !string.IsNullOrWhiteSpace(template) && template.Length <= 512)
                (message, sendItem) = FormatMonsterNotice(template, source, item, location, linked);
            else if (linked)
                message = $"极品掉落：{source.Name} 掉落了 {ItemLink(item, item.FriendlyName)}。";
            else
                message = GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.PlayerHasDroppedItem,
                    source.Name, item.FriendlyName);

            var snapshot = sendItem ? item.Clone() : null;
            var type = linked ? ChatType.Announcement : ChatType.System2;
            for (int i = Envir.Main.Players.Count - 1; i >= 0; i--)
            {
                if (i >= Envir.Main.Players.Count) continue;
                PlayerObject player = Envir.Main.Players[i];
                if (player?.Connection == null || player.Node == null) continue;
                if (snapshot != null) QueueLinkItem(player, snapshot);
                ChatColours.SendDropNotice(player, message, type);
            }
        }

        private static (string Message, bool SendItem) FormatMonsterNotice(string template, MapObject source,
            UserItem item, Point location, bool linked)
        {
            bool sendItem = false;
            string Show(string name)
            {
                if (!linked) return name;
                sendItem = true;
                return ItemLink(item, name);
            }

            string message = MonsterNoticeTokens.Replace(template.Replace(@"\[", "[").Replace(@"\]", "]"), token =>
                token.Value.ToUpperInvariant() switch
                {
                    "%SHOWDBITEM" => Show(item.Info.Name),
                    "%SHOWITEM" => Show(item.FriendlyName),
                    "%DBITEM" => item.Info.Name,
                    "%ITEM" => item.FriendlyName,
                    "%NAME" => source.Name,
                    "%MAP" => source.CurrentMap?.Info?.GameTitle ?? string.Empty,
                    "%X" => location.X.ToString(CultureInfo.InvariantCulture),
                    "%Y" => location.Y.ToString(CultureInfo.InvariantCulture),
                    _ => token.Value,
                });
            return (message, sendItem);
        }

        private static string ItemLink(UserItem item, string name)
        {
            string title = name.Replace('<', '（').Replace('>', '）').Replace('/', '／')
                .Replace('\r', ' ').Replace('\n', ' ');
            if (title.Length > 28) title = title[..28];
            return $"<{title}/{item.UniqueID}>";
        }

        private static void QueueLinkItem(PlayerObject player, UserItem item)
        {
            player.CheckItem(item);
            player.Enqueue(new S.NewChatItem { Item = item });
        }

        private static void SendLink(PlayerObject player, UserItem item, Func<string, string> message, ChatType type)
        {
            QueueLinkItem(player, item);
            ChatColours.SendDropNotice(player, message(ItemLink(item, item.FriendlyName)), type);
        }

        public static bool ProcessCommand(PlayerObject player, string[] parts)
        {
            switch (parts[0].ToUpperInvariant())
            {
                case "重读限爆":
                case "RELOADMONDROPLIMITLIST":
                    if (player.IsGM)
                        player.ReceiveChat(ReloadLimits() ? "每日限爆表已重读。" : "限爆表重读失败，保留当前设置。", ChatType.Hint);
                    return true;
                case "爆率":
                case "MONDROPS":
                    ShowPreview(player, parts);
                    return true;
                default:
                    return false;
            }
        }

        private static void ShowPreview(PlayerObject player, string[] parts)
        {
            if (!_settings.PreviewEnabled)
            {
                player.ReceiveChat("服务器当前关闭了爆率查看。", ChatType.Hint);
                return;
            }

            if (parts.Length < 2)
            {
                player.ReceiveChat("用法 @爆率 怪物名 [页码]", ChatType.Hint);
                return;
            }

            int page = 1;
            bool hasPage = parts.Length > 2 && int.TryParse(parts[^1], out page);
            if (!hasPage) page = 1;
            string search = string.Join(" ", parts.Skip(1).Take(parts.Length - (hasPage ? 2 : 1)));
            var allowed = new HashSet<string>(_settings.AllowedMonsters ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
            MonsterInfo monster = Envir.Main.MonsterInfoList.FirstOrDefault(info =>
                (allowed.Count == 0 || allowed.Contains(info.Name)) &&
                (info.Name.Equals(search, StringComparison.OrdinalIgnoreCase) ||
                 DisplayNames.Monster(info.Name, info.GameName).Equals(search, StringComparison.OrdinalIgnoreCase)));

            if (monster == null)
            {
                player.ReceiveChat("找不到可查看的怪物。", ChatType.Hint);
                return;
            }

            var hidden = new HashSet<string>(_settings.HiddenItems ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
            var candidates = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (DropInfo drop in monster.Drops)
                CollectVisibleDrops(drop, string.Empty, candidates, hidden);

            const int perPage = 5;
            int pages = Math.Max(1, (candidates.Count + perPage - 1) / perPage);
            page = Math.Clamp(page, 1, pages);
            string display = DisplayNames.Monster(monster.Name, monster.GameName);
            player.ReceiveChat($"{display} 掉落表（{page}/{pages}）｜显示原始配置，实际受倍率与限爆影响。", ChatType.Hint);
            if (candidates.Count == 0)
            {
                player.ReceiveChat("没有公开的物品掉落。", ChatType.Hint);
                return;
            }

            foreach (var row in candidates.Skip((page - 1) * perPage).Take(perPage))
                player.ReceiveChat($"{row.Key}  {string.Join("、", row.Value.Distinct().Take(3))}", ChatType.Hint);
        }

        private static void CollectVisibleDrops(DropInfo drop, string group, Dictionary<string, List<string>> entries, HashSet<string> hidden)
        {
            if (drop.QuestRequired || drop.Chance <= 0) return;
            if (drop.Item != null)
            {
                if (hidden.Contains(drop.Item.Name)) return;
                string name = DisplayNames.ItemClientName(drop.Item);
                if (!entries.TryGetValue(name, out var conditions)) entries.Add(name, conditions = new());
                conditions.Add($"{group}1/{drop.Chance}");
            }
            else if (drop.GroupedDrop != null)
            {
                string type = drop.GroupedDrop.First ? "首个" : drop.GroupedDrop.Random ? "随机" : "分组";
                foreach (var nested in drop.GroupedDrop)
                    CollectVisibleDrops(nested, $"{group}{type}1/{drop.Chance} × ", entries, hidden);
            }
        }
    }
}
