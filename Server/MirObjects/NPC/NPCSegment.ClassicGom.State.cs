using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using Server.MirDatabase;
using Server.MirEnvir;
using S = ServerPackets;

namespace Server.MirObjects;

/// <summary>
/// 老 GOM 的技能、骑马、自动加减元宝、按名字找物品（claude/gom-cmd3-state）。
/// #IF
///   CHECKONHORSE                              是不是骑着马
///   DAYTIME SUNRAISE|DAY|SUNSET|NIGHT          现在是清晨、白天、傍晚还是晚上
///   CHECKITEM 名字 数量 模糊 改名               模糊 1 = 名字里有这几个字就算；改名 1 = 按改过的名字找
/// #ACT
///   CONVERTSKILL 原技能 目标技能 [0|1]          换技能，1（或不写）= 等级、熟练度带过去
///   GETSKILLKEY 技能 变量                      快捷键：49 到 56 是 F1 到 F8，69 到 76 是 Ctrl+F1 到 Ctrl+F8，0 是没设
///   SETSKILLKEY 技能 键
///   HORSERIDING 0|1                           0 = 上马 1 = 下马
///   HORSERIDINGBAN                            写在 [@OnHorse] 里：不让骑
///   AUTOADDGAMEGOLD START|STOP                PARAM1 每次多少，PARAM2 几秒一次；下线就停
///   AUTOSUBGAMEGOLD START|STOP                自动扣，不够扣就一点不扣，停下
///   TAKE 名字 数量 模糊 改名                    不够就一件不收
///   CHANGEITEMDURA 位置 +|-|= 点数 [0|1] [0|1]  最后写 1 是改最大持久
///   PRINTUSETIME 1|2，PRINTUSETIME 3|4 [变量]    量一段脚本跑多久
///   LOCKRECALCABILITY 1|2                     引擎不需要，认得，不做事
/// </summary>
public partial class NPCSegment
{
    private sealed class PlayerTimers
    {
        public readonly (uint Amount, int Seconds, long Next)[] Credit = new (uint, int, long)[2]; // 0 加 1 扣
        public long ScriptStarted;
    }

    private static readonly ConditionalWeakTable<PlayerObject, PlayerTimers> ClassicGomTimers = new();

    static partial void AddClassicGomState(Dictionary<string, ClassicGomCommand> table)
    {
        table["CHECKONHORSE"] = new("CHECKONHORSE", a => ClassicGomCount(a, 0, 0), Check: call => call.Player.RidingMount);

        table["DAYTIME"] = new("DAYTIME SUNRAISE|DAY|SUNSET|NIGHT",
            a => ClassicGomFirstError(ClassicGomCount(a, 1, 1), a.Count > 0 && ClassicGomLight(a[0]) == null ? $"「{a[0]}」不对" : null), World: true,
            Check: call => Envir.Lights == ClassicGomLight(call.Name(0)));

        table["CONVERTSKILL"] = new("CONVERTSKILL 原技能 目标技能 [0|1]",
            a => ClassicGomFirstError(ClassicGomCount(a, 2, 3), a.Count > 2 ? ClassicGomNumberAt(a, 2, 0, 1, "第三个参数") : null),
            Act: ConvertClassicGomSkill);

        table["GETSKILLKEY"] = new("GETSKILLKEY 技能 N1", a => ClassicGomFirstError(ClassicGomCount(a, 2, 2), ClassicGomTargetAt(a, 1)),
            Act: call =>
            {
                if (ClassicGomSkill(call, 0) is not { } spell) return;
                int key = call.Player.Info.Magics.Find(magic => magic.Spell == spell)?.Key ?? 0;
                call.Set(call.Name(1), key is >= 1 and <= 8 ? key + 48 : key is >= 9 and <= 16 ? key + 60 : 0);
            });

        table["SETSKILLKEY"] = new("SETSKILLKEY 技能 49 到 56（F1 到 F8）或 69 到 76（Ctrl+F1 到 Ctrl+F8），0 是取消",
            a => ClassicGomFirstError(ClassicGomCount(a, 2, 2), ClassicGomNumberAt(a, 1, 0, 76, "键")),
            Act: call =>
            {
                if (!call.Number(1, 0, 76, "键", out long code)) return;
                int key = code switch { 0 => 0, >= 49 and <= 56 => (int)code - 48, >= 69 => (int)code - 60, _ => -1 };
                if (key < 0) { call.Fail($"键「{code}」不对，要写 49 到 56、69 到 76 或 0"); return; }
                if (ClassicGomSkill(call, 0) is not { } spell) return;
                var magics = call.Player.Info.Magics;
                if (magics.Find(magic => magic.Spell == spell) is not { } chosen) return; // 没学这个技能
                var other = key == 0 ? null : magics.Find(magic => magic != chosen && magic.Key == key);
                if (other != null) ShowClassicGomSkill(call.Player, other, 0);
                if (chosen.Key != key) ShowClassicGomSkill(call.Player, chosen, (byte)key);
            });

        table["HORSERIDING"] = new("HORSERIDING 0（上马）或 1（下马）", a => ClassicGomFirstError(ClassicGomCount(a, 1, 1), ClassicGomNumberAt(a, 0, 0, 1, "参数")),
            Act: call =>
            {
                if (call.Number(0, 0, 1, "参数", out long down) && !call.Player.Dead && call.Player.RidingMount == (down == 1)) call.Player.ToggleRide();
            });
        table["HORSERIDINGBAN"] = new("HORSERIDINGBAN", a => ClassicGomCount(a, 0, 0),
            Act: call => { if (call.Player.RidingMount) call.Player.ToggleRide(); });

        table["AUTOADDGAMEGOLD"] = AutoCredit("AUTOADDGAMEGOLD", 0);
        table["AUTOSUBGAMEGOLD"] = AutoCredit("AUTOSUBGAMEGOLD", 1);

        table["CHECKITEM"] = new("CHECKITEM 名字 数量 模糊 改名（后两个写 0 或 1）",
            a => a.Count == 4 ? ClassicGomItemSearchError(a) : ClassicGomPassOn,
            Check: call => FindClassicGomItems(call, out _, out long wanted) is { } found && found.Sum(item => (long)item.Count) >= wanted);
        table["TAKE"] = new("TAKE 名字 数量 模糊 改名（后两个写 0 或 1）",
            a => a.Count == 4 ? ClassicGomItemSearchError(a) : ClassicGomPassOn, Act: TakeClassicGomItems);

        table["CHANGEITEMDURA"] = new("CHANGEITEMDURA 位置 - 1000 [0|1] [0|1]",
            a => a.Count < 2 || ClassicGomSignAt(a, 1) != null ? ClassicGomPassOn
                : ClassicGomFirstError(ClassicGomCount(a, 3, 5), ClassicGomNumberAt(a, 0, 0, 16, "位置"), ClassicGomNumberAt(a, 2, 0, ushort.MaxValue, "点数"),
                    a.Count > 3 ? ClassicGomNumberAt(a, 3, 0, 1, "第四个参数") : null, a.Count > 4 ? ClassicGomNumberAt(a, 4, 0, 1, "第五个参数") : null),
            Act: call =>
            {
                long maximum = 0;
                if (!call.Number(0, 0, 16, "位置", out _) || !call.Number(2, 0, ushort.MaxValue, "点数", out long amount) || call.Count > 4 && !call.Number(4, 0, 1, "第五个参数", out maximum)) return;
                int slot = GomSlot(call.Player, call.Text(0));
                if (slot < 0 || call.Player.Info.Equipment[slot] == null) return; // 没穿
                if (!ChangeGomItemDurability(call.Player, ClassicGomDigits(slot), maximum == 1 ? "MAX" : "CURRENT", call.Text(1), ClassicGomDigits(amount))) call.Stop();
            });

        table["PRINTUSETIME"] = new("PRINTUSETIME 1 开始，2 结束；3 开始，4 结束并放进变量",
            a => ClassicGomFirstError(ClassicGomCount(a, 1, 2), a is ["1" or "2" or "3" or "4", ..] ? null : "第一个参数要写 1 到 4", a.Count > 1 ? ClassicGomTargetAt(a, 1) : null),
            Act: call =>
            {
                var timers = ClassicGomTimers.GetOrCreateValue(call.Player);
                if (call.Name(0) is "1" or "3") { timers.ScriptStarted = Stopwatch.GetTimestamp(); return; }
                if (timers.ScriptStarted == 0) return;
                double used = Stopwatch.GetElapsedTime(timers.ScriptStarted).TotalMilliseconds;
                timers.ScriptStarted = 0;
                if (call.Count > 1) call.Set(call.Name(1), (long)(used * 1000)); // 微秒
                MessageQueue.Enqueue($"[脚本计时] {call.Segment.Key} 用了 {used.ToString("0.###", CultureInfo.InvariantCulture)} 毫秒（{call.Player.Name}）");
            });

        // GOM 用它把几次属性刷新并成一次。引擎换装备、加属性本来就快，认得就行。
        table["LOCKRECALCABILITY"] = new("LOCKRECALCABILITY 1|2", a => ClassicGomFirstError(ClassicGomCount(a, 1, 1), ClassicGomNumberAt(a, 0, 1, 2, "参数")), Act: _ => { });
    }

    #region 技能

    private static Spell? ClassicGomSkill(ClassicGomCall call, int index)
    {
        string name = call.Text(index).Trim();
        if (GomServerInfo.FindSpell(name) is { } spell) return spell;
        call.Fail($"没有技能「{name}」");
        return null;
    }

    private static void ConvertClassicGomSkill(ClassicGomCall call)
    {
        long keep = 1;
        if (call.Count > 2 && !call.Number(2, 0, 1, "第三个参数", out keep)) return;
        if (ClassicGomSkill(call, 0) is not { } from || ClassicGomSkill(call, 1) is not { } to || from == to) return;
        var player = call.Player;
        if (player.Info.Magics.Find(magic => magic.Spell == from) is not { } old) return; // 没学过，GOM 也不做事
        if (old.IsTempSpell) return; // 戴装备临时有的，换了等于白学一个
        if (player.Info.Magics.Any(magic => magic.Spell == to)) return; // 已经会了，不重复换
        var changed = new UserMagic(to) { Key = old.Key, CastTime = old.CastTime };
        if (changed.Info == null) { call.Fail($"数据库里没有技能「{call.Text(1)}」"); return; }
        if (keep == 1) (changed.Level, changed.Experience) = (old.Level, old.Experience);
        RemoveClassicGomSkill(player, old);
        AddClassicGomSkill(player, changed);
        player.RefreshStats();
    }

    /// <summary>客户端只在收到技能时读快捷键，所以拿掉再发一次。</summary>
    private static void ShowClassicGomSkill(PlayerObject player, UserMagic magic, byte key)
    {
        RemoveClassicGomSkill(player, magic);
        magic.Key = key;
        AddClassicGomSkill(player, magic);
    }

    private static void RemoveClassicGomSkill(PlayerObject player, UserMagic magic)
    {
        int place = player.Info.Magics.IndexOf(magic);
        player.Info.Magics.RemoveAt(place);
        player.Enqueue(new S.RemoveMagic { PlaceId = place });
    }

    private static void AddClassicGomSkill(PlayerObject player, UserMagic magic)
    {
        player.Info.Magics.Add(magic);
        player.SendMagicInfo(magic);
    }

    #endregion

    #region 自动加减元宝

    private static ClassicGomCommand AutoCredit(string name, int kind) => new($"PARAM1 每次多少、PARAM2 几秒，再写 {name} START；停是 {name} STOP",
        a => ClassicGomFirstError(ClassicGomCount(a, 1, 1), a.Count > 0 && a[0].ToUpperInvariant() is ("START" or "STOP") ? null : "要写 START 或 STOP"),
        Act: call =>
        {
            var timers = ClassicGomTimers.GetOrCreateValue(call.Player);
            if (call.Name(0).Equals("STOP", StringComparison.OrdinalIgnoreCase)) { timers.Credit[kind] = default; return; }
            if (!uint.TryParse(call.Segment.Param1, NumberStyles.None, CultureInfo.InvariantCulture, out uint amount) || amount is 0 or > 100_000_000 || call.Segment.Param2 is < 1 or > 86400)
            {
                call.Fail($"PARAM1 是每次多少（1 到 1 亿），PARAM2 是几秒一次（1 到 86400），现在是「{call.Segment.Param1}」「{call.Segment.Param2}」");
                return;
            }
            timers.Credit[kind] = (amount, call.Segment.Param2, Envir.Time + call.Segment.Param2 * 1000L);
        });

    /// <summary>玩家每一拍跑一次；没有设过就什么都不做。</summary>
    internal static void ProcessClassicGomTimers(PlayerObject player)
    {
        player.ProcessClassicGomEdge();
        if (!ClassicGomTimers.TryGetValue(player, out var timers)) return;
        for (int kind = 0; kind < timers.Credit.Length; kind++)
        {
            ref var timer = ref timers.Credit[kind];
            if (timer.Seconds == 0 || Envir.Time < timer.Next) continue;
            timer.Next = Envir.Time + timer.Seconds * 1000L; // 卡住过也只算一次
            if (kind == 0) player.GainCredit(timer.Amount);
            else if (player.Account.Credit < timer.Amount) timer = default;
            else
            {
                player.Account.Credit -= timer.Amount;
                player.Enqueue(new S.LoseCredit { Credit = timer.Amount });
            }
        }
    }

    #endregion

    #region 按名字找物品

    private static string ClassicGomItemSearchError(List<string> args) => ClassicGomFirstError(args[0].Trim('"').Length == 0 ? "少写了物品名" : null,
        ClassicGomNumberAt(args, 1, 1, ushort.MaxValue, "数量"), ClassicGomNumberAt(args, 2, 0, 1, "模糊"), ClassicGomNumberAt(args, 3, 0, 1, "改名"));

    private static List<UserItem> FindClassicGomItems(ClassicGomCall call, out string name, out long wanted)
    {
        name = call.Text(0).Trim();
        if (!call.Number(1, 1, ushort.MaxValue, "数量", out wanted) || !call.Number(2, 0, 1, "模糊", out long partly) || !call.Number(3, 0, 1, "改名", out long renamed)) return null;
        if (name.Length == 0) { call.Fail("物品名是空的"); return null; } // 空名字会模糊到所有东西
        string sought = name;
        bool Same(string text) => partly == 1 ? text.Contains(sought, StringComparison.OrdinalIgnoreCase) : text.Equals(sought, StringComparison.OrdinalIgnoreCase);
        return call.Player.Info.Inventory.Where(item => item?.Info != null && item.Count > 0 &&
            (renamed == 1 ? Same(item.FriendlyName) : Same(item.Info.Name) || Same(item.Info.FriendlyName))).ToList();
    }

    private static void TakeClassicGomItems(ClassicGomCall call)
    {
        if (FindClassicGomItems(call, out string name, out long wanted) is not { } found) return;
        var player = call.Player;
        var takeable = found.Where(PlayerObject.CanDeleteEtItem).ToList();
        if (takeable.Sum(item => (long)item.Count) < wanted)
        {
            player.ReceiveChat($"背包里的{name}不够 {wanted} 件。", ChatType.System);
            call.Stop();
            return;
        }
        foreach (var item in takeable)
        {
            if (wanted == 0) break;
            ushort count = (ushort)Math.Min(wanted, item.Count);
            player.GomTakeItems(candidate => ReferenceEquals(candidate, item), count, false);
            wanted -= count;
        }
    }

    #endregion

    private static LightSetting? ClassicGomLight(string name) => name.ToUpperInvariant() switch
    {
        "SUNRAISE" or "SUNRISE" => LightSetting.Dawn,
        "DAY" => LightSetting.Day,
        "SUNSET" => LightSetting.Evening,
        "NIGHT" => LightSetting.Night,
        _ => null,
    };
}
