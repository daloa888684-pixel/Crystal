// SPDX-License-Identifier: GPL-3.0-only
using System.Text;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;
using Server.MirObjects.Monsters;

namespace StatTool;

/// <summary>一只怪在哪刷、一小时全服刷几只、最多的那张地图一小时刷几只。</summary>
public sealed record Spawns(double PerHour, double BestPerHour, string BestMap, int Maps);

/// <summary>哪些装备玩家拿得到：怪掉的、商店卖的、任务给的、能合成的、脚本给的。</summary>
public sealed class Stock
{
    /// <summary>全服一天大约能出几件。商店、任务、合成这些随时能拿的算无穷多。</summary>
    public Dictionary<ItemInfo, double> PerDay { get; } = [];
    public Dictionary<ItemInfo, string> From { get; } = [];
    public Dictionary<MonsterInfo, Spawns> Spawns { get; } = [];
    /// <summary>读的时候引擎跳过了什么。</summary>
    public List<string> Notes { get; } = [];
    /// <summary>一天出不到这么多件的，不算“常见”。</summary>
    public const double CommonPerDay = 10;

    public bool IsCommon(ItemInfo item) => PerDay.GetValueOrDefault(item) >= CommonPerDay;

    public static Stock Read(string server)
    {
        var stock = new Stock();
        var envir = Envir.Main;
        var monsters = envir.MonsterInfoList.GroupBy(m => m.Index).ToDictionary(g => g.Key, g => g.First());
        foreach (var group in envir.MapInfoList.SelectMany(map => map.Respawns.Select(r => (map, r))).GroupBy(p => p.r.MonsterIndex))
        {
            if (!monsters.TryGetValue(group.Key, out var monster)) continue;
            if (MonsterObject.GetMonster(monster) is Tree or Guard or Trainer) continue; // 树、卫兵、练功木桩不是用来打的
            var maps = group.GroupBy(p => p.map).Select(g => (Map: g.Key, Rate: g.Sum(p => p.r.Count * 60.0 / Math.Max(1, p.r.Delay + p.r.RandomDelay / 2.0)))).OrderByDescending(p => p.Rate).ToList();
            stock.Spawns[monster] = new Spawns(maps.Sum(m => m.Rate), maps[0].Rate, Names.Map(maps[0].Map), maps.Count);
        }

        // 爆率用引擎自己的载入程序读
        EngineHost.CopyFolder(Path.Combine(server, "Envir", "Drops"), Settings.DropPath);
        // 数据库里的爆率路径是 Windows 的写法，别的系统上要换一下才找得到文件（体检只看不存，换了没事）
        if (Path.DirectorySeparatorChar != '\\') foreach (var monster in envir.MonsterInfoList) monster.DropPath = monster.DropPath.Replace('\\', '/');
        EngineHost.Drain();
        try { envir.ReloadDrops(); }
        catch (Exception error) when (error is IOException or ArgumentException or UnauthorizedAccessException or NotSupportedException)
        {
            string drops = Path.Combine(server, "Envir", "Drops");
            var wrong = envir.MonsterInfoList.Select(m => (Monster: m, Trouble: Safety.DropTrouble(m, drops, out _))).Where(p => p.Trouble.Length > 0).ToList();
            throw new UserException("引擎读爆率时出错停下了，服务端这样也开不起来，先改好再体检。\n" + (wrong.Count > 0
                ? string.Join("\n", wrong.Take(10).Select(p => $"怪物 {p.Monster.Index} {Names.Monster(p.Monster)}：{p.Trouble}"))
                : "多半是哪个爆率文件里有写错的行，用「爆率工具」打开这个服务端，看「检查」最上面几条。"));
        }
        // 写错的行引擎跳过不用，服务端照样开得起来，可是东西就不掉了，要告诉用的人
        string done = GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.DropsLoaded);
        var skipped = EngineHost.Drain().Where(line => line.Length > 0 && line != done).Distinct().Select(line => line.StartsWith("爆率文件") ? line : "爆率文件里有一行引擎读不了，不会掉：" + line).ToList();
        stock.Notes.AddRange(skipped.Take(10));
        if (skipped.Count > 10) stock.Notes.Add($"爆率文件里还有 {skipped.Count - 10} 处写错的，用「爆率工具」打开这个服务端看「检查」。");
        foreach (var (monster, spawns) in stock.Spawns)
            foreach (var (item, chance) in Chances(monster.Drops, 1)) stock.Add(item, chance * spawns.PerHour * 24, "怪物掉");

        var byName = envir.ItemInfoList.GroupBy(i => i.Name.Replace(" ", ""), StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        void Free(string word, string from) { if (byName.TryGetValue(word, out var item)) stock.Add(item, double.PositiveInfinity, from); }
        // 只算真的摆在地图上的 NPC；GM 专用的不算，不然测试用的神装商店会让人人一身神装
        var placed = envir.NPCInfoList.Select(n => n.FileName.Replace('\\', '/').Trim('/')).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string npcs = Path.Combine(server, "Envir", "NPCs");
        foreach (string file in Files("NPCs"))
        {
            string name = Path.ChangeExtension(Path.GetRelativePath(npcs, file), null).Replace('\\', '/'), section = "";
            var lines = File.ReadAllLines(file, Encoding.UTF8);
            if (!placed.Contains(name) || name.Split('/').Contains("GM", StringComparer.OrdinalIgnoreCase) || lines.Any(l => l.Trim().StartsWith("ISADMIN", StringComparison.OrdinalIgnoreCase))) continue;
            foreach (string line in lines)
            {
                string text = line.Trim();
                if (text.StartsWith(';')) continue;
                if (text.StartsWith('[')) { section = text.ToUpperInvariant(); continue; }
                var words = text.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
                if (words.Length == 0) continue;
                if (section == "[TRADE]") Free(words[0], "商店");
                // 脚本给的多半有条件，不当成随手能拿，只算“拿得到”
                else if (words.Length > 1 && words[0].Equals("GIVEITEM", StringComparison.OrdinalIgnoreCase) && byName.TryGetValue(words[1].Trim('"'), out var item)) stock.Add(item, 0, "脚本给");
            }
        }
        foreach (string file in Files("Quests"))
        {
            bool reward = false;
            foreach (string line in File.ReadLines(file, Encoding.UTF8))
            {
                string text = line.Trim();
                if (text.StartsWith('[')) { reward = text.Contains("REWARD", StringComparison.OrdinalIgnoreCase); continue; }
                if (reward && text.Length > 0) Free(text.Split([' ', '\t'])[0], "任务");
            }
        }
        foreach (string file in Files("Recipe")) if (byName.TryGetValue(Path.GetFileNameWithoutExtension(file).Replace(" ", ""), out var made)) stock.Add(made, 0, "合成");
        foreach (var item in envir.GameShopList) if (item.Info != null) stock.Add(item.Info, 0, "商城");
        foreach (var item in envir.ItemInfoList) if (item.StartItem) stock.Add(item, double.PositiveInfinity, "开局送");
        return stock;

        IEnumerable<string> Files(string folder)
        {
            string path = Path.Combine(server, "Envir", folder);
            return Directory.Exists(path) ? Directory.EnumerateFiles(path, "*.txt", SearchOption.AllDirectories) : [];
        }
    }

    private void Add(ItemInfo item, double perDay, string from)
    {
        PerDay[item] = PerDay.GetValueOrDefault(item) + perDay;
        string old = From.GetValueOrDefault(item) ?? "";
        if (!old.Split('、').Contains(from)) From[item] = old.Length > 0 ? old + "、" + from : from;
    }

    /// <summary>一次大约有多大机会掉。这里只用来分常见和稀罕，不用很准，准的看爆率工具。</summary>
    private static IEnumerable<(ItemInfo, double)> Chances(List<DropInfo> drops, double outer)
    {
        foreach (var drop in drops)
        {
            double chance = outer * Math.Min(1, Settings.DropRate / Math.Max(1, drop.Chance));
            if (drop.Item != null && !drop.QuestRequired) yield return (drop.Item, chance);
            if (drop.GroupedDrop is { Count: > 0 } group)
                foreach (var inner in Chances(group, group.Random ? chance / group.Count : chance)) yield return inner;
        }
    }
}
