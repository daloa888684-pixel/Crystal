// SPDX-License-Identifier: GPL-3.0-only
using System.Text.Json;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;
using Server.MirObjects.Monsters;

namespace StatTool;

public sealed record LevelStep(int Level, long Required);
public sealed record LevelTarget(string Name, int Level, int Health, long[] Awards);
public sealed record LevelSpawn(int Target, double PerHour);
public sealed record LevelMap(string Title, string File, int Minimum, List<LevelSpawn> Spawns);
public sealed record LevelData(LevelStep[] Levels, List<LevelTarget> Targets, List<LevelMap> Maps,
    double Multiplier, bool ReduceByLevel, string Note);
public enum LevelPace { Normal, Slow, VerySlow }
public sealed record MapEstimate(string Title, string File, double PerHour, double Hours, double Kills, bool Limited, string MainTarget)
{
    public LevelPace Pace => Hours > 10 ? LevelPace.VerySlow : Hours > 3 ? LevelPace.Slow : LevelPace.Normal;
}
public sealed record LevelEstimate(LevelStep Step, List<MapEstimate> Maps);

/// <summary>一次读取数据库和配置。调伤害或找怪时间时，只用内存里的数字重新排序。</summary>
public static class Leveling
{
    public const string Command = "--升级估算";
    public const int DefaultDamage = 30;
    public const int DefaultWalk = 6;

    public static LevelData Read(string server)
    {
        CheckInputs(server);
        var (_, exp) = EngineHost.Start(server);
        NewStatSystem.ApplyDatabaseStats();
        return Collect(exp.Length == 0);
    }

    internal static LevelData Collect(bool defaultTable)
    {
        var world = Envir.Main;
        var limits = LevelLimits.Current;
        if (!float.IsFinite(Settings.ExpRate) || Settings.ExpRate < 0)
            throw new UserException("Configs/Setup.ini 的 ExpRate 必须是非负的有限数字。");
        var steps = Enumerable.Range(1, Math.Max(0, Settings.ExperienceList.Count - 1))
            .Where(l => (l == 1 || l % 5 == 0) && !limits.AtLimit((ushort)l))
            .Select(l => new LevelStep(l, Settings.ExperienceList[l - 1])).ToArray();
        var fighters = steps.Select(s => new Arena.Fighter(MirClass.Warrior, (ushort)s.Level)).ToArray();
        var monsters = world.MonsterInfoList.GroupBy(m => m.Index).ToDictionary(g => g.Key, g => g.First());
        var targets = new List<LevelTarget>();
        var maps = new List<LevelMap>();
        var byId = new Dictionary<int, int>();
        var awards = new Dictionary<(uint, int), long[]>();
        var rules = Limits();
        int missing = 0, special = 0, timers = 0;
        foreach (var map in world.MapInfoList)
        {
            if (map.NoExperience || map.RequiredGroup || map.Respawns.Count == 0) continue;
            rules.TryGetValue(map.FileName, out var rule);
            if (rule is { MinRebirth: > 0 } or { CurrencyAmount: > 0 } or { EntryStatMinimum: > 0 })
            {
                special++;
                continue;
            }
            var spawns = new List<LevelSpawn>();
            foreach (var group in map.Respawns.Where(r => r.Count > 0).GroupBy(r => r.MonsterIndex))
            {
                if (!monsters.TryGetValue(group.Key, out var monster)) { missing++; continue; }
                if (monster.IsBoss || monster.Experience == 0 || monster.Stats[Stat.HP] <= 0) continue;
                if (!byId.TryGetValue(group.Key, out int target))
                {
                    if (MonsterObject.GetMonster(monster) is null or Tree or Guard or Trainer) continue;
                    if (!awards.TryGetValue((monster.Experience, monster.Level), out long[]? values))
                    {
                        // 走和体检相同的单人 WinExp，保留等级差、全额经验开关、倍数和取整顺序。
                        values = fighters.Select(f => Arena.Experience(f, monster)).ToArray();
                        awards.Add((monster.Experience, monster.Level), values);
                    }
                    byId.Add(group.Key, target = targets.Count);
                    targets.Add(new(Names.Monster(monster), monster.Level, monster.Stats[Stat.HP], values));
                }
                double supply = 0;
                foreach (var point in group)
                {
                    if (point.RespawnTicks > 0) timers++;
                    double delay = Interval(point, world.RespawnTick);
                    if (delay > 0) supply += point.Count * (double)world.SpawnMultiplier * 60 / delay;
                }
                if (supply > 0) spawns.Add(new(target, supply));
            }
            if (spawns.Count > 0) maps.Add(new(Names.Map(map), map.FileName, rule?.MinLevel ?? 0, spawns));
        }

        var notes = new List<string>();
        if (defaultTable) notes.Add("没有 ExpList.ini，按引擎默认经验表估算");
        if (missing > 0) notes.Add($"{missing} 组刷怪找不到怪物编号");
        if (special > 0) notes.Add($"略过 {special} 张要求转生、货币或属性的图");
        if (timers > 0) notes.Add($"{timers} 个计时刷新点按一人在线估算");
        if (maps.Count == 0) notes.Add("没有可单人练级的常规刷怪点");
        if (Settings.ExpRate == 0) notes.Add("全服经验倍数为零");
        return new(steps, targets, maps, Settings.ExpRate, Settings.ExpMobLevelDifference && !limits.FullSolo,
            string.Join("。", notes));
    }

    // 必须在引擎往临时配置补默认值之前核对，才能指回原文件的行号。
    private static void CheckInputs(string server)
    {
        var errors = new List<string>();
        var prior = InIReader.Diagnostic;
        try
        {
            InIReader.Diagnostic = errors.Add;
            InIReader? Open(string name)
            {
                string file = Path.Combine(server, "Configs", name);
                return File.Exists(file) ? new InIReader(file) : null;
            }
            if (Open("Setup.ini") is { } setup)
            {
                if (setup.ReadSingle("Game", "ExpRate", 1, false) < 0)
                    setup.ReportInvalid("Game", "ExpRate", "经验倍数不能为负数");
                setup.ReadBoolean("Optional", "ExpMobLevelDifference", true, false);
            }
            if (Open("LevelLimits.ini") is { } limits)
            {
                if (limits.ReadInt32("Control", "HighLevel", 0, false) is < 0 or > 500)
                    limits.ReportInvalid("Control", "HighLevel", "等级上限应在 0 到 500 之间");
                if (limits.ReadExisting("Control", "FullSolo")?.Trim() is { } solo &&
                    solo is not ("0" or "1") && !bool.TryParse(solo, out _))
                    limits.ReportInvalid("Control", "FullSolo", "单人全额经验请写 0、1、True 或 False");
            }
            if (Open(ExpFile.Name) is { } exp)
                for (int i = 1; i <= 500; i++)
                    if (exp.ReadInt64("Exp", $"Level{i}", 0, false) < 0)
                        exp.ReportInvalid("Exp", $"Level{i}", "每级经验不能为负数");
        }
        finally { InIReader.Diagnostic = prior; }
        if (errors.Count > 0) throw new UserException(string.Join(Environment.NewLine, errors.Take(5)) +
            (errors.Count > 5 ? $"{Environment.NewLine}共 {errors.Count} 处，请先改好以上几行。" : ""));
    }

    private static UserException MapError(string name, string reason, string? field = null)
    {
        // 原文件可能把整张图写在一行，也可能对各字段分行缩进。
        ReadOnlySpan<byte> bytes = File.ReadAllBytes(MapParameters.ConfigPath);
        if (bytes.StartsWith(System.Text.Encoding.UTF8.Preamble)) bytes = bytes[3..];
        var reader = new Utf8JsonReader(bytes);
        bool found = false;
        int line = 1;
        while (reader.Read())
        {
            if (reader.TokenType != JsonTokenType.PropertyName) continue;
            if (reader.CurrentDepth == 1) found = reader.GetString() == name;
            if (!found || reader.CurrentDepth > 1 && reader.GetString() != field) continue;
            line = bytes[..(int)reader.TokenStartIndex].Count((byte)'\n') + 1;
            if (field == null || reader.CurrentDepth == 2) break;
        }
        return new UserException($"配置报错｜Configs/MapParameters.json｜第 {line} 行｜地图“{name}”｜{reason}");
    }

    private static Dictionary<string, MapParameterRule> Limits()
    {
        try
        {
            var rules = new Dictionary<string, MapParameterRule>(StringComparer.OrdinalIgnoreCase);
            foreach (var (name, entry) in MapParameters.ReadConfig())
            {
                if (entry == null || string.IsNullOrWhiteSpace(name) || !rules.TryAdd(name.Trim(), entry))
                    throw MapError(name, "地图配置为空或重名");
                if (entry.MinLevel is < 0 or > 65535)
                    throw MapError(name, "最低等级应在 0 到 65535 之间", nameof(entry.MinLevel));
            }
            return rules;
        }
        catch (JsonException e)
        {
            throw new UserException($"Configs/MapParameters.json 第 {(e.LineNumber ?? 0) + 1} 行无法读取。{e.Message}");
        }
    }

    // Map.Process 按 [Delay - RandomDelay, Delay + RandomDelay) 均匀取整数，至少等一分钟。
    public static double Interval(RespawnInfo point, RespawnTimer timer)
    {
        if (point.RespawnTicks != 0)
        {
            double bonus = 1;
            foreach (var option in timer.Respawn)
                if (option.UserCount <= 1) bonus = Math.Min(bonus, option.DelayLoss);
            double period = Math.Round(timer.BaseSpawnRate * 60000 * bonus);
            return double.IsFinite(period) && period > 0 ? period * point.RespawnTicks / 60000 : 0;
        }
        int d = point.Delay, r = point.RandomDelay;
        if (r == 0) return Math.Max(1, d);
        int low = d - r, high = d + r - 1, first = Math.Max(2, low);
        int n = Math.Max(0, high - first + 1);
        return (2 * r - n + (first + (double)high) * n / 2) / (2 * r);
    }

    /// <summary>按刷新量混打。同一张图所有怪共用一小时，不能把每种怪单独打满一小时再相加。</summary>
    public static LevelEstimate[] Estimate(LevelData data, double damage, double walk = DefaultWalk)
    {
        if (!double.IsFinite(damage) || damage <= 0 || damage > 1_000_000_000)
            throw new UserException("每秒伤害要大于零，最多十亿。");
        if (!double.IsFinite(walk) || walk < 0 || walk > 3600)
            throw new UserException("每只找怪时间请填 0 至 3600 秒。");
        return data.Levels.Select((step, i) =>
        {
            var rates = new List<MapEstimate>();
            if (step.Required > 0)
                foreach (var map in data.Maps)
                {
                    if (step.Level < map.Minimum) continue;
                    double seconds = 0, experience = 0, count = 0, largest = 0;
                    string main = "";
                    foreach (var point in map.Spawns)
                    {
                        var monster = data.Targets[point.Target];
                        if (monster.Level > step.Level + Checkup.Above || monster.Awards[i] <= 0) continue;
                        double fight = Math.Max(1, monster.Health / damage);
                        if (fight > Checkup.TooLong) continue;
                        seconds += (fight + walk) * point.PerHour;
                        double gain = monster.Awards[i] * point.PerHour;
                        if (gain > largest) { largest = gain; main = monster.Name; }
                        experience += gain;
                        count += point.PerHour;
                    }
                    if (seconds <= 0 || experience <= 0) continue;
                    double fraction = Math.Min(1, 3600 / seconds);
                    double hourly = experience * fraction;
                    rates.Add(new(map.Title, map.File, hourly, step.Required / hourly, count * fraction, seconds < 3600, main));
                }
            return new LevelEstimate(step, rates.OrderByDescending(m => m.PerHour)
                .ThenBy(m => m.File, StringComparer.OrdinalIgnoreCase).ThenBy(m => m.Title, StringComparer.Ordinal).ToList());
        }).ToArray();
    }
}