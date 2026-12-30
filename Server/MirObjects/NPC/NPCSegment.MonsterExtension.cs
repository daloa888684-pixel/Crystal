using System.Drawing;
using Server.MirEnvir;

namespace Server.MirObjects
{
    public partial class NPCSegment
    {
        private static bool ParseMonsterExtension(List<NPCActions> actions, string[] parts)
        {
            string command = parts[0].ToUpperInvariant();
            string name = command.StartsWith("M.") ? command[2..] : command;
            switch (name)
            {
                case "CHANGEMONABILITY":
                case "RECALCMONABILITY":
                case "CHANGEMONREVIVALCOUNT":
                case "SETMONDAMAGECAP":
                case "DOTAUNT":
                case "MOBDOTAUNT":
                case "MOBFIREBURN":
                case "RALLYMONSTERS":
                case "KILLMON":
                case "MONITEMS":
                case "SETMONBURSTITEMS":
                case "SETMONSTERLOOTTOBAG":
                case "SCATTERBAGITEMS":
                    actions.Add(new NPCActions(ActionType.MonsterExtension, parts));
                    return true;
                default:
                    return false;
            }
        }

        private static int MonNumber(IList<string> args, int index, int fallback = 0) =>
            index < args.Count && int.TryParse(args[index], out int value) ? value : fallback;

        private static Map ScriptMonsterMap(PlayerObject player, MonsterObject monster, string name)
        {
            Map current = player?.CurrentMap ?? monster?.CurrentMap;
            if (name == "." || name.Equals("self", StringComparison.OrdinalIgnoreCase) ||
                name.Equals(current?.Info.FileName, StringComparison.OrdinalIgnoreCase)) return current;
            return Envir.GetMapByNameAndInstance(name) ?? Envir.GetMap(name);
        }

        private static MonsterObject TriggerMonster(PlayerObject player, MonsterObject monster)
        {
            if (monster != null) return monster;
            if (player == null) return null;
            if (ScriptTriggers.TryGetArg(player, "MONID", out string text) && uint.TryParse(text, out uint id) &&
                Envir.GetObject(id) is MonsterObject killed) return killed;
            return player.Target as MonsterObject;
        }

        private static IEnumerable<MonsterObject> ScriptTargetMonsters(Map map, string selector, Point? origin, int radius)
        {
            if (map == null) return Array.Empty<MonsterObject>();
            string idText = selector.TrimStart('#');
            bool hasId = selector.StartsWith('#') && uint.TryParse(idText, out _);
            uint id = hasId ? uint.Parse(idText) : 0;
            return Envir.GetObjects(map.Info.Index, ObjectType.Monster).OfType<MonsterObject>()
                .Where(m => m.CurrentMap == map && !m.Dead && m.Node != null &&
                    (selector == "*" || (hasId ? m.ObjectID == id :
                        m.Info.Name.Equals(selector, StringComparison.OrdinalIgnoreCase) ||
                        m.Info.MatchesGameName(selector) ||
                        string.Equals(m.EscapeName, selector, StringComparison.OrdinalIgnoreCase))) &&
                    (!origin.HasValue || Functions.InRange(origin.Value, m.CurrentLocation, radius)));
        }

        // 一条命令可能选中整张图的怪。先解析一次，避免为每个实例重复报错。
        private static bool TryMonsterAppearance(IList<string> args, int offset, out Monster? appearance)
        {
            appearance = null;
            if (args.Count <= offset || args[offset].ToUpperInvariant() is not ("APPR" or "APPEARANCE" or "IMAGE"))
                return true;
            if (args.Count <= offset + 2) return ScriptPoint.Reject("怪物外观缺少操作符或外观值。");

            string raw = args[offset + 2];
            if (raw.Equals("RESET", StringComparison.OrdinalIgnoreCase)) return true;
            if (raw.StartsWith("SD:", StringComparison.OrdinalIgnoreCase))
            {
                if (args[offset + 1] != "=") return ScriptPoint.Reject("设置盛大怪物外观请使用等号。");
                if (!int.TryParse(raw.AsSpan(3), System.Globalization.NumberStyles.None,
                        System.Globalization.CultureInfo.InvariantCulture, out int number) ||
                    !ShandaLooks.TryEncode(number, out ushort image))
                    return ScriptPoint.Reject($"盛大怪物外观 {raw} 无效，SD: 后面须写 0 至 45535 的原编号。");
                appearance = (Monster)image;
                return true;
            }

            if (!Enum.TryParse(raw, true, out Monster existing) || !Enum.IsDefined(existing))
                return ScriptPoint.Reject($"怪物外观 {raw} 不存在，请用引擎已有外观、SD:原编号或 RESET。");
            appearance = existing;
            return true;
        }

        private static void RunMonsterExtension(PlayerObject player, List<string> args, MonsterObject current = null)
        {
            string command = args[0].ToUpperInvariant();
            bool targetCurrent = command.StartsWith("M.");
            if (targetCurrent) command = command[2..];
            Monster? appearance = null;
            if (command == "CHANGEMONABILITY" && !TryMonsterAppearance(args, targetCurrent ? 1 : 3, out appearance))
                return;
            MonsterObject direct = TriggerMonster(player, current);
            switch (command)
            {
                case "DOTAUNT":
                case "MOBDOTAUNT":
                    if (player != null) ApplyMonsterTaunt(player, args, command == "MOBDOTAUNT");
                    return;
                case "MOBFIREBURN":
                    if (args.Count >= 7) AddMonsterFire(player, current, args);
                    return;
                case "SETMONSTERLOOTTOBAG":
                    if (player != null && !targetCurrent && args.Count == 2 && args[1] is "0" or "1")
                        player.MonsterLootToBag = args[1] == "1";
                    return;
                case "SCATTERBAGITEMS":
                    int rate = 100;
                    if (player == null || args.Count is < 2 or > 3 ||
                        (args.Count == 3 && (!int.TryParse(args[2], out rate) || rate < 0)))
                        return;
                    MonsterObject.ScatterScriptLoot(player, FindGomMonsterInfo(args[1]), rate);
                    return;
                case "MONITEMS":
                    direct?.ScriptReDrop(player);
                    return;
                case "SETMONBURSTITEMS":
                    if ((targetCurrent || args.Count == 3) && args.Count >= 3)
                    {
                        direct?.QueueScriptDrop(Envir.GetItemInfo(args[1]), MonNumber(args, 2), player);
                        return;
                    }
                    if (args.Count >= 5)
                    {
                        Map map = ScriptMonsterMap(player, current, args[1]);
                        ItemInfo info = Envir.GetItemInfo(args[3]);
                        foreach (var target in ScriptTargetMonsters(map, args[2], null, 0))
                            target.QueueScriptDrop(info, MonNumber(args, 4), player);
                    }
                    return;
                case "CHANGEMONREVIVALCOUNT":
                    if (args.Count >= 3 && (targetCurrent || args.Count < 5))
                        direct?.ChangeScriptLives(args[1], MonNumber(args, 2), MonNumber(args, 3) == 1);
                    else if (args.Count >= 5)
                    {
                        Map map = ScriptMonsterMap(player, current, args[1]);
                        foreach (var target in ScriptTargetMonsters(map, args[2], null, 0))
                            target.ChangeScriptLives(args[3], MonNumber(args, 4), MonNumber(args, 5) == 1);
                    }
                    return;
                case "KILLMON" when targetCurrent || args.Count == 1:
                    direct?.KillByScript(player);
                    return;
            }

            if (targetCurrent && direct != null)
            {
                if (command == "CHANGEMONABILITY") ChangeMonsterValue(direct, args, 1, appearance);
                else if (command == "RECALCMONABILITY") direct.RecalcScriptStats();
                else if (command == "SETMONDAMAGECAP") direct.SetScriptDamageCap(MonNumber(args, 1), MonNumber(args, 2));
                return;
            }

            if (args.Count < 3) return;
            Map selectedMap = ScriptMonsterMap(player, current, args[1]);
            Point? center = null;
            int radius = 0;
            if (command is "CHANGEMONABILITY" or "RECALCMONABILITY")
            {
                int start = command == "CHANGEMONABILITY" ? 7 : 3;
                if (args.Count > start && !args[start].Equals("ALL", StringComparison.OrdinalIgnoreCase))
                {
                    if (args.Count < start + 3) return;
                    center = new Point(MonNumber(args, start), MonNumber(args, start + 1));
                    radius = Math.Clamp(MonNumber(args, start + 2, 10), 0, 512);
                }
                else if (args.Count <= start && player?.CurrentMap == selectedMap)
                {
                    center = player.CurrentLocation;
                    radius = 10;
                }
            }

            foreach (var target in ScriptTargetMonsters(selectedMap, args[2], center, radius))
            {
                switch (command)
                {
                    case "CHANGEMONABILITY":
                        ChangeMonsterValue(target, args, 3, appearance);
                        break;
                    case "RECALCMONABILITY":
                        target.RecalcScriptStats();
                        break;
                    case "SETMONDAMAGECAP":
                        target.SetScriptDamageCap(MonNumber(args, 3), MonNumber(args, 4));
                        break;
                    case "RALLYMONSTERS":
                        Point point = new(MonNumber(args, 3), MonNumber(args, 4));
                        if (args.Count >= 5 && selectedMap.ValidPoint(point))
                            target.ScriptRally(point, MonNumber(args, 5, 30));
                        break;
                    case "KILLMON":
                        target.KillByScript(player);
                        break;
                }
            }
        }

        private static void ChangeMonsterValue(MonsterObject target, IList<string> args, int offset, Monster? appearance)
        {
            if (args.Count < offset + 3) return;
            string property = args[offset].ToUpperInvariant();
            string op = args[offset + 1];
            string raw = args[offset + 2];
            bool percent = MonNumber(args, offset + 3) == 1;
            if (property is "NAMECOLOR" or "NAMECOLOUR")
            {
                Color? colour = raw.Equals("RESET", StringComparison.OrdinalIgnoreCase) ? null : NpcLayout.ParseColour(raw);
                if (colour.HasValue || raw.Equals("RESET", StringComparison.OrdinalIgnoreCase))
                    target.SetScriptVisual(null, colour, false);
                return;
            }
            if (property is "APPR" or "APPEARANCE" or "IMAGE")
            {
                target.SetScriptVisual(appearance, null, true);
                return;
            }
            if (!int.TryParse(raw, out int value) || op is not ("=" or "+" or "-")) return;

            switch (property)
            {
                case "0":
                case "CURHP":
                    target.SetHP(MonsterObject.ScriptChange(target.HP, target.MaxHealth, op, value, percent, 0));
                    return;
                case "14":
                case "ATTACKSPEED":
                    target.ChangeScriptSpeed(false, op, value, percent);
                    return;
                case "15":
                case "MOVESPEED":
                    target.ChangeScriptSpeed(true, op, value, percent);
                    return;
                case "30":
                case "DURATION":
                    target.ChangeScriptExpiry(op, value);
                    return;
            }

            Stat? stat = property switch
            {
                "1" or "MAXHP" => Stat.HP,
                "3" or "MAXMP" => Stat.MP,
                "4" => Stat.MinAC, "5" => Stat.MaxAC, "6" => Stat.MinMAC, "7" => Stat.MaxMAC,
                "8" => Stat.MinDC, "9" => Stat.MaxDC, "10" => Stat.MinMC, "11" => Stat.MaxMC,
                "12" => Stat.MinSC, "13" => Stat.MaxSC,
                "2" => null,
                _ => NewStatInfo.TryParse(property, out Stat parsed) ? parsed : null
            };
            if (stat.HasValue && stat.Value != Stat.Hero && stat.Value != Stat.SkillGainMultiplier)
                target.ChangeScriptStat(stat.Value, op, value, percent);
        }

        private static void ApplyMonsterTaunt(PlayerObject player, IList<string> args, bool pet)
        {
            int index = MonNumber(args, 1);
            if (pet && (index < 0 || index >= player.Pets.Count)) return;
            MapObject target = pet ? player.Pets[index] : player;
            if (target.Dead || target.CurrentMap != player.CurrentMap) return;

            int range = Math.Clamp(MonNumber(args, pet ? 2 : 1, 5), 1, 50);
            int min = pet ? 0 : MonNumber(args, 2);
            int max = pet ? MonNumber(args, 3, ushort.MaxValue) : ushort.MaxValue;
            if (!pet && args.Count > 2 && args[2].Contains('|'))
            {
                var levels = args[2].Split('|');
                if (!int.TryParse(levels[0], out min) || !int.TryParse(levels[1], out max)) return;
            }

            int mode = MonNumber(args, pet ? 5 : 4);
            bool onlyIdle = MonNumber(args, pet ? 6 : 5) == 1;
            foreach (var monster in ScriptTargetMonsters(player.CurrentMap, "*", target.CurrentLocation, range))
            {
                if (monster.Master != null || monster == target || monster.Level < min || monster.Level > max ||
                    (onlyIdle && monster.Target != null) || !target.IsAttackTarget(monster)) continue;
                if (mode != 0)
                {
                    Point destination = mode == 3 ? target.Front :
                        mode == 2 ? Functions.PointMove(target.CurrentLocation, monster.Direction, 1) : target.CurrentLocation;
                    if (target.CurrentMap.ValidPoint(destination)) monster.Teleport(target.CurrentMap, destination, false);
                }
                monster.ScriptTaunt(target, 8);
            }
        }

        private static void AddMonsterFire(PlayerObject player, MonsterObject monster, IList<string> args)
        {
            Map map = ScriptMonsterMap(player, monster, args[1]);
            Point location = new(MonNumber(args, 2), MonNumber(args, 3));
            if (map == null || !map.ValidPoint(location)) return;
            int seconds = Math.Clamp(MonNumber(args, 5), 1, 300);
            int damage = Math.Clamp(MonNumber(args, 6), 1, 100000);
            MonsterFireZones.Add(map, location, MonNumber(args, 4, 5), seconds, damage, MonNumber(args, 7) == 1,
                Math.Clamp(MonNumber(args, 8), 0, 8), player);
        }
    }
}
