using System.Text;
using System.Text.RegularExpressions;
using Server.MirDatabase;

namespace Server.MirEnvir
{
    /// <summary>
    /// 底板显示名翻译层（只改玩家看到的名字，不动数据库里的内部名）。
    /// 对照表放在 Localization\{语言}\ 目录下，每行一条：英文内部名[Tab]显示名，# 开头为注释。
    /// 脚本、爆率、NPC 商品、GM 命令仍然用英文内部名，所以换新版底板也不会坏，缺的条目显示原英文。
    /// </summary>
    public static class DisplayNames
    {
        private static Dictionary<string, string> _items = new(), _monsters = new(), _maps = new(), _magics = new(),
            _npcs = new(), _quests = new(), _texts = new(), _toolTips = new();

        public static bool Enabled { get; private set; }
        public static string Folder { get; private set; } = string.Empty;

        private static readonly Regex TrailingDigits = new Regex(@"\d+$", RegexOptions.Compiled);
        private static readonly Regex Brackets = new Regex(@"\[[^\]]*\]", RegexOptions.Compiled);

        public static void Load(string folder)
        {
            Folder = folder;
            Enabled = Directory.Exists(folder);

            _items = Read(folder, "Items.txt");
            _monsters = Read(folder, "Monsters.txt");
            _maps = Read(folder, "Maps.txt");
            _magics = Read(folder, "Magics.txt");
            _npcs = Read(folder, "NPCs.txt");
            _quests = Read(folder, "Quests.txt");
            _toolTips = Read(folder, "ToolTips.txt");

            _texts = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string file in new[] { "NPCDialog.txt", "QuestText.txt" })
                foreach (var pair in Read(folder, file))
                    _texts[pair.Key] = pair.Value;

            ItemInfo.FriendlyNameResolver = Enabled ? info => Item(info.Name, info.BaseName) : null;
            ItemInfo.ClientNameResolver = Enabled ? info => ItemClientName(info) : null;
            ItemInfo.ClientToolTipResolver = Enabled ? info => ToolTip(info.ToolTip) : null;

            if (Enabled)
                MessageQueue.Instance.Enqueue($"底板汉化对照表已加载：物品 {_items.Count}，怪物 {_monsters.Count}，地图 {_maps.Count}，技能 {_magics.Count}，NPC {_npcs.Count}，任务 {_quests.Count}，物品说明 {_toolTips.Count}，对话 {_texts.Count}");
        }

        private static Dictionary<string, string> Read(string folder, string file)
        {
            var dict = new Dictionary<string, string>(StringComparer.Ordinal);
            string path = Path.Combine(folder, file);
            if (!File.Exists(path)) return dict;

            foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
            {
                if (raw.Length == 0 || raw[0] == '#') continue;
                int tab = raw.IndexOf('\t');
                if (tab <= 0) continue;

                string key = Unescape(raw.Substring(0, tab));
                string value = Unescape(raw.Substring(tab + 1));
                if (value.Length == 0) continue;
                dict[key] = value;
            }

            return dict;
        }

        private static string Unescape(string s) => s.Replace("\\n", "\n").Replace("\\t", "\t");

        private static string Lookup(Dictionary<string, string> dict, string key) =>
            key != null && dict.TryGetValue(key, out string value) ? value : null;

        /// <summary>物品显示名：先按完整内部名，再按去掉尾部数字和[..]后的名字。</summary>
        public static string Item(string name, string baseName)
        {
            if (!Enabled) return baseName;
            return Lookup(_items, name) ?? Lookup(_items, baseName) ?? baseName;
        }

        /// <summary>发给客户端的物品名：中文名 + 原名里的 [..] 和尾部数字（客户端会自己去掉，保证同名比较一致）。</summary>
        public static string ItemClientName(ItemInfo info)
        {
            string name = info.Name;
            string display = Item(name, info.BaseName);
            if (display == info.BaseName) return name;

            var sb = new StringBuilder(display);
            foreach (Match m in Brackets.Matches(name)) sb.Append(m.Value);
            sb.Append(TrailingDigits.Match(name).Value);
            return sb.ToString();
        }

        public static string ToolTip(string toolTip)
        {
            if (!Enabled || string.IsNullOrEmpty(toolTip)) return toolTip;
            // 数据库里的说明换行是 \r\n，对照表里统一写成 \n
            bool crlf = toolTip.Contains("\r\n");
            string value = Lookup(_toolTips, crlf ? toolTip.Replace("\r\n", "\n") : toolTip);
            if (value == null) return toolTip;
            return crlf ? value.Replace("\n", "\r\n") : value;
        }

        // 只认末尾一组非空的半角数字。保留前面的数字、连字符和方括号。
        internal static string NumberedBase(string name)
        {
            if (string.IsNullOrEmpty(name) || name[^1] != ']') return null;
            int start = name.LastIndexOf('[');
            if (start <= 0 || start + 2 >= name.Length) return null;
            for (int i = start + 1; i < name.Length - 1; i++)
                if (!char.IsAsciiDigit(name[i])) return null;
            return name[..start];
        }

        /// <summary>怪物显示名：完整内部名的翻译优先，其次为去掉编号后的名字。</summary>
        public static string Monster(string name, string gameName)
        {
            if (!Enabled) return gameName;
            string translated = Lookup(_monsters, name) ?? Lookup(_monsters, gameName);
            return NumberedBase(translated) ?? translated ?? gameName;
        }

        /// <summary>地图显示名：先按地图文件名，再按英文标题。</summary>
        public static string Map(string fileName, string title)
        {
            if (!Enabled) return title;
            return Lookup(_maps, fileName) ?? Lookup(_maps, title) ?? title;
        }

        public static string Magic(string name)
        {
            if (!Enabled) return name;
            return Lookup(_magics, name) ?? name;
        }

        /// <summary>NPC 显示名：按内部名（如 Merchant_Kim）查，查不到用原来的写法。</summary>
        public static string NPC(string name)
        {
            string plain = NumberedBase(name) ?? name;
            if (!Enabled) return plain;
            string translated = Lookup(_npcs, name) ?? Lookup(_npcs, plain);
            return NumberedBase(translated) ?? translated ?? plain;
        }

        public static string Quest(string name)
        {
            if (!Enabled) return name;
            return Lookup(_quests, name) ?? name;
        }

        /// <summary>NPC 对话、任务描述的整行翻译。按去掉首尾空白后的整行匹配，保留原来的行首空白。</summary>
        public static string Text(string line)
        {
            if (!Enabled || string.IsNullOrWhiteSpace(line)) return line;

            string trimmed = line.Trim();
            string value = Lookup(_texts, trimmed);
            if (value == null) return line;

            int lead = line.Length - line.TrimStart().Length;
            return line.Substring(0, lead) + value;
        }
    }
}
