using System.Globalization;
using Server.MirObjects;

namespace Server.MirEnvir
{
    public static partial class ScriptTriggers
    {
        /// <summary>自定义套装凑齐 [@GroupItemOn编号]、拆散 [@GroupItemOff编号]。升到更高一档不重复触发。</summary>
        internal static void OnCustomSetChanged(PlayerObject player, CustomEquipmentSets.Suit suit, int count, bool active)
        {
            string key = $"[@GroupItem{(active ? "On" : "Off")}{suit.Id}]";
            if (!HasPage(key)) return;
            Enqueue(player, new[] { key }, new Dictionary<string, string>
            {
                ["SETID"] = suit.Id.ToString(CultureInfo.InvariantCulture),
                ["SETNAME"] = suit.Name,
                ["SETCOUNT"] = count.ToString(CultureInfo.InvariantCulture),
                ["TRIGGERNAME"] = suit.Name,
            });
        }
    }
}
