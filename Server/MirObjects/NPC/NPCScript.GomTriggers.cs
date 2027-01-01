using Server.MirEnvir;

namespace Server.MirObjects
{
    public partial class NPCScript
    {
        /// <summary>
        /// 默认脚本（00Default.txt、00Robot.txt）原来只认 [@_ 开头的页面。
        /// 这里再把 GOM 原名的触发页面也认进来，比如 [@KillPlay]、[@GetExp]、[@HumDropBagItem]（claude/gom-file-triggers）。
        /// 名单见 ScriptTriggers.GomTriggerPageNames。
        /// </summary>
        private static bool IsPersonalTimerPage(string name, bool includeStandard)
        {
            bool et = name.StartsWith("ETOnTimer", StringComparison.OrdinalIgnoreCase);
            if (!et && (!includeStandard || !name.StartsWith("OnTimer", StringComparison.OrdinalIgnoreCase))) return false;
            return int.TryParse(name.AsSpan(et ? 9 : 7), System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out int index) && index <= (et ? 30 : 255);
        }
        private void ParseGomTriggerPages(List<string> lines)
        {
            if (Type is not (NPCScriptType.AutoPlayer or NPCScriptType.Robot or NPCScriptType.Normal)) return;

            for (int i = 0; i < lines.Count; i++)
            {
                string line = lines[i].Trim();
                if (!line.StartsWith("[@") || line.StartsWith("[@_") || !line.EndsWith("]")) continue;

                string name = line.Substring(2, line.Length - 3);
                bool moneyChange = name.Equals("MoneyChange", StringComparison.OrdinalIgnoreCase) ||
                    (name.StartsWith("MoneyChange(", StringComparison.OrdinalIgnoreCase) && name.EndsWith(")") &&
                     int.TryParse(name[12..^1], out int slot) && slot >= 1 && slot <= CurrencySystem.Count);
                bool timer = Type != NPCScriptType.Robot && IsPersonalTimerPage(name, Type == NPCScriptType.AutoPlayer);
                if (Type == NPCScriptType.Normal && !timer) continue;
                bool setEvent = Type == NPCScriptType.AutoPlayer && ScriptTriggers.IsEtSetEventPage(name);
                bool wearEvent = Type == NPCScriptType.AutoPlayer && ScriptTriggers.IsEtWearPage(name);
                bool pickupEvent = Type == NPCScriptType.AutoPlayer && ScriptTriggers.IsEtPickupPage(name);
                bool upgradeEvent = Type == NPCScriptType.AutoPlayer && ScriptTriggers.IsEtUpgradePage(name);
                bool castleEvent = Type == NPCScriptType.AutoPlayer && ScriptTriggers.IsEtCastleEventPage(name);
                bool panel = Type == NPCScriptType.AutoPlayer && ScriptPanels.Enabled; //别的 NPC 里的 ADDDLG 也指到这里来，谁会用到看不出来，全收（claude/script-panels）
                if (!panel && !timer && !moneyChange && !setEvent && !wearEvent && !pickupEvent && !upgradeEvent && !castleEvent && !(Type == NPCScriptType.AutoPlayer && (ScriptTriggers.IsOldGomPage(name) || ScriptTriggers.IsClassicGomPage(name))) && !ScriptTriggers.GomTriggerPageNames.Concat(LayoutButtonConfig.PageNames).Concat(ScriptTriggers.SocialPageNames).Concat(ScriptTriggers.HeroPageNames).Concat(ScriptTriggers.PersonPageNames).Concat(ScriptTriggers.EtStallPageNames)
                    .Any(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase))) continue;
                if (Type == NPCScriptType.Robot && !string.Equals(name, "Startup", StringComparison.OrdinalIgnoreCase)) continue; //机器人脚本只认开服页面
                if (NPCPages.Any(p => string.Equals(p.Key, line, StringComparison.OrdinalIgnoreCase))) continue;

                AddLinkedPages(ParsePages(lines, line, literalKey: moneyChange, onlyNew: panel));
            }
        }
    }
}
