using System.Globalization;
using System.Text.RegularExpressions;
using Server;

namespace GomImportCheck.Import;

public sealed partial class Importer
{
    private sealed record BehaviourHint(byte Ai, string Kind, params string[] Requires);

    // 这里的编号来自本引擎 MonsterObject.GetMonster，并非 GOM 的 Race 号。
    private static Dictionary<string, BehaviourHint> MonsterSamples()
    {
        var samples = new Dictionary<string, BehaviourHint>(StringComparer.OrdinalIgnoreCase)
        {
            ["SpittingSpider"] = new(4, "隔格喷毒"),
            ["CannibalPlant"] = new(5, "定点不移动"),
            ["AxeSkeleton"] = new(8, "远程投斧"),
            ["FlamingWooma"] = new(10, "魔法攻击"),
            ["BugBagMaggot"] = new(12, "召唤蝙蝠", Settings.BugBatName),
            ["RedMoonEvil"] = new(13, "定点地刺"),
            ["EvilCentipede"] = new(14, "定点群攻"),
            ["ZumaTaurus"] = new(17, "召唤祖玛怪", Settings.Zuma1, Settings.Zuma2, Settings.Zuma3,
                Settings.Zuma4, Settings.Zuma5, Settings.Zuma6, Settings.Zuma7),
            ["RootSpider"] = new(39, "召唤爆蛛", Settings.BombSpiderName),
        };
        foreach (string line in Engine.Source("Monsters.txt").Split('\n'))
        {
            string[] pair = line.Trim().Split('\t');
            if (pair.Length == 2 && samples.TryGetValue(pair[0], out var sample)) samples.TryAdd(pair[1], sample);
        }
        return samples;
    }

    private static (byte Ai, string Detail)? BehaviourSample(IEnumerable<(Row Row, string Name)> group,
        Dictionary<string, BehaviourHint> samples, HashSet<string> names)
    {
        BehaviourHint? found = null;
        string example = "";
        foreach (var (row, name) in group)
        {
            // Race 缺失、截断或混入不同打法时，不凭外观号或名字片段猜。
            if (!int.TryParse(row.Text("Race"), NumberStyles.None, CultureInfo.InvariantCulture, out int race) || race <= 0) return null;
            string key = Regex.Replace(ReferenceNames.Key(name), @"\d+$", "");
            if (!samples.TryGetValue(key, out var sample)) continue;
            if (found != null && found.Ai != sample.Ai) return null;
            if (found == null) (found, example) = (sample, name);
        }
        if (found == null || found.Requires.Any(required => !names.Contains(required))) return null;
        return (found.Ai, $"同一 Race 有“{example}”，按引擎的{found.Kind}推定，请在行为对照表核对。");
    }
}
