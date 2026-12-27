using System.Text.RegularExpressions;

namespace Server.MirDatabase
{
    /// <summary>
    /// 爆率编辑器改爆率文件用。只动要加、要换的那一行，别的内容（组、引用别的文件、自己写的分类和注释）原样留着。
    /// </summary>
    public static class DropFileText
    {
        private static readonly Regex GoldLine = new(@"^\s*1/(\d+)\s+Gold\s+(\d+)\s*$", RegexOptions.IgnoreCase);

        // 物品分类 → 找得到就放进去的标题。第一个是没找到时新加的标题，后面是引擎自动建的空文件和老文件里的写法。
        private static readonly Dictionary<string, string[]> Titles = new()
        {
            ["Weapon"] = new[] { "Weapons", "Weapon" },
            ["Armour"] = new[] { "Armours", "Armour" },
            ["Helmet"] = new[] { "Helmets", "Helmet" },
            ["Necklace"] = new[] { "Necklaces", "Necklace" },
            ["Bracelet"] = new[] { "Bracelets", "Bracelet" },
            ["Ring"] = new[] { "Rings", "Ring" },
            ["Amulet"] = new[] { "Amulets", "Amulet" },
            ["Belt"] = new[] { "Belts", "Belt" },
            ["Boots"] = new[] { "Boots", "Boot", "Shoes" },
            ["Stone"] = new[] { "Stones", "Stone" },
            ["Torch"] = new[] { "Torches", "Torch" },
            ["Potion"] = new[] { "Potions", "Potion", "Pots" },
            ["Ore"] = new[] { "Ores", "Ore" },
            ["CraftingMaterial"] = new[] { "Crafting Materials", "Crafting Material" },
            ["Scroll"] = new[] { "Scrolls", "Scroll" },
            ["Gem"] = new[] { "Gems", "Gem" },
            ["Book"] = new[] { "Books", "Book" },
        };

        /// <summary>在这个分类的末尾加一行，没有这个分类就在文件末尾加一个。</summary>
        public static string AddItem(string text, string type, string line)
        {
            var lines = Lines(text);
            string[] titles = Titles.TryGetValue(type, out var known) ? known : new[] { type };
            int title = TopLevel(lines).FirstOrDefault(i => titles.Any(name => IsTitle(lines[i], name)), -1);
            if (title < 0)
            {
                if (lines.Count > 0) lines.Add(string.Empty);
                lines.Add(";" + titles[0]);
                lines.Add(line);
                return Join(lines);
            }

            int end = TopLevel(lines).FirstOrDefault(i => i > title && lines[i].StartsWith(';'), lines.Count);
            while (end > title + 1 && string.IsNullOrWhiteSpace(lines[end - 1])) end--;
            lines.Insert(end, line);
            return Join(lines);
        }

        /// <summary>第一条不在组里的金币，没有就是 (0, 0)。</summary>
        public static (string Odds, string Amount) Gold(string text)
        {
            var lines = Lines(text);
            int row = GoldRow(lines);
            if (row < 0) return (string.Empty, "0");
            var match = GoldLine.Match(lines[row]);
            return (match.Groups[1].Value, match.Groups[2].Value);
        }

        /// <summary>换掉第一条金币；数量填 0 就去掉那一条。别的金币行不动。</summary>
        public static string SetGold(string text, int odds, uint amount)
        {
            var lines = Lines(text);
            int row = GoldRow(lines);
            string line = $"1/{odds} Gold {amount}";
            if (amount == 0)
            {
                if (row >= 0) lines.RemoveAt(row);
            }
            else if (row >= 0) lines[row] = line;
            else
            {
                int title = TopLevel(lines).FirstOrDefault(i => IsTitle(lines[i], "Gold"), -1);
                if (title >= 0) lines.Insert(title + 1, line);
                else lines.InsertRange(0, new[] { ";Gold", line, string.Empty });
            }
            return Join(lines);
        }

        private static int GoldRow(List<string> lines) => TopLevel(lines).FirstOrDefault(i => GoldLine.IsMatch(lines[i]), -1);

        private static bool IsTitle(string line, string name)
        {
            if (!line.StartsWith(';')) return false;
            string title = line.TrimStart(';', ' ');
            return title.StartsWith(name, StringComparison.OrdinalIgnoreCase) && (title.Length == name.Length || !char.IsLetterOrDigit(title[name.Length]));
        }

        // 组里面的行不算：不能把新东西塞进别人的组。
        private static IEnumerable<int> TopLevel(List<string> lines)
        {
            int depth = 0;
            for (int i = 0; i < lines.Count; i++)
            {
                string line = lines[i].Trim();
                if (!line.StartsWith(';') && (line is "{" or "(" || line.StartsWith("#CHILD", StringComparison.OrdinalIgnoreCase) && line.EndsWith('('))) depth++;
                else if (line is "}" or ")") depth = Math.Max(0, depth - 1);
                else if (depth == 0) yield return i;
            }
        }

        private static List<string> Lines(string text)
        {
            var lines = text.Replace("\r\n", "\n").Split('\n').ToList();
            if (lines[^1].Length == 0) lines.RemoveAt(lines.Count - 1);
            return lines;
        }

        private static string Join(List<string> lines) => string.Concat(lines.Select(line => line + Environment.NewLine));
    }
}
