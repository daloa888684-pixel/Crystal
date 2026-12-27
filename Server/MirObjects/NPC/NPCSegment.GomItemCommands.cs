using System.Globalization;
using Server.MirDatabase;
using Server.MirEnvir;

namespace Server.MirObjects;

public partial class NPCSegment
{
    private static readonly Dictionary<string, (int Min, int Max, int Result)> GomItemSyntax = new(StringComparer.OrdinalIgnoreCase)
    {
        ["GETUSERITEMNAME"] = (2, 2, 2),
        ["GETITEMNAMEBYMAKEINDEX"] = (2, 2, 2),
        ["LINKPICKUPITEM"] = (0, 0, 0),
        ["CHANGEITEMLOOKS"] = (3, 3, 0),
        ["CHANGEITEMSHAPE"] = (3, 3, 0),
        ["ETSETITEMSHAPE"] = (2, 2, 0),
        ["GETDBITEMFIELDVALUE"] = (3, 3, 3),
        ["ETGETDBITEMFIELDVALUE"] = (3, 3, 3),
        ["ETGETDBIDXITEMFIELDVALUE"] = (3, 3, 3),
        ["ETGETITEMFIELDVALUE"] = (3, 3, 3),
        ["ETGETITEMFIELDVALUEA"] = (3, 3, 3),
        ["GETALLDBITEMFIELDVALUE"] = (2, 2, 2),
        ["GETDBMONSTERFIELDVALUE"] = (3, 3, 3),
        ["GETSTORAGEITEMCOUNT"] = (2, 2, 2),
        ["GETSTORAGEITEMINFO"] = (3, 3, 3),
        ["TAKESTORAGEITEM"] = (2, 2, 0),
        ["TAKE"] = (1, 3, 0),
        ["TAKEITEM"] = (1, 3, 0),
        ["DELITEMBYMAKEINDEX"] = (1, 1, 0),
        ["ETDELUSERITEM"] = (4, 4, 0),
        ["TAKEDLGITEM"] = (0, 0, 0),
        ["TAKEBAGITEM"] = (7, 9, 0),
        ["TAKEBAGITEMEX"] = (10, 12, 0),
        ["LOOPBAGITEMS"] = (4, 4, 0),
        ["TAKEEX"] = (1, 1, 0),
        ["CHANGEITEMDURA"] = (4, 4, 0),
        ["EATITEM"] = (1, 2, 0),
        ["AUTOTAKEONITEM"] = (0, 1, 0),
        ["TAKEONITEM"] = (1, 2, 0),
        ["GETBAGITEMINFO"] = (3, 3, 3),
        ["GETEQUIPITEMINFO"] = (3, 3, 3),
        ["REDEEMGIFTCODE"] = (2, 2, 2),
        ["UPGRADEITEMEX"] = (4, 5, 5),
        ["TRANSFERITEMADDVALUE"] = (4, 4, 4),
        ["GIFTCREDIT"] = (3, 3, 3),
        ["GIFTCREDITTOCHAR"] = (3, 3, 3),
        ["DUELINVITE"] = (2, 2, 2),
        ["DUELREPLY"] = (3, 3, 3),
        ["DUELEND"] = (1, 1, 1),
        ["SETSHOPITEMPRICERATE"] = (1, 1, 0),
        ["PERSONALSTALL"] = (1, 3, 0),
        ["ENTERCROSSSIEGE"] = (0, 0, 0),
        ["LEAVECROSSSIEGE"] = (0, 0, 0),
    };

    private bool ParseGomItemAct(List<NPCActions> actions, string command, string line)
    {
        if (!GomItemSyntax.TryGetValue(command, out var syntax)) return false;
        string[] tokens = ParseArguments(ScriptLangTokens(line).ToArray());
        if (command == "TAKEITEM" && (tokens.Length < 2 || !tokens[1].Trim('"').EndsWith('*'))) return false;

        int resultIndex = syntax.Result;
        if (resultIndex > 0 && resultIndex < tokens.Length)
        {
            int end = resultIndex;
            string variable;
            if (IsEtItemQuery(command))
            {
                string legacy = tokens[end].Trim('"');
                if (legacy.StartsWith("<$STR(", StringComparison.OrdinalIgnoreCase) && legacy.EndsWith(")>", StringComparison.Ordinal))
                    tokens[end] = legacy[6..^2];
            }
            if (IsEtItemQuery(command) && IsEtTemporaryVar(tokens[end]))
                variable = tokens[end++];
            else
                variable = ScriptLangTarget(tokens, ref end);
            if (variable == null || end != tokens.Length)
            {
                ScriptPoint.Reject($"{command} 的最后一项需要有效的变量");
                return true;
            }
            tokens = tokens.Take(resultIndex).Append(variable).ToArray();
        }

        if (tokens.Length - 1 < syntax.Min || tokens.Length - 1 > syntax.Max)
        {
            if (command.ToUpperInvariant() is "TAKE" or "TAKEITEM" or "TAKESTORAGEITEM" or "TAKEDLGITEM")
                return InvalidCost(actions, $"{command} 参数数量不正确");
            ScriptPoint.Reject($"{command} 参数数量不正确");
        }
        else
        {
            // 背包逐件回调无需出现在对话按钮中。只登记供脚本执行的页，不开放点击。
            if (command.Equals("LOOPBAGITEMS", StringComparison.OrdinalIgnoreCase) &&
                NPCScript.TryFlowTarget(tokens[1].Trim('"'), false, out var target) &&
                target.Args.Length == 0 && target.Result.Length == 0)
                Page.ExternalCallbacks.Add(target.Key);
            actions.Add(new NPCActions(ActionType.VarsFetch, tokens));
        }
        return true;
    }

    private bool RunGomItemAct(PlayerObject player, IList<string> args)
    {
        string command = args[0].ToUpperInvariant();
        if (!GomItemSyntax.TryGetValue(command, out var syntax)) return false;
        if (player == null) return true;

        if (command is "TAKEBAGITEM" or "TAKEBAGITEMEX")
        {
            if (command == "TAKEBAGITEM" && TryClassicGomRecycle(player, args)) return true; //claude/gom-cmd5-small
            EtTakeBag(player, args, command == "TAKEBAGITEMEX");
            return true;
        }

        if (command == "PERSONALSTALL")
            return player.ProcessPersonalStall(args.ToArray());

        if (command == "LINKPICKUPITEM")
        {
            ScriptTriggers.LinkItemEvent(player);
            return true;
        }

        if (command is "CHANGEITEMLOOKS" or "CHANGEITEMSHAPE" or "ETSETITEMSHAPE")
        {
            RunEtItemAppearance(player, command, args);
            return true;
        }

        if (command is "ENTERCROSSSIEGE" or "LEAVECROSSSIEGE")
            return CrossSiege.HandleCommand(player, "@" + command);

        if (syntax.Result > 0 && command != "UPGRADEITEMEX")
        {
            if (!ScriptVars.Enabled)
            {
                ScriptPoint.Reject($"{command} 需要启用脚本变量");
                return true;
            }
            if (command == "REDEEMGIFTCODE")
            {
                string code = ReplaceValue(player, SLValue(player, args[1]));
                SLSet(player, args[2], (int)GiftCodeRewards.TryRedeem(player, code));
                return true;
            }
            if (command is "GIFTCREDIT" or "GIFTCREDITTOCHAR")
            {
                RunCreditGift(player, args);
                return true;
            }
            if (command == "TRANSFERITEMADDVALUE")
            {
                bool moved = false;
                if (!ItemBoxSystem.TryGetBoxSlot(SLValue(player, args[1]), out int fromSlot) ||
                    !ItemBoxSystem.TryGetBoxSlot(SLValue(player, args[2]), out int toSlot))
                    ScriptPoint.Reject("来源或目标物品框格号无效");
                else if (!NewStatInfo.TryParse(SLValue(player, args[3]), out Stat stat))
                    ScriptPoint.Reject("指定的附加属性不存在");
                else moved = ItemBoxSystem.TransferAddedStat(player, fromSlot, toSlot, stat);
                SLSet(player, args[4], moved ? 1 : 0);
                return true;
            }
            if (command is "DUELINVITE" or "DUELREPLY" or "DUELEND")
            {
                RunDuelAction(player, args);
                return true;
            }
            object result = ReadGomItemCommand(player, command, args);
            string target = args[syntax.Result];
            string resultText = Convert.ToString(result, CultureInfo.InvariantCulture) ?? string.Empty;
            if (IsEtItemQuery(command) && IsEtTemporaryVar(target)) SetEtHumanValue(player, target, resultText);
            else SLSet(player, target, resultText);
            return true;
        }

        string selector = args.Count > 1 ? SLValue(player, args[1]).Trim() : string.Empty;
        bool success;
        switch (command)
        {
            case "TAKE":
            case "TAKEITEM":
            case "TAKESTORAGEITEM":
                bool fromStorage = command == "TAKESTORAGEITEM";
                int count = 1, durability = 0;
                success = (args.Count < 3 || GomItemNumber(player, args[2], 0, int.MaxValue, out count)) &&
                    (args.Count < 4 || GomItemNumber(player, args[3], 0, ushort.MaxValue / 1000, out durability)) &&
                    TryGomItemFilter(selector, !fromStorage, out var filter) &&
                    (count == 0 || player.GomTakeItems(item => filter(item) && item.CurrentDura >= durability * 1000,
                        count, fromStorage));
                if (!success)
                    ScriptPoint.RejectCost(fromStorage ? "个人仓库未解锁或可用物品不足" : "符合名称和持久要求的可用物品不足");
                break;

            case "SETSHOPITEMPRICERATE":
                success = GomItemNumber(player, args[1], 1, 100, out int shopRate);
                if (success) player.SetGameShopPriceRate(shopRate);
                break;

            case "TAKEEX":
                success = TryGomEquipmentSlot(player, selector, out int removeSlot) && player.GomUnequip(removeSlot);
                break;

            case "DELITEMBYMAKEINDEX":
                DeleteBagItemsById(player, selector);
                return true;

            case "ETDELUSERITEM":
                DeleteEtUserItems(player, selector, args);
                return true;

            case "TAKEDLGITEM":
                if (ItemBoxSystem.GetBoxItem(player) is { } submitted && PlayerObject.CanDeleteEtItem(submitted) &&
                    ItemBoxSystem.TakeItem(player, Key))
                    ItemInstanceStore.RemoveLostDrop(submitted);
                else ScriptPoint.RejectCost("物品框中没有可收取的物品");
                return true;

            case "LOOPBAGITEMS":
                LoopBagItems(player, selector, args);
                return true;

            case "CHANGEITEMDURA":
                success = ChangeGomItemDurability(player, selector, SLValue(player, args[2]), args[3], args[4]);
                break;

            case "EATITEM":
                int wanted = 1;
                success = args.Count < 3 || GomItemNumber(player, args[2], 1, 100, out wanted);
                if (!success) break;
                var potion = FindGomItemInfo(selector);
                if (potion == null) return true;
                if (potion.Type != ItemType.Potion)
                {
                    ScriptPoint.Reject("指定物品不是可饮用的药水");
                    return true;
                }
                success = player.GomEatItems(item => item.Info.Index == potion.Index, wanted) == wanted;
                break;

            case "AUTOTAKEONITEM":
            case "TAKEONITEM":
                success = RunGomEquip(player, selector, args, command == "AUTOTAKEONITEM" && args.Count == 1);
                break;

            case "UPGRADEITEMEX":
                if (args.Count == 6 && !ScriptVars.Enabled)
                {
                    ScriptPoint.Reject("UPGRADEITEMEX 写入结果需要启用脚本变量");
                    return true;
                }
                success = UpgradeGomItem(player, selector, args, out bool upgraded);
                if (args.Count == 6) SLSet(player, args[5], upgraded ? 1 : 0);
                break;

            default:
                return false;
        }

        if (!success && !ScriptPoint.Rejected)
            ScriptPoint.Current.Report("未完成，目标物品不足、未解锁或物品当前状态不允许");
        return true;
    }

    private static void DeleteBagItemsById(PlayerObject player, string list)
    {
        var ids = new HashSet<ulong>();
        foreach (string value in list.Split(',', StringSplitOptions.TrimEntries))
            if (ulong.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out ulong id) && id != 0)
                ids.Add(id);
            else
                ScriptPoint.Reject("物品唯一编号须为正整数，已跳过无效编号");

        var targets = player.Info.Inventory.Where(item => item?.Info != null && item.Count > 0 && ids.Contains(item.UniqueID)).ToArray();
        foreach (UserItem item in targets)
            player.GomTakeItems(candidate => ReferenceEquals(candidate, item), item.Count, false);
    }

    private static void DeleteEtUserItems(PlayerObject player, string name, IList<string> args)
    {
        if (!ulong.TryParse(SLValue(player, args[2]), NumberStyles.None, CultureInfo.InvariantCulture, out ulong id))
        {
            ScriptPoint.Reject("物品唯一编号须为非负整数，0 表示不限编号");
            return;
        }
        if (!GomItemNumber(player, args[3], 0, 1, out int fuzzy) ||
            !GomItemNumber(player, args[4], 0, 2, out int scope) ||
            !TryGomItemFilter(name, fuzzy == 1, out var filter)) return;

        player.DeleteEtUserItems(item => (id == 0 || item.UniqueID == id) && filter(item),
            bag: scope != 2, equipped: scope != 1);
    }

    private const string BagLoopActive = "GomLoopBagItemsActive";

    private void LoopBagItems(PlayerObject player, string callback, IList<string> args)
    {
        if (!ScriptVars.Enabled || !NPCScript.TryFlowTarget(callback, false, out var target) ||
            target.Args.Length != 0 || target.Result.Length != 0 ||
            !NPCScript.TryFlowVariable(player, args[2], out var idVariable) ||
            !NPCScript.TryFlowVariable(player, args[3], out var nameVariable) || !nameVariable.IsString ||
            !NPCScript.TryFlowVariable(player, args[4], out var countVariable))
        {
            ScriptPoint.Reject("LOOPBAGITEMS 需要有效的回调标签和三个变量");
            return;
        }

        var script = NPCScript.Get(player.NPCScriptID);
        if (script == null || !script.HasFlowPage(target.Key))
        {
            ScriptPoint.Reject($"LOOPBAGITEMS 找不到本 NPC 的回调 {callback}");
            return;
        }
        if (!player.NPCData.TryAdd(BagLoopActive, true))
        {
            ScriptPoint.Reject("LOOPBAGITEMS 不能在自己的回调内再次启动");
            return;
        }

        try
        {
            ulong[] originalIds = player.Info.Inventory.Where(item => item?.Info != null)
                .Select(item => item.UniqueID).ToArray();
            foreach (ulong id in originalIds)
            {
                var item = player.Info.Inventory.FirstOrDefault(candidate => candidate?.UniqueID == id);
                if (item?.Info == null) continue;

                ScriptVars.SetString(player, idVariable, id.ToString(CultureInfo.InvariantCulture));
                ScriptVars.SetString(player, nameVariable, item.Info.FriendlyName);
                ScriptVars.SetString(player, countVariable, item.Count.ToString(CultureInfo.InvariantCulture));
                script.RunFlowSubpage(player, target);
            }
        }
        finally { player.NPCData.Remove(BagLoopActive); }
    }

    private static object ReadGomItemCommand(PlayerObject player, string command, IList<string> args)
    {
        string value = (IsEtItemQuery(command) ? EtHumanValue(player, args[1]) : SLValue(player, args[1])).Trim();
        switch (command)
        {
            case "GETUSERITEMNAME":
                return TryGomEquipmentSlot(player, value, out int slot) ? player.Info.Equipment[slot]?.Info?.Name : null;
            case "GETITEMNAMEBYMAKEINDEX":
                if (value == "-1") return ScriptTriggers.GetLinkedItem(player)?.Info?.Name;
                return ulong.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out ulong id) && id > 0
                    ? player.GomFindItemById(id)?.Info?.Name : BadItemQuery("物品唯一编号须为正整数，-1 表示当前关联物品");
            case "GETDBITEMFIELDVALUE":
                return ReadGomItemField(FindGomItemInfo(value), SLValue(player, args[2]));
            case "ETGETDBITEMFIELDVALUE":
            case "ETGETDBIDXITEMFIELDVALUE":
            case "ETGETITEMFIELDVALUE":
            case "ETGETITEMFIELDVALUEA":
                return ReadEtItemCommand(player, command, value, SLValue(player, args[2]));
            case "GETDBMONSTERFIELDVALUE":
                return ReadGomMonsterField(FindGomMonsterInfo(value), SLValue(player, args[2]));
            case "GETALLDBITEMFIELDVALUE":
                return player.Info.Equipment.Select((item, index) => (item, index))
                    .Where(entry => !BagSlotTable.IsBagIndex(entry.index) && entry.item != null)
                    .Select(entry => entry.item.Info).DefaultIfEmpty()
                    .Sum(item => ReadGomItemField(item, value) switch { long numeric => numeric, _ => 0L });
            case "GETBAGITEMINFO":
                var inventory = player.Info.Inventory;
                return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int bagIndex) &&
                    bagIndex < inventory.Length ? ReadGomStoredItem(inventory[bagIndex], SLValue(player, args[2])) :
                        BadItemQuery($"背包格号须为 0 至 {inventory.Length - 1} 的整数");
            case "GETEQUIPITEMINFO":
                return TryGomEquipmentSlot(player, value, out int equipmentSlot)
                    ? ReadGomStoredItem(player.Info.Equipment[equipmentSlot], SLValue(player, args[2])) : null;
            case "GETSTORAGEITEMCOUNT":
                var template = FindGomItemInfo(value);
                if (template == null) return 0L;
                return player.GomStorageItems().Where(entry => PlayerObject.CanUseAsMaterial(entry.Item) &&
                    entry.Item.Info.Index == template.Index).Sum(entry => (long)entry.Item.Count);
            case "GETSTORAGEITEMINFO":
                if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int storageIndex) ||
                    player.Account?.Storage == null || storageIndex >= player.Account.Storage.Length ||
                    !player.Account.IsValidStorageIndex(storageIndex))
                    return BadItemQuery("个人仓库格号无效或越界，从 0 起算");
                return ReadGomStoredItem(player.GomStorageItems().FirstOrDefault(entry => entry.Slot == storageIndex).Item, SLValue(player, args[2]));
            default:
                return null;
        }
    }

    private static object BadItemQuery(string reason)
    {
        ScriptPoint.Reject(reason);
        return null;
    }

    private static bool TryGomItemFilter(string selector, bool allowPrefix, out Func<UserItem, bool> filter)
    {
        filter = null;
        if (!selector.EndsWith('*'))
        {
            var info = FindGomItemInfo(selector);
            if (info == null) return false;
            filter = item => item?.Info?.Index == info.Index;
            return true;
        }
        if (!allowPrefix) return ScriptPoint.Reject("这里需要完整物品名，不能用通配符");
        string prefix = selector[..^1];
        if (string.IsNullOrWhiteSpace(prefix)) return ScriptPoint.Reject("物品名前缀不能为空");
        filter = item => item?.Info != null && (item.Info.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
            item.Info.FriendlyName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
        return true;
    }

    private static ItemInfo FindGomItemInfo(string name)
    {
        var result = Envir.GetItemInfo(name?.Trim().Trim('"'), out int matches);
        if (result == null)
            ScriptPoint.Reject(matches > 1 ? $"物品「{name}」重名，共 {matches} 条，请改用唯一内部名" : $"找不到物品「{name}」");
        return result;
    }

    internal static MonsterInfo FindGomMonsterInfo(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            ScriptPoint.Reject("怪物名称不能为空");
            return null;
        }
        var result = Envir.GetMonsterInfo(name);
        if (result != null) return result;
        result = MirEnvir.Envir.FindCommandAlias(Envir.MonsterInfoList, name, monster => monster.GameName, out int matches);
        if (result == null)
            ScriptPoint.Reject(matches > 1 ? $"怪物「{name}」重名，请改用唯一内部名" : $"找不到怪物「{name}」");
        return result;
    }

    private static bool GomItemNumber(PlayerObject player, string expression, int min, int max, out int result) =>
        (int.TryParse(SLValue(player, expression), NumberStyles.Integer, CultureInfo.InvariantCulture, out result) &&
            result >= min && result <= max) || ScriptPoint.Reject($"数值非法或越界，须为 {min} 至 {max} 的整数");

    private static bool TryGomEquipmentSlot(PlayerObject player, string value, out int slot)
    {
        if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out slot))
        {
            slot = Enum.TryParse(value, true, out EquipmentSlot known) && Enum.IsDefined(known)
                ? (int)known
                : StrengthenSystem.ParseSlot(value);
        }
        return (slot >= 0 && slot < player.Info.Equipment.Length && !BagSlotTable.IsBagIndex(slot)) ||
            ScriptPoint.Reject("装备格号或部位无效，不能指定背包格");
    }

    private static bool TryGomItemStat(string value, out Stat stat) =>
        Enum.TryParse(value, true, out stat) && Enum.IsDefined(stat) && stat != Stat.Unknown;

    private static object ReadGomItemField(ItemInfo info, string field)
    {
        return field.Trim().ToUpperInvariant() switch
        {
            "NAME" => info?.Name, "DISPLAYNAME" => info?.FriendlyName, "INDEX" => (long?)info?.Index,
            "TYPE" => (long?)info?.Type, "GRADE" => (long?)info?.Grade, "SHAPE" => (long?)info?.Shape,
            "DURABILITY" => (long?)info?.Durability, "WEIGHT" => (long?)info?.Weight, "LIGHT" => (long?)info?.Light,
            "PRICE" => (long?)info?.Price, "STACKSIZE" => (long?)info?.StackSize, "IMAGE" => (long?)info?.Image,
            "REQUIREDAMOUNT" or "REQUIREDLEVEL" => (long?)info?.RequiredAmount, "REQUIREDTYPE" => (long?)info?.RequiredType,
            "REQUIREDCLASS" => (long?)info?.RequiredClass, "REQUIREDGENDER" => (long?)info?.RequiredGender,
            _ => TryGomItemStat(field, out Stat stat) ? (long?)info?.Stats[stat] : BadItemQuery($"无法识别物品字段「{field}」")
        };
    }

    private static object ReadGomMonsterField(MonsterInfo info, string field)
    {
        if (info == null) return null;
        return field.Trim().ToUpperInvariant() switch
        {
            "NAME" => info.Name, "DISPLAYNAME" => info.GameName, "INDEX" => (long)info.Index,
            "LEVEL" => (long)info.Level, "EXPERIENCE" or "EXP" => (long)info.Experience, "AI" => (long)info.AI,
            "VIEWRANGE" => (long)info.ViewRange, "ATTACKSPEED" => (long)info.AttackSpeed, "MOVESPEED" => (long)info.MoveSpeed,
            "ISBOSS" => info.IsBoss ? 1L : 0L,
            _ => TryGomItemStat(field, out Stat stat) ? (long)info.Stats[stat] : BadItemQuery($"无法识别怪物字段「{field}」")
        };
    }

    private static object ReadGomStoredItem(UserItem item, string field)
    {
        return field.Trim().ToUpperInvariant() switch
        {
            "COUNT" => (long?)item?.Count, "MAKEINDEX" or "UNIQUEID" => item?.UniqueID,
            "CURRENTDURA" => (long?)item?.CurrentDura, "MAXDURA" => (long?)item?.MaxDura,
            _ => ReadGomItemField(item?.Info, field)
        };
    }

    private static bool RunGomEquip(PlayerObject player, string selector, IList<string> args, bool equipAll)
    {
        int? requestedSlot = null;
        if (args.Count == 3)
        {
            if (!TryGomEquipmentSlot(player, SLValue(player, args[2]), out int slot)) return false;
            requestedSlot = slot;
        }
        if (equipAll)
        {
            bool equipped = false;
            foreach (UserItem item in player.Info.Inventory.ToArray())
                equipped |= player.GomEquip(item, null);
            return equipped;
        }

        UserItem candidate;
        if (ulong.TryParse(selector, NumberStyles.None, CultureInfo.InvariantCulture, out ulong id))
        {
            if (id == 0) return ScriptPoint.Reject("穿戴物品的唯一编号不能为 0");
            candidate = player.Info.Inventory.FirstOrDefault(item => item?.UniqueID == id);
        }
        else
        {
            var info = FindGomItemInfo(selector);
            if (info == null) return false;
            candidate = player.Info.Inventory.FirstOrDefault(item => item?.Info?.Index == info.Index);
        }
        return player.GomEquip(candidate, requestedSlot);
    }

    private static bool ChangeGomItemDurability(PlayerObject player, string selector, string field, string op, string value)
    {
        if (!TryGomEquipmentSlot(player, selector, out int slot) || player.Info.Equipment[slot] is not UserItem item ||
            !GomItemNumber(player, value, 0, ushort.MaxValue, out int amount)) return false;

        bool maximum = field.Equals("MAX", StringComparison.OrdinalIgnoreCase);
        if (!maximum && !field.Equals("CURRENT", StringComparison.OrdinalIgnoreCase)) return ScriptPoint.Reject("持久字段须写 MAX 或 CURRENT");
        int current = maximum ? item.MaxDura : item.CurrentDura;
        int adjusted = op switch { "=" => amount, "+" => current + amount, "-" => current - amount, _ => -1 };
        if (op is not ("=" or "+" or "-")) return ScriptPoint.Reject("调整持久的运算符须写 =、+ 或 -");
        if (adjusted > current && (item.Info.Bind.HasFlag(BindMode.DontRepair) || ItemInstanceStore.HasMailRule(item, EtMailRule.Repair))) return false;

        if (maximum) item.MaxDura = (ushort)Math.Clamp(adjusted, 0, ushort.MaxValue);
        item.CurrentDura = (ushort)Math.Clamp(maximum ? item.CurrentDura : adjusted, 0, item.MaxDura);
        player.GomRefreshEquipmentItem(item);
        return true;
    }

    private static bool UpgradeGomItem(PlayerObject player, string selector, IList<string> args, out bool upgraded)
    {
        upgraded = false;
        if (!TryGomEquipmentSlot(player, selector, out int slot)) return false;
        if (!TryGomItemStat(SLValue(player, args[2]), out Stat stat) || stat == Stat.Hero)
            return ScriptPoint.Reject("升级物品指定了无效的属性");
        if (!GomItemNumber(player, args[3], 1, short.MaxValue, out int increment) ||
            !GomItemNumber(player, args[4], 0, 100, out int chance) ||
            player.Info.Equipment[slot] is not UserItem item) return false;

        if (Envir.Random.Next(100) >= chance) return true;
        int before = item.AddedStats[stat];
        int after = (int)Math.Min(short.MaxValue, (long)before + increment);
        if (after <= before) return true;

        item.AddedStats[stat] = after;
        player.GomRefreshEquipmentItem(item);
        upgraded = true;
        return true;
    }
}
