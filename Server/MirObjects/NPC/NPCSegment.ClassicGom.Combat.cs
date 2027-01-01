using System.Drawing;
using System.Globalization;
using System.Text.RegularExpressions;
using Server.MirEnvir;

namespace Server.MirObjects;

/// <summary>
/// 老 GOM 攻击触发里用的命令和变量（claude/gom-cmd3-combat）。触发页面见 ScriptTriggers.ClassicGom.cs。
/// “当前对象” = 触发页面里的对方；不在触发里，就是 SETCURRTARGET 定的那个人。
/// #IF
///   CHECKHITMONNAME 怪物名                     正在打的是不是这种怪
///   CHECKKILLSLAVE                            写在杀怪触发里：这只怪是不是宝宝打死的
///   M.CHECKMONADDBYTE 标识号 比较符 值          正在打的怪的标识（0-9 号，值 0-255）
/// #ACT
///   SETCURRTARGET [人物名]                     定当前对象；不写、不在线 = 清空
///   MOV|INC|DEC &lt;$CSTR(变量)&gt; 值              改当前对象的变量；&lt;$STR(变量)&gt; 改自己的
///   M.DELMONHP 值 方式 嘲讽 目标 基数 数字 模式   切割当前对象的血
///   DELMONHPEX 值 方式 嘲讽 0 X Y 范围 目标 基数 数字   切割一圈
///   M.SETMONADDBYTE 标识号 值 [秒]、M.GETMONADDBYTE 标识号 变量
///   SETRANGEMONADDBYTE 地图 X Y 范围 怪物名|* 标识号 值 [秒]
///   MAGICDISABLED                             写在 [@Magic技能号] 里：不让放
/// 文字里：&lt;$C.变量&gt; &lt;$CSTR(变量)&gt; &lt;$CHUMAN(名字)&gt; &lt;$CGUILD(名字)&gt; &lt;$CURRRTARGETNAME&gt; &lt;$CURRRUSEMAGICID&gt; &lt;$CURRRSLAVENAME&gt;
///   &lt;$KILLMONNAMEEX&gt; &lt;$KILLMONXEX&gt; &lt;$KILLMONYEX&gt; &lt;$GOLDCOUNT&gt; &lt;$X&gt; &lt;$Y&gt;
/// </summary>
public partial class NPCSegment
{
    static partial void AddClassicGomCombat(Dictionary<string, ClassicGomCommand> table)
    {
        table["CHECKHITMONNAME"] = new("CHECKHITMONNAME 怪物名",
            a =>
            {
                PlayerObject.GomTrackHits = true;
                return ClassicGomCount(a, 1, 1);
            },
            Check: call => MonsterMatches(ScriptTriggers.CurrentTarget(call.Player, chosen: false) is { } target
                ? (target as MonsterObject)?.Info : call.Player.GomLastHitMonster, call.Text(0)));

        table["CHECKKILLSLAVE"] = new("CHECKKILLSLAVE（写在杀怪触发里）", a => ClassicGomCount(a, 0, 0),
            Check: call => ScriptTriggers.TryGetArg(call.Player, "KILLBYSLAVE", out string pet) && pet == "1");

        table["M.CHECKMONADDBYTE"] = new("M.CHECKMONADDBYTE 1 = 100",
            a => ClassicGomFirstError(ClassicGomNumberAt(a, 0, 0, 9, "标识号"), ClassicGomCompareAt(a, 1), ClassicGomNumberAt(a, 2, 0, 255, "标识值"), ClassicGomCount(a, 3, 3)),
            Check: call => call.Number(0, 0, 9, "标识号", out long slot) && call.Number(2, 0, 255, "标识值", out long value) &&
                TriggerMonster(call.Player, null) is { } monster && call.Compare(1, monster.GetClassicGomMark((int)slot), value));

        table["SETCURRTARGET"] = new("SETCURRTARGET 人物名", a => ClassicGomCount(a, 0, 1),
            Act: call =>
            {
                string name = call.Text(0).Trim();
                ScriptTriggers.ChooseTarget(call.Player, name.Length == 0 ? null : Envir.GetPlayer(name));
            });

        foreach (string name in new[] { "MOV", "INC", "DEC" })
            table[name] = new($"{name} <$CSTR(S1)> 值", a => a.Count > 0 && (ClassicGomWrapped.IsMatch(a[0]) || a.Count > 1 && ClassicGomConst.IsMatch(a[1])) ? ClassicGomCount(a, 1, 64) : ClassicGomPassOn,
                World: true, FreeText: true, Act: call => ChangeWrappedVariable(call, name));

        table["M.DELMONHP"] = new("M.DELMONHP 值 [方式0-4] [0|1] [目标0-3] [基数] [0|1] [0|1]",
            a => ClassicGomFirstError(ClassicGomCount(a, 1, 7), ClassicGomCutArgs(a, 1, 3), a.Count > 6 ? ClassicGomNumberAt(a, 6, 0, 1, "模式") : null),
            Act: call =>
            {
                if (!ClassicGomCutPlan(call, 1, 3, out var cut) || !ClassicGomOption(call, 6, 1, "模式", out int quiet)) return;
                if ((ScriptTriggers.CurrentTarget(call.Player, chosen: false) ?? TriggerMonster(call.Player, null)) is { } target) cut(target, quiet == 1);
            });

        table["DELMONHPEX"] = new("DELMONHPEX 值 方式 0 0 X Y 范围 [目标0-3] [基数] [0|1]",
            a => a.Count < 7 || !int.TryParse(a[1], out int mode) || mode is < 0 or > 4 ? ClassicGomPassOn // 引擎原来的写法第二个是怪物名
                : ClassicGomFirstError(ClassicGomCount(a, 7, 10), ClassicGomCutArgs(a, 1, 7), ClassicGomNumberAt(a, 3, 0, 1, "范围中心"),
                    ClassicGomNumberAt(a, 4, 0, short.MaxValue, "X 坐标"), ClassicGomNumberAt(a, 5, 0, short.MaxValue, "Y 坐标"), ClassicGomNumberAt(a, 6, 0, 20, "范围")),
            Act: call =>
            {
                var player = call.Player;
                if (player.CurrentMap == null || !ClassicGomCutPlan(call, 1, 7, out var cut) || !call.Number(3, 0, 1, "范围中心", out long around) ||
                    !call.Number(4, 0, short.MaxValue, "X 坐标", out long x) || !call.Number(5, 0, short.MaxValue, "Y 坐标", out long y) || !call.Number(6, 0, 20, "范围", out long range)) return;
                Point centre = new((int)x, (int)y);
                if (around == 1)
                {
                    if (ScriptTriggers.CurrentTarget(player, chosen: false) is not { } target || target.CurrentMap != player.CurrentMap) return;
                    centre = target.CurrentLocation;
                }
                foreach (var target in ClassicGomObjects(player.CurrentMap, centre, (int)range)) cut(target, false);
            });

        table["M.SETMONADDBYTE"] = new("M.SETMONADDBYTE 标识号 值 [秒]",
            a => ClassicGomFirstError(ClassicGomCount(a, 2, 3), ClassicGomMarkArgs(a, 0)),
            Act: call =>
            {
                if (ClassicGomMarkValues(call, 0, out int slot, out int value, out int seconds)) TriggerMonster(call.Player, null)?.SetClassicGomMark(slot, value, seconds);
            });

        table["M.GETMONADDBYTE"] = new("M.GETMONADDBYTE 标识号 N1",
            a => ClassicGomFirstError(ClassicGomCount(a, 2, 2), ClassicGomNumberAt(a, 0, 0, 9, "标识号"), ClassicGomTargetAt(a, 1)),
            Act: call =>
            {
                if (call.Number(0, 0, 9, "标识号", out long slot)) call.Set(call.Name(1), TriggerMonster(call.Player, null)?.GetClassicGomMark((int)slot) ?? 0);
            });

        table["SETRANGEMONADDBYTE"] = new("SETRANGEMONADDBYTE 地图 X Y 范围 怪物名|* 标识号 值 [秒]",
            a => a.Count < 7 ? ClassicGomPassOn // 引擎原来的写法是六个：地图 怪物名 X Y 范围 值
                : ClassicGomFirstError(ClassicGomCount(a, 7, 8), ClassicGomNumberAt(a, 1, 0, short.MaxValue, "X 坐标"),
                    ClassicGomNumberAt(a, 2, 0, short.MaxValue, "Y 坐标"), ClassicGomNumberAt(a, 3, 0, 100, "范围"), ClassicGomMarkArgs(a, 5)),
            Act: call =>
            {
                if (!call.Number(1, 0, short.MaxValue, "X 坐标", out long x) || !call.Number(2, 0, short.MaxValue, "Y 坐标", out long y) ||
                    !call.Number(3, 0, 100, "范围", out long range) || !ClassicGomMarkValues(call, 5, out int slot, out int value, out int seconds)) return;
                if (VFMap(call.Player, call.Text(0)) is not { } map)
                {
                    call.Fail($"找不到地图「{call.Text(0)}」");
                    return;
                }
                foreach (var monster in MatchingMonsters(map, call.Text(4), new Point((int)x, (int)y), (int)range)) monster.SetClassicGomMark(slot, value, seconds);
            });

        table["MAGICDISABLED"] = new("MAGICDISABLED（写在 [@Magic技能号] 里）", a => ClassicGomCount(a, 0, 0),
            Act: call =>
            {
                if (!ScriptTriggers.DisableMagic(call.Player)) call.Fail("MAGICDISABLED 只能写在 [@Magic技能号] 里");
            });
    }

    #region 切割

    /// <param name="at">“方式”在第几个，后面一个是“嘲讽”。</param>
    /// <param name="kindAt">“目标”在第几个，后面两个是“基数”和“数字”。</param>
    private static string ClassicGomCutArgs(List<string> args, int at, int kindAt) => ClassicGomFirstError(ClassicGomNumberAt(args, 0, 1, int.MaxValue, "切割值"),
        args.Count > at ? ClassicGomNumberAt(args, at, 0, 4, "方式") : null, args.Count > at + 1 ? ClassicGomNumberAt(args, at + 1, 0, 1, "嘲讽") : null,
        args.Count > kindAt ? ClassicGomNumberAt(args, kindAt, 0, 3, "目标") : null, args.Count > kindAt + 1 ? ClassicGomNumberAt(args, kindAt + 1, 0, int.MaxValue, "基数") : null,
        args.Count > kindAt + 2 ? ClassicGomNumberAt(args, kindAt + 2, 0, 1, "数字") : null);

    /// <summary>可以不写的参数，不写就是 0。</summary>
    private static bool ClassicGomOption(ClassicGomCall call, int index, long max, string what, out int value)
    {
        value = 0;
        if (index >= call.Count) return true;
        if (!call.Number(index, 0, max, what, out long number)) return false;
        value = (int)number;
        return true;
    }

    private static bool ClassicGomCutPlan(ClassicGomCall call, int at, int kindAt, out Action<MapObject, bool> cut)
    {
        cut = null;
        var player = call.Player;
        if (!call.Number(0, 1, int.MaxValue, "切割值", out long power) || !ClassicGomOption(call, at, 4, "方式", out int mode) ||
            !ClassicGomOption(call, at + 1, 1, "嘲讽", out int taunted) || !ClassicGomOption(call, kindAt, 3, "目标", out int kind) ||
            !ClassicGomOption(call, kindAt + 1, int.MaxValue, "基数", out int part) || !ClassicGomOption(call, kindAt + 2, 1, "数字", out int shown)) return false;

        cut = (target, quiet) =>
        {
            if (target.Dead || target.Node == null || !target.IsAttackTarget(player) || target is MonsterObject beast && !beast.ClassicGomCuttable(player)) return;
            if (kind != 0 && kind != target switch { PlayerObject => 1, HeroObject => 2, MonsterObject => 3, _ => -1 }) return;
            if (taunted == 1 && target is MonsterObject { ScriptTaunted: false }) return;

            long amount = mode switch
            {
                0 => target.Health * power / Math.Max(100, part),
                1 => power,
                2 => target.MaxHealth * power / Math.Max(100, part),
                3 => target.MaxHealth * power / 1000,
                _ => target.MaxHealth * power / 10000,
            };
            int loss = (int)Math.Min(target.Health, amount);
            if (loss <= 0) return;
            if (target is MonsterObject monster) monster.ClassicGomCut(player, loss);
            else if (target is HumanObject human)
            {
                // 被切割死的，算谁杀的看这两个；模式 1 不算人杀的，没有 PK 值。
                (human.LastHitter, human.LastHitTime) = quiet ? (null, 0) : (player, Envir.Time + 10000);
                human.ChangeHP(-loss);
            }
            if (shown == 1) target.BroadcastDamageIndicator(DamageType.Hit, -loss, CombatNumber.Cut);
        };
        return true;
    }

    private static List<MapObject> ClassicGomObjects(Map map, Point centre, int range)
    {
        var found = new List<MapObject>();
        for (int y = Math.Max(0, centre.Y - range); y <= Math.Min(map.Height - 1, centre.Y + range); y++)
            for (int x = Math.Max(0, centre.X - range); x <= Math.Min(map.Width - 1, centre.X + range); x++)
                if (map.ValidPoint(x, y) && map.GetCell(x, y).Objects is { } here)
                    found.AddRange(here.Where(ob => !ob.Dead && ob is MonsterObject or HumanObject));
        return found;
    }

    #endregion

    #region 怪物标识

    private static string ClassicGomMarkArgs(List<string> args, int at) => ClassicGomFirstError(ClassicGomNumberAt(args, at, 0, 9, "标识号"),
        ClassicGomNumberAt(args, at + 1, 0, 255, "标识值"), args.Count > at + 2 ? ClassicGomNumberAt(args, at + 2, 0, int.MaxValue / 1000, "秒数") : null);

    private static bool ClassicGomMarkValues(ClassicGomCall call, int at, out int slot, out int value, out int seconds)
    {
        (slot, value, seconds) = (0, 0, 0);
        if (!call.Number(at, 0, 9, "标识号", out long first) || !call.Number(at + 1, 0, 255, "标识值", out long second) ||
            !ClassicGomOption(call, at + 2, int.MaxValue / 1000, "秒数", out seconds)) return false;
        (slot, value) = ((int)first, (int)second);
        return true;
    }

    #endregion

    #region 当前对象的变量

    private static readonly Regex ClassicGomWrapped = new(@"^<\$(C?)STR\(\s*([^()<>]+?)\s*\)>$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex ClassicGomOppositeText = new(@"<\$C(?:\.([A-Za-z0-9_.]+(?:\([^()<>]*\))?)|(STR|HUMAN|GUILD)\(([^()<>]+)\))>", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>MOV &lt;$STR(S1)&gt; 值 改自己的，MOV &lt;$CSTR(S1)&gt; 值 改当前对象的。不带壳的写法还走原来的代码。</summary>
    private static void ChangeWrappedVariable(ClassicGomCall call, string command)
    {
        var wrapped = ClassicGomWrapped.Match(call.Name(0));
        string name = wrapped.Success ? wrapped.Groups[2].Value : call.Name(0);
        bool lasting = ScriptVars.TryParseVar(name, out var variable);
        if (!lasting && !ClassicGomTempVar.IsMatch(name))
        {
            call.Fail($"「{name}」不是变量，要写 S1、U1、T1 这样的变量名");
            return;
        }
        var other = call.Player;
        if (wrapped.Groups[1].Length > 0 && (other = ScriptTriggers.CurrentTarget(call.Player) as PlayerObject) == null)
        {
            if (command == "DEC") call.Stop(); // 对方是怪物，或者没有当前对象：没扣到就不能照给
            return;
        }
        var opposite = new ClassicGomCall(call.Segment, other, [command, name], [command, name]);
        bool isText = lasting ? variable.IsString : name[0] is 'S' or 's';
        string value = call.TextFrom(1);
        if (command != "MOV" && !isText)
        {
            if (!ClassicGomRead(opposite, name, out long before)) { call.Stop(); return; }
            long step = 1;
            if (call.Count > 1 && !call.Number(1, long.MinValue, long.MaxValue, "数值", out step)) return;
            try { value = checked(command == "INC" ? before + step : before - step).ToString(CultureInfo.InvariantCulture); }
            catch (OverflowException) { call.Fail("算出来的数太大，没有改"); return; }
        }
        else if (command != "MOV")
        {
            string before = lasting ? ScriptVars.GetString(other, variable)
                : other?.NPCVar.Find(pair => pair.Key.Equals(name, StringComparison.OrdinalIgnoreCase)).Value ?? string.Empty;
            value = command == "INC" ? before + value : value.Length == 0 ? before : before.Replace(value, string.Empty);
        }
        opposite.Set(name, value);
        if (opposite.Failed) call.Stop();
    }

    /// <summary>&lt;$C.变量&gt; 换成对方身上的内容。</summary>
    private string ReplaceOppositeTokens(PlayerObject player, string text)
    {
        if (!text.Contains("<$C", StringComparison.OrdinalIgnoreCase)) return text;
        return ClassicGomOppositeText.Replace(text, match =>
        {
            var target = ScriptTriggers.CurrentTarget(player);
            string name = match.Groups[1].Value;
            if (target is PlayerObject other && other != player)
                return ReplaceValue(other, name.Length > 0 ? $"<${name}>" : $"<${match.Groups[2].Value}({match.Groups[3].Value})>");
            if (target is PlayerObject) return ReplaceValue(player, name.Length > 0 ? $"<${name}>" : $"<${match.Groups[2].Value}({match.Groups[3].Value})>");
            if (target == null || name.Length == 0) return string.Empty;
            return name.ToUpperInvariant() switch
            {
                "USERNAME" => target is MonsterObject monster ? monster.Info.GameName : target.Name,
                "LEVEL" => target.Level.ToString(CultureInfo.InvariantCulture),
                "HP" => target.Health.ToString(CultureInfo.InvariantCulture),
                "MAXHP" => target.MaxHealth.ToString(CultureInfo.InvariantCulture),
                "MAP" => target.CurrentMap?.Info?.FileName ?? string.Empty,
                "X" => target.CurrentLocation.X.ToString(CultureInfo.InvariantCulture),
                "Y" => target.CurrentLocation.Y.ToString(CultureInfo.InvariantCulture),
                _ => string.Empty,
            };
        });
    }

    static partial void AddClassicGomCombatTokens(Dictionary<string, Func<PlayerObject, int, string>> table)
    {
        static Func<PlayerObject, int, string> Argument(string name, string missing) =>
            (player, _) => ScriptTriggers.TryGetArg(player, name, out string value) ? value : missing;
        table["CURRRTARGETNAME"] = table["CURRRTARGETNAMEEX"] = Argument("CURRRTARGETNAME", string.Empty);
        table["CURRRSLAVENAME"] = Argument("CURRRSLAVENAME", string.Empty);
        table["CURRRUSEMAGICID"] = Argument("CURRRUSEMAGICID", "0");
        table["X"] = (player, _) => player.CurrentLocation.X.ToString(CultureInfo.InvariantCulture);
        table["Y"] = (player, _) => player.CurrentLocation.Y.ToString(CultureInfo.InvariantCulture);
        table["GOLDCOUNT"] = (player, _) => player.Account.Gold.ToString(CultureInfo.InvariantCulture);
        // 引擎的 KILLMONNAME 本来就包括宝宝打死的
        foreach (string name in new[] { "KILLMONNAME", "KILLMONX", "KILLMONY" })
            table[name + "EX"] = (player, _) => GomScriptValues.ReplaceTokens(player, $"<${name}>");
    }

    #endregion
}
