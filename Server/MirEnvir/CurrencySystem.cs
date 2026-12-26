using System.Drawing;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using Server.MirObjects;
using S = ServerPackets;

namespace Server.MirEnvir
{
    public sealed record CurrencyRule(string Name, int Icon, long Maximum, bool Trade, bool Visible, Point Position,
        bool ScriptCredit = true);

    public static class CurrencySystem
    {
        private static readonly string[] Codes = { "CREDITPOINT", "GAMEPOINT", "GAMETOKEN", "GAMEDIAMOND", "GAMEGLORY" };
        private static readonly string[] DefaultNames = { "声望", "泡点", "灵符", "金刚石", "荣誉值" };
        private static readonly Regex Tokens = new(@"<\$([^<>]+)>", RegexOptions.Compiled);
        private static readonly ConditionalWeakTable<PlayerObject, SentRules> Sent = new();
        private static CurrencyRule[] _rules = Defaults();
        private static int _gameGoldExSlot = -1;

        private sealed class SentRules
        {
            public CurrencyRule[] Rules;
        }

        public const int Count = S.CurrencyDisplay.Count;
        public static bool SupportsScriptCreditSetting(int slot) => slot is 2 or 3;
        public static string ConfigPath => Path.Combine(Settings.ConfigPath, "Currencies.ini");
        public static IReadOnlyList<CurrencyRule> Rules => Array.AsReadOnly(Volatile.Read(ref _rules));

        private static CurrencyRule[] Defaults()
        {
            return DefaultNames.Select((name, index) => new CurrencyRule(name, -1, int.MaxValue, false,
                true, new Point(index % 2 * 151 + 6, index / 2 * 22 + 4))).ToArray();
        }

        public static void Load()
        {
            Volatile.Write(ref _gameGoldExSlot, LoadGameGoldExSlot());
            try
            {
                if (!File.Exists(ConfigPath))
                {
                    Save(Defaults());
                    return;
                }

                var reader = new InIReader(ConfigPath);
                CurrencyRule[] next = Defaults();
                for (int i = 0; i < next.Length; i++)
                {
                    string section = $"Currency{i + 1}";
                    CurrencyRule fallback = next[i];
                    string max = reader.ReadString(section, "Maximum", fallback.Maximum.ToString(CultureInfo.InvariantCulture), false);
                    if (!long.TryParse(max, NumberStyles.None, CultureInfo.InvariantCulture, out long maximum))
                        throw new InvalidDataException($"{section} 的金额上限无效。");

                    next[i] = new CurrencyRule(
                        reader.ReadString(section, "Name", fallback.Name, false).Trim(),
                        reader.ReadInt32(section, "Icon", fallback.Icon, false),
                        maximum,
                        reader.ReadBoolean(section, "Trade", fallback.Trade, false),
                        reader.ReadBoolean(section, "Visible", fallback.Visible, false),
                        new Point(reader.ReadInt32(section, "X", fallback.Position.X, false),
                            reader.ReadInt32(section, "Y", fallback.Position.Y, false)),
                        !SupportsScriptCreditSetting(i) || reader.ReadBoolean(section, "ScriptCredit", true, false));
                }

                Validate(next);
                Volatile.Write(ref _rules, next);
            }
            catch (Exception ex)
            {
                MessageQueue.Instance.Enqueue($"自定义货币配置读取失败：{ex.Message}");
            }
        }

        internal static bool TryGameGoldExSlot(out int slot)
        {
            slot = Volatile.Read(ref _gameGoldExSlot);
            return slot >= 0;
        }

        private static int LoadGameGoldExSlot()
        {
            string path = Path.Combine(Settings.ConfigPath, "GomCurrencyAliases.ini");
            try
            {
                if (!File.Exists(path)) return -1;

                var reader = new InIReader(path);
                string value = reader.ReadString("Currency", "GameGoldExSlot", "0", false).Trim();
                if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int slot) &&
                    slot >= 0 && slot <= Count)
                    return slot - 1;

                MessageQueue.Instance.Enqueue($"GomCurrencyAliases.ini 的 GameGoldExSlot 应填 0 到 {Count}，已停用 CHECKGAMEGOLDEX。");
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                MessageQueue.Instance.Enqueue($"GomCurrencyAliases.ini 读取失败：{error.Message}");
            }

            return -1;
        }

        public static void Save(IEnumerable<CurrencyRule> rules)
        {
            CurrencyRule[] next = rules.Select(rule => rule with { Name = rule.Name.Trim() }).ToArray();
            Validate(next);

            var contents = new StringBuilder("; 货币编号固定，改名不改变已有余额。\r\n; Icon=-1 使用文字，其他值为 Prguse.Lib 图片编号。X/Y 相对背包底部。\r\n");
            for (int i = 0; i < next.Length; i++)
            {
                CurrencyRule rule = next[i];
                contents.AppendLine($"[Currency{i + 1}]");
                contents.AppendLine($"Name={rule.Name}");
                contents.AppendLine($"Icon={rule.Icon}");
                contents.AppendLine($"Maximum={rule.Maximum.ToString(CultureInfo.InvariantCulture)}");
                contents.AppendLine($"Trade={rule.Trade}");
                contents.AppendLine($"Visible={rule.Visible}");
                contents.AppendLine($"X={rule.Position.X}");
                contents.AppendLine($"Y={rule.Position.Y}");
                if (SupportsScriptCreditSetting(i))
                    contents.AppendLine($"ScriptCredit={rule.ScriptCredit}");
                contents.AppendLine();
            }

            Directory.CreateDirectory(Settings.ConfigPath);
            string temporary = ConfigPath + ".tmp";
            try
            {
                File.WriteAllText(temporary, contents.ToString(), new UTF8Encoding(false));
                File.Move(temporary, ConfigPath, true);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
            Volatile.Write(ref _rules, next);
        }

        private static void Validate(CurrencyRule[] rules)
        {
            if (rules.Length != Count)
                throw new InvalidDataException($"必须配置 {Count} 个货币。");

            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < rules.Length; i++)
            {
                CurrencyRule rule = rules[i];
                if (string.IsNullOrWhiteSpace(rule.Name) || rule.Name.Length > 16 ||
                    rule.Name.Any(c => char.IsControl(c) || "=<>[]|@$".Contains(c)) ||
                    !names.Add(rule.Name) ||
                    (TryFixedSlot(rule.Name, out int reserved) && reserved != i))
                    throw new InvalidDataException($"货币 {i + 1} 的名称无效、重名或占用了另一个货币的脚本名。");

                if (rule.Maximum < 0 || rule.Icon < -1 || rule.Icon > 65535 ||
                    rule.Position.X is < 0 or > 166 || rule.Position.Y is < 0 or > 160)
                    throw new InvalidDataException($"货币 {i + 1} 的上限、图标或坐标超出范围。");
            }
        }

        private static bool TryFixedSlot(string name, out int slot)
        {
            if (int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out int number) && number > 0 && number <= Count)
            {
                slot = number - 1;
                return true;
            }
            slot = Array.FindIndex(Codes, code => code.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (slot < 0) slot = Array.IndexOf(DefaultNames, name);
            return slot >= 0;
        }

        internal static string CanonicalLegacyCode(string code) =>
            string.Equals(code, "GAMEGIRD", StringComparison.OrdinalIgnoreCase) ? "GAMETOKEN" : code;

        public static bool IsLegacyCode(string code) =>
            Codes.Contains(CanonicalLegacyCode(code), StringComparer.OrdinalIgnoreCase);

        public static bool TrySlot(string name, out int slot)
        {
            if (TryFixedSlot(name, out slot)) return true;
            CurrencyRule[] rules = Volatile.Read(ref _rules);
            slot = Array.FindIndex(rules, rule => rule.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            return slot >= 0;
        }

        public static string ReplaceTokens(PlayerObject player, string text, bool display = false)
        {
            if (player == null || string.IsNullOrEmpty(text) || !text.Contains("<$", StringComparison.Ordinal))
                return text;

            display = display && player.Connection?.SupportsCurrencyDisplay == true;
            return Tokens.Replace(text, match => TryNamedSlot(match.Groups[1].Value.Trim(), out int slot)
                ? display ? $"\uE000{slot}\uE001" : Balance(player, slot).ToString(CultureInfo.InvariantCulture)
                : match.Value);
        }

        private static bool TryNamedSlot(string name, out int slot)
        {
            if (name.Equals("GAMEGOLDEX", StringComparison.OrdinalIgnoreCase) && TryGameGoldExSlot(out slot))
                return true;


            if (name.StartsWith("CURRENCY(", StringComparison.OrdinalIgnoreCase) && name.EndsWith(")", StringComparison.Ordinal))
                return TryFixedSlot(name[9..^1], out slot);

            slot = -1;
            return !int.TryParse(name, out _) && (TrySlot(name, out slot) ||
                (string.Equals(name, "GAMEGIRD", StringComparison.OrdinalIgnoreCase) && TrySlot("GAMETOKEN", out slot)));
        }

        public static long Balance(PlayerObject player, int slot) => player.Info.CurrencyBalances[slot];

        public static bool Change(PlayerObject player, int slot, string op, long amount, bool scripted = false)
        {
            if (amount < 0 || player?.Info == null) return false;

            long current = Balance(player, slot);
            CurrencyRule rule = Volatile.Read(ref _rules)[slot];
            long limit = rule.Maximum;
            long next;
            switch (op)
            {
                case "+" when current >= limit:
                    return amount == 0;
                case "+":
                    next = current + Math.Min(limit - current, amount);
                    break;
                case "-" when amount <= current:
                    next = current - amount;
                    break;
                case "=" when amount <= limit:
                    next = amount;
                    break;
                default:
                    return false;
            }

            if (scripted && next > current && !rule.ScriptCredit) return false;

            SetBalance(player, slot, next);
            return true;
        }

        internal static void SetBalance(PlayerObject player, int slot, long next)
        {
            long previous = Balance(player, slot);
            if (previous == next) return;
            player.Info.CurrencyBalances[slot] = next;
            Sync(player, force: true);
            ScriptTriggers.OnMoneyChange(player, slot, previous, next);
        }

        // TakeFromBag 已按实际件数检查所有余额和发放开关。一次同步，回调只看到最终余额。
        internal static void CommitBagRewards(PlayerObject player, ReadOnlySpan<long> bonuses)
        {
            bool changed = false;
            var balances = player.Info.CurrencyBalances;
            for (int i = 0; i < bonuses.Length; i++)
            {
                if (bonuses[i] == 0) continue;
                balances[i] += bonuses[i];
                changed = true;
            }
            if (!changed) return;
            Sync(player, force: true);
            for (int i = 0; i < bonuses.Length; i++)
                if (bonuses[i] != 0)
                    ScriptTriggers.OnMoneyChange(player, i, balances[i] - bonuses[i], balances[i]);
        }

        public static void Sync(PlayerObject player, bool force = false)
        {
            if (player.Node == null || player.Info == null || player.Connection?.SupportsCurrencyDisplay != true) return;
            CurrencyRule[] rules = Volatile.Read(ref _rules);
            SentRules last = Sent.GetOrCreateValue(player);
            if (!force && ReferenceEquals(last.Rules, rules)) return;
            last.Rules = rules;

            var entries = new S.CurrencyDisplayEntry[Count];
            for (int i = 0; i < entries.Length; i++)
            {
                CurrencyRule rule = rules[i];
                entries[i] = new S.CurrencyDisplayEntry(rule.Name, rule.Icon, rule.Visible, rule.Position, Balance(player, i));
            }
            player.Enqueue(new S.CurrencyDisplay { Entries = entries });
        }
    }
}
