using Server.MirDatabase;
using Server.MirObjects;

namespace Server.MirEnvir;

/// <summary>
/// 老 GOM 的精准爆率和状态消失触发（claude/gom-cmd5-small），写在 00Default.txt：
///   爆率文件里 1/10 屠龙|@页面      几率中了以后当场跑 [@页面]，里面写 ALLOWDROP 1 才掉。没有人杀、没写这一页，都不掉
///   [@BuffClose]                  隐身、魔法盾这些没了；&lt;$PARAM1&gt; 是编号：8 隐身 9 神圣战甲 10 幽灵盾 11 魔法盾
///   [@Buff2Open] [@Buff2Close]    增益药水开始、结束；&lt;$PARAM1&gt;：0 攻击 1 魔法 2 道术 3 攻速 4 生命 5 魔法值
/// </summary>
public static partial class ScriptTriggers
{
    private const string DropMark = "CLASSICDROP";
    private static readonly object DropGate = new(); // 被毒死的怪在怪物线程里掉东西，一次只问一页，限量才数得准
    private static readonly Dictionary<string, long> MissingDropPages = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>这件东西已经中了几率，问脚本掉不掉。</summary>
    internal static bool AllowDrop(PlayerObject killer, DropInfo drop, MapObject from)
    {
        lock (DropGate) return AskDropPage(killer, drop, from);
    }

    private static bool AskDropPage(PlayerObject killer, DropInfo drop, MapObject from)
    {
        if (killer?.Node == null) return false;
        string key = $"[{drop.Page}]";
        var script = Envir.DefaultNPC;
        if (script?.FindEtFlowPage(key) == null)
        {
            if (!MissingDropPages.TryGetValue(key, out long last) || Envir.Time - last > 60_000 || Envir.Time < last)
            {
                MissingDropPages[key] = Envir.Time;
                MessageQueue.Instance.Enqueue($"爆率里写了 {drop.Item.Name}|{drop.Page}，00Default.txt 里没有 {key} 这一页，这件不掉");
            }
            return false;
        }
        if (_interceptDepth >= MaxInterceptDepth) return false;

        var at = from?.CurrentLocation ?? killer.CurrentLocation;
        var args = new Dictionary<string, string>
        {
            [InterceptMark] = "1", [DropMark] = "0",
            ["CURITEMNAME"] = drop.Item.Name, ["ITEMCODE"] = drop.Item.Name, ["ITEMNAME"] = drop.Item.FriendlyName, ["CURITEMMAKEINDEX"] = "0",
            ["MONNAME"] = (from as MonsterObject)?.Info.GameName ?? string.Empty, ["SCATTERX"] = $"{at.X}", ["SCATTERY"] = $"{at.Y}",
        };
        _interceptDepth++;
        try { Run(new Pending { Player = killer, Keys = [key], Args = args, RouteScript = script }); }
        finally { _interceptDepth--; }
        return args[DropMark] == "1";
    }

    /// <summary>ALLOWDROP。不在爆率页里返回 false。</summary>
    internal static bool DecideDrop(PlayerObject player, bool allow)
    {
        if (!TryGetInterceptArgs(player, out var args) || !args.ContainsKey(DropMark)) return false;
        args[DropMark] = allow ? "1" : "0";
        return true;
    }

    private static void ClassicGomBuff(PlayerObject player, string eventName, BuffType type)
    {
        int spell = type switch { BuffType.Hiding => 8, BuffType.BlessedArmour => 9, BuffType.SoulShield => 10, BuffType.MagicShield => 11, _ => -1 };
        int potion = type switch { BuffType.Impact => 0, BuffType.Magic => 1, BuffType.Taoist => 2, BuffType.Storm => 3, BuffType.HealthAid => 4, BuffType.ManaAid => 5, _ => -1 };
        if (spell < 0 && potion < 0) return;
        string page = eventName switch { "DelBuff" => spell >= 0 ? "[@BuffClose]" : "[@Buff2Close]", "AddBuff" when potion >= 0 => "[@Buff2Open]", _ => null };
        if (page != null && HasPage(page)) Enqueue(player, [page], new Dictionary<string, string> { [AliveOnly] = "1", ["PARAM1"] = $"{Math.Max(spell, potion)}" });
    }
}
