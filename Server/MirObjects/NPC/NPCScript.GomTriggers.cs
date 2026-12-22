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
        private void ParseGomTriggerPages(List<string> lines)
        {
            if (Type != NPCScriptType.AutoPlayer && Type != NPCScriptType.Robot) return;

            for (int i = 0; i < lines.Count; i++)
            {
                string line = lines[i].Trim();
                if (!line.StartsWith("[@") || line.StartsWith("[@_") || !line.EndsWith("]")) continue;

                string name = line.Substring(2, line.Length - 3);
                bool moneyChange = name.Equals("MoneyChange", StringComparison.OrdinalIgnoreCase) ||
                    (name.StartsWith("MoneyChange(", StringComparison.OrdinalIgnoreCase) && name.EndsWith(")") &&
                     int.TryParse(name[12..^1], out int slot) && slot >= 1 && slot <= CurrencySystem.Count);
                if (!moneyChange && !ScriptTriggers.GomTriggerPageNames.Concat(ScriptTriggers.SocialPageNames).Concat(ScriptTriggers.HeroPageNames).Concat(ScriptTriggers.PersonPageNames)
                    .Any(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase))) continue;
                if (Type == NPCScriptType.Robot && !string.Equals(name, "Startup", StringComparison.OrdinalIgnoreCase)) continue; //机器人脚本只认开服页面
                if (NPCPages.Any(p => string.Equals(p.Key, line, StringComparison.OrdinalIgnoreCase))) continue;

                NPCPages.AddRange(ParsePages(lines, line, literalKey: moneyChange));
            }
        }
    }
}
