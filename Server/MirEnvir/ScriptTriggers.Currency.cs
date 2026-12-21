using System.Globalization;

namespace Server.MirEnvir
{
    public static partial class ScriptTriggers
    {
        public static void OnMoneyChange(MirObjects.PlayerObject player, int slot, long previous, long current)
        {
            // A balance change made inside this trigger still updates the player, but does not enqueue another chain.
            if (TryGetArg(player, "MONEYID", out _)) return;

            string id = (slot + 1).ToString(CultureInfo.InvariantCulture);
            string key = "[@MoneyChange(" + id + ")]";
            var keys = new List<string>();
            if (HasPage(key)) keys.Add(key);
            if (HasPage("[@MoneyChange]")) keys.Add("[@MoneyChange]");
            string[] local = FindKeys("MoneyChange", id);
            if (local != null) keys.AddRange(local);
            if (keys.Count == 0) return;

            Enqueue(player, keys.ToArray(), new Dictionary<string, string>
            {
                ["MONEYID"] = id,
                ["MONEYNAME"] = CurrencySystem.Rules[slot].Name,
                ["MONEYOLD"] = previous.ToString(CultureInfo.InvariantCulture),
                ["MONEYNEW"] = current.ToString(CultureInfo.InvariantCulture),
                ["MONEYDELTA"] = (current - previous).ToString(CultureInfo.InvariantCulture)
            });
        }
    }
}
