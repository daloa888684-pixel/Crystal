using System.Globalization;
using Server.MirEnvir;

namespace Server.MirObjects
{
    public partial class NPCSegment
    {
        private const string GameGoldExScriptKey = "$GAMEGOLDEX";

        private bool ParseCurrencyCheck(string[] parts, string line)
        {
            string cmd = parts[0].ToUpperInvariant();
            string currency;
            int first;
            if (cmd is "CHECKCURRENCY" or "检查货币")
            {
                if (parts.Length < 3) return InvalidCurrency(line);
                currency = parts[1];
                first = 2;
            }
            else if (cmd == "CHECKGAMEGOLDEX")
            {
                currency = GameGoldExScriptKey;
                first = 1;
            }
            else if (cmd.StartsWith("CHECK", StringComparison.Ordinal) && CurrencySystem.IsLegacyCode(cmd[5..]))
            {
                currency = CurrencySystem.CanonicalLegacyCode(cmd[5..]);
                first = 1;
            }
            else
                return false;

            if (parts.Length == first + 1)
                CheckList.Add(new NPCChecks(CheckType.CustomCurrency, currency, ">=", parts[first]));
            else if (parts.Length == first + 2)
                CheckList.Add(new NPCChecks(CheckType.CustomCurrency, currency, parts[first], parts[first + 1]));
            else
                return InvalidCurrency(line);
            return true;
        }

        private bool ParseCurrencyAct(List<NPCActions> acts, string[] parts, string line)
        {
            string cmd = parts[0].ToUpperInvariant();
            string op = cmd switch
            {
                "GIVECURRENCY" or "加货币" => "+",
                "TAKECURRENCY" or "减货币" => "-",
                "SETCURRENCY" or "设置货币" => "=",
                _ => null
            };
            if (op != null)
            {
                if (parts.Length != 3)
                    return op == "-" ? InvalidCost(acts, "扣货币需要货币名和数量") : InvalidCurrency(line);
                acts.Add(new NPCActions(ActionType.CustomCurrency, parts[1], op, parts[2]));
            }
            else if (cmd == "GAMEGOLDEX")
            {
                if (parts.Length != 3 || parts[1] is not ("+" or "-" or "="))
                    return parts.ElementAtOrDefault(1) == "-" ? InvalidCost(acts, "扣货币需要一个数量") : InvalidCurrency(line);
                acts.Add(new NPCActions(ActionType.CustomCurrency, GameGoldExScriptKey, parts[1], parts[2]));
            }
            else if (CurrencySystem.IsLegacyCode(cmd))
            {
                if (parts.Length != 3 || parts[1] is not ("+" or "-" or "="))
                    return parts.ElementAtOrDefault(1) == "-" ? InvalidCost(acts, "扣货币需要一个数量") : InvalidCurrency(line);
                acts.Add(new NPCActions(ActionType.CustomCurrency, CurrencySystem.CanonicalLegacyCode(cmd), parts[1], parts[2]));
            }
            else
                return false;
            return true;
        }

        private bool InvalidCurrency(string line)
        {
            MessageQueue.Enqueue("货币脚本参数有误：" + line + "，页面 " + Key);
            return true;
        }

        private static bool CompareCurrency(PlayerObject player, IList<string> parameters)
        {
            if (parameters.Count < 3 ||
                !long.TryParse(parameters[2], NumberStyles.None, CultureInfo.InvariantCulture, out long amount))
                return false;

            if (!TryScriptCurrencySlot(parameters[0], out int slot)) return false;

            long balance = CurrencySystem.Balance(player, slot);
            return parameters[1].ToUpperInvariant() switch
            {
                ">" or "LARGE" => balance > amount,
                "<" or "SMALL" => balance < amount,
                "=" or "==" or "EQUAL" => balance == amount,
                ">=" => balance >= amount,
                "<=" => balance <= amount,
                "<>" or "!=" => balance != amount,
                _ => false
            };
        }

        private static bool TryScriptCurrencySlot(string name, out int slot) =>
            name == GameGoldExScriptKey ? CurrencySystem.TryGameGoldExSlot(out slot) : CurrencySystem.TrySlot(name, out slot);

        private void RunCurrencyAct(PlayerObject player, IList<string> parameters)
        {
            if (parameters.Count < 3 || !TryScriptCurrencySlot(parameters[0], out int slot) ||
                !long.TryParse(parameters[2], NumberStyles.None, CultureInfo.InvariantCulture, out long amount))
            {
                if (parameters.ElementAtOrDefault(1) == "-") ScriptPoint.RejectCost("货币名称或扣除数量无效");
                else ScriptPoint.Reject("货币名称或金额无效");
                return;
            }
            if (parameters[1] == "-")
            {
                if (amount != 0 && !CurrencySystem.Change(player, slot, "-", amount, scripted: true))
                    ScriptPoint.RejectCost($"{CurrencySystem.Rules[slot].Name}扣除量须为 0 或正整数且不超过可用余额");
                return;
            }
            if (!CurrencySystem.Change(player, slot, parameters[1], amount, scripted: true))
                player.ReceiveChat($"{CurrencySystem.Rules[slot].Name}调整失败，请检查发放权限、余额和上限。", ChatType.System);
        }
    }
}
