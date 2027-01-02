using System.Runtime.CompilerServices;
using Server.MirObjects;

namespace Server.MirEnvir;

/// <summary>
/// 老 GOM 的走路、跑步和武器升级触发（claude/gom-cmd3-triggers），写在 00Default.txt：
///   [@Walk] [@Run]                                     走一步、跑一步之后；一个人一秒最多跑 4 次，没写这两页时不花时间
///   [@WeaponRefineSuccess] [@WeaponRefineFail] [@WeaponRefineBroke]   武器升级验货的结果：成功、失败没碎、碎了
///   [@GetBackupgWeapon]                                从 NPC 那里取回升级的武器之后
///   [@BeginWeaponUnlock]                               杀人武器要被诅咒之前，当场跑；STOPWEAPONUNLOCK 1 = 这次不诅咒
/// 还记着“关联物品”：LINKGIVEITEM、LINKBAGITEM 之后，位置 -1 指的是哪一件。只在这一次点击、这一次触发里有效。
/// </summary>
public static partial class ScriptTriggers
{
    private const long StepGap = 250;
    private static readonly string[] EventPages = ["StartAutoPlayGame", "StopAutoPlayGame", "StartMyShop", "ConfirmShopItemUp", "ConfirmShopItemDown", "BeginBuyUserItem", "BuyUserShopItem", "GetUserShopItemMoney",
        "ChangeingHumName",
        "QueryHumNameOK", "ChangeHumNameOK", "ChangeHumNameFail", "NameLengthFail", "HumNameFilter", "HumNameExists", "BuffClose", "Buff2Open", "Buff2Close", "BeginTakeOn", "BeginTakeOff", "TakeOnEx", "TakeOffEx", "ProtectHP", "ChangePowerTimeOut0", "ChangePowerTimeOut1", "ChangePowerTimeOut2", "Walk", "Run", "WeaponRefineSuccess", "WeaponRefineFail", "WeaponRefineBroke", "GetBackupgWeapon", "BeginWeaponUnlock"];

    private sealed class StepState { public long Next; }
    private static readonly ConditionalWeakTable<PlayerObject, StepState> Steps = new();

    internal static void Stepped(HumanObject actor, bool running)
    {
        string page = running ? "[@Run]" : "[@Walk]";
        if (actor is not PlayerObject { Dead: false } player || !HasPage(page)) return;
        var state = Steps.GetOrCreateValue(player);
        if (Envir.Time < state.Next) return;
        state.Next = Envir.Time + StepGap;
        Enqueue(player, [page], new Dictionary<string, string> { [AliveOnly] = "1" }); // 一步踩死了就不跑
    }

    /// <summary>现在是不是在 [@BeginTakeOn]（穿）或 [@BeginTakeOff]（脱）里。</summary>
    internal static bool BeforeWearing(PlayerObject player, bool takingOn) =>
        TryGetArg(player, "CLASSICWEAR", out string mark) && mark == (takingOn ? "1" : "0");

    /// <summary>没有参数的一页。死了就不跑。</summary>
    internal static void ClassicGomEvent(PlayerObject player, string name)
    {
        string page = "[@" + name + "]";
        if (HasPage(page)) Enqueue(player, [page], new Dictionary<string, string> { [AliveOnly] = "1" });
    }

    /// <summary>说一件武器的事。碎掉的武器已经不在了，名字这些照样能显示。</summary>
    internal static void WeaponEvent(PlayerObject player, string name, UserItem item)
    {
        string page = "[@" + name + "]";
        if (item.Info.Type == ItemType.Weapon && HasPage(page)) Enqueue(player, [page], WeaponArgs(item));
    }

    internal static bool BeforeWeaponCurse(PlayerObject player, UserItem item) =>
        !HasPage("[@BeginWeaponUnlock]") || RunIntercept(player, ["[@BeginWeaponUnlock]"], WeaponArgs(item));

    private static Dictionary<string, string> WeaponArgs(UserItem item)
    {
        var args = ItemArgs(item, -1);
        args["CURITEMMAKEINDEX"] = $"{item.UniqueID}";
        args["CURITEMNAME"] = args["CURRTEMNAME"] = item.Info.Name;
        return args;
    }

    private sealed class Link { public ulong Given, Linked; public long Time; public object Scope; }
    private static readonly ConditionalWeakTable<PlayerObject, Link> Links = new();

    /// <summary>这一次运行里的关联。换了一次点击、换了触发、过了这一刻，都从头算，不会改到别的物品上。</summary>
    private static Link CurrentLink(PlayerObject player)
    {
        var link = Links.GetOrCreateValue(player);
        player.NPCData.TryGetValue(ArgKey, out object scope);
        if (link.Time == Envir.Time && ReferenceEquals(link.Scope, scope)) return link;
        (link.Given, link.Linked, link.Time, link.Scope) = (0, 0, Envir.Time, scope);
        return link;
    }

    internal static void ForgetLinks(PlayerObject player) => Links.Remove(player);
    internal static void LinkGiven(PlayerObject player, UserItem item) => CurrentLink(player).Given = item.UniqueID;
    internal static void LinkItem(PlayerObject player, ulong id) => CurrentLink(player).Linked = id;

    /// <summary>
    /// LINKGIVEITEM：刚给的那件；没给过，就是触发说的那件（取回的武器、捡到的东西）。
    /// 找不到时（比如并进别的一叠了）也不再指着上一件，后面的命令不会改错东西。
    /// </summary>
    internal static bool LinkGivenItem(PlayerObject player)
    {
        ulong id = CurrentLink(player).Given;
        if (id == 0 && TryGetArg(player, "CURITEMMAKEINDEX", out string text)) ulong.TryParse(text, out id);
        if (id != 0) LinkItem(player, id);
        return id != 0 && FindLinked(player, id) != null;
    }

    // 背包放不下、寄到邮箱的那件也算。
    private static UserItem FindLinked(PlayerObject player, ulong id) => player.GomFindItemById(id) ?? player.FindScriptMailItem(id);

    internal static bool HasLink(PlayerObject player) => CurrentLink(player).Linked != 0;

    /// <summary>位置 -1 指的物品。没关联时 linked = false，照旧是物品框里那件。</summary>
    internal static UserItem LinkedByScript(PlayerObject player, out bool linked)
    {
        ulong id = CurrentLink(player).Linked;
        linked = id != 0;
        return linked ? FindLinked(player, id) : null;
    }
}
