using System.Runtime.CompilerServices;
using Server.MirDatabase;
using Server.MirEnvir;
using S = ServerPackets;

namespace Server.MirObjects;

/// <summary>
/// 老 GOM 零碎的人物和物品命令（claude/gom-cmd4-misc）。
/// #IF
///   GENDER man|woman                 CHECKHUM 地图 人数            CHECKDURAEVA 物品 品质
///   CHECKMAGIC 技能                   CHECKTRANPOINT 技能 > 100     LASTKILLBYHUM
/// #ACT
///   MOV 变量                          只写一个 = 清空
///   ADDSKILL 技能 [级]                 CLEARPASSWORD               REFRESHBAG
///   AUTOTAKEOFFITEM 位置               CHANGEBAGCOUNT +|= 格数      SETSTORAGEOPEN 2 1
///   STOPTAKEON 1                      写在 [@BeginTakeOn] 里：不让穿；STOPTAKEOFF 1 写在 [@BeginTakeOff] 里：不让脱
///   ADDGUILDMEMBER 行会 人名           GETUPGRADECOUNT 位置|all 变量
///   HIGHLEVELKILLMONFIXEXP 秒 [0|1]    LOADFILETOMEMORY 文件 0|1
/// </summary>
public partial class NPCSegment
{
    static partial void AddClassicGomMisc(Dictionary<string, ClassicGomCommand> table)
    {
        AddClassicGomMiscChecks(table);

        var wrappedMove = table["MOV"];
        table["MOV"] = wrappedMove with
        {
            Parse = a => a.Count == 1 && !ClassicGomWrapped.IsMatch(a[0]) ? ClassicGomTargetAt(a, 0) : wrappedMove.Parse(a),
            Act = call =>
            {
                if (call.Count == 1 && !ClassicGomWrapped.IsMatch(call.Name(0))) call.Set(call.Name(0), string.Empty);
                else wrappedMove.Act(call);
            },
        };

        table["ADDSKILL"] = new("ADDSKILL 技能 [0-3]", a => ClassicGomFirstError(ClassicGomCount(a, 1, 2), ClassicGomSpellAt(a, 0), a.Count > 1 ? ClassicGomNumberAt(a, 1, 0, 3, "等级") : null), Act: call =>
        {
            if (ClassicGomSkill(call, 0) is not { } spell || !ClassicGomOption(call, 1, 3, "等级", out int level)) return;
            if (call.Player.Info.Magics.Exists(known => known.Spell == spell)) return;
            var magic = new UserMagic(spell) { Level = (byte)level };
            if (magic.Info == null) { call.Fail($"数据库里没有技能「{call.Text(0)}」"); return; }
            AddClassicGomSkill(call.Player, magic);
        });

        table["CLEARPASSWORD"] = new("CLEARPASSWORD", a => ClassicGomCount(a, 0, 0), Act: call =>
        {
            var player = call.Player;
            if (!player.Account.HasStoragePassword) return;
            player.Account.ClearStoragePassword();
            player.SetStorageUnlocked(true);
            player.Enqueue(new S.StoragePasswordResult { Result = 4, Removing = true, HasPassword = false, LastSetTime = DateTime.MinValue });
        });

        // 背包的变化引擎当场就发给客户端；文本文件引擎本来就放在内存里读。认得就行。
        table["REFRESHBAG"] = new("REFRESHBAG", a => ClassicGomCount(a, 0, 0), Act: _ => { });
        table["LOADFILETOMEMORY"] = table["LOADFILETOMEMORYEX"] = new("LOADFILETOMEMORY ..\\QuestDiary\\名单.txt 0", a => ClassicGomFirstError(ClassicGomCount(a, 1, 2), a.Count > 1 ? ClassicGomNumberAt(a, 1, 0, 1, "类型") : null),
            World: true, Act: _ => { });

        table["AUTOTAKEOFFITEM"] = new("AUTOTAKEOFFITEM 1", a => ClassicGomFirstError(ClassicGomCount(a, 1, 1), ClassicGomNumberAt(a, 0, 0, 100, "位置")), Act: call =>
        {
            var player = call.Player;
            if (!call.Number(0, 0, 100, "位置", out long position)) return;
            int slot = GomSlot(player, position.ToString());
            if (slot < 0 || BagSlotTable.IsBagIndex(slot)) { call.Fail($"没有 {position} 号位置"); return; }
            if (player.Info.Equipment[slot] is not { } worn) return; // 本来就没穿
            int free = Array.FindIndex(player.Info.Inventory, Math.Min(6, player.Info.Inventory.Length), item => item == null);
            if (free < 0) call.Fail("背包满了，脱不下来");
            else
            {
                player.RemoveItem(MirGridType.Inventory, worn.UniqueID, free);
                if (player.Info.Equipment[slot] == worn) call.Fail("这件脱不下来，可能是诅咒、结婚戒指，或者触发里不让脱");
            }
        });

        foreach (bool on in new[] { true, false })
        {
            string name = on ? "STOPTAKEON" : "STOPTAKEOFF", page = on ? "[@BeginTakeOn]" : "[@BeginTakeOff]";
            table[name] = new(name + " 1", a => ClassicGomFirstError(ClassicGomCount(a, 1, 1), a.Count > 0 ? ClassicGomNumberAt(a, 0, 0, 1, "参数") : null), Act: call =>
            {
                if (!call.Number(0, 0, 1, "参数", out long stop)) return;
                if (!ScriptTriggers.BeforeWearing(call.Player, on)) call.Fail($"只能写在 {page} 里");
                else if (stop == 1) call.Segment.RunInterceptAct(call.Player, ["CANCEL"]);
            });
        }

        table["CHANGEBAGCOUNT"] = new("CHANGEBAGCOUNT + 1", a => ClassicGomFirstError(ClassicGomCount(a, 2, 2), a.Count == 0 || a[0] is "+" or "=" ? null : a[0] == "-" ? "引擎的背包只能加不能减" : $"「{a[0]}」不对，要写 + 或 =",
            ClassicGomNumberAt(a, 1, 1, 206, "格数")), Act: ChangeClassicGomBag);

        table["SETSTORAGEOPEN"] = new("SETSTORAGEOPEN 2|3 1", a => ClassicGomFirstError(ClassicGomCount(a, 2, 2),
            ClassicGomNumberAt(a, 0, 2, Globals.StoragePageLimit, "第几个仓库"), ClassicGomNumberAt(a, 1, 1, 1, "开")), Act: call =>
        {
            if (ClassicGomInTrigger(call)) return;
            if (!call.Number(0, 2, Globals.StoragePageLimit, "第几个仓库", out long page) ||
                !call.Number(1, 1, 1, "开", out _)) return;
            var player = call.Player;
            var account = player.Account;
            var permanent = new DateTime(2999, 1, 1);
            if (page == 3 && (!account.HasExpandedStorage || account.ExpandedStorageExpiryDate < permanent ||
                account.Storage.Length < 2 * Globals.StorageGridSize))
            {
                call.Fail("开启第三页前，请先永久开启仓库第二页");
                return;
            }
            account.ExpandStorage((int)page);
            account.HasExpandedStorage = true;
            if (account.ExpandedStorageExpiryDate < permanent) account.ExpandedStorageExpiryDate = permanent;
            player.SendStorageCapacity();
        });

        table["ADDGUILDMEMBER"] = new("ADDGUILDMEMBER 行会 [人名]", a => a.Count < 2 ? ClassicGomPassOn : ClassicGomCount(a, 2, 2), Act: call =>
        {
            var guild = Envir.GetGuild(call.Text(0));
            var other = Envir.GetPlayer(call.Text(1));
            if (guild == null) call.Fail($"没有行会「{call.Text(0)}」");
            else if (other == null) call.Fail($"「{call.Text(1)}」不在线");
            else if (other.MyGuild != null) call.Fail($"「{other.Name}」已经有行会了");
            else
            {
                other.PendingGuildInvite = guild;
                other.GuildInvite(true);
                if (other.MyGuild != guild) call.Fail($"「{other.Name}」没进得了「{guild.Name}」，可能是行会满了");
            }
        });

        table["GETUPGRADECOUNT"] = new("GETUPGRADECOUNT 1 N1", a => ClassicGomFirstError(ClassicGomCount(a, 2, 2), ClassicGomTargetAt(a, 1)), Act: call =>
        {
            var player = call.Player;
            string position = call.Text(0).Trim();
            if (position == "*" || position.Equals("all", StringComparison.OrdinalIgnoreCase))
                call.Set(call.Name(1), player.Info.Equipment.Where((item, slot) => !BagSlotTable.IsBagIndex(slot)).Sum(item => (long)ItemInstanceStore.UpgradeCount(item)));
            else if (position != "-1" && GomSlot(player, position) < 0) call.Fail($"没有 {position} 号位置");
            else call.Set(call.Name(1), ItemInstanceStore.UpgradeCount(EtUpgradeItem(player, position, upgrading: position == "-1")));
        });

        table["HIGHLEVELKILLMONFIXEXP"] = new("HIGHLEVELKILLMONFIXEXP 720", a => a.Count == 1 && TryPlayerSwitch(a[0], out _) ? ClassicGomPassOn // 引擎原来的写法：0、1、ON、OFF、开、关
                : ClassicGomFirstError(ClassicGomCount(a, 1, 2), ClassicGomNumberAt(a, 0, 0, int.MaxValue, "秒数"), a.Count > 1 ? ClassicGomNumberAt(a, 1, 0, 1, "保存") : null),
            Act: call =>
            {
                if (call.Count == 1 && TryPlayerSwitch(call.Text(0), out bool on)) call.Player.GomFullMonsterExp = on; // 变量里是 0、1、ON、OFF
                else if (call.Number(0, 0, int.MaxValue, "秒数", out long seconds) && ClassicGomOption(call, 1, 1, "保存", out _)) call.Player.SetClassicGomFullExp(seconds);
            });
    }

    private static string ClassicGomSpellAt(List<string> args, int index) =>
        index >= args.Count ? "少写了技能" : args[index].Contains("<$") || args[index].Contains('%') || ScriptVars.TryParseVar(args[index], out _) || ClassicGomTempVar.IsMatch(args[index]) || Envir.MagicInfoList.Count == 0 ||
            GomServerInfo.FindSpell(args[index].Trim('"')) != null ? null : $"没有技能「{args[index]}」";

    /// <summary>“之前”的触发页跑完，引擎还要接着搬手上的东西，这时候不能把背包、仓库换成大的。</summary>
    private static bool ClassicGomInTrigger(ClassicGomCall call)
    {
        if (!ScriptTriggers.TryGetInterceptArgs(call.Player, out _)) return false;
        call.Fail("穿脱、掉落这类“之前”的触发页里不能改背包和仓库的格子，放到 NPC 的页里");
        return true;
    }

    private static void ChangeClassicGomBag(ClassicGomCall call)
    {
        if (ClassicGomInTrigger(call)) return;
        if (!call.Number(1, 1, 206, "格数", out long amount)) return;
        var player = call.Player;
        long wanted = call.Text(0) == "=" ? amount : player.Info.Inventory.Length + amount;
        if (wanted > 86) { call.Fail("引擎的背包最大 86 格"); return; }
        int before = player.Info.Inventory.Length;
        while (player.Info.Inventory.Length < wanted) player.Info.ResizeInventory();
        if (player.Info.Inventory.Length != before) player.Enqueue(new S.ResizeInventory { Size = player.Info.Inventory.Length });
    }

    private static void AddClassicGomMiscChecks(Dictionary<string, ClassicGomCommand> table)
    {
        static MirGender? Gender(string text) => text.Trim('"').ToUpperInvariant() switch { "MAN" or "男" or "0" => MirGender.Male, "WOMAN" or "女" or "1" => MirGender.Female, _ => null };

        table["GENDER"] = new("GENDER man", a => ClassicGomFirstError(ClassicGomCount(a, 1, 1), a.Count > 0 && !a[0].Contains("<$") && Gender(a[0]) == null ? $"性别「{a[0]}」不对，要写 man 或 woman" : null),
            Check: call => call.Player.Gender == Gender(call.Text(0)));

        table["CHECKHUM"] = new("CHECKHUM 3 300", a => a.Count > 2 ? ClassicGomPassOn // 引擎原来的写法：CHECKHUM >= 10 地图 [副本号]
                : ClassicGomFirstError(ClassicGomCount(a, 2, 2), ClassicGomNumberAt(a, 1, 0, int.MaxValue, "人数")), Check: call =>
        {
            if (!call.Number(1, 0, int.MaxValue, "人数", out long people)) return false;
            if (VFMap(call.Player, call.Text(0)) is { } map) return map.Players.Count >= people;
            call.Fail($"找不到地图「{call.Text(0)}」");
            return false;
        });

        table["CHECKDURAEVA"] = new("CHECKDURAEVA 黑铁矿石 10", a => ClassicGomFirstError(ClassicGomCount(a, 2, 2), ClassicGomNumberAt(a, 1, 0, 65, "品质")), Check: call =>
        {
            if (!call.Number(1, 0, 65, "品质", out long quality)) return false;
            var held = call.Player.Info.Inventory.Where(item => item?.Info != null && GomItemNameMatch(item, call.Text(0))).ToArray();
            return held.Length > 0 && held.Average(item => item.CurrentDura) >= quality * 1000;
        });

        table["CHECKMAGIC"] = new("CHECKMAGIC 雷电术", a => ClassicGomFirstError(ClassicGomCount(a, 1, 1), ClassicGomSpellAt(a, 0)), Check: call => ClassicGomSkill(call, 0) is { } spell && call.Player.Info.Magics.Exists(known => known.Spell == spell));

        table["CHECKTRANPOINT"] = new("CHECKTRANPOINT 雷电术 > 100", a => ClassicGomFirstError(ClassicGomSpellAt(a, 0), ClassicGomCompareAt(a, 1), ClassicGomCount(a, 3, 3), ClassicGomNumberAt(a, 2, 0, ushort.MaxValue, "点数")), Check: call =>
            ClassicGomSkill(call, 0) is { } spell && call.Number(2, 0, ushort.MaxValue, "点数", out long points) &&
            call.Player.Info.Magics.Find(known => known.Spell == spell) is { } magic && call.Compare(1, magic.Experience, points));

        table["LASTKILLBYHUM"] = new("LASTKILLBYHUM", a => ClassicGomCount(a, 0, 0), Check: call => GomScriptValues.KilledByHuman(call.Player));
    }
}
