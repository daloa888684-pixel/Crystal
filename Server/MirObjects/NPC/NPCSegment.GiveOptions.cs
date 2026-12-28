using System.Globalization;
using Server.MirEnvir;

namespace Server.MirObjects
{
    public partial class NPCSegment
    {
        private static string ItemAmountError(ItemInfo info, string value, out ushort count, PlayerObject player = null)
        {
            count = 1;
            if (info.StackSize == 0) return "该物品的堆叠上限不能为 0";
            if (value == null || value.Contains('=')) return null; // 省略数量，后面可直接写 BIND 等选项
            if (!ushort.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out count) || count == 0)
                return "数量必须是正整数，最大 65535";
            if (count > PlayerObject.ScriptGiveLimit * (long)info.StackSize)
            {
                player?.ReceiveChat("一次给得太多，没有给。", ChatType.System);
                return $"一次给 {count} 个，超过 {PlayerObject.ScriptGiveLimit} 格，没给";
            }
            return null;
        }

        private static string PetAmountError(string value, out byte count) =>
            byte.TryParse(value, out count) && count is >= 1 and <= 5 ? null : "宝宝数量须为 1 至 5 的整数";

        private bool GiveScriptItems(PlayerObject player, List<string> parameters, ItemInstanceStore.Origin origin,
            ushort currentDurability = 0, ItemInfo resolvedInfo = null)
        {
            if (parameters.Count == 0) return ScriptPoint.Reject("缺少物品名");

            var info = resolvedInfo ?? FindGomItemInfo(parameters[0]);
            if (info == null) return false;
            string valueText = parameters.ElementAtOrDefault(1);
            string error = ItemAmountError(info, valueText, out ushort count, player);
            if (error != null) return ScriptPoint.Reject($"「{info.Name}」{error}");

            int firstOption = valueText != null && !valueText.Contains('=') ? 2 : 1;
            int bound = -1;
            long seconds = 0;
            var stats = new Stats();
            HashSet<Stat> specified = null;
            for (int i = firstOption; i < parameters.Count; i++)
            {
                string[] option = parameters[i].Split('=', 2, StringSplitOptions.TrimEntries);
                string key = option[0].ToUpperInvariant();
                if (option.Length != 2 || key.Length == 0 || option[1].Length == 0)
                {
                    return ScriptPoint.Reject($"参数 {parameters[i]} 需要使用 名称=值");
                }

                string value = option[1];
                switch (key)
                {
                    case "BIND" when value is "0" or "1":
                        bound = value == "1" ? player.Info.Index : -1;
                        break;
                    case "EXPIRE" when TryGiveExpiry(value, out seconds):
                        break;
                    case "BIND":
                        return ScriptPoint.Reject("BIND 须写 0 或 1");
                    case "EXPIRE":
                        return ScriptPoint.Reject("EXPIRE 须为正整数，可加 s、m、h、d，折合秒数不能大于 315360000");
                    default:
                        if (!char.IsLetter(key[0]) || !Enum.TryParse(key, true, out Stat stat) ||
                            !Enum.IsDefined(stat) || !int.TryParse(value, NumberStyles.AllowLeadingSign,
                                CultureInfo.InvariantCulture, out int amount) || amount is < short.MinValue or > short.MaxValue)
                        {
                            return ScriptPoint.Reject($"物品属性「{key}」无效或数值超出 -32768 至 32767");
                        }
                        stats[stat] = amount;
                        (specified ??= new()).Add(stat);
                        break;
                }
            }

            DateTime expires = seconds > 0 ? Envir.Now.AddSeconds(seconds) : DateTime.MinValue;
            List<UserItem> items = Envir.CreateFreshItemStacks(info, count);
            foreach (UserItem item in items)
            {
                item.SoulBoundId = bound;
                if (currentDurability > item.MaxDura)
                    LogGiveOption($"指定持久超过物品上限 {item.MaxDura}，沿用上限");
                if (currentDurability > 0) item.CurrentDura = Math.Min(currentDurability, item.MaxDura);
                if (seconds > 0) item.ExpireInfo = new ExpireInfo { ExpiryDate = expires };
                item.AddedStats.Add(stats);
                EquipmentQualityTables.Current.Apply(item, EquipmentElementRules.Source.Script, currentDurability > 0, specified);
                EquipmentElementRules.Current.Apply(item, EquipmentElementRules.Source.Script);
                if (origin != null)
                    ItemInstanceStore.Set(item, new ItemInstanceStore.Details(DropOrigin: origin));
            }

            player.GiveFromScript(items);

            if (seconds > 0)
                player.ItemExpireTime = Math.Min(player.ItemExpireTime, Envir.Time + seconds * 1000);
            return true;
        }

        /// <summary>只兑换时，能确定一样都给不出才拦。改过变量的段留到发放时判断。</summary>
        private bool NothingToTrade(IList<NPCActions> acts, PlayerObject player, out int lastCost)
        {
            lastCost = -1;
            bool gives = false;
            int unknownWrite = acts.Count;
            for (int i = 0; i < acts.Count; i++)
            {
                NPCActions act = acts[i];
                switch (act.Type)
                {
                    case ActionType.TakeGold or ActionType.TakeCredit or ActionType.TakePearls or ActionType.TakeGuildGold or ActionType.TakeItem:
                    case ActionType.CustomCurrency when act.Params.ElementAtOrDefault(1) == "-":
                    case ActionType.VarsFetch when act.Params[0].ToUpperInvariant() is "TAKE" or "TAKEITEM" or "TAKESTORAGEITEM":
                        lastCost = i;
                        break;
                    case ActionType.GiveItem or ActionType.GivePet:
                        gives = true;
                        break;
                    case ActionType.Mov or ActionType.Calc or ActionType.ScriptVar:
                        break;
                    case ActionType.ScriptLang or ActionType.VarsFetch:
                        unknownWrite = Math.Min(i, unknownWrite);
                        break;
                    case ActionType.LocalMessage or ActionType.GlobalMessage or ActionType.Break or ActionType.CloseNpcDialog:
                    case ActionType.Goto when act.Params[0].Equals("@MAIN", StringComparison.OrdinalIgnoreCase):
                        break;
                    default:
                        lastCost = -1; // 还给钱、传送或记标志等，保留原来的处理
                        return false;
                }
            }
            if (lastCost < 0 || !gives) return false;

            bool deferred = false;
            HashSet<string> changed = null;
            List<(NPCActions Gift, string Error)> errors = null;
            for (int i = 0; i < acts.Count; i++)
            {
                NPCActions act = acts[i];
                if (act.Type is ActionType.Mov or ActionType.Calc or ActionType.ScriptVar)
                {
                    // 只记已经写过的变量，不能因为改了 U2 就放弃核对 U1。编号别名沿用引擎解析。
                    string target = act.Type == ActionType.ScriptVar ? act.Params[1] : act.Params[0].TrimStart('%');
                    if (SLTarget(player, target, out var write))
                        (changed ??= new(StringComparer.OrdinalIgnoreCase)).Add(write.Key);
                    else
                        unknownWrite = Math.Min(i, unknownWrite);
                    continue;
                }
                if (act.Type is not (ActionType.GiveItem or ActionType.GivePet)) continue;
                string name = act.Params[0], amount = act.Params.ElementAtOrDefault(1);
                if (!TryTradeValue(player, ref name, changed, i > unknownWrite) ||
                    !TryTradeValue(player, ref amount, changed, i > unknownWrite))
                {
                    deferred = true;
                    continue;
                }

                string error = TradeGiftError(act.Type, name.Trim().Trim('"'), amount);
                if (error == null)
                {
                    lastCost = -1; // 还有能给的奖励
                    return false;
                }
                (errors ??= new()).Add((act, $"「{name}」{error}"));
            }
            if (deferred) return false;

            foreach (var (gift, error) in errors)
            {
                using var location = (gift.Source with { Role = player.Name, Page = Page?.Key }).Enter();
                ScriptPoint.Reject($"{error}。这一段没有别的可给，没有收玩家的东西");
            }
            player.ReceiveChat("要给你的东西现在给不出来，没有收你的东西，请联系管理员。", ChatType.System);
            return true;
        }

        // 只读当前变量。余额、背包、随机数等到真正执行时才取，不能在这里算两次。
        private bool TryTradeValue(PlayerObject player, ref string value, HashSet<string> changed, bool unknownWrite)
        {
            if (value == null || (!value.Contains('%') && !value.Contains("<$"))) return true;
            if (unknownWrite) return false;
            if (changed != null)
            {
                string key = value.StartsWith('%') ? value[1..] :
                    value.StartsWith("<$STR(", StringComparison.OrdinalIgnoreCase) && value.EndsWith(")>") ? value[6..^2] : null;
                if (!ScriptVars.TryParseTarget(key, out var read) || changed.Contains(read.Key)) return false;
            }
            if (value.Contains('%')) value = FindVariable(player, value);
            value = ScriptVars.ReplaceTokens(player, value);
            if (value.Contains("<$")) return false;
            if (player.NPCData.TryGetValue("NPCInputStr", out object input))
                value = value.Replace("%INPUTSTR", (string)input);
            return true;
        }

        private static string TradeGiftError(ActionType type, string name, string amount)
        {
            if (type == ActionType.GivePet)
                return Envir.GetMonsterInfo(name) == null ? "找不到这种怪" : PetAmountError(amount, out _);
            var info = Envir.GetItemInfo(name, out int matches);
            if (info == null) return matches > 1 ? $"物品重名，共 {matches} 条" : "找不到这种物品";
            return ItemAmountError(info, amount, out _);
        }

        // CHECKITEM 的缺省数量由解析器填 1，TAKEITEM 仍要求数量。显式非法值不能当作省略。
        /// <summary>收 0 件就是不收。名字写错仍按写错处理。</summary>
        private static bool NoItemNeeded(string count) => ushort.TryParse(count, out ushort amount) && amount == 0;

        private static bool TryItemAmount(IList<string> parts, out ushort count, out ushort dura)
        {
            count = dura = 0;
            if (parts.Count < 2 || !ushort.TryParse(parts[1], out count) || count == 0)
                return ScriptPoint.Reject("物品数量须为 1 至 65535 的整数");
            if (parts.Count >= 3 && !string.IsNullOrEmpty(parts[2]) &&
                (!ushort.TryParse(parts[2], out dura) || dura > ushort.MaxValue / 1000))
                return ScriptPoint.Reject("物品持久须为 0 至 65 的整数");
            return true;
        }

        private static bool TryGiveExpiry(string value, out long seconds)
        {
            seconds = 0;
            if (value.Length == 0) return false;
            char unit = char.ToLowerInvariant(value[^1]);
            long scale = unit switch { 's' => 1, 'm' => 60, 'h' => 3600, 'd' => 86400, _ => 0 };
            ReadOnlySpan<char> number = scale == 0 ? value.AsSpan() : value.AsSpan(0, value.Length - 1);
            if (scale == 0) scale = 1;
            if (!long.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out long amount) ||
                amount < 1 || amount > 315360000 / scale) return false;

            seconds = amount * scale;
            return true;
        }

        private static void LogGiveOption(string message) => ScriptPoint.Reject(message);
    }
}
