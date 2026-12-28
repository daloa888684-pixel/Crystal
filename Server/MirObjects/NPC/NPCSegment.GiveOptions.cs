using System.Globalization;
using Server.MirEnvir;

namespace Server.MirObjects
{
    public partial class NPCSegment
    {
        private void GiveScriptItems(PlayerObject player, List<string> parameters, ItemInstanceStore.Origin origin,
            ushort currentDurability = 0, ItemInfo resolvedInfo = null)
        {
            if (parameters.Count == 0)
            {
                LogGiveOption("缺少物品名");
                return;
            }

            var info = resolvedInfo ?? FindGomItemInfo(parameters[0]);
            if (info == null) return;
            if (info.StackSize == 0)
            {
                LogGiveOption("该物品的堆叠上限不能为 0");
                return;
            }

            int firstOption = parameters.Count > 1 && !parameters[1].Contains('=') ? 2 : 1;
            ushort count = 1;
            if (firstOption == 2 &&
                (!ushort.TryParse(parameters[1], NumberStyles.None, CultureInfo.InvariantCulture, out count) || count == 0))
            {
                LogGiveOption("数量必须是正整数，最大 65535");
                return;
            }

            if (count > PlayerObject.ScriptGiveLimit * (long)info.StackSize)
            {
                LogGiveOption($"{info.Name} 一次给 {count} 个，超过 {PlayerObject.ScriptGiveLimit} 格，没给");
                player.ReceiveChat("一次给得太多，没有给。", ChatType.System);
                return;
            }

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
                    LogGiveOption($"参数 {parameters[i]} 需要使用 名称=值");
                    return;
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
                        LogGiveOption("BIND 须写 0 或 1");
                        return;
                    case "EXPIRE":
                        LogGiveOption("EXPIRE 须为正整数，可加 s、m、h、d，折合秒数不能大于 315360000");
                        return;
                    default:
                        if (!char.IsLetter(key[0]) || !Enum.TryParse(key, true, out Stat stat) ||
                            !Enum.IsDefined(stat) || !int.TryParse(value, NumberStyles.AllowLeadingSign,
                                CultureInfo.InvariantCulture, out int amount) || amount is < short.MinValue or > short.MaxValue)
                        {
                            LogGiveOption($"物品属性「{key}」无效或数值超出 -32768 至 32767");
                            return;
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
        }

        /// <summary>
        /// 一段里只有收东西和给物品、给宝宝，要给的一样都给不出来（库里没有、数量写 0）：先不收，日志写明是哪一样。
        /// 段里还做别的（给钱、传送、记标志、跳去别的页），或者有一件给得出来，照旧往下走。
        /// </summary>
        private bool NothingToTrade(IList<NPCActions> acts, PlayerObject player)
        {
            bool takes = false;
            NPCActions gift = null;
            foreach (NPCActions act in acts)
            {
                switch (act.Type)
                {
                    case ActionType.TakeGold or ActionType.TakeCredit or ActionType.TakePearls or ActionType.TakeGuildGold or ActionType.TakeItem:
                    case ActionType.CustomCurrency when act.Params.ElementAtOrDefault(1) == "-":
                    case ActionType.VarsFetch when act.Params[0].ToUpperInvariant() is "TAKE" or "TAKEITEM" or "TAKESTORAGEITEM":
                        takes = true;
                        break;
                    case ActionType.GiveItem or ActionType.GivePet:
                        gift ??= act;
                        break;
                    case ActionType.LocalMessage or ActionType.GlobalMessage or ActionType.Break or ActionType.CloseNpcDialog:
                    case ActionType.Goto when act.Params[0].Equals("@MAIN", StringComparison.OrdinalIgnoreCase):
                        break;
                    default:
                        return false;
                }
            }
            if (!takes || gift == null) return false;
            foreach (NPCActions act in acts)
            {
                if (act.Type is not (ActionType.GiveItem or ActionType.GivePet)) continue;
                string name = act.Params[0].Trim().Trim('"');
                if (name.AsSpan().IndexOfAny('<', '%', '$') >= 0) return false; // 变量，执行到了才知道
                bool known = act.Type == ActionType.GivePet ? Envir.GetMonsterInfo(name) != null : Envir.GetItemInfo(name, out int _) != null;
                if (known && !(int.TryParse(act.Params.ElementAtOrDefault(1), out int count) && count == 0)) return false;
            }

            using var location = (gift.Source with { Role = player.Name, Page = Page?.Key }).Enter();
            ScriptPoint.Reject($"「{gift.Params[0]}」给不出来（库里没有、有重名或者数量写了 0）。这一段没有别的可给，没有收玩家的东西");
            player.ReceiveChat("要给你的东西现在给不出来，没有收你的东西，请联系管理员。", ChatType.System);
            return true;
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
