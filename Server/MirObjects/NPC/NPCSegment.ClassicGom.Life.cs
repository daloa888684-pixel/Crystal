using System.Runtime.CompilerServices;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.WorldMerge;
using S = ServerPackets;

namespace Server.MirObjects;

/// <summary>
/// 老 GOM 的在线改名、挂机、摆摊（claude/gom-cmd5-life）。
/// #ACT
///   QUERYHUMNAMEEXIST 名字            CHANGEHUMNAME 名字            CHANGEHUMNAMEFILE 文件（写在 [@ChangeHumNameOK] 里）
///   OFFLINEPLAY 分钟 [每分钟经验]       OFFLINE 几秒 经验
///   STARTAUTOPLAYGAME 范围 间隔 模式    STOPAUTOPLAYGAME
///   SETSHOPNAME 店名                   SETUSERSHOPBUSINESS 人名 0|1  OPENSHOPDLG 0|1        GETSHOPITEMCOUNT 0|1 变量
///   ADDSHOPITEM 物品 数量 2 价格 …       DELSHOPITEM 物品 数量 0|1 …
///   FORBIDMYSHOP、CONFIRMSHOPITEMUP 1、CONFIRMSHOPITEMDOWN 1、STOPOP 写在各自的触发页里：不让
/// #IF
///   CHECKAUTOPLAYGAME
/// </summary>
public partial class NPCSegment
{
    private const string ClassicGomGold = "2"; // 老 GOM 的货币编号，引擎的摊位只收金币
    private static readonly HashSet<string> RenamesUnderWay = new(StringComparer.OrdinalIgnoreCase);

    static partial void AddClassicGomLife(Dictionary<string, ClassicGomCommand> table)
    {
        AddClassicGomNames(table);
        AddClassicGomStall(table);

        table["OFFLINEPLAY"] = new("OFFLINEPLAY 分钟 [每分钟经验]", a => ClassicGomFirstError(ClassicGomCount(a, 1, 2), ClassicGomNumberAt(a, 0, 1, ClassicGomOffline.MostMinutes, "分钟"),
            a.Count > 1 ? ClassicGomNumberAt(a, 1, 0, int.MaxValue, "每分钟经验") : null), Act: call =>
        {
            if (call.Number(0, 1, ClassicGomOffline.MostMinutes, "分钟", out long minutes) && ClassicGomOption(call, 1, int.MaxValue, "每分钟经验", out int exp)) LeaveClassicGom(call, (int)minutes, exp);
        });
        table["OFFLINE"] = new("OFFLINE 60 2000", a => ClassicGomFirstError(ClassicGomCount(a, 2, 2), ClassicGomNumberAt(a, 0, 1, 86_400, "几秒给一次"), ClassicGomNumberAt(a, 1, 0, int.MaxValue, "经验")), Act: call =>
        {
            if (call.Number(0, 1, 86_400, "几秒给一次", out long every) && call.Number(1, 0, int.MaxValue, "经验", out long exp)) LeaveClassicGom(call, 24 * 60, exp * 60 / every); // 没写挂多久，最多算一天
        });

        // 范围、间隔、模式用玩家在内挂窗口里设的，这里只收下。
        table["STARTAUTOPLAYGAME"] = new("STARTAUTOPLAYGAME 100 60 1", a => ClassicGomFirstError(ClassicGomCount(a, 0, 3), a.Count > 0 ? ClassicGomNumberAt(a, 0, 0, int.MaxValue, "范围") : null,
            a.Count > 1 ? ClassicGomNumberAt(a, 1, 0, int.MaxValue, "间隔") : null, a.Count > 2 ? ClassicGomNumberAt(a, 2, 0, 2, "模式") : null), Act: call =>
        {
            if (ScriptTriggers.DecideAutoPlay(call.Player, true)) return;
            if (!AutoPlayGuard.StartByScript(call.Player)) call.Player.ReceiveChat(AutoPlayConfig.AttackDeniedMessage, ChatType.System);
        });
        table["STOPAUTOPLAYGAME"] = new("STOPAUTOPLAYGAME", a => ClassicGomCount(a, 0, 0), Act: call =>
        {
            if (!ScriptTriggers.DecideAutoPlay(call.Player, false) && AutoPlayGuard.IsHunting(call.Player)) AutoPlayGuard.StopByScript(call.Player);
        });
        table["CHECKAUTOPLAYGAME"] = new("CHECKAUTOPLAYGAME", a => ClassicGomCount(a, 0, 0), Check: call => AutoPlayGuard.IsHunting(call.Player));
    }

    private static void LeaveClassicGom(ClassicGomCall call, int minutes, long exp)
    {
        if (CrossSiege.IsCenter) { call.Fail("跨服地图上不能离线挂机"); return; }
        if (call.Player.Dead) { call.Fail("死了不能离线挂机"); return; }
        ClassicGomOffline.Leave(call.Player, minutes, exp);
    }

    #region 改名

    private static void AddClassicGomNames(Dictionary<string, ClassicGomCommand> table)
    {
        table["QUERYHUMNAMEEXIST"] = new("QUERYHUMNAMEEXIST S1", a => ClassicGomCount(a, 1, 1), FreeText: true, Act: call =>
        {
            string name = ClassicGomOperand(call, 0, call.Text(0));
            ScriptTriggers.NameEvent(call.Player, ClassicGomRefuseName(name) ?? "QueryHumNameOK", name);
        });

        table["CHANGEHUMNAME"] = new("CHANGEHUMNAME S2", a => ClassicGomCount(a, 1, 1), FreeText: true, Act: call =>
        {
            var player = call.Player;
            string name = ClassicGomOperand(call, 0, call.Text(0)), refused = ClassicGomRefuseName(name);
            if (refused == null && (player.GroupMembers != null || CrossSiege.IsCenter))
            {
                player.ReceiveChat(CrossSiege.IsCenter ? "回到原区才能改名。" : "先退出队伍才能改名。", ChatType.System); // 队友那边按名字记着人
                refused = "ChangeHumNameFail";
            }
            if (refused != null)
            {
                ScriptTriggers.NameEvent(player, refused, name);
                call.Stop(); // 没改成，后面收东西、记名单的都不跑
                return;
            }

            RenamesUnderWay.Add(name); // 页面里再写一次 CHANGEHUMNAME 也进不来
            try
            {
                ScriptTriggers.BeforeRename(player, name);
                MergeNames.RenameByScript(Envir, player.Info, name);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                MessageQueue.Instance.Enqueue($"{player.Name} 改名「{name}」时出错：{error.Message}");
            }
            finally { RenamesUnderWay.Remove(name); }
            if (player.Name != name) { ScriptTriggers.NameEvent(player, "ChangeHumNameFail", name); call.Stop(); return; }
            var renamed = new S.ObjectName { ObjectID = player.ObjectID, Name = name };
            player.Enqueue(renamed);
            player.Broadcast(renamed);
            player.ReceiveChat($"改名成功，现在叫「{name}」。行会、好友这些窗口重新登录后会刷新。", ChatType.System);
        });

        table["CHANGEHUMNAMEFILE"] = new(@"CHANGEHUMNAMEFILE ..\QuestDiary\会员名称.txt", a => ClassicGomCount(a, 1, 1), FreeText: true, Act: call =>
        {
            if (!ScriptTriggers.TryGetInterceptArgs(call.Player, out var args) || !args.ContainsKey("CLASSICRENAME") || !args.TryGetValue(ScriptTriggers.NewNameMark, out string name))
                call.Fail("只能写在 [@ChangeHumNameOK] 里");
            else if (!GomTextFiles.TryResolve(call.Text(0), out string path, out string error)) call.Fail(error);
            else if (File.Exists(path) && MergeNames.ReplaceName(path, call.Player.Name, name) < 0) call.Fail($"文件「{call.Text(0)}」改不了，看看是不是别的程序开着它");
        });
    }

    private static string ClassicGomRefuseName(string name) => Envir.RefuseCharacterName(name) ?? (RenamesUnderWay.Contains(name) ? "HumNameExists" : null);

    #endregion

    #region 摆摊

    private static void AddClassicGomStall(Dictionary<string, ClassicGomCommand> table)
    {
        table["SETSHOPNAME"] = new("SETSHOPNAME 极品摊位", a => a.Count == 0 ? "少写了店名" : null, FreeText: true, Act: call =>
        {
            if (call.Player.RenamePersonalStall(call.TextFrom(0)) is { } wrong) call.Fail(wrong);
        });

        table["SETUSERSHOPBUSINESS"] = new("SETUSERSHOPBUSINESS 人名 0（0 不许营业，1 恢复）", a => ClassicGomFirstError(ClassicGomCount(a, 2, 2), ClassicGomNumberAt(a, 1, 0, 1, "营业")), Act: call =>
        {
            if (!call.Number(1, 0, 1, "营业", out long open)) return;
            if (Envir.GetCharacterInfo(call.Text(0)) is not { } owner) { call.Fail($"没有「{call.Text(0)}」这个人"); return; }
            var extra = CharacterExtraStore.Get(owner);
            extra.PersonalStallBanned = open == 0;
            if (open == 0) extra.PersonalStallOpen = false;
        });

        table["OPENSHOPDLG"] = new("OPENSHOPDLG 0（0 看都有谁开着店，1 看自己的）", a => ClassicGomFirstError(ClassicGomCount(a, 1, 1), ClassicGomNumberAt(a, 0, 0, 1, "看哪个")), Act: call =>
        {
            if (call.Number(0, 0, 1, "看哪个", out long mine)) call.Player.ShowStalls(mine == 1);
        });

        table["GETSHOPITEMCOUNT"] = new("GETSHOPITEMCOUNT 0 N0", a => ClassicGomFirstError(ClassicGomCount(a, 2, 2), ClassicGomNumberAt(a, 0, 0, 1, "哪种"), ClassicGomTargetAt(a, 1)),
            Act: call => call.Set(call.Name(1), call.Player.StallCount));

        table["ADDSHOPITEM"] = new("ADDSHOPITEM 物品 1 2 价格 [1]（第三个是货币，引擎的摊位只收金币，写 2）", a => ClassicGomFirstError(ClassicGomCount(a, 4, 8), ClassicGomNumberAt(a, 1, 1, ushort.MaxValue, "数量"),
            a.Count < 3 || a[2] == ClassicGomGold || a[2].Contains("<$") ? null : $"货币「{a[2]}」引擎的摊位不收，只收金币，写 2", ClassicGomNumberAt(a, 3, 1, uint.MaxValue, "价格")), Act: call =>
        {
            if (!call.Number(1, 1, ushort.MaxValue, "数量", out long count) || !call.Number(3, 1, uint.MaxValue, "价格", out long price)) return;
            if (call.Text(2) != ClassicGomGold) call.Fail($"货币「{call.Text(2)}」引擎的摊位不收，只收金币，写 2");
            else if (!call.Player.StallAdd(call.Text(0), (ushort)count, (uint)price)) call.Stop(); // 原因已经告诉玩家了
        });

        table["DELSHOPITEM"] = new("DELSHOPITEM 物品 1 0（0 放回背包，1 直接删掉）", a => ClassicGomFirstError(ClassicGomCount(a, 3, 6), ClassicGomNumberAt(a, 1, 1, ushort.MaxValue, "数量"), ClassicGomNumberAt(a, 2, 0, 1, "放哪")), Act: call =>
        {
            if (!call.Number(1, 1, ushort.MaxValue, "数量", out long count) || !call.Number(2, 0, 1, "放哪", out long destroy)) return;
            if (!call.Player.StallRemove(call.Text(0), (ushort)count, destroy == 1)) call.Stop();
        });

        foreach (var (name, page) in new[] { ("FORBIDMYSHOP", "StartMyShop"), ("CONFIRMSHOPITEMUP", "ConfirmShopItemUp"), ("CONFIRMSHOPITEMDOWN", "ConfirmShopItemDown"), ("STOPOP", "BeginBuyUserItem") })
        {
            bool numbered = name.StartsWith("CONFIRM", StringComparison.Ordinal);
            table[name] = new(numbered ? $"{name} 1（写在 [@{page}] 里：0 让，1 不让）" : $"{name}（写在 [@{page}] 里）",
                a => numbered ? ClassicGomFirstError(ClassicGomCount(a, 1, 1), a.Count > 0 ? ClassicGomNumberAt(a, 0, 0, 1, "参数") : null) : ClassicGomCount(a, 0, 0), Act: call =>
                {
                    long stop = 1;
                    if (numbered && !call.Number(0, 0, 1, "参数", out stop) || stop == 0) return;
                    if (!ScriptTriggers.StopStall(call.Player, page)) call.Fail($"只能写在 [@{page}] 里");
                });
        }
    }

    #endregion

    static partial void AddClassicGomLifeTokens(Dictionary<string, Func<PlayerObject, int, string>> table)
    {
        foreach (string name in new[] { "USERNEWNAME", "USERSHOPSELLER", "USERSHOPBUYER", "BUYITEPRICE" })
            table[name] = (player, _) => ScriptTriggers.TryGetArg(player, name, out string value) ? value : string.Empty;
        table["BUYITEMMONEYTYPE"] = (_, _) => ClassicGomGold;
        table["BUYITEMMONEYTYPENAME"] = (_, _) => "金币";
        table["SHOPNAME"] = (player, _) => player.Extra.PersonalStallName ?? string.Empty;
    }
}
