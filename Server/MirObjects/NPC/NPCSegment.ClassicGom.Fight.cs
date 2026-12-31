using System.Drawing;
using System.Globalization;
using System.Runtime.CompilerServices;
using Server.MirEnvir;
using Server.MirObjects.Monsters;

namespace Server.MirObjects;

/// <summary>
/// 老 GOM 有时间的伤害命令、范围切割和给一群人跑页面（claude/gom-cmd4-combat）。
/// #IF
///   ISDUPMODE [0|1]                          脚下还站着别人，1 = 只看玩家
/// #ACT
///   CHANGEDAMAGE 0|1|2 倍数 秒                打出去的伤害，0 全部 1 玩家 2 怪物，200 = 两倍，-1 = 一直到下线
///   STRUCKDAMAGEABSORB 怪物名|* 百分比 秒      怪打来的伤害少挨百分之几
///   PROTECTHP 至少 剩下 秒 0|1                血不少于“至少”时不会被一下打死，剩这么多，1 = 百分比
///   CHANGEHUMNEWVALUE 元素 数值 秒            临时元素
///   SETATTACKRANGE X Y 范围 目标 方式 值 [地图]  SETATTACHATTACK 编号 数  SETATTACKTARGETEFFECT …  STARTATTACK [0|1]
///   GOTOLABEL 模式 @页 [X Y 范围] 0|1 [变量…]   给队伍、行会、地图上的人跑页面，变量一起带过去
/// </summary>
public partial class NPCSegment
{
    private sealed class Sweep
    {
        public long Time;
        public Map Map;
        public Point Centre;
        public int Range, Kind, Mode, Power, Extra = -1, ExtraValue;
    }

    private static readonly ConditionalWeakTable<PlayerObject, Sweep> Sweeps = new();

    static partial void AddClassicGomFight(Dictionary<string, ClassicGomCommand> table)
    {
        table["ISDUPMODE"] = new("ISDUPMODE [0|1]", a => ClassicGomFirstError(ClassicGomCount(a, 0, 1), a.Count > 0 ? ClassicGomNumberAt(a, 0, 0, 1, "参数") : null), Check: call =>
        {
            long people = 0;
            if (call.Count > 0 && !call.Number(0, 0, 1, "参数", out people)) return false;
            var here = call.Player.CurrentMap?.GetCell(call.Player.CurrentLocation)?.Objects;
            return here != null && here.Any(ob => ob != call.Player && !ob.Dead && (ob is PlayerObject || people == 0 && ob is MonsterObject or HeroObject));
        });

        table["CHANGEDAMAGE"] = new("CHANGEDAMAGE 2 200 120（0 全部 1 玩家 2 怪物，200 是两倍，秒数 -1 是一直）",
            a => a.Count == 2 ? ClassicGomPassOn // 引擎原来的写法：对象 倍数
                : ClassicGomFirstError(ClassicGomCount(a, 3, 3), ClassicGomNumberAt(a, 0, 0, 2, "对象"), ClassicGomNumberAt(a, 1, 0, 100_000, "倍数"), ClassicGomNumberAt(a, 2, -1, int.MaxValue, "秒数")),
            Act: call =>
            {
                if (call.Number(0, 0, 2, "对象", out long target) && call.Number(1, 0, 100_000, "倍数", out long rate) && call.Number(2, -1, int.MaxValue, "秒数", out long seconds))
                    call.Player.SetClassicGomDamage((int)target, (int)rate, seconds);
            });

        table["STRUCKDAMAGEABSORB"] = new("STRUCKDAMAGEABSORB *|怪物名 80 360", a => a.Count == 2 ? ClassicGomPassOn // 引擎原来的写法：怪物名 点数
                : ClassicGomFirstError(ClassicGomCount(a, 3, 3), ClassicGomNumberAt(a, 1, 0, 100, "百分比"), ClassicGomNumberAt(a, 2, -1, int.MaxValue, "秒数")),
            Act: call =>
            {
                if (!call.Number(1, 0, 100, "百分比", out long percent) || !call.Number(2, -1, int.MaxValue, "秒数", out long seconds)) return;
                string name = call.Text(0);
                if (name != "*")
                {
                    if (FindGomMonsterInfo(name) is not { } info) { call.Stop(); return; }
                    name = info.Name;
                }
                call.Player.SetClassicGomAbsorb(name, (int)percent, seconds);
            });

        table["PROTECTHP"] = new("PROTECTHP 90 10 360 1", a => ClassicGomFirstError(ClassicGomCount(a, 3, 4), ClassicGomNumberAt(a, 0, 0, int.MaxValue, "至少"), ClassicGomNumberAt(a, 1, 0, int.MaxValue, "剩下"),
                ClassicGomNumberAt(a, 2, -1, int.MaxValue, "秒数"), a.Count > 3 ? ClassicGomNumberAt(a, 3, 0, 1, "是不是百分比") : null),
            Act: call =>
            {
                if (!call.Number(0, 0, int.MaxValue, "至少", out long least) || !call.Number(1, 0, int.MaxValue, "剩下", out long left) ||
                    !call.Number(2, -1, int.MaxValue, "秒数", out long seconds) || !ClassicGomOption(call, 3, 1, "是不是百分比", out int percent)) return;
                if (percent == 1 && (least > 100 || left > 100)) call.Fail("按百分比算，前两个数最大 100");
                else call.Player.SetClassicGomGuard(least, left, percent == 1, seconds);
            });

        table["CHANGEHUMNEWVALUE"] = new("CHANGEHUMNEWVALUE 0 10 100", a => a.Count != 3 ? ClassicGomPassOn // 四个的是引擎原来的写法
                : ClassicGomFirstError(a[0].Contains("<$") || ClassicGomElement(a[0]) != Stat.Unknown ? null : $"元素「{a[0]}」引擎没有，能用 0 到 8、11 到 16、20",
                    ClassicGomNumberAt(a, 1, 0, 65535, "数值"), ClassicGomNumberAt(a, 2, 0, int.MaxValue, "秒数")),
            Act: call =>
            {
                var element = ClassicGomElement(call.Text(0));
                if (element == Stat.Unknown) call.Fail($"元素「{call.Text(0)}」引擎没有，能用 0 到 8、11 到 16、20");
                else if (call.Number(1, 0, Math.Max(100, EtElementCatalog.TimedLimit(element)), "数值", out long value) && call.Number(2, 0, int.MaxValue, "秒数", out long seconds))
                    call.Player.ChangeEtTimedElement(PlayerObject.ClassicElementSource, element, "=", seconds == 0 ? 0 : (int)value, Envir.Time + seconds * 1000);
            });

        AddClassicGomSweep(table);
        AddClassicGomCrowd(table);
    }

    /// <summary>老 GOM 的元素编号，12 往后和引擎原来那套编号不一样。</summary>
    private static Stat ClassicGomElement(string text) => int.TryParse(text.Trim('"'), NumberStyles.None, CultureInfo.InvariantCulture, out int id) ? id switch
    {
        >= 0 and <= 8 => EtElementCatalog.Resolve(id),
        11 => Stat.EtCriticalResistance,
        12 => Stat.EtResistParalysis,
        13 => Stat.EtPreventRevival,
        14 => Stat.EtResistToxins,
        15 => Stat.EtResistFreeze,
        16 => Stat.EtResistWeb,
        20 => Stat.EtFatalChance,
        _ => Stat.Unknown,
    } : Stat.Unknown;

    #region 范围切割

    private static void AddClassicGomSweep(Dictionary<string, ClassicGomCommand> table)
    {
        table["SETATTACKRANGE"] = new("SETATTACKRANGE X Y 范围 目标 方式 值 [地图]", a => ClassicGomFirstError(ClassicGomCount(a, 6, 7), ClassicGomNumberAt(a, 0, 0, short.MaxValue, "X 坐标"),
                ClassicGomNumberAt(a, 1, 0, short.MaxValue, "Y 坐标"), ClassicGomNumberAt(a, 2, 0, 20, "范围"), ClassicGomNumberAt(a, 3, 0, 2, "目标"), ClassicGomNumberAt(a, 4, 0, 4, "方式"),
                ClassicGomNumberAt(a, 5, 1, int.MaxValue, "值")),
            Act: call =>
            {
                Sweeps.Remove(call.Player);
                if (!call.Number(0, 0, short.MaxValue, "X 坐标", out long x) || !call.Number(1, 0, short.MaxValue, "Y 坐标", out long y) || !call.Number(2, 0, 20, "范围", out long range) ||
                    !call.Number(3, 0, 2, "目标", out long kind) || !call.Number(4, 0, 4, "方式", out long mode) || !call.Number(5, 1, int.MaxValue, "值", out long power)) return;
                var map = call.Count > 6 ? VFMap(call.Player, call.Text(6)) : call.Player.CurrentMap;
                if (map == null) call.Fail($"找不到地图「{call.Text(6)}」");
                else if (mode is 0 or 1 && power > 100) call.Fail("按百分比切，值最大 100");
                else Sweeps.Add(call.Player, new Sweep { Time = Envir.Time, Map = map, Centre = new((int)x, (int)y), Range = (int)range, Kind = (int)kind, Mode = (int)mode, Power = (int)power });
            });

        table["SETATTACHATTACK"] = new("SETATTACHATTACK 编号 数（0 红毒 1 绿毒 2 麻痹 3 冰冻 4 推开 5 吸血 6 吸蓝 7 蛛网）",
            a => ClassicGomFirstError(ClassicGomCount(a, 2, 2), ClassicGomNumberAt(a, 0, 0, 7, "编号"), ClassicGomNumberAt(a, 1, 1, 3600, "数")),
            Act: call =>
            {
                if (!call.Number(0, 0, 7, "编号", out long extra) || !call.Number(1, 1, 3600, "数", out long value)) return;
                if (ClassicGomSweep(call) is { } sweep) (sweep.Extra, sweep.ExtraValue) = ((int)extra, (int)value);
            });

        // 特效要用老客户端补丁里的图，这里收下不放。
        table["SETATTACKTARGETEFFECT"] = new("SETATTACKTARGETEFFECT 文件 开始 张数 速度 …", a => ClassicGomCount(a, 4, 8), Act: _ => { });

        table["STARTATTACK"] = new("STARTATTACK [0|1]", a => ClassicGomFirstError(ClassicGomCount(a, 0, 1), a.Count > 0 ? ClassicGomNumberAt(a, 0, 0, 1, "模式") : null), Act: call =>
        {
            var player = call.Player;
            if (!ClassicGomOption(call, 0, 1, "模式", out int counted) || ClassicGomSweep(call) is not { } sweep) return;
            Sweeps.Remove(player);
            // 和 DELMONHP 用同一套切割：值 方式 嘲讽 目标 基数 数字
            string[] plan = ["STARTATTACK", $"{sweep.Power}", $"{sweep.Mode switch { 1 => 2, 2 => 1, var same => same }}", "0", $"{(sweep.Kind == 2 ? 3 : sweep.Kind)}", "0", "1"];
            if (!ClassicGomCutPlan(new ClassicGomCall(call.Segment, player, [.. plan], [.. plan]), 1, 3, out var cut)) return;
            foreach (var target in ClassicGomObjects(sweep.Map, sweep.Centre, sweep.Range))
            {
                if (target == player) continue;
                long before = target.Health;
                cut(target, counted == 0);
                long lost = before - target.Health;
                if (lost > 0) ClassicGomExtra(player, target, sweep, lost);
            }
        });
    }

    private static Sweep ClassicGomSweep(ClassicGomCall call)
    {
        if (Sweeps.TryGetValue(call.Player, out var sweep) && sweep.Time == Envir.Time) return sweep;
        call.Fail("前面要先写 SETATTACKRANGE，写在同一页里");
        return null;
    }

    private static void ClassicGomExtra(PlayerObject player, MapObject target, Sweep sweep, long lost)
    {
        int gain = (int)Math.Min(int.MaxValue, lost * Math.Min(sweep.ExtraValue, 100) / 100);
        if (sweep.Extra == 5 && !player.Dead)
        {
            int before = player.HP;
            player.ChangeHP(gain);
            player.ShowDrain(before);
        }
        else if (sweep.Extra == 6 && !player.Dead) player.ChangeMP(gain);
        // 城门、城墙、守城弓箭手只掉血：推开、中毒这些都不给。
        if (target.Dead || target.Node == null || target is Wall or CastleGate or ConquestArcher) return;
        if (sweep.Extra == 4)
        {
            var away = target.CurrentLocation == sweep.Centre ? player.Direction : Functions.DirectionFromPoint(sweep.Centre, target.CurrentLocation);
            target.Pushed(player, away, Math.Min(sweep.ExtraValue, 10));
            return;
        }
        if (sweep.Extra == 7 && EtElementCatalog.Resist(target, Stat.EtResistWeb)) return;
        PoisonType poison = sweep.Extra switch { 0 => PoisonType.Red, 1 => PoisonType.Green, 2 => PoisonType.Paralysis, 3 => PoisonType.Frozen, 7 => PoisonType.Slow, _ => PoisonType.None };
        if (poison == PoisonType.None) return;
        target.ApplyPoison(new Poison { Owner = player, PType = poison, Duration = sweep.ExtraValue, TickSpeed = 1000, IsSpiderWeb = sweep.Extra == 7,
            Value = poison == PoisonType.Green ? Math.Max(1, player.GetAttackPower(player.Stats[Stat.MinSC], player.Stats[Stat.MaxSC]) / 5) : 0 }, player);
    }

    #endregion

    #region 给一群人跑页面

    private static void AddClassicGomCrowd(Dictionary<string, ClassicGomCommand> table)
    {
        // 模式 3 5 6 7 8 后面带 X Y 范围。
        static bool Ranged(string mode) => mode.Trim('"') is "3" or "5" or "6" or "7" or "8";

        table["GOTOLABEL"] = new("GOTOLABEL 0 @页 1 [变量…]，GOTOLABEL 3 @页 X Y 范围 1 [变量…]",
            a =>
            {
                if (a.Count == 2 && a[0] is "0" or "1" or "2" || a.Count == 3 && a[0] == "3") return ClassicGomPassOn; // 引擎原来的写法
                if (a.Count < 2) return "少写了参数";
                int first = Ranged(a[0]) ? 5 : 2;
                return ClassicGomFirstError(ClassicGomNumberAt(a, 0, 0, 8, "模式"), a[1].StartsWith('@') ? null : $"「{a[1]}」不是页名，要写 @页", ClassicGomCount(a, first, first + 5),
                    first == 5 ? ClassicGomFirstError(ClassicGomNumberAt(a, 2, 0, short.MaxValue, "X 坐标"), ClassicGomNumberAt(a, 3, 0, short.MaxValue, "Y 坐标"), ClassicGomNumberAt(a, 4, 0, 100, "范围")) : null,
                    a.Count > first ? ClassicGomNumberAt(a, first, 0, a.Count == 3 && a[0].Contains("<$") ? short.MaxValue : 1, "包不包含自己") : null,
                    ClassicGomFirstError([.. Enumerable.Range(first + 1, Math.Max(0, a.Count - first - 1)).Select(i => ClassicGomTargetAt(a, i))]));
            },
            // 不登记页名：登记了会给没写的页补一张空的，就轮不到 00Default 里的那一页。
            Act: call =>
            {
                var player = call.Player;
                if (player.CurrentMap == null) return;
                if (ScriptTriggers.IsEtRoutedPage(player)) { call.Fail("这一页是被 GOTOLABEL 叫来跑的，里面不能再叫人，不然会没完没了"); return; }
                if (!call.Number(0, 0, 8, "模式", out long mode)) return;
                if (call.Count == 2 && mode < 3 || call.Count == 3 && mode == 3) // 模式写成变量，参数个数是引擎原来的写法
                {
                    call.Segment.RouteEtLabel(player, ["GOTOLABEL", $"{mode}", call.Name(1), .. call.Count == 3 ? new[] { call.Text(2) } : []]);
                    return;
                }
                int first = Ranged(call.Text(0)) ? 5 : 2;
                if (!ClassicGomOption(call, first, 1, "包不包含自己", out int others)) return;
                IEnumerable<PlayerObject> crowd = mode switch
                {
                    0 or 6 => player.GroupMembers ?? [player],
                    1 or 7 => player.MyGuild == null ? [player] : EtGuildMembers(player),
                    _ => player.CurrentMap.Players,
                };
                if (first == 5)
                {
                    if (!call.Number(2, 0, short.MaxValue, "X 坐标", out long x) || !call.Number(3, 0, short.MaxValue, "Y 坐标", out long y) || !call.Number(4, 0, 100, "范围", out long range)) return;
                    crowd = InEtRange(crowd, player.CurrentMap, new Point((int)x, (int)y), (int)range);
                }
                if (mode == 5) crowd = crowd.Where(other => other == player || other.AMode != player.AMode);

                string key = $"[{call.Name(1)}]".ToUpperInvariant();
                var script = NPCScript.Get(player.NPCScriptID);
                if (script?.FindEtFlowPage(key) == null) script = Envir.DefaultNPC;
                if (script?.FindEtFlowPage(key) == null) { call.Fail($"没有 {key} 这一页"); return; }

                var carried = Enumerable.Range(first + 1, Math.Max(0, call.Count - first - 1)).Select(call.Name).Select(name => (Name: name, Value: ClassicGomVariableText(player, name))).ToArray();
                var chosen = crowd.Where(other => other?.Node != null && !(others == 1 && other == player)).Distinct().ToArray();
                foreach (var other in chosen)
                {
                    if (other == player) continue;
                    var opposite = new ClassicGomCall(call.Segment, other, ["GOTOLABEL"], ["GOTOLABEL"]);
                    foreach (var (name, value) in carried) opposite.Set(name, value);
                }
                ScriptTriggers.QueueEtRoutedPage(player, script, key, chosen);
            });
    }

    private static string ClassicGomVariableText(PlayerObject player, string name) => ScriptVars.TryParseVar(name, out var variable) ? ScriptVars.GetString(player, variable)
        : player.NPCVar.Find(pair => pair.Key.Equals(name, StringComparison.OrdinalIgnoreCase)).Value ?? (name[0] is 'S' or 's' ? string.Empty : "0");

    #endregion
}
