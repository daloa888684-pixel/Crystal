using System.Drawing;
using System.Globalization;
using Server.MirEnvir;

namespace Server.MirObjects;

/// <summary>
/// 老 GOM 常用判断和加减魔法（claude/gom-cmd2-basic）。
/// #IF
///   CHECKSLAVELEVEL 比较符 等级                宝宝的最高等级；没有宝宝不成立（PETLEVEL 没宝宝时算成立）
///   CHECKHUMINRANGE 地图 X Y 范围              自己在不在这一圈里；地图写 SELF = 当前地图
///   CHECKBAGGAGE [物品名]                      背包还放得下（有空格；写了物品名就看这件放不放得下）
///   CHECKNAMELISTPOSITION 文件 比较符 数 [变量]  自己在名单第几行（从 0 数，跳过空行和注释）；不在名单里不成立，变量 = 9999999
///   CHECKLUCKYPOINT [比较符] 数                幸运值；不写比较符 = 大于等于
/// #ACT
///   HUMANMP +|-|= 点数                         加、减、设定魔法值
///   ADDMPPER [+|-|=] 百分比 [0|1|2]            按最大魔法的比例；0 = 百分比 1 = 千分比 2 = 万分比；ADDHPPER 带符号的写法同理
/// </summary>
public partial class NPCSegment
{
    static partial void AddClassicGomChecks(Dictionary<string, ClassicGomCommand> table)
    {
        // 与 DUMMYCOUNT 一致，当前没有假人角色。保留条件本身，让 NOT、#OR 和分支照常执行。
        table["ISDUMMY"] = new("ISDUMMY", a => ClassicGomCount(a, 0, 0), Check: _ => false);

        table["CHECKSLAVELEVEL"] = new("CHECKSLAVELEVEL > 3",
            a => ClassicGomFirstError(ClassicGomCompareAt(a, 0), ClassicGomNumberAt(a, 1, 0, 255, "等级"), ClassicGomCount(a, 2, 2)),
            Check: call =>
            {
                var levels = call.Player.Pets.Where(pet => !pet.Dead).Select(pet => (long)pet.PetLevel).ToList();
                return call.Number(1, 0, 255, "等级", out long level) && levels.Count > 0 && call.Compare(0, levels.Max(), level);
            });

        table["CHECKHUMINRANGE"] = new("CHECKHUMINRANGE 地图 X Y 范围",
            a => ClassicGomFirstError(ClassicGomCount(a, 4, 4), ClassicGomNumberAt(a, 1, 0, short.MaxValue, "X 坐标"),
                ClassicGomNumberAt(a, 2, 0, short.MaxValue, "Y 坐标"), ClassicGomNumberAt(a, 3, 0, 500, "范围")),
            Check: call =>
            {
                var player = call.Player;
                if (player.CurrentMap == null || !call.Number(1, 0, short.MaxValue, "X 坐标", out long x) ||
                    !call.Number(2, 0, short.MaxValue, "Y 坐标", out long y) || !call.Number(3, 0, 500, "范围", out long range)) return false;
                Map map = VFMap(player, call.Text(0));
                if (map == null) call.Fail($"找不到地图「{call.Text(0)}」");
                return map != null && string.Equals(map.Info.FileName, player.CurrentMap.Info.FileName, StringComparison.OrdinalIgnoreCase) &&
                    Functions.InRange(player.CurrentLocation, new Point((int)x, (int)y), (int)range);
            });

        table["CHECKBAGGAGE"] = new("CHECKBAGGAGE [物品名]",
            a => ClassicGomCount(a, 0, 1),
            Check: call =>
            {
                if (call.Count == 0) return call.Player.Info.Inventory.Any(item => item == null);
                return FindGomItemInfo(call.Text(0)) is { } info &&
                    call.Player.CanGainItem(new UserItem(info) { Count = 1, CurrentDura = info.Durability, MaxDura = info.Durability });
            });

        table["M.CHECKNAMELIST"] = new("M.CHECKNAMELIST 名单文件", a => ClassicGomCount(a, 1, 1), Check: call =>
        {
            if (ScriptTriggers.CurrentTarget(call.Player, chosen: false) is not MonsterObject { Dead: false, Master: null } monster ||
                monster.CurrentMap != call.Player.CurrentMap)
                return false;
            string file = call.Text(0);
            if (!GomTextFiles.TryResolve(file, out string path, out string error)) call.Fail(error);
            else if (!File.Exists(path)) call.Fail($"找不到怪物名单文件 {file}");
            else if (GomTextFiles.PeekLines(path, out error) is not { } lines) call.Fail(error);
            else return lines.Any(line => !GomTextFiles.IsComment(line) && GomTextFiles.SameLine(line, monster.Info.Name));
            return false;
        });

        table["CHECKNAMELISTPOSITION"] = new("CHECKNAMELISTPOSITION 名单文件 < 10 P0",
            a => ClassicGomFirstError(a.Count == 0 ? "少写了名单文件" : null, ClassicGomCompareAt(a, 1), ClassicGomNumberAt(a, 2, 0, int.MaxValue, "行数"),
                ClassicGomCount(a, 3, 4), a.Count == 4 ? ClassicGomTargetAt(a, 3) : null),
            Check: call =>
            {
                if (!call.Number(2, 0, int.MaxValue, "行数", out long limit)) return false;
                long row = -1;
                if (!GomTextFiles.TryResolve(call.Text(0), out string path, out string error)) call.Fail(error);
                else if (!File.Exists(path)) call.Fail($"没有名单文件 {call.Text(0)}，当成不在名单里");
                else if (GomTextFiles.PeekLines(path, out error) is not { } lines) call.Fail(error);
                else
                {
                    long index = 0;
                    foreach (string line in lines)
                    {
                        if (string.IsNullOrWhiteSpace(line) || GomTextFiles.IsComment(line)) continue;
                        if (GomTextFiles.SameLine(line, call.Player.Name)) { row = index; break; }
                        index++;
                    }
                }
                if (call.Count > 3) call.Set(call.Name(3), row < 0 ? GomNotFound : row.ToString(CultureInfo.InvariantCulture));
                return row >= 0 && call.Compare(1, row, limit);
            });

        table["CHECKLUCKYPOINT"] = new("CHECKLUCKYPOINT 5 或 CHECKLUCKYPOINT > 5",
            a =>
            {
                if (a.Count == 1 && a[0][0] is not ('<' or '>' or '=' or '!') || a.Count > 0 && a[0].StartsWith("<$")) a.Insert(0, ">=");
                return ClassicGomFirstError(ClassicGomCompareAt(a, 0), ClassicGomNumberAt(a, 1, -1000, 1000, "幸运值"), ClassicGomCount(a, 2, 2));
            },
            Check: call => call.Number(1, -1000, 1000, "幸运值", out long luck) && call.Compare(0, call.Player.Stats[Stat.Luck], luck));

        table["HUMANMP"] = new("HUMANMP + 100（也能写 - 和 =）",
            a => ClassicGomFirstError(ClassicGomSignAt(a, 0), ClassicGomNumberAt(a, 1, 0, int.MaxValue, "点数"), ClassicGomCount(a, 2, 2)),
            Act: call =>
            {
                if (call.Number(1, 0, int.MaxValue, "点数", out long value)) ChangeClassicGomPool(call.Player, call.Text(0), value, mana: true);
            });

        table["ADDMPPER"] = new("ADDMPPER + 30 或 ADDMPPER 30",
            a =>
            {
                if (a.Count > 0 && a[0][0] is not ('+' or '-' or '=')) a.Insert(0, "+");
                return ClassicGomPercent(a);
            },
            Act: call => ChangeClassicGomPercent(call, mana: true));

        // 引擎原有的 ADDHPPER 是“百分比 [MP]”，只接手 GOM 带符号的写法。
        table["ADDHPPER"] = new("ADDHPPER + 30",
            a => a.Count == 0 || a[0] is not ("+" or "-" or "=") ? ClassicGomPassOn : ClassicGomPercent(a),
            Act: call => ChangeClassicGomPercent(call, mana: false));
    }

    private static string ClassicGomPercent(List<string> a) =>
        ClassicGomFirstError(ClassicGomSignAt(a, 0), ClassicGomNumberAt(a, 1, 0, 10000, "比例"), ClassicGomCount(a, 2, 3),
            a.Count == 3 ? ClassicGomNumberAt(a, 2, 0, 2, "模式") : null);

    /// <summary>加减符号；“+30”这种连写拆开。</summary>
    private static string ClassicGomSignAt(List<string> args, int index)
    {
        if (index >= args.Count) return "少写了参数";
        if (args[index].Length > 1 && args[index][0] is '+' or '-' or '=')
        {
            args.Insert(index + 1, args[index][1..]);
            args[index] = args[index][..1];
        }
        return args[index] is "+" or "-" or "=" ? null : $"符号「{args[index]}」不对，只能写 + - =";
    }

    private static void ChangeClassicGomPercent(ClassicGomCall call, bool mana)
    {
        long mode = 0;
        if (!call.Number(1, 0, 10000, "比例", out long rate) || call.Count > 2 && !call.Number(2, 0, 2, "模式", out mode)) return;
        long whole = call.Player.Stats[mana ? Stat.MP : Stat.HP];
        ChangeClassicGomPool(call.Player, call.Text(0), whole * rate / (mode == 0 ? 100 : mode == 1 ? 1000 : 10000), mana);
    }

    private static void ChangeClassicGomPool(PlayerObject player, string sign, long value, bool mana)
    {
        if (player.Dead) return;
        long current = mana ? player.MP : player.HP, whole = player.Stats[mana ? Stat.MP : Stat.HP];
        long target = Math.Clamp(sign switch { "+" => current + value, "-" => current - value, _ => value }, 0, whole);
        if (target == current) return;
        if (mana) player.ChangeMP((int)(target - current));
        else player.ChangeHP((int)(target - current));
    }
}
