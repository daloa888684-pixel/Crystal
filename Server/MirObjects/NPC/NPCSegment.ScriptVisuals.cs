using System.Drawing;
using System.Text.RegularExpressions;
using Server.MirEnvir;
using S = ServerPackets;

namespace Server.MirObjects
{
    public partial class NPCSegment
    {
        private const int VisualHealthLimit = 1_000_000;
        private const string VisualHealthFormat = "应写 + - = 其中一个，空一格，再写 0 至 1000000 的整数";

        private static bool ParseVisualAct(List<NPCActions> actions, string[] parts)
        {
            string name = parts[0].ToUpperInvariant();
            if (name == "SETICON")
            {
                try
                {
                    if (HeadIconCommand.TryRead(parts[1..], HeadIconLibrary, true, out var icon, out string reason))
                        actions.Add(new NPCActions(ActionType.ScriptVisual, icon.Script.Split(' ')));
                    else ScriptPoint.Reject(reason);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    ScriptPoint.Reject($"读取 {Path.Combine(Settings.EnvirPath, HeadIconCommand.ListFile)} 失败，{error.Message}");
                }
                return true;
            }
            // HUMANHP 没写符号的是百分比写法，由人物命令处理
            if (name == "HUMANHP" && parts.Length > 1 && parts[1].Length > 0 && !"+-=".Contains(parts[1][0])) return false;
            switch (name)
            {
                case "PLAYEFFECT":
                case "SCREENEFFECT":
                case "MAPEFFECT":
                case "CLEARPLAYEFFECT":
                case "CLEARSCREENEFFECT":
                case "DELMAPEFFECT":
                case "SCENEVIBRATION":
                case "SETSHADOWSHOW":
                case "SETBODYCOLOR":
                case "H.SETBODYCOLOR":
                    actions.Add(new NPCActions(ActionType.ScriptVisual, parts));
                    return true;
                case "HUMANHP":
                case "M.HUMANHP":
                    if (parts.Length < 3 || parts[1] is not ("+" or "-" or "=") ||
                        Regex.IsMatch(parts[2], @"^[+-]?\d+(?:\.\d+)?$") &&
                        (!int.TryParse(parts[2], out int literal) || literal is < 0 or > VisualHealthLimit))
                        ScriptPoint.Reject(VisualHealthFormat);
                    else
                        actions.Add(new NPCActions(ActionType.ScriptVisual, parts));
                    return true;
                default:
                    return false;
            }
        }

        // 原始数字库号仅在加载脚本时查顺序表。改写后的命令只保留库名，不在玩家使用时读文件。
        private static string HeadIconLibrary(int index)
        {
            string path = Path.Combine(Settings.EnvirPath, HeadIconCommand.ListFile);
            return File.Exists(path) ? File.ReadLines(path).ElementAtOrDefault(index) : null;
        }

        private static int Arg(List<string> args, int index, int fallback = 0)
            => index < args.Count && int.TryParse(args[index], out int value) ? value : fallback;

        private static bool Number(List<string> args, int index, int min, int max, out int value)
        {
            value = 0;
            return index < args.Count && int.TryParse(args[index], out value) && value >= min && value <= max;
        }

        private static S.ScriptVisual Animation(List<string> args, int start, S.ScriptVisualKind kind)
        {
            if (!Number(args, start, 0, 4, out int library) ||
                !Number(args, start + 1, 0, 999_999, out int first) ||
                !Number(args, start + 2, 1, 256, out int frames))
                return null;

            int repeat = 1;
            if (args.Count > start + 3 && (!int.TryParse(args[start + 3], out repeat) ||
                repeat < -1 || repeat == -1 && kind != S.ScriptVisualKind.MapEffect)) return null;

            return new S.ScriptVisual
            {
                Kind = kind,
                Library = library,
                FirstFrame = first,
                Frames = frames,
                Repeat = Math.Clamp(repeat, -1, 20),
                Interval = Math.Clamp(Arg(args, start + 4, 100), 16, 5000),
                Style = Arg(args, start + 5) == 0 ? 0 : 1
            };
        }

        private static void RunVisualAct(PlayerObject player, List<string> args, MonsterObject monster = null)
        {
            string name = args[0].ToUpperInvariant();
            switch (name)
            {
                case "SETICON":
                    if (player == null) ScriptPoint.Reject("SETICON 需要玩家。");
                    else if (HeadIconCommand.TryRead(args.Skip(1).ToArray(), _ => "", true, out var icon, out string problem))
                        player.SetHeadIcon(icon);
                    else ScriptPoint.Reject(problem);
                    return;
                case "HUMANHP":
                case "M.HUMANHP":
                    ApplyVisualHealth(name == "M.HUMANHP" ? (MapObject)monster ?? ScriptTriggers.CurrentTarget(player, chosen: false) : player == null ? monster : player, player, args);
                    return;
                case "MAPEFFECT":
                    PlayMapEffect(player, args);
                    return;
                case "DELMAPEFFECT":
                    ClearMapEffect(player, args);
                    return;
            }

            if (player?.CurrentMap == null) return;
            switch (name)
            {
                case "PLAYEFFECT":
                    var attached = Animation(args, 1, S.ScriptVisualKind.ActorEffect);
                    if (attached == null) return;
                    attached.ObjectId = player.ObjectID;
                    attached.Location = new Point(Math.Clamp(Arg(args, 7), -2048, 2048), Math.Clamp(Arg(args, 8), -2048, 2048));
                    attached.Style = (attached.Style == 0 ? 1 : 0) | (Arg(args, 9) == 1 ? 2 : 0);
                    ScriptVisuals.SendNearby(player.CurrentMap, player.CurrentLocation, attached);
                    return;
                case "SCREENEFFECT":
                    var screen = Animation(args, 3, S.ScriptVisualKind.ScreenEffect);
                    if (screen == null || !Number(args, 1, 0, 8191, out int x) || !Number(args, 2, 0, 8191, out int y)) return;
                    screen.Location = new Point(x, y);
                    if (args.Count > 9 && !Number(args, 9, 0, 1, out _)) return;
                    SendScreenVisual(player, screen, Arg(args, 9) == 1);
                    return;
                case "CLEARPLAYEFFECT":
                    ScriptVisuals.SendNearby(player.CurrentMap, player.CurrentLocation,
                        new S.ScriptVisual { Kind = S.ScriptVisualKind.ClearActorEffects, ObjectId = player.ObjectID });
                    return;
                case "CLEARSCREENEFFECT":
                    if (args.Count > 1 && !Number(args, 1, 0, 1, out _)) return;
                    SendScreenVisual(player, new S.ScriptVisual { Kind = S.ScriptVisualKind.ClearScreenEffects }, Arg(args, 1) == 1);
                    return;
                case "SCENEVIBRATION":
                    ShakeScene(player, args);
                    return;
                case "SETSHADOWSHOW":
                    if (args.Count == 3 && Number(args, 1, 0, 1, out int enabled) &&
                        Number(args, 2, 0, 86400, out int seconds))
                        player.SetRunTrail(enabled == 1, seconds);
                    return;
                case "SETBODYCOLOR":
                case "H.SETBODYCOLOR":
                    HumanObject target = name == "H.SETBODYCOLOR" ? player.Hero : player;
                    if (target?.Node == null || args.Count < 2) return;
                    if (name == "SETBODYCOLOR" && args.Count > 2 && !Number(args, 2, 0, 86400, out _)) return;
                    Color? colour = args[1] == "255" || args[1].Equals("DEFAULT", StringComparison.OrdinalIgnoreCase)
                        ? Color.Empty : NpcLayout.ParseColour(args[1]);
                    if (colour.HasValue)
                        target.SetScriptBodyColour(colour.Value, Math.Clamp(Arg(args, 2), 0, 86400));
                    return;
            }
        }

        private static void SendScreenVisual(PlayerObject player, S.ScriptVisual packet, bool everyone)
        {
            if (!everyone)
            {
                ScriptVisuals.Send(player, packet);
                return;
            }

            foreach (PlayerObject viewer in Envir.Players)
                ScriptVisuals.Send(viewer, packet);
        }

        private static Map VisualMap(PlayerObject player, string name)
        {
            Map current = player?.CurrentMap;
            if (name == "." || string.Equals(current?.Info.FileName, name, StringComparison.OrdinalIgnoreCase)) return current;
            return Envir.GetMapByNameAndInstance(name) ?? Envir.GetMap(name);
        }

        private static void PlayMapEffect(PlayerObject player, List<string> args)
        {
            var effect = Animation(args, 4, S.ScriptVisualKind.MapEffect);
            if (effect == null || !Number(args, 2, 0, short.MaxValue, out int x) || !Number(args, 3, 0, short.MaxValue, out int y)) return;
            Map map = VisualMap(player, args[1]);
            if (map == null || !map.ValidPoint(x, y)) return;

            effect.Location = new Point(x, y);
            string[] options = args.Count > 10 ? args[10].Split('|') : Array.Empty<string>();
            if (options.Length > 1 && (!int.TryParse(options[1], out int mode) || mode is < 0 or > 4)) return;
            if (options.Length > 2 && !int.TryParse(options[2], out _)) return;
            effect.Colour = int.TryParse(options.ElementAtOrDefault(0), out int light) ? Math.Clamp(light, 0, 5) * 2 : 0;
            int scope = int.TryParse(options.ElementAtOrDefault(1), out int visibility) ? visibility : 0;
            effect.EffectId = int.TryParse(options.ElementAtOrDefault(2), out int id) ? id : 0;

            foreach (PlayerObject viewer in map.Players)
            {
                bool visible = scope switch
                {
                    0 => true,
                    1 => player == viewer,
                    2 => player == viewer || player?.GroupMembers?.Contains(viewer) == true,
                    3 => player?.MyGuild != null && player.MyGuild == viewer.MyGuild,
                    4 => player?.MyGuild != null && viewer.MyGuild != null && player.MyGuild.IsEnemy(viewer.MyGuild),
                    _ => false
                };
                if (visible) ScriptVisuals.Send(viewer, effect);
            }
        }

        private static void ClearMapEffect(PlayerObject player, List<string> args)
        {
            Map map = player?.CurrentMap;
            if (map == null) return;
            string[] options = args[^1].Split('|');
            if (options.Length < 3 || options[1] is not ("0" or "1") || !int.TryParse(options[2], out int id)) return;
            var clear = new S.ScriptVisual { Kind = S.ScriptVisualKind.ClearMapEffects, EffectId = id, Value = options[1] == "1" ? 1 : 0 };
            foreach (PlayerObject viewer in map.Players) ScriptVisuals.Send(viewer, clear);
        }

        private static void ShakeScene(PlayerObject player, List<string> args)
        {
            if (!Number(args, 1, 0, 4, out int mode) || !Number(args, 2, 1, 3, out int intensity) ||
                args.Count > 3 && !Number(args, 3, 1, int.MaxValue, out _)) return;
            var packet = new S.ScriptVisual
            {
                Kind = S.ScriptVisualKind.Shake,
                Value = intensity,
                Repeat = Math.Clamp(Arg(args, 3, 1), 1, 20)
            };
            switch (mode)
            {
                case 0:
                case 1:
                    SendScreenVisual(player, packet, mode == 1);
                    break;
                case 2:
                    ScriptVisuals.SendNearby(player.CurrentMap, player.CurrentLocation, packet);
                    break;
                case 3:
                case 4:
                    Map target = mode == 3 ? player.CurrentMap : args.Count > 4 ? VisualMap(player, args[4]) : null;
                    if (target == null) return;
                    foreach (PlayerObject viewer in target.Players) ScriptVisuals.Send(viewer, packet);
                    break;
            }
        }

        private static void ApplyVisualHealth(MapObject target, PlayerObject source, List<string> args)
        {
            if (args.Count < 3 || args[1] is not ("+" or "-" or "=") || !Number(args, 2, 0, VisualHealthLimit, out int value))
            {
                ScriptPoint.Reject(VisualHealthFormat);
                return;
            }
            if (target == null || target.Dead) return;

            int hp = target is HumanObject human ? human.HP : ((MonsterObject)target).HP;
            int delta = args[1] switch
            {
                "+" => value,
                "-" => -value,
                "=" => value - hp,
                _ => 0
            };
            if (delta == 0) return;

            int count = Math.Clamp(Arg(args, 3, 1), 1, 20);
            int interval = Math.Clamp(Arg(args, 4, 500), 50, 60_000);
            int library = args[1] == "-" ? Arg(args, 5, -1) : -1;
            int firstFrame = Math.Clamp(Arg(args, 6), 0, 999_990);
            var tick = new ScriptHealthTicks(target, delta, count, interval, library, firstFrame);
            tick.Apply();
            if (tick.Remaining > 0 && source != null && !target.Dead) source.ScheduleScriptHealth(tick);
        }
    }

    internal sealed class ScriptHealthTicks(MapObject target, int delta, int count, int interval, int library, int firstFrame)
    {
        private readonly Map _map = target.CurrentMap;
        public int Remaining { get; private set; } = count;
        public long NextTick { get; private set; }

        public void Apply()
        {
            if (target.Dead || target.Node == null || target.CurrentMap != _map)
            {
                Remaining = 0;
                return;
            }
            int before;
            int after;
            if (target is HumanObject human)
            {
                before = human.HP;
                human.ChangeHP(delta);
                after = human.HP;
            }
            else
            {
                var monster = (MonsterObject)target;
                before = monster.HP;
                monster.ChangeHP(delta);
                after = monster.HP;
            }

            if (after < before && library >= 0 && library <= 4)
                ScriptVisuals.SendNearby(_map, target.CurrentLocation, new S.ScriptVisual
                {
                    Kind = S.ScriptVisualKind.Damage,
                    ObjectId = target.ObjectID,
                    Value = before - after,
                    Library = library,
                    FirstFrame = firstFrame
                });

            Remaining--;
            NextTick = Envir.Main.Time + interval;
        }
    }
}
