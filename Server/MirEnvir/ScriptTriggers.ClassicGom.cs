using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using Server.MirDatabase;
using Server.MirObjects;

namespace Server.MirEnvir;

/// <summary>
/// 老 GOM 的攻击、挨打触发和“当前对象”（claude/gom-cmd3-combat），写在 00Default.txt：
///   [@Attack] [@MagicAttack]              打中一下之后，在打人的玩家身上跑；前一个是物理攻击，后一个是魔法攻击
///   [@Struck] [@MagicStruck]              挨了一下之后，在挨打的玩家身上跑
///   [@SlaveAttack] [@SlaveMagicAttack]    自己的宝宝打中一下之后
///   [@SlaveStruck] [@SlaveMagicStruck]    自己的宝宝挨了一下之后
///   [@Magic技能号]                         放这个技能之前，当场跑；MAGICDISABLED = 不让放
/// 打中才触发，没打中和伤害为 0 不触发。这些页面自己打出来的伤害当场不再触发，后续触发按人限速。
/// “当前对象”就是对方：&lt;$C.USERNAME&gt; &lt;$CSTR(S1)&gt; M.HUMANHP CHECKCURRTARGETRACE 都认它。
/// </summary>
public static partial class ScriptTriggers
{
    /// <summary>触发参数里记对方的对象编号。名字带 #，脚本里写不出来，玩家也改不了。</summary>
    internal const string CurrentTargetKey = "#CURRENTTARGET";
    private const string CombatMark = "#COMBAT", MagicMark = "#MAGICID";

    private static readonly string[] CombatPages =
        ["Attack", "MagicAttack", "Struck", "MagicStruck", "SlaveAttack", "SlaveMagicAttack", "SlaveStruck", "SlaveMagicStruck", "SlaveLevel"];
    private static readonly Regex MagicPage = new(@"^Magic\d{1,5}$", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>00Default.txt 里这些页要载入。技能号不认识也载入，但写日志。</summary>
    internal static bool IsClassicGomPage(string name)
    {
        if (CombatPages.Contains(name, StringComparer.OrdinalIgnoreCase) || EventPages.Contains(name, StringComparer.OrdinalIgnoreCase)) return true;
        if (!MagicPage.IsMatch(name)) return false;
        if (!GomServerInfo.KnowsSpell(int.Parse(name.AsSpan(5), CultureInfo.InvariantCulture)))
            MessageQueue.Instance.Enqueue($"脚本触发：不知道 GOM 的 {name[5..]} 号是哪个技能，[@{name}] 不会响。在 Configs\\GomIds.txt 加一行：技能 {name[5..]} 技能名");
        return true;
    }

    #region 当前对象

    /// <summary>把对方记进触发参数。</summary>
    private static Dictionary<string, string> WithCurrentTarget(Dictionary<string, string> args, MapObject target)
    {
        if (target == null) return args;
        args[CurrentTargetKey] = target.ObjectID.ToString(CultureInfo.InvariantCulture);
        args["CURRRTARGETNAME"] = target is MonsterObject monster ? monster.Info.GameName : target.Name ?? string.Empty;
        args["ETKILLERRACE"] = target switch { PlayerObject => "0", HeroObject => "1", MonsterObject => "2", _ => "-1" };
        if (target is MonsterObject) args.TryAdd("MONID", args[CurrentTargetKey]); // M. 开头的命令
        return args;
    }

    // SETCURRTARGET 定的对象。只在内存里，人走了就没了。
    private static readonly ConditionalWeakTable<PlayerObject, PlayerObject> ChosenTargets = new();

    internal static void ChooseTarget(PlayerObject player, PlayerObject target)
    {
        ChosenTargets.Remove(player);
        if (target != null) ChosenTargets.Add(player, target);
    }

    /// <summary>触发页面里的对方；不在触发里就是 SETCURRTARGET 定的那个。没有或者已经走了返回 null。</summary>
    internal static MapObject CurrentTarget(PlayerObject player, bool chosen = true)
    {
        if (player == null) return null;
        if (TryGetArg(player, CurrentTargetKey, out string text))
            return uint.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out uint id) && Envir.GetObject(id) is { Node: not null } found ? found : null;
        if (TryGetArg(player, "LOOKHUMNAME", out string looked)) return Envir.GetPlayer(looked);
        return chosen && ChosenTargets.TryGetValue(player, out var target) && target.Node != null ? target : null;
    }

    #endregion

    #region 攻击和挨打

    private sealed class CombatRate
    {
        public long Since;
        public int Count;
    }

    private static readonly ConditionalWeakTable<PlayerObject, CombatRate> CombatRates = new();
    private static readonly Lazy<int> CombatLimit = new(LoadCombatLimit);

    private static int LoadCombatLimit()
    {
        const int normal = 20, most = 200;
        string path = Path.Combine(Settings.ConfigPath, "CombatTrigger.ini");
        try
        {
            if (!File.Exists(path))
                File.WriteAllText(path, """
                    ; 老 GOM 的攻击、挨打触发（[@Attack] [@Struck] [@SlaveAttack] 等）。改完重启服务端。
                    [攻击触发]
                    ; 每个人一秒最多跑几次，超过的不跑，防止群攻打一堆怪时卡服。1 到 200
                    每人每秒最多=20
                    """, new UTF8Encoding(false));
            string setting = File.ReadLines(path).Select(line => line.Split('=', 2)).FirstOrDefault(pair => pair.Length == 2 && pair[0].Trim() == "每人每秒最多")?[1].Trim();
            if (setting == null) return normal;
            if (int.TryParse(setting, NumberStyles.None, CultureInfo.InvariantCulture, out int limit) && limit is >= 1 and <= most) return limit;
            MessageQueue.Instance.Enqueue($"Configs\\CombatTrigger.ini：每人每秒最多要写 1 到 {most}，现在是「{setting}」，按 {normal} 算。");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            MessageQueue.Instance.Enqueue($"Configs\\CombatTrigger.ini 读不了，按每人每秒 {normal} 次算：{error.Message}");
        }
        return normal;
    }

    // 剑法打出去的伤害过一会才结算，那时候已经不知道是哪个剑法，所以挥的时候先记下来。
    private sealed class Swing { public Spell Spell; }
    private static readonly ConditionalWeakTable<PlayerObject, Swing> Swings = new();
    private static void RememberSwing(PlayerObject player, Spell spell) => Swings.GetOrCreateValue(player).Spell = spell;

    private static int CombatSkill(MapObject source, bool magic)
    {
        if (source is not HumanObject human) return 0;
        Spell spell = ScriptCombatState.ActiveSpell(human);
        if (spell == Spell.None && !magic && source is PlayerObject player && Swings.TryGetValue(player, out var swing)) spell = swing.Spell;
        return spell == Spell.None ? 0 : GomServerInfo.SpellIds(spell).FirstOrDefault();
    }

    // 排队到真正跑，中间人可能死了。死人跑这一页，里面加血就成了“死人有血”。
    private const string AliveOnly = "CLASSICGOMALIVE";
    private static bool TooLate(PlayerObject player, Dictionary<string, string> args) => player.Dead && args?.ContainsKey(AliveOnly) == true;

    /// <summary>真的打掉血之后。</summary>
    private static void OnClassicGomHit(MapObject source, MapObject victim, int damage, DefenceType type)
    {
        if (source == null || victim == null) return;
        bool magic = type is DefenceType.MAC or DefenceType.MACAgility;
        int skill = CombatSkill(source, magic);

        QueueCombat(source as PlayerObject, magic ? "MagicAttack" : "Attack", victim, null, damage, skill);
        QueueCombat(victim as PlayerObject, magic ? "MagicStruck" : "Struck", source, null, damage, skill);
        if (source is MonsterObject { Master: not null } attacking) QueueCombat(PetOwner(attacking.Master), magic ? "SlaveMagicAttack" : "SlaveAttack", victim, attacking, damage, skill);
        if (victim is MonsterObject { Master: not null } hurt) QueueCombat(PetOwner(hurt.Master), magic ? "SlaveMagicStruck" : "SlaveStruck", source, hurt, damage, skill);
    }

    private static void QueueCombat(PlayerObject player, string page, MapObject opposite, MonsterObject pet, int damage, int skill)
    {
        if (player?.Node == null || player.Dead || !HasGomPage(page)) return;
        if (TryGetArg(player, CombatMark, out _) || opposite is PlayerObject other && TryGetArg(other, CombatMark, out _)) return; // 触发页面自己打的

        lock (CombatRates)
        {
            var rate = CombatRates.GetOrCreateValue(player);
            if (Envir.Time - rate.Since is < 0 or >= 1000) (rate.Since, rate.Count) = (Envir.Time, 0);
            if (++rate.Count > CombatLimit.Value) return;
        }

        var args = WithCurrentTarget(new Dictionary<string, string> { [CombatMark] = "1", [AliveOnly] = "1" }, opposite);
        AddObjectArgs(args, "TARGET", opposite);
        args["TARGETOBJECTID"] = args[CurrentTargetKey];
        args["TARGETISMONSTER"] = opposite is MonsterObject ? "1" : "0";
        args["TRIGGERNAME"] = args["TARGETNAME"];
        args["CURRRUSEMAGICID"] = skill.ToString(CultureInfo.InvariantCulture);
        args["DAMAGE"] = damage.ToString(CultureInfo.InvariantCulture);
        if (pet != null)
        {
            args["SLAVENAME"] = args["CURRRSLAVENAME"] = pet.Info.GameName;
            args["SLAVECODE"] = pet.Info.Name;
            args["SLAVELEVEL"] = pet.PetLevel.ToString(CultureInfo.InvariantCulture);
        }
        Enqueue(player, ["[@" + page + "]"], args);
    }

    #endregion

    #region 放技能之前

    /// <summary>[@Magic技能号]。返回 false = 不让放。</summary>
    private static bool BeforeClassicGomMagic(PlayerObject player, UserMagic magic, uint targetID)
    {
        if (player == null || magic?.Info == null) return true;
        foreach (int id in GomServerInfo.SpellIds(magic.Spell))
        {
            string page = $"[@Magic{id}]";
            if (!HasPage(page)) continue;
            MapObject target = targetID == 0 ? null : FindObject(player, targetID);
            var args = WithCurrentTarget(SkillArgs(magic.Spell, id, magic.Level, TargetName(player, target)), target);
            args["CURRRUSEMAGICID"] = args[MagicMark] = id.ToString(CultureInfo.InvariantCulture);
            if (!RunIntercept(player, [page], args)) return false;
        }
        return true;
    }

    /// <summary>MAGICDISABLED。不在 [@Magic技能号] 里返回 false。</summary>
    internal static bool DisableMagic(PlayerObject player)
    {
        if (!TryGetInterceptArgs(player, out var args) || !args.ContainsKey(MagicMark)) return false;
        args[CancelMark] = "1";
        return true;
    }

    #endregion
}
