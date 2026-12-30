using System.Globalization;
using Server.MirEnvir;
using S = ServerPackets;

namespace Server.MirObjects;

/// <summary>
/// 老 GOM 的骰子、放装备窗口、一键特修、改伤害和属性点（claude/gom-cmd2-player）。
/// #IF
///   REPAIRALL                              一键特修身上的装备，扣钱；钱不够或有坏的但一件都修不了，不成立。写在最后一条判断
///   CHECKBONUSPOINT [比较符] 数             还没用掉的属性点
/// #ACT
///   ACTREPAIRALL                           一键特修，不扣钱
///   PLAYDICE 个数 @页面                     掷 1 到 10 个骰子，点数在 D0 到 D9，动画放完跳页
///   OPENUPGRADEDLG 标题                     打开放装备窗口，放进去跑 [@UPGRADEDLGITEM]
///   RECLAIMITEM                            把窗口里的装备退回去
///   CHANGEDAMAGEVALUE 0|1 +|-|= 数          改这一次的伤害，0 = 点数 1 = 百分比；只能写在 [@_AttackDamage]、[@_StruckDamage]
///   BONUSPOINT =|+|- 数                     给人物属性点
///   USEBONUSPOINT 位置 +|-|= 数             把属性点加到 1 到 14 号属性上；先扣点，不够就一点也不加，这一段后面的动作也停下
///   RESTBONUSPOINT                         加过的全部收回，点数退回来
/// 文字：&lt;$DAMAGEVALUE&gt; &lt;$DLGITEM.NAME&gt; &lt;$DLGITEM.STDMODE&gt; &lt;$DLGITEM.DURA&gt; &lt;$DLGITEM.DURAMAX&gt; &lt;$BONUSPOINT&gt; &lt;$BONUSPOINT1&gt; 到 14
/// </summary>
public partial class NPCSegment
{
    private const string ClassicGomBoxPage = "@UPGRADEDLGITEM";

    static partial void AddClassicGomPlayer(Dictionary<string, ClassicGomCommand> table)
    {
        table["PLAYDICE"] = new("PLAYDICE 1 @结果",
            a => ClassicGomFirstError(ClassicGomCount(a, 2, 2), ClassicGomNumberAt(a, 0, 1, 10, "骰子个数"),
                a.Count == 2 && !a[1].StartsWith('@') ? $"跳转的页面「{a[1]}」要用 @ 开头" : null),
            Act: PlayClassicGomDice, Page: a => a[1]);

        table["OPENUPGRADEDLG"] = new("OPENUPGRADEDLG 请放入装备", a => null,
            Act: call => ItemBoxSystem.Open(call.Player, ClassicGomBoxPage, call.TextFrom(0), string.Empty), Page: _ => ClassicGomBoxPage);
        table["RECLAIMITEM"] = new("RECLAIMITEM", a => ClassicGomCount(a, 0, 0), Act: call => ItemBoxSystem.ReturnItem(call.Player));

        table["TAKEDLGITEM"] = new("TAKEDLGITEM", a => ClassicGomCount(a, 0, 0), Act: call =>
        {
            if (ItemBoxSystem.GetBoxItem(call.Player) is { } item && PlayerObject.CanDeleteEtItem(item) && ItemBoxSystem.TakeItem(call.Player, call.Segment.Key))
            {
                ItemInstanceStore.RemoveLostDrop(item);
                return;
            }
            call.Player.ReceiveChat("窗口里的东西收不了。", ChatType.System);
            call.Stop(); // 没收到就不能照给
        });

        table["REPAIRALL"] = new("REPAIRALL（写在 #IF 下面，会扣钱；不扣钱的是 #ACT 下面的 ACTREPAIRALL）",
            a => ClassicGomCount(a, 0, 0), Check: call => RepairClassicGomEquipment(call.Player, charge: true));
        table["ACTREPAIRALL"] = new("ACTREPAIRALL（写在 #ACT 下面，不扣钱）",
            a => ClassicGomCount(a, 0, 0), Act: call => RepairClassicGomEquipment(call.Player, charge: false));

        table["CHANGEDAMAGEVALUE"] = new("CHANGEDAMAGEVALUE 1 + 20（0 点数 1 百分比，符号 + - =，数）",
            a => ClassicGomFirstError(ClassicGomNumberAt(a, 0, 0, 1, "类型"), ClassicGomSignAt(a, 1), ClassicGomNumberAt(a, 2, 0, int.MaxValue, "数值"), ClassicGomCount(a, 3, 3)),
            Act: call =>
            {
                if (!call.Number(0, 0, 1, "类型", out long type) || !call.Number(2, 0, int.MaxValue, "数值", out long value)) return;
                if (!ScriptTriggers.TryGetInterceptArgs(call.Player, out var damage) || !damage.ContainsKey("DAMAGE"))
                {
                    call.Fail("只能写在 [@_AttackDamage] 和 [@_StruckDamage] 里");
                    return;
                }
                string sign = call.Text(1);
                string[] change = type == 0
                    ? sign == "=" ? ["SET", $"{value}"] : ["ADD", sign == "-" ? $"-{value}" : $"{value}"]
                    : ["RATE", sign switch { "+" => $"{100 + value}", "-" => $"{Math.Max(0, 100 - value)}", _ => $"{value}" }];
                call.Segment.RunInterceptAct(call.Player, [.. change]);
            });

        table["BONUSPOINT"] = new("BONUSPOINT + 5（符号 + - =）",
            a => ClassicGomFirstError(ClassicGomSignAt(a, 0), ClassicGomNumberAt(a, 1, 0, BonusPoints.Most, "点数"), ClassicGomCount(a, 2, 2)),
            Act: call =>
            {
                if (!call.Number(1, 0, BonusPoints.Most, "点数", out long value)) return;
                long now = BonusPoints.Left(call.Player);
                if (call.Text(0) == "-" && value > now)
                {
                    call.Player.ReceiveChat($"属性点不够，要 {value} 点，只剩 {now} 点。", ChatType.System);
                    call.Stop();
                    return;
                }
                BonusPoints.SetLeft(call.Player, call.Text(0) switch { "+" => now + value, "-" => now - value, _ => value });
            });
        table["USEBONUSPOINT"] = new("USEBONUSPOINT 1 + 20（位置 1 到 14，符号 + - =，点数）",
            a => ClassicGomFirstError(ClassicGomNumberAt(a, 0, 1, BonusPoints.Slots, "属性位置"), ClassicGomSignAt(a, 1),
                ClassicGomNumberAt(a, 2, 0, BonusPoints.SlotMost, "点数"), ClassicGomCount(a, 3, 3)),
            Act: call =>
            {
                if (!call.Number(0, 1, BonusPoints.Slots, "属性位置", out long slot) || !call.Number(2, 0, BonusPoints.SlotMost, "点数", out long value)) return;
                long now = BonusPoints.Used(call.Player, (int)slot);
                string error = BonusPoints.Use(call.Player, (int)slot, call.Text(1) switch { "+" => now + value, "-" => now - value, _ => value });
                if (error == null) return;
                call.Player.ReceiveChat(error, ChatType.System);
                call.Fail($"{call.Player.Name} {error}{(BonusPoints.Left(call.Player) == 0 ? BonusPoints.FreeHint : string.Empty)}");
            });
        table["RESTBONUSPOINT"] = new("RESTBONUSPOINT", a => ClassicGomCount(a, 0, 0), Act: call => BonusPoints.Reset(call.Player));
        table["CHECKBONUSPOINT"] = new("CHECKBONUSPOINT > 0",
            a => ClassicGomFirstError(ClassicGomCompareAt(a, 0), ClassicGomNumberAt(a, 1, 0, BonusPoints.Most, "点数"), ClassicGomCount(a, 2, 2)),
            Check: call => call.Number(1, 0, BonusPoints.Most, "点数", out long value) && call.Compare(0, BonusPoints.Left(call.Player), value));
    }

    static partial void AddClassicGomPlayerTokens(Dictionary<string, Func<PlayerObject, int, string>> table)
    {
        // 不在伤害页面、窗口里没东西时原样留着，交给触发自己的同名变量。
        table["DAMAGEVALUE"] = (player, _) => ScriptTriggers.TryGetInterceptArgs(player, out var args) && args.TryGetValue("DAMAGE", out string damage) ? damage : null;
        table["DLGITEM.NAME"] = (player, _) => ItemBoxSystem.GetBoxItem(player)?.Info.FriendlyName;
        table["DLGITEM.STDMODE"] = (player, _) => ItemBoxSystem.GetBoxItem(player) is { } item ? $"{ScriptTriggers.EtWearStdMode(item.Info)}" : null;
        table["DLGITEM.DURA"] = (player, _) => ItemBoxSystem.GetBoxItem(player)?.CurrentDura.ToString(CultureInfo.InvariantCulture);
        table["DLGITEM.DURAMAX"] = (player, _) => ItemBoxSystem.GetBoxItem(player)?.MaxDura.ToString(CultureInfo.InvariantCulture);
        table["BONUSPOINT"] = (player, slot) => slot > BonusPoints.Slots ? null :
            (slot == 0 ? BonusPoints.Left(player) : BonusPoints.Used(player, slot)).ToString(CultureInfo.InvariantCulture);
    }

    #region 骰子

    /// <summary>
    /// GOM 只管把 D0 到 D9 里的点数演出来，点数由脚本先 MOVR 好。上次掷完以后脚本没有写过这个变量，就由引擎掷，掷完写回去。
    /// 客户端一次只能演一个骰子，掷几个时演第一个，每个的点数写在聊天栏。
    /// </summary>
    private static void PlayClassicGomDice(ClassicGomCall call)
    {
        if (!call.Number(0, 1, 10, "骰子个数", out long count)) return;
        var player = call.Player;
        var points = new int[count];
        for (int i = 0; i < count; i++)
        {
            points[i] = (int)Math.Clamp(ScriptDice(call, i), 0, 6);
            if (points[i] > 0) continue;
            points[i] = Envir.Random.Next(1, 7);
            SetClassicGomFixed(call, 'D', i, points[i]);
        }
        if (count > 1) player.ReceiveChat($"骰子点数：{string.Join("、", points)}，一共 {points.Sum()} 点。", ChatType.System);
        player.NPCData["NPCRollResult"] = points.Sum();
        ClassicGomDice.Rolled(player, $"[{call.Name(1)}]");
        (player.PendingNpcRolls ??= []).Add(new S.Roll { Type = 0, Page = call.Name(1), AutoRoll = true, Result = points[0] });
        player.NpcAwaitsReply = true;
    }

    private static long ScriptDice(ClassicGomCall call, int index) => ClassicGomDice.WrittenAs(call.Player, index) switch
    {
        ClassicGomDice.Imported => ScriptVars.TryParseVar($"{ScriptVars.PlayerIntLetter}{ClassicGomImported['D'].Personal + index}", out var lasting) ? ScriptVars.GetInt(call.Player, lasting) : 0,
        ClassicGomDice.Plain => long.TryParse(call.Player.NPCVar.Find(pair => pair.Key.Equals("D" + index, StringComparison.OrdinalIgnoreCase)).Value, out long value) ? value : 0,
        _ => 0,
    };

    #endregion

    /// <summary>和特修一样算价、一样有修不了的东西，只是修的是穿在身上的。先扣钱再修。</summary>
    internal static bool RepairClassicGomEquipment(PlayerObject player, bool charge, bool usingItem = false)
    {
        var worn = player.Info.Equipment.Where((item, slot) => item != null && !BagSlotTable.IsBagIndex(slot) && item.CurrentDura < item.MaxDura).ToList();
        if (worn.Count == 0)
        {
            if (usingItem) player.ReceiveChat("身上没有要修的装备，原物已保留。", ChatType.System);
            return !usingItem;
        }

        var script = usingItem ? null : NPCScript.Get(player.NPCScriptID);
        var items = worn.Where(item => !item.Info.Bind.HasFlag(BindMode.DontRepair) && !item.Info.Bind.HasFlag(BindMode.NoSRepair) &&
            !ItemInstanceStore.HasMailRule(item, EtMailRule.Repair) &&
            (script == null || script.Types.Count == 0 || script.Types.Contains(item.Info.Type))).ToList();
        if (items.Count == 0)
        {
            player.ReceiveChat("身上坏的装备都不能在这里特修。", ChatType.System);
            return false;
        }

        if (charge)
        {
            long Price(bool baseRate) => items.Sum(item => (long)item.SpecialRepairPrice(script?.PriceRate(player, baseRate) ?? 1F, Settings.SpecialRepairPriceMultiplier));
            long cost = Price(false), basis = Price(true);
            // 税和商店买东西一个算法：金库或当天收满了就不多收，玩家也少付那一份。
            var treasury = player.CurrentMap?.NPCs.Find(npc => npc.ObjectID == player.NPCObjectID)?.Conq?.GuildInfo;
            uint tax = treasury?.AcceptableTax((uint)Math.Clamp(cost - basis, 0, uint.MaxValue)) ?? 0;
            if (treasury != null) cost = Math.Min(cost, basis) + tax;
            if (cost > player.Account.Gold)
            {
                player.ReceiveChat($"特修要 {cost:N0} 金币，钱不够。", ChatType.System);
                return false;
            }
            if (cost > 0)
            {
                player.Account.Gold -= (uint)cost;
                player.Enqueue(new S.LoseGold { Gold = (uint)cost });
                treasury?.CreditTax(tax);
            }
        }

        foreach (var item in items)
        {
            item.CurrentDura = item.MaxDura;
            item.DuraChanged = false;
            player.Enqueue(new S.ItemRepaired { UniqueID = item.UniqueID, MaxDura = item.MaxDura, CurrentDura = item.CurrentDura });
        }
        player.RefreshStats(); // 持久为 0 的装备修好后属性要回来
        return true;
    }
}

/// <summary>骰子要记的两件事：脚本写过哪几个点数变量，还有结果页能不能进。</summary>
internal static class ClassicGomDice
{
    internal const int Plain = 1, Imported = 2; // D0，和导入工具换成的 U3000
    private const int ImportedFrom = 3000;

    private sealed class State
    {
        public readonly int[] Written = new int[10];
        public string Result;
        public uint Npc;
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<PlayerObject, State> States = new();

    /// <summary>放物品和触发页各收自己的骰子。只有整页处理成功后才发，出错时撤掉本页的结果入口。</summary>
    internal readonly struct TriggerRolls : IDisposable
    {
        private readonly PlayerObject player;
        private readonly List<S.Roll> outer;
        private readonly bool waiting;
        private readonly (string Result, uint Npc) previous;
        private readonly object outerPoints;

        internal TriggerRolls(PlayerObject player)
        {
            this.player = player;
            outer = player.PendingNpcRolls;
            waiting = player.NpcAwaitsReply;
            if (outer != null && States.TryGetValue(player, out var state))
            {
                previous = (state.Result, state.Npc);
                player.NPCData.TryGetValue("NPCRollResult", out outerPoints);
            }
            player.PendingNpcRolls = null;
        }

        internal bool Any => player.PendingNpcRolls is { Count: > 0 };

        internal void Send()
        {
            if (!Any) return;
            foreach (var roll in player.PendingNpcRolls) player.Enqueue(roll);
            player.PendingNpcRolls = null;
        }

        public void Dispose()
        {
            // 内层处理完后，外层还要发它自己的点数，结果页也要跟着还原。
            if (outer != null || Any)
            {
                if (outerPoints != null) player.NPCData["NPCRollResult"] = outerPoints;
                player.NpcAwaitsReply = waiting;
                if (States.TryGetValue(player, out var state)) (state.Result, state.Npc) = previous;
            }
            player.PendingNpcRolls = outer;
        }
    }

    /// <summary>变量被写时调用。</summary>
    internal static void Wrote(MapObject target, string name)
    {
        if (name is not { Length: 2 or 5 } || target is not PlayerObject player) return;
        if (name.Length == 2)
        {
            if (name[0] is 'D' or 'd' && char.IsAsciiDigit(name[1])) States.GetOrCreateValue(player).Written[name[1] - '0'] = Plain;
        }
        else if (char.ToUpperInvariant(name[0]) == ScriptVars.PlayerIntLetter && int.TryParse(name.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out int number) &&
            number - ImportedFrom is >= 0 and < 10 and var index)
            States.GetOrCreateValue(player).Written[index] = Imported;
    }

    internal static int WrittenAs(PlayerObject player, int index) => States.TryGetValue(player, out var state) ? state.Written[index] : 0;

    /// <summary>真的掷了，结果页能进一次；写过的点数用掉了，下次要重新写。</summary>
    internal static void Rolled(PlayerObject player, string page)
    {
        var state = States.GetOrCreateValue(player);
        Array.Clear(state.Written);
        (state.Result, state.Npc) = (page, player.NPCObjectID);
    }

    /// <summary>玩家点了一页：是掷出来的结果页就放行一次。点了别的页，结果页也作废。</summary>
    internal static bool Enter(PlayerObject player, uint npc, string page)
    {
        if (!States.TryGetValue(player, out var state) || state.Result == null) return false;
        bool result = state.Npc == npc && state.Result.Equals(page, StringComparison.OrdinalIgnoreCase);
        state.Result = null;
        return result;
    }

    /// <summary>结果页跑完了：在那里改过的点数不留到下一次。</summary>
    internal static void Left(PlayerObject player)
    {
        if (States.TryGetValue(player, out var state)) Array.Clear(state.Written);
    }
}
