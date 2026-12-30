// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing;
using System.Text.RegularExpressions;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects.Monsters;

namespace GomImportCheck.Import;

public sealed partial class Importer
{
    // 只重用本次按同一来源、同一用途生成的单位。底板里的同名怪物不能直接拿来守城。
    private readonly Dictionary<(int Index, byte AI, bool Melee), MonsterInfo> _defenceUnits = [];

    private int ImportDefences(ConquestInfo castle, MapInfo map, string file, Dictionary<string, string> values,
        Dictionary<string, int> numbers)
    {
        int guards = 0;
        var fees = new Dictionary<string, int>();
        int Cost(string key, int fallback)
        {
            if (fees.TryGetValue(key, out int known)) return known;
            if (!_setup.TryGetValue(key, out var raw)) return fees[key] = fallback;
            if (int.TryParse(raw, out int amount) && amount >= 0) return fees[key] = amount;
            Note("沙城", castle.Name, $"{_setupLocations[key]}，{key} 费用“{raw}”不是有效的非负整数，先用 {fallback}，请核对。");
            return fees[key] = fallback;
        }

        Add("MainDoor", "城门", 81);
        Add("LeftWall", "左城墙", 82);
        Add("CenterWall", "中城墙", 82);
        Add("RightWall", "右城墙", 82);

        // 只枚举配置中出现过的位置。弓手先排，沿用已有编号，再给卫士分配独立的守兵编号。
        var slots = new Dictionary<(bool Guard, int Id), string>();
        foreach (string key in values.Keys)
        {
            var match = Regex.Match(key, @"^(Guard|Archer)_([^_]+)_(X|Y|Name)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (!match.Success) continue;
            if (!int.TryParse(match.Groups[2].Value, out int id) || id < 1)
            {
                Note("沙城", castle.Name, $"{file} 第 {numbers[key]} 行，{key} 守兵位置编号应为正整数。", true);
                continue;
            }
            bool melee = match.Groups[1].Value.Equals("Guard", StringComparison.OrdinalIgnoreCase);
            string prefix = key[..(key.LastIndexOf('_') + 1)];
            if (!slots.TryAdd((melee, id), prefix) && !slots[(melee, id)].Equals(prefix, StringComparison.OrdinalIgnoreCase))
                Note("沙城", castle.Name, $"{file} 第 {numbers[key]} 行，{key} 的位置编号与前面的配置重复。", true);
        }
        foreach (var ((guard, id), prefix) in slots.OrderBy(p => p.Key.Guard).ThenBy(p => p.Key.Id))
            Add(prefix, (guard ? "卫士" : "弓箭手") + id, 80, guard);
        return guards;

        void Add(string prefix, string title, byte ai, bool guard = false)
        {
            string xKey = prefix + "X", yKey = prefix + "Y", nameKey = prefix + "Name";
            string monster = values.GetValueOrDefault(nameKey, "");
            string xText = values.GetValueOrDefault(xKey, ""), yText = values.GetValueOrDefault(yKey, "");
            if (monster.Length == 0 && xText is "" or "0" && yText is "" or "0") return;
            int line = numbers.GetValueOrDefault(xKey, numbers.GetValueOrDefault(yKey, numbers.GetValueOrDefault(nameKey)));
            void Missing(string key, string reason) => Note("沙城", title,
                $"{file} 第 {numbers.GetValueOrDefault(key, line)} 行，{castle.Name}的{title}，{key} {reason}。", true);
            if (monster.Length == 0) { Missing(nameKey, "没填怪物名"); return; }
            _scan.Sources.References.Add(("怪物", monster, file, numbers[nameKey]));
            var source = Envir.Main.GetMonsterInfo(monster);
            if (source == null) { Missing(nameKey, $"用的怪物“{monster}”数据库里没有"); return; }
            if (!int.TryParse(xText, out int x)) { Missing(xKey, $"坐标“{xText}”不是整数"); return; }
            if (!int.TryParse(yText, out int y)) { Missing(yKey, $"坐标“{yText}”不是整数"); return; }

            MonsterInfo mob = DefenceUnit(source, ai, guard, title);
            var origin = new Point(x, y);
            Action<Point> place;
            if (ai == 81)
            {
                var gate = new ConquestGateInfo { Index = ++castle.GateIndex, Name = title, MobIndex = mob.Index,
                    Location = origin, RepairCost = Cost("RepairDoor", 2000000) };
                castle.ConquestGates.Add(gate);
                place = p => gate.Location = p;
            }
            else if (ai == 82)
            {
                var wall = new ConquestWallInfo { Index = ++castle.WallIndex, Name = title, MobIndex = mob.Index,
                    Location = origin, RepairCost = Cost("RepairWall", 500000) };
                castle.ConquestWalls.Add(wall);
                place = p => wall.Location = p;
            }
            else
            {
                var defender = new ConquestArcherInfo { Index = ++castle.GuardIndex, Name = title, MobIndex = mob.Index,
                    Location = origin, RepairCost = (uint)Cost(guard ? "HireGuard" : "HireArcher", 300000) };
                castle.ConquestGuards.Add(defender);
                if (guard) guards++;
                place = p => defender.Location = p;
            }
            _result.Checks.RegisterDefence(map, title, monster, file, line, numbers[yKey], origin, place);
        }
    }

    private MonsterInfo DefenceUnit(MonsterInfo source, byte ai, bool guard, string title)
    {
        var world = Envir.Main;
        var key = (source.Index, ai, guard);
        if (_defenceUnits.TryGetValue(key, out var previous)) return previous;
        var model = _names.Monsters.FirstOrDefault(m => m.AI == ai);
        if (source.AI == ai && !guard && (ai != 80 || source.Effect != ConquestArcher.MeleeGuardEffect))
        {
            // 城门需要占位方向。底板怪物缺少方向时也不能就地修改。
            if (ai != 81 || source.Effect != 0) return source;
            if (_result.Monsters.Contains(source))
            {
                source.Effect = model is { Effect: > 0 } ? model.Effect : (byte)1;
                return source;
            }
        }

        string stem = source.Name + (guard ? "_守城" : "_攻城"), copy = stem;
        for (int suffix = 2; world.GetMonsterInfo(copy) != null; suffix++) copy = stem + suffix;
        byte effect = ai switch
        {
            80 when guard => ConquestArcher.MeleeGuardEffect,
            80 when source.Effect == ConquestArcher.MeleeGuardEffect => 0,
            81 => model is { Effect: > 0 } ? model.Effect : (byte)1,
            _ => source.Effect
        };
        var unit = new MonsterInfo
        {
            Index = ++world.MonsterIndex, Name = copy, AI = ai, Effect = effect,
            Image = ai == 80 || model == null ? source.Image : model.Image, ViewRange = source.ViewRange,
            CoolEye = source.CoolEye, Level = source.Level, Light = source.Light,
            AttackSpeed = source.AttackSpeed, MoveSpeed = source.MoveSpeed,
            CanTame = false, CanPush = false, Stats = new Stats(source.Stats)
        };
        world.MonsterInfoList.Add(unit);
        Count("怪物")[0]++;
        _result.Monsters.Add(unit);
        Note("沙城", source.Name, $"另建“{copy}”给{title}用，保留原来的怪物。");
        return _defenceUnits[key] = unit;
    }
}

public sealed partial class ImportChecks
{
    private sealed record Defence(MapInfo Map, string Title, string Monster, string File, int XLine, int YLine,
        Point Origin, Action<Point> Place);
    private readonly Dictionary<string, List<Defence>> _defences = new(StringComparer.OrdinalIgnoreCase);

    internal void RegisterDefence(MapInfo map, string title, string monster, string file, int xLine, int yLine,
        Point point, Action<Point> place)
    {
        if (!_defences.TryGetValue(map.FileName, out var list)) _defences[map.FileName] = list = [];
        list.Add(new(map, title, monster, file, xLine, yLine, point, place));
    }

    // 复用出生点核对时实际选定的地形。只调整刚搬入的城防，不改底板或普通刷怪记录。
    private void CheckDefences(string map, Map? land, ImportResult? moved)
    {
        if (moved == null || !_defences.TryGetValue(map, out var units)) return;
        var info = units[0].Map;
        var world = Envir.Main;
        var claimed = world.NPCInfoList.Where(n => n.MapIndex == info.Index).Select(n => n.Location).ToHashSet();
        claimed.UnionWith(info.Respawns.Select(s => s.Location));
        claimed.UnionWith(info.Movements.Select(m => m.Source));
        claimed.UnionWith(world.MapInfoList.SelectMany(m => m.Movements).Where(m => m.MapIndex == info.Index).Select(m => m.Destination));
        claimed.UnionWith(info.SafeZones.Where(s => s.StartPoint).Select(s => s.Location));
        var reserved = new HashSet<Point>(claimed);
        reserved.UnionWith(units.Select(u => u.Origin));
        foreach (var unit in units)
        {
            var p = unit.Origin;
            if (land != null && land.ValidPoint(p) && claimed.Add(p)) continue;
            int line = land != null && (uint)p.X < (uint)land.Width && (uint)p.Y >= (uint)land.Height ? unit.YLine : unit.XLine;
            string why = land == null ? "缺地图或读图失败" :
                (uint)p.X >= (uint)land.Width || (uint)p.Y >= (uint)land.Height ? $"超出 {land.Width}×{land.Height} 的地图范围" :
                land.ValidPoint(p) ? "已被占用" : "是障碍格";
            string where = $"{unit.File} 第 {line} 行，{unit.Title}“{unit.Monster}”，地图 {map}（{p.X},{p.Y}）{why}";
            if (land == null || Nearest(land, p, reserved) is not { } next)
            {
                string problem = where + "，无法确定可站的空格，保留原记录，请先核对地图。";
                Unplaced.Add(problem);
                moved.Remarks.Add(new("沙城", unit.Title, problem, false));
                continue;
            }
            unit.Place(next);
            reserved.Add(next);
            claimed.Add(next);
            string text = $"{where}，已挪到（{next.X},{next.Y}）。";
            Positions.Add(text);
            moved.Remarks.Add(new("沙城", unit.Title, text, false));
        }
    }
}
