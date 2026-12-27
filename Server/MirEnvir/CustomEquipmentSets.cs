using System.Globalization;
using System.Text;
using Server.MirObjects;

namespace Server.MirEnvir
{
    /// <summary>
    /// 自定义套装：Configs\CustomSets.txt 里一行一档，写明哪几件算一套、凑几件生效、加什么属性。
    /// 按物品名认，不动物品数据库里的套装字段，和引擎原有的几十种套装互不影响。
    /// 同一编号写多行就是分档，只算已经达到的最高一档。
    /// 凑齐和拆散触发 [@GroupItemOn编号] / [@GroupItemOff编号]。
    /// </summary>
    public static class CustomEquipmentSets
    {
        public const int MaxId = 9999;
        /// <summary>一条属性最多写到正负这么多。再大和装备、BUFF 一加就超出整数。</summary>
        public const int MaxValue = 100_000_000;

        /// <summary>套装的一档。</summary>
        public sealed record Tier(int Id, string Name, int Required, string[] Items, Stats Bonus, string BonusText, int Line);

        /// <summary>一个编号的全部档，按件数从少到多排。</summary>
        public sealed record Suit(int Id, string Name, Tier[] Tiers);

        /// <summary>某个角色身上这一套的情况。Active 为空就是一档都没凑齐。</summary>
        public sealed record Worn(Suit Suit, int Count, Tier Active);

        private sealed class Table
        {
            public Dictionary<int, Suit> Suits = new();
            //物品编号 → 用到它的档。读数据库之后才填
            public Dictionary<int, HashSet<Tier>> ByItem = new();
        }

        private static MessageQueue MessageQueue => MessageQueue.Instance;
        private static volatile Table _table = new();

        public static string ConfigFile => Path.Combine(Settings.ConfigPath, "CustomSets.txt");
        public static IReadOnlyCollection<Suit> All => _table.Suits.Values;
        public static bool Contains(int id) => _table.Suits.ContainsKey(id);

        #region 读配置

        /// <summary>读配置文件。坏行只跳过那一行，写清第几行、为什么。整个文件没读成就沿用旧表，返回 false。</summary>
        public static bool Load()
        {
            var table = new Table();
            try
            {
                if (!File.Exists(ConfigFile)) WriteDefaultConfig();
                var lines = GomTextFiles.ReadLines(ConfigFile, out string error);
                if (lines == null)
                {
                    MessageQueue.Enqueue("自定义套装：" + error + "。沿用原来的套装");
                    return false;
                }

                var tiers = new List<Tier>();
                for (int i = 0; i < lines.Count; i++)
                {
                    string text = lines[i].Trim();
                    if (text.Length == 0 || text[0] == ';' || text.StartsWith("//", StringComparison.Ordinal)) continue;
                    Tier tier = Parse(text, i + 1, out string reason);
                    if (tier != null && tiers.Find(t => t.Id == tier.Id && t.Required == tier.Required) is { } same)
                        (tier, reason) = (null, $"编号 {same.Id} 的 {same.Required} 件档在第 {same.Line} 行写过了");
                    if (tier == null) MessageQueue.Enqueue($"自定义套装：CustomSets.txt 第 {i + 1} 行没用上，{reason}：{text}");
                    else tiers.Add(tier);
                }
                foreach (var group in tiers.GroupBy(t => t.Id))
                    table.Suits[group.Key] = new Suit(group.Key, group.First().Name, group.OrderBy(t => t.Required).ToArray());
            }
            catch (Exception ex) //读配置出任何错都不能带倒服务端
            {
                MessageQueue.Enqueue("自定义套装：读取 CustomSets.txt 失败，沿用原来的套装。" + ex.Message);
                return false;
            }

            var taken = EquipmentSetRules.SupportedSets.Where(s => table.Suits.ContainsKey(EquipmentSetRules.TriggerId(s)))
                .Select(s => $"{EquipmentSetRules.TriggerId(s)}（{s}）").ToArray();
            if (taken.Length > 0)
                MessageQueue.Enqueue("自定义套装：编号 " + string.Join("、", taken) +
                    " 和引擎原有套装相同，GroupItemOn/Off 触发页以自定义套装为准。原有套装的属性不受影响");
            _table = table;
            return true;
        }

        /// <summary>数据库读完后把物品名对上物品编号。对不上的名字写日志，这一行里其余物品照常算。</summary>
        public static void Bind()
        {
            Table table = _table;
            var names = new Dictionary<string, List<ItemInfo>>(StringComparer.OrdinalIgnoreCase);
            if (table.Suits.Count > 0)
                foreach (ItemInfo info in Envir.Main.ItemInfoList)
                {
                    string key = Compact(info.Name);
                    if (!names.TryGetValue(key, out var list)) names[key] = list = new List<ItemInfo>(1);
                    list.Add(info);
                }

            var index = new Dictionary<int, HashSet<Tier>>();
            foreach (Tier tier in table.Suits.Values.SelectMany(s => s.Tiers))
            {
                int most = 0;
                foreach (string item in tier.Items)
                {
                    //数据库里同名的几件都算这一件。没有同名的再试改名前的旧名和显示名
                    if (!names.TryGetValue(Compact(item), out var found))
                    {
                        ItemInfo alias = Envir.Main.GetItemInfo(item, out _);
                        if (alias == null)
                        {
                            MessageQueue.Enqueue($"自定义套装：CustomSets.txt 第 {tier.Line} 行的物品“{item}”数据库里没有，先不算它");
                            continue;
                        }
                        found = new List<ItemInfo> { alias };
                    }
                    most += found.Any(i => i.Type is ItemType.Ring or ItemType.Bracelet) ? 2 : 1;
                    foreach (ItemInfo info in found)
                    {
                        if (!index.TryGetValue(info.Index, out var tiers)) index[info.Index] = tiers = new HashSet<Tier>();
                        tiers.Add(tier);
                    }
                }
                if (most < tier.Required)
                    MessageQueue.Enqueue($"自定义套装：CustomSets.txt 第 {tier.Line} 行要凑 {tier.Required} 件，列出的物品最多只能戴 {most} 件，这一档凑不齐");
            }
            table.ByItem = index;
            if (table.Suits.Count > 0) MessageQueue.Enqueue($"自定义套装已加载：{table.Suits.Count} 套");
        }

        private static string Compact(string name) => (name ?? string.Empty).Replace(" ", string.Empty);

        private static Tier Parse(string text, int line, out string reason)
        {
            reason = null;
            string[] p = Columns(text);
            if (p.Length is < 4 or > 5)
                reason = "要写 4 或 5 列：编号、名字、需要几件、物品名、属性";
            else if (!int.TryParse(p[0], NumberStyles.None, CultureInfo.InvariantCulture, out int id) || id > MaxId)
                reason = $"编号要写 0 到 {MaxId} 的整数";
            else if (!int.TryParse(p[2], NumberStyles.None, CultureInfo.InvariantCulture, out int required) ||
                required < 1 || required > ExtraEquipTable.TotalSlots)
                reason = $"需要几件要写 1 到 {ExtraEquipTable.TotalSlots} 的整数";
            else
            {
                string[] items = p[3].Split(new[] { '|', '｜' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                if (items.Length == 0) reason = "没写物品名";
                else if (ParseBonus(p.Length > 4 ? p[4] : string.Empty, line, out Stats bonus, out string shown, out reason))
                    return new Tier(id, p[1], required, items, bonus, shown, line);
            }
            return null;
        }

        private static bool ParseBonus(string text, int line, out Stats bonus, out string shown, out string reason)
        {
            bonus = new Stats();
            shown = string.Empty;
            reason = null;
            if (text is "" or "无" or "-") return true;
            var parts = new List<string>();
            foreach (string part in text.Split(new[] { '|', '｜', ',', '，', ';', '；' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                //和 ADDHUMSTAT、自定义 BUFF 用同一套属性名。写错的那条由 ParseStats 说明原因
                Stats one = PlayerAttrSystem.ParseStats(part, $"自定义套装：CustomSets.txt 第 {line} 行");
                if (one.Values.Count == 0)
                {
                    reason = $"属性“{part}”认不出来或者是 0";
                    return false;
                }
                if (one.Values.Values.Any(v => v is > MaxValue or < -MaxValue))
                {
                    reason = $"属性“{part}”太大，一条最多写到正负 {MaxValue}（1 亿）";
                    return false;
                }
                bonus.AddCapped(one);
                int at = part.IndexOfAny(new[] { ':', '：', '=' });
                string value = part[(at + 1)..].Trim();
                bool range = value.IndexOf('-', 1) > 0;
                parts.Add(part[..at].Trim() + " " + (range || value[0] is '+' or '-' ? value : "+" + value));
            }
            shown = string.Join("，", parts);
            return true;
        }

        /// <summary>有制表符就按制表符分列（物品名可以带空格），没有就按空格分列，带空格的内容用英文双引号括起来。</summary>
        private static string[] Columns(string text)
        {
            if (text.Contains('\t'))
                return text.Split('\t', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(c => c.Trim('"')).ToArray();
            var list = new List<string>();
            var part = new StringBuilder();
            bool quoted = false, any = false;
            foreach (char c in text + " ")
            {
                if (c == '"') { quoted = !quoted; any = true; }
                else if (!quoted && char.IsWhiteSpace(c))
                {
                    if (any) list.Add(part.ToString().Trim());
                    part.Clear();
                    any = false;
                }
                else { part.Append(c); any = true; }
            }
            if (any) list.Add(part.ToString().Trim());
            return list.ToArray();
        }

        private static void WriteDefaultConfig()
        {
            Directory.CreateDirectory(Settings.ConfigPath);
            File.WriteAllLines(ConfigFile, new[]
            {
                "; 自定义套装。一行一档，改完用 GM 命令 @重载套装 生效，不用重启。",
                ";",
                "; 五列，中间用制表符或空格隔开：",
                ";   编号    0 到 9999，照 GOM 版本里的套装编号填，触发页 [@GroupItemOn编号] / [@GroupItemOff编号] 就能对上",
                ";   名字    显示在物品提示框里",
                ";   几件    身上穿够几件生效。左右手镯、左右戒指戴两只同样的算两件",
                ";   物品    数据库里的物品名，多个用 | 隔开。名字带空格时用制表符分列，或者用英文双引号括起来",
                ";   属性    名字:数值，多个用 | 隔开，名字和 ADDHUMSTAT 一样。只想要触发、不加属性就写 无",
                ";",
                "; 同一个编号写多行就是分档（3 件、5 件……）。只算已经达到的最高一档，所以高档要写总数，不用减掉低档。",
                "; 例子（去掉行首的分号就生效）：",
                ";0\t圣战套装\t3\t圣战头盔|圣战项链|圣战手镯|圣战戒指\t攻击:0-2",
                ";0\t圣战套装\t6\t圣战头盔|圣战项链|圣战手镯|圣战戒指\t攻击:1-5|生命:100",
            }, new UTF8Encoding(true));
        }

        #endregion

        #region 计算

        /// <summary>数一遍身上的装备。持久掉光的不算，和引擎原有套装一致。</summary>
        public static List<Worn> Count(PlayerObject player)
        {
            var result = new List<Worn>();
            Table table = _table;
            if (table.ByItem.Count == 0 || player?.Info?.Equipment == null) return result;

            Dictionary<Tier, int> counts = null;
            foreach (UserItem item in player.Info.Equipment)
            {
                if (item?.Info == null || item.CurrentDura == 0 && item.Info.Durability > 0) continue;
                if (!table.ByItem.TryGetValue(item.Info.Index, out var tiers)) continue;
                counts ??= new Dictionary<Tier, int>();
                foreach (Tier tier in tiers) counts[tier] = counts.GetValueOrDefault(tier) + 1;
            }
            if (counts == null) return result;

            foreach (int id in counts.Keys.Select(t => t.Id).Distinct().OrderBy(id => id))
            {
                Suit suit = table.Suits[id];
                Tier active = suit.Tiers.LastOrDefault(t => counts.GetValueOrDefault(t) >= t.Required);
                result.Add(new Worn(suit, suit.Tiers.Max(t => counts.GetValueOrDefault(t)), active));
            }
            return result;
        }

        #endregion

        #region 提示框

        //提示框不可能放下几十行，物品多的套装只列前面这些
        private const int MaxShownItems = 12;

        /// <summary>把这件物品所在的套装写到提示框备注后面。每行开头的记号给客户端上色用。</summary>
        public static CustomItemTooltip AddTo(CustomItemTooltip tooltip, PlayerObject player, UserItem item)
        {
            Table table = _table;
            if (item?.Info == null || !table.ByItem.TryGetValue(item.Info.Index, out var tiers)) return tooltip;

            var worn = Count(player);
            var names = new HashSet<string>(player.Info.Equipment.Where(e => e?.Info != null && !(e.CurrentDura == 0 && e.Info.Durability > 0))
                .Select(e => Compact(e.Info.Name)), StringComparer.OrdinalIgnoreCase);
            var lines = new List<string>();
            foreach (int id in tiers.Select(t => t.Id).Distinct().OrderBy(i => i))
            {
                Suit suit = table.Suits[id];
                Worn mine = worn.Find(w => w.Suit == suit);
                Tier top = suit.Tiers[^1];
                lines.Add($"◆{suit.Name}（{Math.Min(mine?.Count ?? 0, top.Required)}/{top.Required}）");
                string[] items = suit.Tiers.SelectMany(t => t.Items).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                foreach (string name in items.Take(MaxShownItems))
                    lines.Add((names.Contains(Compact(name)) ? "●" : "○") + name);
                if (items.Length > MaxShownItems) lines.Add($"○还有 {items.Length - MaxShownItems} 件没列出");
                foreach (Tier tier in suit.Tiers)
                    if (tier.BonusText.Length > 0) lines.Add($"{(tier == mine?.Active ? "●" : "○")}{tier.Required}件：{tier.BonusText}");
            }
            string text = string.Join("\n", lines);
            return tooltip with { Notes = tooltip.Notes.Length == 0 ? text : tooltip.Notes + "\n" + text };
        }

        #endregion

        /// <summary>GM 命令 @重载套装：重读配置，在线玩家马上按新表算。</summary>
        public static bool ProcessCommand(PlayerObject player, string[] parts)
        {
            if (player == null || parts == null || parts.Length == 0 || !player.IsGM) return false;
            if (!parts[0].Equals("RELOADCUSTOMSETS", StringComparison.OrdinalIgnoreCase) && parts[0] != "重载套装") return false;

            if (!Load())
            {
                player.ReceiveChat("CustomSets.txt 没读成，还在用原来的套装。原因看服务端日志，多半是文件正被别的程序占着。", ChatType.Hint);
                return true;
            }
            Bind();
            foreach (PlayerObject online in Envir.Main.Players.ToList())
                if (online?.Info != null && online.Node != null) online.RefreshStats();
            player.ReceiveChat($"自定义套装已重载，共 {All.Count} 套。在线玩家的属性已刷新，有写错的行请看服务端日志。", ChatType.Hint);
            return true;
        }
    }
}
