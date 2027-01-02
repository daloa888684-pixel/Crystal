using System.Drawing;
using System.Globalization;
using System.Text;
using Server.MirDatabase;
using Server.MirEnvir;
using S = ServerPackets;

namespace Server.MirObjects
{
    public partial class NPCSegment
    {
        private static readonly Dictionary<string, (int Min, int Max)> PlayerChecks = new(StringComparer.OrdinalIgnoreCase)
        {
            ["CHECKSTOPM2MAKEMON"] = (2, 2),
            ["CHECKITEMUPGRADECOUNT"] = (5, 5),
            ["CHECKNOTDROPITEMCOUNT"] = (3, 3),
            ["CHECKSHOPSTALLSTATUS"] = (1, 1),
            ["CHECKMYSHOP"] = (1, 1),
            ["CHECKSHOPNAME"] = (2, 2),
            ["CHECKPOSELEVEL"] = (3, 3),
            ["CHECKPOSEGENDER"] = (2, 2),
            ["CHECKPOSEDIR"] = (1, 1),
            ["ISHIGH"] = (2, 2),
            ["CHECKATTACKMODE"] = (2, 2),
            ["CHECKMEMBERLEVEL"] = (3, 3),
            ["CHECKMEMBERTYPE"] = (2, 2),
            ["CHECKUSERDATE"] = (4, 4),
            ["CHECKNAMEDATETIMELIST"] = (4, 4),
            ["CHECKSTATEVALUE"] = (4, 4),
            ["KILLBYHUM"] = (1, 1),
            ["CHECKCURRTARGETRACE"] = (3, 3),
            ["CHECKRECALL"] = (2, 2),
            ["PLAYDIE"] = (1, 2),
            ["CHECKKILLMONNAME"] = (2, 2),
            ["HITMON"] = (2, 2),
            ["CHECKFIRSTBLOOD"] = (2, 2),
            ["CHECKSUCKDAMAGE"] = (3, 4),
            ["CHECKBAGITEM"] = (3, 4),
            ["CHECKFENGHAOCOUNT"] = (3, 3),
            ["CHECKBAGSIZE"] = (2, 2),
            ["CHECKHUMBAG"] = (4, 4),
            ["CHECKGROUPMEMBERCOUNT"] = (3, 3),
            ["CHECKMAPNAME"] = (2, 2),
            ["ISONMAP"] = (2, 2),
            ["ISGROUPMASTER"] = (1, 1),
            ["COMPARETEXT"] = (3, 3),
            ["CHECKTIME"] = (6, 6),
            ["CHECKCONTAINSTEXT"] = (3, 3),
            ["CHECKMAPHUMANCOUNT"] = (4, 4),
            ["CHECKMONMAP"] = (3, 3),
            ["CHECKSTRINGLENGTH"] = (4, 4),
            ["ETCHECKTEXTLENGTH"] = (4, 4),
            ["CHECKKILLSLAVENAME"] = (2, 2),
        };

        private static readonly Dictionary<string, (int Min, int Max)> PlayerActions = new(StringComparer.OrdinalIgnoreCase)
        {
            ["STOPM2MAKEMON"] = (4, 5),
            ["BACKPACKRECOVERY"] = (2, 2),
            ["SETNUMBER"] = (3, 3),
            ["SENDRECYCLE"] = (1, 1),
            ["CLEARMAPMON"] = (2, 2),
            ["ETGETITEMSTONECOUNT"] = (4, 4),
            ["ETGETUPGRADECOUNT"] = (3, 3),
            ["CHANGEITEMUPGRADECOUNT"] = (4, 4),
            ["ETGETSTONECOUNT"] = (3, 3),
            ["DRILLHOLE"] = (11, 11),
            ["ETSOCKETMOVE"] = (5, 5),
            ["SOCKETABLEITEM"] = (11, 11),
            ["CLEARSTONEUPGRADE"] = (2, 2),
            ["ETNOTDROPITEMCOUNT"] = (2, 2),
            ["NOTDROPITEMCOUNT"] = (3, 3),
            ["ETHUMANDROPUSEITEM"] = (3, 3),
            ["CREATEMYSHOP"] = (2, 2),
            ["SHOPSTALL"] = (1, 1),
            ["GETPOSENAME"] = (2, 3),
            ["ETGETMAPHUMCOUNT"] = (4, 4),
            ["GETMAPMONSTERNUMXY"] = (6, 6),
            ["ETGETITEMSNUMBER"] = (3, 4),
            ["QUERYBAG"] = (1, 1),
            ["GETBAGINFO"] = (3, 4),
            ["GETBAGITEMFIELDVALUE"] = (5, 5),
            ["ETDECODETIME"] = (3, 4),
            ["ETGETDATETIME"] = (3, 3),
            ["ETSETPICKSTATE"] = (2, 2),
            ["PICKUPITEMS"] = (4, 4),
            ["ETUNIXTOSTR"] = (4, 4),
            ["SETONTIMER"] = (3, 3),
            ["SETOFFTIMER"] = (2, 2),
            ["ETSETONTIMER"] = (3, 4),
            ["ETSETOFFTIMER"] = (2, 2),
            ["TEXTLENGTH"] = (3, 3),
            ["DELAYCALL"] = (3, 5),
            ["DEPRIVETITLE"] = (2, 2),
            ["ANSIREPLACETEXT"] = (4, 4),
            ["ETRPSUBTEXT"] = (4, 5),
            ["CHANGEATTATCKMODE"] = (2, 2),
            ["CHANGEATTACKMODE"] = (2, 2),
            ["SETHUMATTACKMODE"] = (2, 3),
            ["HUMANHP"] = (2, 3),
            ["CHANGEEXP"] = (3, 4),
            ["ADDHPPER"] = (2, 3),
            ["SHOWWINDOW"] = (2, 2),
            ["MAKEPOSION"] = (3, 4),
            ["DETOXIFCATION"] = (1, 2),
            ["GETSTATEVALUE"] = (3, 4),
            ["GMEXECUTE"] = (2, 24),
            ["SETSUCKDAMAGE"] = (2, 5),
            ["STRUCKDAMAGEABSORB"] = (3, 3),
            ["HIGHLEVELKILLMONFIXEXP"] = (2, 2),
            ["CHANGENAMECOLOR"] = (2, 2),
            ["CHANGEMODE"] = (3, 3),
            ["CHANGEDAMAGE"] = (3, 3),
            ["SETNEXTDAMAGE"] = (2, 2),
            ["CHANGEBODYSIZE"] = (3, 4),
            ["STARTFRAMERECT"] = (6, 6),
            ["SETUSEITEMETEXT"] = (6, 6),
            ["UIWINDOW"] = (8, 8),
            ["UITEXT"] = (8, 8),
            ["UIIMAGE"] = (8, 8),
            ["UIBUTTON"] = (9, 9),
            ["UISHOW"] = (2, 2),
            ["UICLOSE"] = (2, 2),
            ["UISETTEXT"] = (4, 4),
            ["UISETIMAGE"] = (4, 4),
            ["UIREFRESH"] = (3, 3),
            ["UIITEM"] = (8, 8),
            ["UIPROGRESS"] = (9, 9),
            ["UIINPUT"] = (9, 9),
            ["UICHECK"] = (9, 9),
            ["UILIST"] = (8, 8),
            ["UISETPROGRESS"] = (5, 5),
            ["UIHUD"] = (7, 7),
            ["UIICON"] = (9, 9),
            ["UIOPTIONS"] = (5, 5),
            ["UIPERSIST"] = (3, 3),
        };

        private bool ParseGomPlayerCheck(string command, string line)
        {
            if (!PlayerChecks.TryGetValue(command, out var arity)) return false;
            string[] tokens = ParseArguments(ScriptLangTokens(line).ToArray());
            if (tokens.Length < arity.Min || tokens.Length > arity.Max)
            {
                GomParseError($"{command} 参数数量不正确（{line}）");
                tokens = new[] { "BAD" };
            }
            else if (command.Equals("CHECKFIRSTBLOOD", StringComparison.OrdinalIgnoreCase) || command.Equals("HITMON", StringComparison.OrdinalIgnoreCase))
                PlayerObject.GomTrackHits = true;
            if (tokens.Length == 6 && command.Equals("CHECKTIME", StringComparison.OrdinalIgnoreCase))
            {
                for (int i = 1; i <= 2; i++)
                    if (tokens[i].Trim('"').Equals("<$TIME>", StringComparison.OrdinalIgnoreCase))
                        tokens[i] = "<$TIME(yyyy-MM-dd-HH:mm:ss)>";
            }
            CheckList.Add(new NPCChecks(CheckType.GomPlayer, tokens));
            return true;
        }

        private bool ParseGomPlayerAct(List<NPCActions> actions, string command, string line)
        {
            if (!PlayerActions.TryGetValue(command, out var arity)) return false;
            string[] tokens = ParseArguments(ScriptLangTokens(line).ToArray());
            if (tokens.Length < arity.Min || tokens.Length > arity.Max ||
                command.Equals("SETSUCKDAMAGE", StringComparison.OrdinalIgnoreCase) && tokens.Length is not (2 or 5))
            {
                if (command.Equals("CHANGEEXP", StringComparison.OrdinalIgnoreCase) && tokens.ElementAtOrDefault(1) == "-")
                    return InvalidCost(actions, "扣除经验需要数量，可选的聚灵珠参数只接受 0");
                if (command.Equals("SETSUCKDAMAGE", StringComparison.OrdinalIgnoreCase))
                    ScriptPoint.Reject("应写固定吸收点数，或运算符、吸收池总量、千分比和成功率");
                else
                    GomParseError($"{command} 参数数量不正确（{line}）");
            }
            else
            {
                if ((command.Equals("UIBUTTON", StringComparison.OrdinalIgnoreCase) ||
                     command.Equals("UIICON", StringComparison.OrdinalIgnoreCase)) &&
                    ScriptUiRuntime.ButtonPage(tokens[8]) is string page)
                    Page.ExternalCallbacks.Add(page);
                actions.Add(new NPCActions(ActionType.GomPlayer, tokens));
            }
            return true;
        }

        private static PlayerObject FacingPlayer(PlayerObject player)
        {
            if (player.CurrentMap == null || !player.CurrentMap.ValidPoint(player.Front)) return null;
            return player.CurrentMap.GetCell(player.Front)?.Objects?.OfType<PlayerObject>().FirstOrDefault(other =>
                other != player && !other.Dead && Functions.FacingEachOther(player.Direction, player.CurrentLocation,
                    other.Direction, other.CurrentLocation));
        }

        private bool RunGomPlayerCheck(PlayerObject player, List<string> p)
        {
            switch (p[0].ToUpperInvariant())
            {
                case "CHECKITEMUPGRADECOUNT":
                    return CheckEtUpgradeCount(player, p);
                case "CHECKSTOPM2MAKEMON":
                    return EtHumanValue(player, p[1]) switch
                    {
                        "0" => EtSpawnControl.PauseNatural,
                        "1" => EtSpawnControl.PauseScript,
                        "2" => EtSpawnControl.PauseNatural && EtSpawnControl.PauseScript,
                        _ => false
                    };
                case "CHECKNOTDROPITEMCOUNT":
                    return p[1] is ("=" or "<" or ">") && TryEtDropCount(player, p[2], out int count) &&
                        GomCompare(p[1], player.EtDeathEquipmentProtection, count);
                case "CHECKSHOPSTALLSTATUS":
                    return player.PersonalStallIsOpen;
                case "CHECKMYSHOP":
                    return player.HasPersonalStall;
                case "CHECKSHOPNAME":
                    return CharacterExtraStore.IsStallNameTaken(SLValue(player, p[1]).Trim());
                case "CHECKPOSELEVEL":
                    return FacingPlayer(player) is PlayerObject other && ComparePlayerValue(player, p, other.Level, 1);
                case "CHECKPOSEGENDER":
                    return FacingPlayer(player) is PlayerObject partner && CheckPoseGender(partner, SLValue(player, p[1]));
                case "CHECKPOSEDIR":
                    return FacingPlayer(player) != null;
                case "ISHIGH":
                    return IsOnlineHighest(player, SLValue(player, p[1]));
                case "CHECKATTACKMODE":
                    return TryAttackMode(SLValue(player, p[1]), out AttackMode mode) && player.AMode == mode;
                case "CHECKMEMBERLEVEL":
                    return ScriptVars.Enabled && ComparePlayerValue(player, p,
                        ScriptVars.GetInt(player, ScriptVars.Named(player, ScriptVars.VarScope.Player, "会员等级", false)), 1);
                case "CHECKMEMBERTYPE":
                    return ScriptVars.Enabled && string.Equals(
                        ScriptVars.GetString(player, ScriptVars.Named(player, ScriptVars.VarScope.Player, "会员类型", true)),
                        SLValue(player, p[1]), StringComparison.OrdinalIgnoreCase);
                case "CHECKUSERDATE":
                case "CHECKNAMEDATETIMELIST":
                    return TryMemberDays(player, SLValue(player, p[1]), out long days) && ComparePlayerValue(player, p, days, 2);
                case "CHECKSTATEVALUE":
                    return TryPoison(SLValue(player, p[1]), out PoisonType poison) &&
                        ComparePlayerValue(player, p, player.GomPoisonRemainingSeconds(poison), 2);
                case "CHECKRECALL":
                    return Envir.GetPlayer(SLValue(player, p[1]))?.CurrentMap?.Info?.NoRecall == true;
                case "CHECKCURRTARGETRACE":
                    return GomIsOp(p[1]) &&
                           ScriptTriggers.TryGetArg(player, "ETKILLERRACE", out string race) &&
                           long.TryParse(race, NumberStyles.Integer, CultureInfo.InvariantCulture, out long actualRace) &&
                           SLInt(player, p[2], out long expectedRace) && GomCompare(p[1], actualRace, expectedRace);
                case "KILLBYHUM":
                    return player.GomHasDeathSource("PLAYER");
                case "PLAYDIE":
                    return player.Dead && (p.Count == 1 || player.GomHasDeathSource(SLValue(player, p[1])));
                case "CHECKKILLMONNAME":
                    return MonsterMatches(player.GomLastKilledMonster, SLValue(player, p[1]));
                case "HITMON":
                    string name = SLValue(player, p[1]);
                    if (!ScriptTriggers.TryGetArg(player, "TARGETISMONSTER", out string isMonster))
                        return MonsterMatches(player.GomLastHitMonster, name);
                    if (isMonster != "1" || string.IsNullOrEmpty(name)) return false;
                    ScriptTriggers.TryGetArg(player, "TARGETCODE", out string code);
                    ScriptTriggers.TryGetArg(player, "TARGETNAME", out string display);
                    return name.Equals(code, StringComparison.OrdinalIgnoreCase) || name.Equals(display, StringComparison.OrdinalIgnoreCase);
                case "CHECKKILLSLAVENAME":
                    string petName = SLValue(player, p[1]);
                    return !string.IsNullOrEmpty(petName) &&
                        ScriptTriggers.TryGetArg(player, "KILLSLAVECODE", out string petCode) &&
                        (string.Equals(petName, petCode, StringComparison.OrdinalIgnoreCase) ||
                         ScriptTriggers.TryGetArg(player, "SLAVENAME", out string petDisplay) &&
                         string.Equals(petName, petDisplay, StringComparison.OrdinalIgnoreCase));
                case "CHECKFIRSTBLOOD":
                    return SLInt(player, p[1], out long window) && window >= 1 && window <= PlayerObject.GomHitHistorySeconds &&
                        player.GomIsFirstHit((int)window);
                case "CHECKBAGITEM":
                    return CheckBagItem(player, p);
                case "CHECKFENGHAOCOUNT":
                    return GomIsOp(p[1]) && SLInt(player, p[2], out long titleThreshold) && titleThreshold is >= 0 and <= 30 &&
                        GomCompare(p[1], CharacterExtraStore.Get(player.Info).Owned(0)
                            .Where(RebirthTitleConfig.Titles.ContainsKey).Distinct().Count(), titleThreshold);
                case "CHECKBAGSIZE":
                    return SLInt(player, p[1], out long free) && free >= 0 &&
                        player.Info.Inventory.Count(item => item == null) >= free;
                case "CHECKHUMBAG":
                    return Envir.GetPlayer(SLValue(player, p[1])) is { Connection.Connected: true } role &&
                        ComparePlayerValue(player, p, role.Info.Inventory.Count(item => item == null), 2);
                case "CHECKGROUPMEMBERCOUNT":
                    return ComparePlayerValue(player, p, player.GroupMembers?.Count ?? 0, 1);
                case "CHECKMAPNAME":
                    return string.Equals(player.CurrentMap?.Info?.FileName, SLValue(player, p[1]),
                        StringComparison.OrdinalIgnoreCase);
                case "ISGROUPMASTER":
                    return player.GroupMembers is { Count: > 0 } && player.GroupMembers[0] == player;
                case "ISONMAP":
                    string mapName = SLValue(player, p[1]);
                    return !string.IsNullOrWhiteSpace(mapName) && player.CurrentMap?.Info is { } current &&
                        (string.Equals(current.FileName, mapName, StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(current.Title, mapName, StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(current.GameTitle, mapName, StringComparison.OrdinalIgnoreCase));
                case "CHECKCONTAINSTEXT":
                    string needle = SLValue(player, p[2]);
                    return needle.Length > 0 && SLValue(player, p[1]).Contains(needle, StringComparison.Ordinal);
                case "CHECKTIME":
                    return EtCheckTime(player, p);
                case "COMPARETEXT":
                    return string.Equals(SLValue(player, p[1]), SLValue(player, p[2]), StringComparison.OrdinalIgnoreCase);
                case "CHECKMONMAP":
                    return SLInt(player, p[2], out long populationThreshold) && populationThreshold >= 0 &&
                        VFMap(player, SLValue(player, p[1])) is { } populationMap &&
                        VFCountMapMonsters(populationMap, true, null, false) > populationThreshold;
                case "CHECKMAPHUMANCOUNT":
                    return Envir.GetMapByNameAndInstance(SLValue(player, p[1])) is { } map &&
                        ComparePlayerValue(player, p, map.Players.Count, 2);
                case "CHECKSTRINGLENGTH":
                case "ETCHECKTEXTLENGTH":
                    string operation = p[0].Equals("ETCHECKTEXTLENGTH", StringComparison.OrdinalIgnoreCase)
                        ? EtTextComparison(p[2]) : p[2];
                    return GomIsOp(operation) && SLInt(player, p[3], out long width) && width >= 0 &&
                        GomCompare(operation, EtTextWidth(SLValue(player, p[1])), width);
                case "CHECKSUCKDAMAGE":
                    return p.Count == 3
                        ? ComparePlayerValue(player, p, player.GomDamageAbsorb, 1)
                        : FindMonster(SLValue(player, p[1])) is { } monster &&
                            ComparePlayerValue(player, p, player.GomGetMonsterAbsorb(monster), 2);
                default:
                    return false;
            }
        }

        private static readonly Lazy<Encoding> EtTextEncoding = new(() =>
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            return Encoding.GetEncoding(936);
        });

        private static int EtTextWidth(string text) => EtTextEncoding.Value.GetByteCount(text);
        private static string EtTextComparison(string operation) => operation switch
        {
            "1" => "=", "2" => ">", "3" => ">=", "4" => "<", "5" => "<=", "6" => "!=",
            _ => operation
        };

        private void SetEtQueryNumber(PlayerObject player, string target, long value)
        {
            if (SLVarRef(player, target, out _))
                SLSet(player, target, value);
            else if (target.Length > 1 && char.ToUpperInvariant(target[0]) == 'N' &&
                int.TryParse(target.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out _))
                AddVariable(player, target, value.ToString(CultureInfo.InvariantCulture));
        }

        private bool CheckBagItem(PlayerObject player, List<string> parameters)
        {
            string mode = parameters.Count == 4 ? SLValue(player, parameters[3]).Trim() : "0";
            string variable = GmpVarName(parameters[2]);
            if (mode is not ("" or "0" or "1"))
            {
                GmpSetVar(player, variable, string.Empty);
                return false;
            }

            HashSet<ulong> bagIds = player.Info.Inventory
                .Where(item => item?.Info != null)
                .Select(item => mode == "1" ? (ulong)item.Info.Index : item.UniqueID)
                .ToHashSet();
            var matches = new List<ulong>();
            foreach (string token in SLValue(player, parameters[1]).Split(',', StringSplitOptions.TrimEntries))
            {
                if (ulong.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out ulong id) && bagIds.Remove(id))
                    matches.Add(id);
            }

            GmpSetVar(player, variable, string.Join(",", matches.Select(id => id.ToString(CultureInfo.InvariantCulture))));
            return matches.Count > 0;
        }

        private void SetEtReplacement(PlayerObject player, string target, string text, string from, string to)
        {
            if (from.Length == 0) return;
            string result = text.Replace(from, to, StringComparison.Ordinal);
            target = target.Trim('"').TrimStart('%');
            if (NPCScript.TryFlowVariable(player, target, out var reference))
            {
                if (reference.IsString) ScriptVars.SetString(player, reference, result);
                return;
            }

            if (target.Length > 1 && char.ToUpperInvariant(target[0]) == 'S' &&
                int.TryParse(target.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out _))
                AddVariable(player, target, result);
        }

        private void RunEtTimerCommand(PlayerObject player, List<string> args)
        {
            string command = args[0].ToUpperInvariant();
            bool et = command.StartsWith("ET", StringComparison.Ordinal);
            if (!SLInt(player, args[1], out long index) || index < 0 || index > (et ? 30 : 255)) return;

            if (command.EndsWith("OFFTIMER", StringComparison.Ordinal))
            {
                player.ClearPersonalTimer(et, (int)index);
                return;
            }

            if (!SLInt(player, args[2], out long delay) || delay <= 0 || (!et && delay > long.MaxValue / 1000))
                return;
            bool defaultScript = !et || args.Count == 4;
            if (et && defaultScript && !SLValue(player, args[3]).Equals("QF", StringComparison.OrdinalIgnoreCase))
                return;
            var script = defaultScript ? Envir.DefaultNPC : Envir.Scripts.GetValueOrDefault(player.NPCScriptID);
            string page = FormattableString.Invariant($"[@{(et ? "ETONTIMER" : "ONTIMER")}{index}]");
            player.SetPersonalTimer(et, (int)index, et ? delay : delay * 1000, script, page);
        }

        private static void SetEtSpawnControl(PlayerObject player, List<string> p)
        {
            string natural = EtHumanValue(player, p[1]);
            string script = EtHumanValue(player, p[2]);
            string clear = EtHumanValue(player, p[3]);
            if (natural is not ("0" or "1") || script is not ("0" or "1") || clear is not ("0" or "1")) return;

            string rawLevel = p.Count > 4 ? EtHumanValue(player, p[4]).Trim() : string.Empty;
            ushort? protectLevel = null;
            if (rawLevel.Length > 0)
            {
                if (!ushort.TryParse(rawLevel, NumberStyles.None, CultureInfo.InvariantCulture, out ushort level)) return;
                protectLevel = level;
            }
            EtSpawnControl.SetPaused(natural == "1", script == "1");
            if (clear == "1") EtSpawnControl.Clear(null, protectLevel);
        }

        private void RunGomPlayerAct(PlayerObject player, List<string> p, IReadOnlyList<string> original)
        {
            string cmd = p[0].ToUpperInvariant();
            switch (cmd)
            {
                case "GETMAPMONSTERNUMXY":
                    var locationMap = VFMap(player, SLValue(player, p[1]));
                    string monsterName = SLValue(player, p[2]);
                    MapObject located = null;
                    long liveCount = 0;
                    if (locationMap != null && monsterName.Length > 0)
                    {
                        foreach (var actor in Envir.Objects)
                        {
                            if (actor.CurrentMap != locationMap || actor.Race != ObjectType.Monster ||
                                actor.Dead || actor.Master != null || !VFMonsterMatch(actor, monsterName, false)) continue;
                            liveCount++;
                            if (located == null || actor.ObjectID < located.ObjectID) located = actor;
                        }
                    }
                    GmpSetVar(player, p[3], liveCount.ToString(CultureInfo.InvariantCulture));
                    GmpSetVar(player, p[4], (located?.CurrentLocation.X ?? -1).ToString(CultureInfo.InvariantCulture));
                    GmpSetVar(player, p[5], (located?.CurrentLocation.Y ?? -1).ToString(CultureInfo.InvariantCulture));
                    return;
                case "STOPM2MAKEMON":
                    SetEtSpawnControl(player, p);
                    return;
                case "BACKPACKRECOVERY":
                    if (TryScriptInt(player, p[1], 0, 1, out int allowRecycle))
                        RecycleSystem.AllowEtRecycle(player, allowRecycle == 1);
                    return;
                case "SETNUMBER":
                    if (TryScriptInt(player, p[1], 0, 99, out int preset) &&
                        TryScriptInt(player, p[2], 0, 1, out int activePreset))
                        RecycleSystem.SetEtRecyclePreset(player, preset, activePreset == 1);
                    return;
                case "SENDRECYCLE":
                    RecycleSystem.RunEtRecycle(player);
                    return;
                case "CLEARMAPMON":
                    if (VFMap(player, EtHumanValue(player, p[1])) is { } map)
                        EtSpawnControl.Clear(map, null);
                    return;
                case "ETGETUPGRADECOUNT":
                case "CHANGEITEMUPGRADECOUNT":
                    RunEtUpgradeCount(player, cmd, p);
                    return;
                case "ETGETITEMSTONECOUNT":
                case "ETGETSTONECOUNT":
                case "DRILLHOLE":
                case "CLEARSTONEUPGRADE":
                    RunEtSockets(player, cmd, p);
                    return;
                case "ETSOCKETMOVE":
                    MoveEtSocket(player, p);
                    return;
                case "SOCKETABLEITEM":
                    ScriptPoint.RejectCost("SOCKETABLEITEM 缺少已核实的宝石收发，请用导入工具核对后生成实物转移");
                    return;
                case "ETNOTDROPITEMCOUNT":
                    if (TryEtDropCount(player, p[1], out int remaining))
                        player.EtDeathEquipmentProtection = remaining;
                    return;
                case "NOTDROPITEMCOUNT":
                    AdjustEtDropCount(player, p[1], p[2]);
                    return;
                case "ETHUMANDROPUSEITEM":
                    RunEtDropEquipped(player, p[1], original[2]);
                    return;
                case "CREATEMYSHOP":
                    player.CreatePersonalStall(SLValue(player, p[1]));
                    return;
                case "SHOPSTALL":
                    player.TogglePersonalStall();
                    return;
                case "ETGETMAPHUMCOUNT":
                    if (SLValue(player, p[2]) is "0" or "1")
                        SetEtQueryNumber(player, p[3], VFMap(player, SLValue(player, p[1]))?.Players.Count ?? 0);
                    return;
                case "ETGETITEMSNUMBER":
                    long requiredAmount = 0;
                    if (p.Count == 4 && SLValue(player, p[3]).Length > 0 &&
                        (!SLInt(player, p[3], out requiredAmount) || requiredAmount < 0)) return;
                    long amount = VFItemCount(player, "0", SLValue(player, p[1]));
                    SetEtQueryNumber(player, p[2], requiredAmount == 0 ? amount : Math.Max(0, requiredAmount - amount));
                    return;
                case "ANSIREPLACETEXT":
                    string variable = original[1].Trim('"').TrimStart('%');
                    if (variable.StartsWith("<$STR(", StringComparison.OrdinalIgnoreCase) &&
                        variable.EndsWith(")>", StringComparison.Ordinal))
                        variable = variable[6..^2];
                    if (NPCScript.TryFlowVariable(player, variable, out var textReference))
                        SetEtReplacement(player, variable, ScriptVars.GetString(player, textReference), SLValue(player, p[2]), SLValue(player, p[3]));
                    else if (player.NPCVar.FirstOrDefault(entry => entry.Key.Equals(variable, StringComparison.OrdinalIgnoreCase)).Value is string previous)
                        SetEtReplacement(player, variable, previous, SLValue(player, p[2]), SLValue(player, p[3]));
                    return;
                case "ETRPSUBTEXT":
                    SetEtReplacement(player, original[3], SLValue(player, p[1]), SLValue(player, p[2]),
                        p.Count == 5 ? SLValue(player, p[4]) : string.Empty);
                    return;
                case "DEPRIVETITLE":
                    string title = SLValue(player, p[1]);
                    if (title.Equals("ALL", StringComparison.OrdinalIgnoreCase))
                    {
                        foreach (short index in CharacterExtraStore.Get(player.Info).Owned(0).ToArray())
                            player.TakeLook(0, index);
                    }
                    else
                    {
                        short index = PlayerObject.ResolveLook(0, title);
                        if (index > 0) player.TakeLook(0, index);
                    }
                    return;
                case "QUERYBAG":
                    player.SortInventory();
                    return;
                case "GETBAGINFO":
                    EtGetBagInfo(player, p, original[2]);
                    return;
                case "GETBAGITEMFIELDVALUE":
                    EtGetBagItemField(player, p, original[4]);
                    return;
                case "ETDECODETIME":
                    EtDecodeTime(player, p);
                    return;
                case "ETGETDATETIME":
                    EtGetDateTime(player, p);
                    return;
                case "ETUNIXTOSTR":
                    EtUnixToString(player, p);
                    return;
                case "PICKUPITEMS":
                    if (GomItemNumber(player, p[1], 0, int.MaxValue, out int centerX) &&
                        GomItemNumber(player, p[2], 0, int.MaxValue, out int centerY) &&
                        GomItemNumber(player, p[3], 0, Globals.DataRange, out int pickupRadius))
                        player.PickUpFromScript(new Point(centerX, centerY), pickupRadius);
                    return;
                case "ETSETPICKSTATE":
                    string pickupState = SLValue(player, p[1]);
                    if (pickupState is "0" or "1")
                        player.PickupBlockedByScript = pickupState == "1";
                    return;
                case "DELAYCALL":
                    string page = SLValue(player, p[2]);
                    string scope = p.Count == 5 ? SLValue(player, p[4]) : "0";
                    if (scope is not ("0" or "1") || !SLInt(player, p[1], out long milliseconds) ||
                        milliseconds < 0 || milliseconds > long.MaxValue - Envir.Time ||
                        page.Length < 2 || page[0] != '@' || page.IndexOfAny(new[] { '[', ']', '(', ')' }) >= 0) return;
                    var etCall = new NPCScript.EtDelay(p.Count >= 4 ? SLValue(player, p[3]) : null, scope == "1");
                    ScriptRun.Queue(player, new DelayedAction(DelayedType.NPC, Envir.Time + milliseconds,
                        player.NPCObjectID, player.NPCScriptID, "[" + page + "]", etCall), Page);
                    return;
                case "SETONTIMER":
                case "SETOFFTIMER":
                case "ETSETONTIMER":
                case "ETSETOFFTIMER":
                    RunEtTimerCommand(player, p);
                    return;
                case "TEXTLENGTH":
                    SetEtQueryNumber(player, p[2], EtTextWidth(SLValue(player, p[1])));
                    return;
                case "GETPOSENAME":
                    string target = p.Count == 3 ? $"{p[1]} {p[2]}" : p[1];
                    SLSet(player, target, FacingPlayer(player)?.Name ?? "");
                    return;
                case "CHANGEATTATCKMODE":
                case "CHANGEATTACKMODE":
                case "SETHUMATTACKMODE":
                    PlayerObject targetPlayer = p.Count == 3 ? Envir.GetPlayer(SLValue(player, p[1])) : player;
                    if (targetPlayer != null && TryAttackMode(SLValue(player, p[^1]), out AttackMode attackMode))
                    {
                        targetPlayer.AMode = attackMode;
                        targetPlayer.Enqueue(new S.ChangeAMode { Mode = attackMode });
                        return;
                    }
                    break;
                case "CHANGEEXP":
                    string experienceOperation = SLValue(player, p[1]);
                    if (experienceOperation is not ("=" or "+" or "-") ||
                        !SLInt(player, p[2], out long experienceAmount) || experienceAmount < 0)
                    {
                        if (experienceOperation != "-") break;
                        ScriptPoint.RejectCost("扣除经验需要正整数");
                        return;
                    }
                    if (experienceOperation == "-" && experienceAmount > player.Experience)
                    {
                        ScriptPoint.RejectCost("经验扣除量须为 0 或正整数且不超过当前经验");
                        return;
                    }
                    if (p.Count == 4 && SLValue(player, p[3]) is not ("" or "0"))
                    {
                        if (experienceOperation == "-") ScriptPoint.RejectCost("扣除经验时聚灵珠参数只接受 0");
                        else GomParseError("CHANGEEXP 只接受省略或 0 的聚灵珠参数");
                        return;
                    }
                    player.GomChangeExperience(experienceOperation, experienceAmount);
                    return;
                case "HUMANHP":
                case "ADDHPPER":
                    bool mp = p.Count == 3 && string.Equals(SLValue(player, p[2]), "MP", StringComparison.OrdinalIgnoreCase);
                    if (p.Count == 3 && !mp && !string.Equals(SLValue(player, p[2]), "HP", StringComparison.OrdinalIgnoreCase)) break;
                    if (SLInt(player, p[1], out long percent) && percent >= (cmd == "HUMANHP" ? 0 : -100) && percent <= 100)
                    {
                        player.GomChangeHealthPercent((int)percent, mp, cmd == "HUMANHP");
                        return;
                    }
                    break;
                case "SHOWWINDOW":
                    if (!AutoPlayConfig.Panel.AllowWindow) return;
                    if (SLInt(player, p[1], out long pageNumber) && pageNumber is 0 or 1 or 2021)
                    {
                        var panelRules = AutoPlayConfig.CreateRules(player.CurrentMap);
                        panelRules.Window = pageNumber switch
                        {
                            0 => S.AutoPlayWindowRequest.Hide,
                            1 => S.AutoPlayWindowRequest.Show,
                            _ => S.AutoPlayWindowRequest.Hunt
                        };
                        player.Enqueue(panelRules);
                        return;
                    }
                    break;
                case "MAKEPOSION":
                    long strength = 0;
                    if (TryPoison(SLValue(player, p[1]), out PoisonType type) && SLInt(player, p[2], out long seconds) &&
                        seconds > 0 && seconds <= int.MaxValue && (p.Count == 3 || (SLInt(player, p[3], out strength) && strength >= 0 && strength <= int.MaxValue)))
                    {
                        player.ApplyPoison(new Poison { PType = type, Duration = seconds, TickTime = Envir.Time + 1000, TickSpeed = 1000, Value = (int)strength });
                        return;
                    }
                    break;
                case "DETOXIFCATION":
                    if (p.Count == 1)
                    {
                        player.GomClearPoison(null);
                        return;
                    }
                    if (TryPoison(SLValue(player, p[1]), out PoisonType remove))
                    {
                        player.GomClearPoison(remove);
                        return;
                    }
                    break;
                case "GETSTATEVALUE":
                    if (TryPoison(SLValue(player, p[1]), out PoisonType state))
                    {
                        SLSet(player, p.Count == 4 ? $"{p[2]} {p[3]}" : p[2], player.GomPoisonRemainingSeconds(state));
                        return;
                    }
                    break;
                case "GMEXECUTE":
                    if (player.GomExecuteGm(string.Join(" ", p.Skip(1).Select(token => SLValue(player, token))))) return;
                    break;
                case "SETSUCKDAMAGE":
                    if (p.Count == 2)
                    {
                        if (TryPlayerAmount(player, p[1], out int absorb))
                        {
                            player.GomDamageAbsorb = absorb;
                            return;
                        }
                    }
                    else if (p.Count == 5)
                    {
                        string operation = SLValue(player, p[1]);
                        if (operation is ("+" or "-" or "=") &&
                            TryPlayerAmount(player, p[2], out int pool) && pool is >= 1 and <= PlayerObject.GomDamagePoolLimit &&
                            TryPlayerAmount(player, p[3], out int poolRate) && poolRate is >= 1 and <= 1000 &&
                            TryPlayerAmount(player, p[4], out int chance) && chance is >= 1 and <= 100)
                        {
                            player.GomSetDamagePool(operation, pool, poolRate, chance);
                            return;
                        }
                        ScriptPoint.Reject("吸收池要求运算符 +、- 或 =，总量 1～2000000000，比例 1～1000，成功率 1～100");
                        return;
                    }
                    break;
                case "STRUCKDAMAGEABSORB":
                    if (FindMonster(SLValue(player, p[1])) is { } monster && TryPlayerAmount(player, p[2], out int monsterAbsorb))
                    {
                        player.GomSetMonsterAbsorb(monster, monsterAbsorb);
                        return;
                    }
                    break;
                case "HIGHLEVELKILLMONFIXEXP":
                    if (TryPlayerSwitch(SLValue(player, p[1]), out bool fullExp))
                    {
                        player.GomFullMonsterExp = fullExp;
                        return;
                    }
                    break;
                case "CHANGENAMECOLOR":
                    if (TryPlayerColour(SLValue(player, p[1]), out Color colour))
                    {
                        player.GomNameColour = colour;
                        player.RefreshNameColour();
                        return;
                    }
                    break;
                case "CHANGEMODE":
                    if (TryPlayerSwitch(SLValue(player, p[2]), out bool enabled) && player.GomSetMode(SLValue(player, p[1]), enabled)) return;
                    break;
                case "CHANGEDAMAGE":
                    if (TryPlayerAmount(player, p[2], out int rate) && rate <= 10000 && player.GomSetDamageRate(SLValue(player, p[1]), rate)) return;
                    break;
                case "CHANGEBODYSIZE":
                    if (!SLInt(player, p[1], out long bodyPercent) || bodyPercent is < 1 or > 255 ||
                        !SLInt(player, p[2], out long durationSeconds) || durationSeconds is < 0 or > int.MaxValue)
                        break;

                    if (p.Count == 3)
                    {
                        player.SetScriptBodyScale((byte)bodyPercent, (int)durationSeconds);
                        return;
                    }

                    string pet = SLValue(player, p[3]);
                    foreach (var owned in player.Pets)
                    {
                        if (owned.Master == player && owned.Node != null && !owned.Dead && owned.Race == ObjectType.Monster &&
                            (pet == "*" || MonsterMatches(owned.Info, pet)))
                            owned.SetScriptBodyScale((byte)bodyPercent, (int)durationSeconds);
                    }
                    return;
                case "STARTFRAMERECT":
                    if (!SLInt(player, p[1], out long frameMode) || frameMode is < 0 or > 1 ||
                        !SLInt(player, p[2], out long frameSlot) || frameSlot is < 0 or > 1 ||
                        !SLInt(player, p[3], out long frameRange) || frameRange is < 0 or > ushort.MaxValue ||
                        !SLInt(player, p[4], out long frameColour) || frameColour is < 0 or > byte.MaxValue ||
                        !SLInt(player, p[5], out long frameWidth) || frameWidth is < 0 or > ushort.MaxValue ||
                        (frameMode == 1 && (frameRange == 0 || frameWidth == 0)))
                        break;

                    if (player.Connection?.SupportsScriptSpellRangeFrame == true)
                        player.Enqueue(new S.ScriptSpellRangeFrame
                        {
                            Slot = (byte)frameSlot,
                            Range = frameMode == 0 ? (ushort)0 : (ushort)frameRange,
                            ColorIndex = (byte)frameColour,
                            Width = (ushort)frameWidth
                        });
                    return;
                case "SETUSEITEMETEXT":
                    if (!SLInt(player, p[1], out long gomSlot) ||
                        !SLInt(player, p[3], out long slotTextColor) || slotTextColor is < 0 or > byte.MaxValue ||
                        !SLInt(player, p[4], out long slotTextX) || slotTextX is < short.MinValue or > short.MaxValue ||
                        !SLInt(player, p[5], out long slotTextY) || slotTextY is < short.MinValue or > short.MaxValue)
                        break;

                    EquipmentSlot? targetSlot = gomSlot switch
                    {
                        0 => EquipmentSlot.Armour,
                        1 => EquipmentSlot.Weapon,
                        2 => EquipmentSlot.Torch,
                        3 => EquipmentSlot.Necklace,
                        4 => EquipmentSlot.Helmet,
                        5 => EquipmentSlot.BraceletR,
                        6 => EquipmentSlot.BraceletL,
                        7 => EquipmentSlot.RingR,
                        8 => EquipmentSlot.RingL,
                        9 => EquipmentSlot.Amulet,
                        10 => EquipmentSlot.Belt,
                        11 => EquipmentSlot.Boots,
                        12 => EquipmentSlot.Stone,
                        _ => null
                    };
                    string slotText = SLValue(player, p[2]);
                    if (targetSlot == null || slotText.Length > 40 || new StringInfo(slotText).LengthInTextElements > 10)
                        break;

                    if (player.Connection?.SupportsScriptEquipmentSlotText == true)
                        player.Enqueue(new S.ScriptEquipmentSlotText
                        {
                            Slot = targetSlot.Value,
                            Text = slotText,
                            ColorIndex = (byte)slotTextColor,
                            X = (short)slotTextX,
                            Y = (short)slotTextY
                        });
                    return;
                case "UIWINDOW":
                case "UITEXT":
                case "UIIMAGE":
                case "UIBUTTON":
                case "UISHOW":
                case "UICLOSE":
                case "UISETTEXT":
                case "UISETIMAGE":
                case "UIREFRESH":
                case "UIITEM":
                case "UIPROGRESS":
                case "UIINPUT":
                case "UICHECK":
                case "UILIST":
                case "UISETPROGRESS":
                case "UIHUD":
                case "UIICON":
                case "UIPERSIST":
                case "UIOPTIONS":
                    if (ScriptUiRuntime.Apply(player, p, original,
                        value => ReplaceValue(player, ScriptVars.ResolveValue(player,value)))) return;
                    break;
                case "SETNEXTDAMAGE":
                    if (TryPlayerAmount(player, p[1], out int nextDamage))
                    {
                        player.GomSetNextDamage(nextDamage);
                        return;
                    }
                    if (SLValue(player, p[1]).Equals("CLEAR", StringComparison.OrdinalIgnoreCase))
                    {
                        player.GomSetNextDamage(-1);
                        return;
                    }
                    break;
            }
            GomParseError($"{cmd} 的目标、参数或权限不符合要求");
        }

        private static bool ComparePlayerValue(PlayerObject player, List<string> parts, long left, int index) =>
            GomIsOp(parts[index]) && SLInt(player, parts[index + 1], out long right) && GomCompare(parts[index], left, right);

        private static bool SLInt(PlayerObject player, string value, out long result) =>
            long.TryParse(SLValue(player, value), NumberStyles.Integer, CultureInfo.InvariantCulture, out result);

        private static bool TryPlayerAmount(PlayerObject player, string value, out int result) =>
            int.TryParse(SLValue(player, value), NumberStyles.Integer, CultureInfo.InvariantCulture, out result) && result >= 0;

        private static bool TryPlayerSwitch(string raw, out bool enabled)
        {
            string value = raw.Trim().ToUpperInvariant();
            enabled = value is "ON" or "TRUE" or "1" or "开";
            return enabled || value is "OFF" or "FALSE" or "0" or "关";
        }

        private static bool TryPlayerColour(string value, out Color colour)
        {
            value = value.Trim();
            colour = Color.Empty;
            if (value.Equals("DEFAULT", StringComparison.OrdinalIgnoreCase)) return true;
            if (value.Length == 7 && value[0] == '#' && int.TryParse(value.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int rgb))
            {
                colour = Color.FromArgb(unchecked((int)0xFF000000) | rgb);
                return true;
            }
            if (Enum.TryParse(value, true, out KnownColor known) && !char.IsDigit(value[0]) && Enum.IsDefined(known) && known != KnownColor.Transparent)
            {
                colour = Color.FromKnownColor(known);
                return !colour.IsSystemColor;
            }
            return false;
        }

        private static MonsterInfo FindMonster(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            return Envir.MonsterInfoList.FirstOrDefault(monster => value.Equals(monster.Name, StringComparison.OrdinalIgnoreCase))
                ?? Envir.MonsterInfoList.FirstOrDefault(monster => monster.MatchesGameName(value));
        }

        private static bool MonsterMatches(MonsterInfo monster, string value) => monster != null && value.Length != 0 &&
            (value.Equals(monster.Name, StringComparison.OrdinalIgnoreCase) || monster.MatchesGameName(value));

        private static bool CheckPoseGender(PlayerObject other, string value) => value.Trim().ToUpperInvariant() switch
        {
            "MALE" or "男" or "0" => other.Gender == MirGender.Male,
            "FEMALE" or "女" or "1" => other.Gender == MirGender.Female,
            _ => false
        };

        private static bool TryAttackMode(string value, out AttackMode mode)
        {
            value = value.Trim() switch
            {
                "和平" => "Peace", "组队" => "Group", "行会" => "Guild", "敌对" => "EnemyGuild",
                "红名" => "RedBrown", "全体" => "All", _ => value.Trim()
            };
            return Enum.TryParse(value, true, out mode) && Enum.IsDefined(mode);
        }

        private static bool TryPoison(string value, out PoisonType type)
        {
            value = value.Trim() switch
            {
                "绿毒" => "Green", "红毒" => "Red", "减速" => "Slow", "冰冻" => "Frozen",
                "眩晕" => "Stun", "麻痹" => "Paralysis", _ => value.Trim()
            };
            return Enum.TryParse(value, true, out type) && type is PoisonType.Green or PoisonType.Red or PoisonType.Slow or
                PoisonType.Frozen or PoisonType.Stun or PoisonType.Paralysis;
        }

        private static bool IsOnlineHighest(PlayerObject player, string field)
        {
            Func<PlayerObject, int> score = field.Trim().ToUpperInvariant() switch
            {
                "DC" or "攻击" => target => target.Stats[Stat.MaxDC],
                "MC" or "魔法" => target => target.Stats[Stat.MaxMC],
                "SC" or "道术" => target => target.Stats[Stat.MaxSC],
                "AC" or "防御" => target => target.Stats[Stat.MaxAC],
                "MAC" or "魔防" => target => target.Stats[Stat.MaxMAC],
                "PK" => target => target.PKPoints,
                _ => null
            };
            if (score == null) return false;
            int threshold = score(player);
            return Envir.Players.All(other => score(other) <= threshold);
        }

        private static bool TryMemberDays(PlayerObject player, string path, out long days)
        {
            days = 0;
            if (!GomTextFiles.TryResolve(path, out string full, out _)) return false;
            var lines = GomTextFiles.ReadLines(full, out _);
            if (lines == null) return false;
            string accountDate = null;
            foreach (string line in lines)
            {
                string[] parts = line.Split(new[] { '|', '\t' }, 2, StringSplitOptions.TrimEntries);
                if (parts.Length != 2) continue;
                if (parts[0].Equals(player.Name, StringComparison.OrdinalIgnoreCase))
                {
                    accountDate = parts[1];
                    break;
                }
                if (IsAccountLine(parts[0], player)) accountDate ??= parts[1]; //只写账号名的不认，会和别人的角色名撞
            }
            if (!ScriptLang.TryParseDateTime(accountDate, out DateTime expiration)) return false;
            days = (expiration.Date - ScriptLang.LocalNow.Date).Days;
            return true;
        }
    }
}
