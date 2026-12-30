using System.Collections.Concurrent;
using System.ComponentModel;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Server.MirObjects;

namespace Server.MirEnvir
{
    public sealed class MapParameterRule
    {
        [Browsable(false), System.Text.Json.Serialization.JsonExtensionData]
        public Dictionary<string, JsonElement> Extra { get; set; }

        [Category("掉落"), DisplayName("物品与金币爆率百分比"), Description("100 使用原爆率，200 为两倍，0 禁止怪物掉落。")]
        public int DropPercent { get; set; } = 100;

        [Category("进入条件"), DisplayName("最低等级")]
        public int MinLevel { get; set; }

        [Category("进入条件"), DisplayName("最低转生次数")]
        public int MinRebirth { get; set; }

        [Category("进入条件"), DisplayName("货币"), Description("填写金币、元宝或已定义的自定义货币名称。")]
        public string Currency { get; set; } = string.Empty;

        [Category("进入条件"), DisplayName("货币数量")]
        public long CurrencyAmount { get; set; }

        [Category("进入条件"), DisplayName("进入时扣除")]
        public bool SpendCurrency { get; set; }

        [Category("地图内限制"), DisplayName("停留上限（秒）")]
        public int MaxSeconds { get; set; }

        [Category("地图内限制"), DisplayName("到期出口地图"), Description("填文件名。未填时尝试绑定点和出生点。")]
        public string ExitMap { get; set; } = string.Empty;

        [Category("地图内限制"), DisplayName("出口 X")]
        public int ExitX { get; set; }

        [Category("地图内限制"), DisplayName("出口 Y")]
        public int ExitY { get; set; }

        [Category("地图内限制"), DisplayName("禁用技能"), Description("填写技能枚举英文名或数字编号，使用逗号或竖线分隔。")]
        public string BlockedSpells { get; set; } = string.Empty;

        [Category("地图内限制"), DisplayName("禁用物品"), Description("填写物品英文内部名，使用逗号或竖线分隔。")]
        public string BlockedItems { get; set; } = string.Empty;

        [Category("地图内限制"), DisplayName("匿名乱斗"), Description("隐藏名称并允许在非安全区互相攻击。原地图禁战规则继续有效。")]
        public bool HideNames { get; set; }

        [Category("缩圈"), DisplayName("中心 X")]
        public int CenterX { get; set; }

        [Category("缩圈"), DisplayName("中心 Y")]
        public int CenterY { get; set; }

        [Category("缩圈"), DisplayName("初始半径（格）"), Description("0 关闭缩圈。")]
        public int StartRadius { get; set; }

        [Category("缩圈"), DisplayName("最终半径（格）")]
        public int FinalRadius { get; set; } = 1;

        [Category("缩圈"), DisplayName("每次减少（格）")]
        public int ShrinkStep { get; set; } = 1;

        [Category("缩圈"), DisplayName("缩圈间隔（秒）")]
        public int ShrinkSeconds { get; set; } = 30;

        [Category("缩圈"), DisplayName("圈外每秒扣血")]
        public int OutsideDamage { get; set; }

        [Category("进入条件"), DisplayName("属性门槛"), Description("填属性中文名称或英文编号名。留空并将最小值设为 0 可以关闭。")]
        public string EntryStat { get; set; } = string.Empty;

        [Category("进入条件"), DisplayName("属性最小值"), Description("填写大于 0 的属性原始数值。")]
        public int EntryStatMinimum { get; set; }
    }

    public static class MapParameters
    {
        private sealed record Rule(MapParameterRule Values, HashSet<Spell> BlockedSpells, HashSet<string> BlockedItems, Stat? EntryStat);
        private sealed record Visit(int MapIndex, long DeadlineUtc);
        private sealed class Ring
        {
            public Rule Rule;
            public long Started;
        }

        public static string ConfigPath => Path.Combine(Settings.ConfigPath, "MapParameters.json");
        private const string VisitPath = "Server.MirMapVisits.json";
        private static readonly JsonSerializerOptions Format = new() { WriteIndented = true };
        private static readonly object RulesLock = new();
        private static readonly ConditionalWeakTable<Map, Ring> Rings = new();
        private static readonly ConcurrentDictionary<int, Visit> Visits = new();
        private static volatile Dictionary<string, Rule> _rules = new(StringComparer.OrdinalIgnoreCase);
        private static int _dirty;

        public static Dictionary<string, MapParameterRule> ReadConfig()
        {
            if (!File.Exists(ConfigPath)) return new Dictionary<string, MapParameterRule>(StringComparer.OrdinalIgnoreCase);
            using var input = File.OpenRead(ConfigPath);
            return new Dictionary<string, MapParameterRule>(
                JsonSerializer.Deserialize<Dictionary<string, MapParameterRule>>(input) ??
                new Dictionary<string, MapParameterRule>(), StringComparer.OrdinalIgnoreCase);
        }

        public static void SaveConfig(Dictionary<string, MapParameterRule> edit, EditorFile original = null)
        {
            lock (RulesLock)
            {
                var copy = JsonSerializer.Deserialize<Dictionary<string, MapParameterRule>>(JsonSerializer.Serialize(edit));
                Dictionary<string, Rule> loaded = Compile(copy);
                Directory.CreateDirectory(Settings.ConfigPath);
                (original ?? new EditorFile(ConfigPath)).Write(ConfigPath, JsonSerializer.SerializeToUtf8Bytes(edit, Format));
                _rules = loaded;
            }
        }

        public static void Load()
        {
            lock (RulesLock)
            {
                try
                {
                    _rules = Compile(ReadConfig());
                }
                catch (Exception ex) when (ex is IOException or JsonException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
                {
                    MessageQueue.Instance.Enqueue($"地图参数读取失败：{ex.Message}");
                }
            }
        }

        // 停留记录跟账号一起存，开服时等这一批恢复完再读。
        internal static void LoadVisits()
        {
            Visits.Clear();
            _dirty = 0;
            try
            {
                var saved = DurableStore.ReadOptional(VisitPath, () =>
                {
                    using var input = File.OpenRead(VisitPath);
                    return JsonSerializer.Deserialize<Dictionary<int, Visit>>(input);
                });
                if (saved != null)
                    foreach (var row in saved)
                        if (row.Value != null && row.Value.DeadlineUtc >= 0) Visits[row.Key] = row.Value;
            }
            catch (JsonException ex)
            {
                MessageQueue.Instance.Enqueue($"地图停留记录读取失败：{ex.Message}");
            }
        }

        /// <summary>有改动才取，和账号同一批提交。</summary>
        internal static DurableStore.Extra CaptureVisits() => Interlocked.Exchange(ref _dirty, 0) == 0 ? null
            : new DurableStore.Extra(Path.GetFileName(VisitPath), JsonSerializer.SerializeToUtf8Bytes(Visits.ToArray().ToDictionary(pair => pair.Key, pair => pair.Value), Format));

        private static void WriteFile<T>(string path, T data)
        {
            string next = path + ".tmp";
            using (var output = File.Create(next))
            {
                JsonSerializer.Serialize(output, data, Format);
                output.Flush(true);
            }
            File.Move(next, path, true);
        }

        private static Dictionary<string, Rule> Compile(Dictionary<string, MapParameterRule> config)
        {
            var rules = new Dictionary<string, Rule>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in config)
            {
                MapParameterRule r = row.Value;
                if (string.IsNullOrWhiteSpace(row.Key) || r == null || r.DropPercent is < 0 or > 100000 ||
                    r.MinLevel is < 0 or > 65535 || r.MinRebirth is < 0 or > 10000 || r.CurrencyAmount < 0 ||
                    r.MaxSeconds is < 0 or > 604800 || r.StartRadius is < 0 or > 10000 || r.OutsideDamage is < 0 or > 1000000 ||
                    r.ExitX is < 0 or > short.MaxValue || r.ExitY is < 0 or > short.MaxValue ||
                    r.CenterX is < 0 or > short.MaxValue || r.CenterY is < 0 or > short.MaxValue ||
                    (r.CurrencyAmount > 0 && string.IsNullOrWhiteSpace(r.Currency)) ||
                    (r.StartRadius > 0 && (r.FinalRadius < 1 || r.FinalRadius > r.StartRadius ||
                        r.ShrinkStep <= 0 || r.ShrinkSeconds is < 1 or > 86400)))
                    throw new InvalidDataException($"地图 {row.Key} 有超出范围或缺失的参数。");

                Stat? entryStat = null;
                if (!string.IsNullOrWhiteSpace(r.EntryStat))
                {
                    if (r.EntryStatMinimum < 1 || !NewStatInfo.TryParse(r.EntryStat, out Stat stat))
                        throw new InvalidDataException($"地图 {row.Key} 的属性门槛需要有效属性和正数最小值。");
                    entryStat = stat;
                }
                else if (r.EntryStatMinimum != 0)
                {
                    throw new InvalidDataException($"地图 {row.Key} 设置了属性最小值，但未指定属性。");
                }

                var spells = new HashSet<Spell>();
                foreach (string value in SplitNames(r.BlockedSpells))
                {
                    if (!Enum.TryParse(value, true, out Spell spell) || spell == Spell.None || !Enum.IsDefined(spell))
                        throw new InvalidDataException($"地图 {row.Key} 技能名无效：{value}");
                    spells.Add(spell);
                }
                rules.Add(row.Key.Trim(), new Rule(r, spells,
                    new HashSet<string>(SplitNames(r.BlockedItems), StringComparer.OrdinalIgnoreCase), entryStat));
            }
            return rules;
        }

        private static IEnumerable<string> SplitNames(string value) => (value ?? string.Empty)
            .Split(new[] { ',', '，', '|' }, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

        private static Rule ForMap(Map map) => map?.Info?.FileName is string name && _rules.TryGetValue(name, out Rule rule) ? rule : null;
        public static bool HideNames(Map map) => map?.Info?.NoNames == true || ForMap(map)?.Values.HideNames == true;
        internal static bool FreeForAll(Map map) => ForMap(map)?.Values.HideNames == true;
        internal static double DropMultiplier(Map map) => (ForMap(map)?.Values.DropPercent ?? 100) / 100.0;
        internal static void ResetRing(Map map)
        {
            if (ForMap(map)?.Values.StartRadius > 0) Rings.Remove(map);
        }

        internal static bool BlocksSpell(HumanObject user, Spell spell) =>
            ForMap(user.CurrentMap)?.BlockedSpells.Contains(spell) == true ||
            MapRestrictions.For(user.CurrentMap)?.Spells.Contains(spell) == true;
        internal static bool BlocksItem(HumanObject user, ItemInfo item) =>
            ForMap(user.CurrentMap)?.BlockedItems.Contains(item.Name) == true ||
            MapRestrictions.For(user.CurrentMap)?.Items.Contains(item.Index) == true;

        internal static bool CanEnter(PlayerObject player, Map destination, bool returning = false, bool hint = true)
        {
            Rule rule = ForMap(destination);
            if (rule == null || player.IsGM) return true;
            MapParameterRule r = rule.Values;

            string denial = player.Level < r.MinLevel ? $"进入地图需要达到 {r.MinLevel} 级。" :
                player.RebirthLevel < r.MinRebirth ? $"进入地图需要转生 {r.MinRebirth} 次。" : null;

            if (denial == null && rule.EntryStat is Stat requirement && player.Stats[requirement] < r.EntryStatMinimum)
                denial = $"进入地图需要{PlayerAttrSystem.StatName(requirement)}达到 {r.EntryStatMinimum}。";

            bool resume = returning && Visits.TryGetValue(player.Info.Index, out Visit visit) &&
                visit.MapIndex == destination.Info.Index;
            if (denial == null && !resume && r.CurrencyAmount > 0 && Balance(player, r.Currency) < r.CurrencyAmount)
                denial = $"进入地图需要 {r.CurrencyAmount} {r.Currency}。";

            if (denial == null) return true;
            if (hint) player.ReceiveChat(denial, ChatType.Hint);
            return false;
        }

        private static long Balance(PlayerObject player, string currency)
        {
            switch (currency.Trim().ToUpperInvariant())
            {
                case "GOLD":
                case "金币":
                    return player.Account.Gold;
                case "CREDIT":
                case "元宝":
                    return player.Account.Credit;
            }
            return CurrencySystem.TrySlot(currency.Trim(), out int slot) ? CurrencySystem.Balance(player, slot) : -1;
        }

        private static void Pay(PlayerObject player, MapParameterRule rule)
        {
            string currency = rule.Currency.Trim();
            uint amount = (uint)Math.Clamp(Balance(player, currency), 0, rule.CurrencyAmount); //离开原图的触发页可能刚花过钱，不能扣成负数
            switch (currency.ToUpperInvariant())
            {
                case "GOLD":
                case "金币":
                    player.Account.Gold -= amount;
                    player.Enqueue(new ServerPackets.LoseGold { Gold = amount });
                    return;
                case "CREDIT":
                case "元宝":
                    player.Account.Credit -= amount;
                    player.Enqueue(new ServerPackets.LoseCredit { Credit = amount });
                    return;
            }
            if (CurrencySystem.TrySlot(currency, out int slot)) CurrencySystem.Change(player, slot, "-", rule.CurrencyAmount);
        }

        internal static void Enter(PlayerObject player, bool charge)
        {
            MapParameterRule r = ForMap(player.CurrentMap)?.Values;
            if (r == null || player.IsGM)
            {
                if (Visits.TryRemove(player.Info.Index, out _)) Interlocked.Exchange(ref _dirty, 1);
                return;
            }

            if (!charge && Visits.TryGetValue(player.Info.Index, out Visit current) && current.MapIndex == player.CurrentMapIndex &&
                (r.MaxSeconds == 0 || current.DeadlineUtc != 0))
                return;

            if (r.MaxSeconds > 0 || r.CurrencyAmount > 0)
            {
                long deadline = r.MaxSeconds > 0 ? DateTime.UtcNow.AddSeconds(r.MaxSeconds).Ticks : 0;
                Visits[player.Info.Index] = new Visit(player.CurrentMap.Info.Index, deadline);
                Interlocked.Exchange(ref _dirty, 1);
            }
            else if (Visits.TryRemove(player.Info.Index, out _))
                Interlocked.Exchange(ref _dirty, 1);

            if (charge && r.SpendCurrency && r.CurrencyAmount > 0)
                Pay(player, r);
            if (r.MaxSeconds > 0)
                player.ReceiveChat($"本地图最多可停留 {r.MaxSeconds} 秒。", ChatType.Hint);
        }

        internal static bool FindExit(PlayerObject player, Map source, out Map exit, out Point location)
        {
            MapParameterRule r = ForMap(source)?.Values;
            if (!string.IsNullOrWhiteSpace(r?.ExitMap))
            {
                exit = Envir.Main.GetMapByNameAndInstance(r.ExitMap) ?? Envir.Main.GetMap(r.ExitMap);
                location = new Point(r.ExitX, r.ExitY);
                if (SafeExit(player, source, exit, location)) return true;
            }

            exit = Envir.Main.GetMap(player.BindMapIndex);
            location = player.BindLocation;
            if (SafeExit(player, source, exit, location)) return true;

            foreach (var point in Envir.Main.StartPoints)
            {
                exit = Envir.Main.GetMap(point.Info.Index);
                location = point.Location;
                if (SafeExit(player, source, exit, location)) return true;
            }

            exit = null;
            location = Point.Empty;
            return false;
        }

        private static bool SafeExit(PlayerObject player, Map source, Map exit, Point location) =>
            exit != source && CanUseSafeReturn(player, exit, location);

        internal static bool CanUseSafeReturn(PlayerObject player, Map exit, Point location)
        {
            MapParameterRule rule = ForMap(exit)?.Values;
            return exit != null && exit.ValidPoint(location) && !exit.Info.RequiredGroup &&
                (rule == null || (rule.MaxSeconds == 0 && (rule.CurrencyAmount == 0 || !rule.SpendCurrency))) &&
                CanEnter(player, exit, hint: false);
        }

        internal static bool Expired(PlayerObject player, Map map)
        {
            return !player.IsGM && ForMap(map)?.Values.MaxSeconds > 0 &&
                Visits.TryGetValue(player.Info.Index, out var visit) && visit.MapIndex == map.Info.Index &&
                visit.DeadlineUtc > 0 && visit.DeadlineUtc <= DateTime.UtcNow.Ticks;
        }

        internal static void Process(PlayerObject player, ref long next, ref int lastRadius)
        {
            Map map = player.CurrentMap;
            Rule rule = ForMap(map);
            if (rule == null || player.IsGM || Envir.Main.Time < next) return;
            next = Envir.Main.Time + 1000;

            if (rule.Values.MaxSeconds > 0 &&
                (!Visits.TryGetValue(player.Info.Index, out Visit visit) || visit.MapIndex != map.Info.Index || visit.DeadlineUtc == 0))
                Enter(player, charge: false);

            if (Expired(player, map))
            {
                if (FindExit(player, map, out Map exit, out Point to) && player.Teleport(exit, to, false))
                    player.ReceiveChat("地图停留时间已到，已送回出口。", ChatType.Hint);
                return;
            }

            MapParameterRule values = rule.Values;
            if (values.StartRadius == 0 || player.Dead) return;
            Ring ring = Rings.GetValue(map, _ => new Ring());
            if (ring.Rule != rule)
            {
                ring.Rule = rule;
                ring.Started = Envir.Main.Time;
            }

            long intervals = (Envir.Main.Time - ring.Started) / (values.ShrinkSeconds * 1000L);
            int radius = (int)Math.Max(values.FinalRadius, values.StartRadius - intervals * values.ShrinkStep);
            if (lastRadius != radius)
            {
                lastRadius = radius;
                player.ReceiveChat($"安全圈中心 ({values.CenterX},{values.CenterY})，当前半径 {radius} 格。", ChatType.Announcement);
            }

            long x = player.CurrentLocation.X - values.CenterX;
            long y = player.CurrentLocation.Y - values.CenterY;
            if (x * x + y * y > radius * (long)radius && values.OutsideDamage > 0)
                player.ChangeHP(-values.OutsideDamage);
        }
    }
}
