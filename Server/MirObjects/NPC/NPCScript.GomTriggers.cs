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
        private PageIndex _pageIndex;

        /// <summary>
        /// 脚本面板打开以后全部页都要收，每收一页从头扫一遍文件的话，两千页开服要多花二十几秒。
        /// 先扫一遍，记下每页从哪一行开始（claude/script-panels）。
        /// </summary>
        private sealed class PageIndex
        {
            public readonly IList<string> Source;
            public readonly ScriptLines Lines;
            public readonly HashSet<string> Known = new(StringComparer.OrdinalIgnoreCase); //已经收进来的页
            private readonly Dictionary<string, int> _pages = new();
            private readonly List<(int Line, string Text)> _heads = new();

            public PageIndex(IList<string> source, string path)
            {
                Source = source;
                Lines = ScriptLines.PageLines(source, path);
                for (int i = 0; i < Lines.Count; i++)
                {
                    if (!Lines[i].StartsWith('[')) continue;
                    string text = Lines[i].ToUpper();
                    _heads.Add((i, text));
                    int end = text.IndexOf(']');
                    if (end > 0) _pages.TryAdd(text[..(end + 1)], i);
                }
            }

            /// <summary>这一页从哪一行开始。没有这一页就是最后一行后面。</summary>
            public int Find(string section)
            {
                section = section.ToUpper();
                if (section.StartsWith('[') && section.IndexOf(']') == section.Length - 1)
                    return _pages.GetValueOrDefault(section, Lines.Count);
                foreach (var (line, text) in _heads)
                    if (text.StartsWith(section)) return line;
                return Lines.Count;
            }
        }

        private void ParseGomTriggerPages(List<string> lines)
        {
            if (Type is not (NPCScriptType.AutoPlayer or NPCScriptType.Robot or NPCScriptType.Normal)) return;
            if (Type != NPCScriptType.AutoPlayer || !ScriptPanels.Enabled)
            {
                CollectGomTriggerPages(lines);
                return;
            }
            _pageIndex = new PageIndex(lines, Path.Combine(Settings.NPCPath, FileName + ".txt"));
            _pageIndex.Known.UnionWith(NPCPages.Select(page => page.Key));
            try { CollectGomTriggerPages(lines); }
            finally { _pageIndex = null; }
        }

        private void CollectGomTriggerPages(List<string> lines)
        {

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
                if (_pageIndex?.Known.Contains(line) ?? NPCPages.Any(p => string.Equals(p.Key, line, StringComparison.OrdinalIgnoreCase))) continue;

                AddLinkedPages(ParsePages(lines, line, literalKey: moneyChange, onlyNew: panel));
            }
        }
    }
}
