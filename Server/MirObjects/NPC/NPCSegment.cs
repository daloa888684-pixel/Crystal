using System.Drawing;
﻿using Server.MirDatabase;
using Server.MirEnvir;
using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;
using S = ServerPackets;
using Timer = Server.MirEnvir.Timer;
using Server.MirNetwork;
using Server.Library.MirDatabase;

namespace Server.MirObjects
{
    public partial class NPCSegment
    {
        protected static Envir Envir
        {
            get { return Envir.Main; }
        }

        protected static MessageQueue MessageQueue
        {
            get { return MessageQueue.Instance; }
        }

        public NPCPage Page;

        public readonly string Key;
        public List<NPCChecks> CheckList = new List<NPCChecks>();
        public List<NPCActions> ActList = new List<NPCActions>(), ElseActList = new List<NPCActions>();
        public List<string> Say, ElseSay, Buttons, ElseButtons, GotoButtons;
        internal Dictionary<(bool Passed, string Link), ScriptPoint> LinkSources;

        public string Param1;
        public int Param1Instance, Param2, Param3;

        public List<string> Args = new List<string>();

        public NPCSegment(NPCPage page, List<string> say, List<string> buttons, List<string> elseSay, List<string> elseButtons, List<string> gotoButtons)
        {
            Page = page;

            Say = say;
            Buttons = buttons;

            ElseSay = elseSay;
            ElseButtons = elseButtons;

            GotoButtons = gotoButtons;
        }

        public string[] ParseArguments(string[] words)
        {
            Regex r = new Regex(@"\%ARG\((\d+)\)");

            for (int i = 0; i < words.Length; i++)
            {
                foreach (Match m in r.Matches(words[i].ToUpper()))
                {
                    if (!m.Success) continue;

                    int sequence = Convert.ToInt32(m.Groups[1].Value);

                    if (Page.Args.Count >= (sequence + 1)) words[i] = words[i].Replace(m.Groups[0].Value, Page.Args[sequence]);
                }
            }

            return words;
        }

        public void AddVariable(MapObject player, string key, string value)
        {
            ClassicGomDice.Wrote(player, key); //骰子点数（claude/gom-cmd2-player）
            Regex regex = new Regex(@"[A-Za-z][0-9]");

            if (!regex.Match(key).Success) return;

            for (int i = 0; i < player.NPCVar.Count; i++)
            {
                if (!String.Equals(player.NPCVar[i].Key, key, StringComparison.CurrentCultureIgnoreCase)) continue;
                player.NPCVar[i] = new KeyValuePair<string, string>(player.NPCVar[i].Key, value);
                return;
            }

            player.NPCVar.Add(new KeyValuePair<string, string>(key, value));
        }

        public string FindVariable(MapObject player, string key)
        {
            Regex regex = new Regex(@"\%[A-Za-z][0-9]");

            if (!regex.Match(key).Success) return key;

            string tempKey = key.Substring(1);

            foreach (KeyValuePair<string, string> t in player.NPCVar)
            {
                if (String.Equals(t.Key, tempKey, StringComparison.CurrentCultureIgnoreCase)) return t.Value;
            }

            //持久变量也能用 %U1 这种原版写法取值（feature-script-vars）
            if (player is PlayerObject varPlayer && ScriptVars.TryParseVar(tempKey, out var persistVar)) return ScriptVars.GetString(varPlayer, persistVar);

            return key;
        }

        private static bool TryScriptCastleNumber(string text, out ConquestObject castle)
        {
            castle = null;
            if (!int.TryParse(text, out int index) || index < 0)
                return ScriptPoint.Reject("城堡编号须为非负整数");
            castle = Envir.Conquests.FirstOrDefault(c => c.Info.Index == index);
            return castle != null || ScriptPoint.Reject($"找不到编号为 {index} 的城堡");
        }

        public void ParseCheck(string line)
        {
            var parts = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

            parts = ParseArguments(parts);

            if (parts.Length == 0) return;

            if (ParseGomNot(parts, line)) return; //NOT 取反（claude/gom-check-flow，见 NPCSegment.GomCheck.cs）
            if (ParseOldGomCheck(parts[0], line)) return; //老 GOM 命令（claude/gom-old-commands，见 NPCSegment.OldGom.cs）
            if (ParseClassicGom(line, null)) return; //老 GOM 常用命令第二批（claude/gom-cmd2-basic，见 NPCSegment.ClassicGom.cs）
            if (ParseInstanceItemCheck(parts)) return;
            if (ParseMailCheck(parts)) return;
            if (parts[0].ToUpperInvariant() is "CHECKNATIONAL" or "CHECKNATIONHUMCOUNT")
            {
                CheckList.Add(new NPCChecks(CheckType.Nation, parts));
                return;
            }
            if (ParseGomPlayerCheck(parts[0], line)) return;
            if (ParseScriptVarCheck(parts, line)) return; //持久变量（feature-script-vars）
            if (ParseCurrencyCheck(parts, line)) return;
            if (ParseBossTimerCheck(parts)) return; //BOSS 刷新倒计时（claude/boss-timer）
            if (ParseCombatPowerCheck(parts, line)) return; //战斗力（claude/combat-power）
            if (ParseNewStatCheck(parts, line)) return; //新属性（claude/new-stats，见 NPCSegment.NewStats.cs）
            if (ParseDungeonCheck(parts)) return; //副本计时结算（feature-dungeon）
            if (ParseCustomTooltipCheck(parts)) return;
            if (ParseItemBoxCheck(parts, line)) return; //物品附加属性 + 物品框（claude/item-attr，见 NPCSegment.ItemBox.cs）
            if (ParsePlayerAttrCheck(parts, line)) return; //人物属性和自定义BUFF（claude/player-attr-buff，见 NPCSegment.PlayerAttr.cs）
            if (ParseInterceptCheck(parts)) return; //拦截触发点（claude/script-triggers）
            if (ParseScriptLangCheck(parts, line)) return; //脚本语言补强（claude/script-lang，见 NPCSegment.ScriptLang.cs）
            if (ParseMainButtonCheck(parts)) return; //主界面常驻按钮（claude/main-buttons）
            if (ParseBagSlotCheck(parts)) return; //背包侧边专属格（claude/bag-side-slots）
            if (ParseGomCheck(parts, line)) return; //新 GOM 写法的人物判断（claude/gom-check-flow，见 NPCSegment.GomCheck.cs）
            if (ParseVarsFetchCheck(parts, line)) return; //取数到变量、读写别人变量（claude/gom-vars-fetch，见 NPCSegment.VarsFetch.cs）
            if (ParseMapMonster(line, null)) return;
            if (ParseGuildCastle(line, null)) return;
            if (ParseSlaveRest(line, null)) return;
            if (ParseFlowFiles(line, null)) return;
            if (ParseHeroScript(line, null)) return;
            if (ParseGomFileCheck(parts, line)) return; //文本读写和名单（claude/gom-file-triggers，见 NPCSegment.GomFile.cs）

            string tempString, tempString2;

            var regexFlag = new Regex(@"\[(.*?)\]");

            switch (parts[0].ToUpper())
            {
                //转生 / 称号 / 时装 / 翅膀（feature-rebirth-title）
                case "CHECKREBIRTH":
                case "CHECKRENEWLEVEL": //996/GOM 写法
                    if (parts.Length < 3) return;
                    CheckList.Add(new NPCChecks(CheckType.CheckRebirth, parts[1], parts[2]));
                    break;
                case "CANREBIRTH":
                    CheckList.Add(new NPCChecks(CheckType.CanRebirth));
                    break;
                case "CHECKTITLE":
                case "CHECKFASHION":
                case "CHECKWING":
                    if (parts.Length < 2) return;
                    CheckList.Add(new NPCChecks(CheckType.CheckExtraLook, parts[0].ToUpper() == "CHECKTITLE" ? "0" : parts[0].ToUpper() == "CHECKFASHION" ? "1" : "2", parts[1]));
                    break;

                //全部位强化（claude/strengthen）：CHECKSTRENGTHEN 装备位置 比较符 等级
                case "CHECKSTRENGTHEN":
                    if (parts.Length < 4) return;
                    CheckList.Add(new NPCChecks(CheckType.CheckStrengthen, parts[1], parts[2], parts[3]));
                    break;

                //红名PK规则（feature-pk-rules）：CHECKPKSTATE RED/YELLOW/BROWN/WHITE（或 红名/黄名/灰名/白名）
                case "CHECKPKSTATE":
                    if (parts.Length < 2) return;
                    CheckList.Add(new NPCChecks(CheckType.CheckPkState, parts[1]));
                    break;
                //装备栏扩展（claude/extra-equip）：
                //  CHECKEXTRAEQUIP 位置            这个扩展位有没有穿东西
                //  CHECKEXTRAEQUIP 位置 物品名     这个扩展位穿的是不是这件（内部名或中文名）
                //  CHECKEXTRAEQUIPCOUNT 比较符 数量  扩展位一共穿了几件
                //  位置：ExtraEquip.ini 里的格子名（如 斗笠），或 扩展1-扩展10，或 1-10
                case "CHECKEXTRAEQUIP":
                    if (parts.Length < 2) return;
                    CheckList.Add(new NPCChecks(CheckType.CheckExtraEquip, parts[1], parts.Length > 2 ? parts[2] : string.Empty));
                    break;
                case "CHECKEXTRAEQUIPCOUNT":
                    if (parts.Length < 3) return;
                    CheckList.Add(new NPCChecks(CheckType.CheckExtraEquipCount, parts[1], parts[2]));
                    break;

                case "LEVEL":
                    if (parts.Length < 3) return;

                    CheckList.Add(new NPCChecks(CheckType.Level, parts[1], parts[2]));
                    break;

                case "CHECKGOLD":
                    if (parts.Length < 3) return;

                    CheckList.Add(new NPCChecks(CheckType.CheckGold, parts[1], parts[2]));
                    break;
                case "CHECKGUILDGOLD":
                    if (parts.Length != 3)
                    {
                        ScriptPoint.Reject("参数数量不符，应写 CHECKGUILDGOLD 比较符 金币数");
                        CheckList.Add(new NPCChecks(CheckType.CheckGuildGold));
                        return;
                    }

                    CheckList.Add(new NPCChecks(CheckType.CheckGuildGold, parts[1], parts[2]));
                    break;
                case "CHECKCREDIT":
                    if (parts.Length < 3) return;

                    CheckList.Add(new NPCChecks(CheckType.CheckCredit, parts[1], parts[2]));
                    break;
                case "CHECKITEM":
                    if (parts.Length is < 2 or > 4)
                    {
                        ScriptPoint.Reject("应写 CHECKITEM 物品名 [数量] [持久]");
                        CheckList.Add(new NPCChecks(CheckType.CheckItem));
                        return;
                    }

                    tempString = parts.Length < 3 ? "1" : parts[2];
                    tempString2 = parts.Length > 3 ? parts[3] : "";

                    CheckList.Add(new NPCChecks(CheckType.CheckItem, parts[1], tempString, tempString2));
                    break;

                case "CHECKGENDER":
                    if (parts.Length < 2) return;

                    CheckList.Add(new NPCChecks(CheckType.CheckGender, parts[1]));
                    break;

                case "CHECKCLASS":
                    if (parts.Length < 2) return;

                    CheckList.Add(new NPCChecks(CheckType.CheckClass, parts[1]));
                    break;

                case "DAYOFWEEK":
                    if (parts.Length < 2) return;
                    CheckList.Add(new NPCChecks(CheckType.CheckDay, parts[1]));
                    break;

                case "HOUR":
                    if (parts.Length < 2) return;

                    CheckList.Add(parts.Length > 2 ? new NPCChecks(CheckType.CheckHour, parts[2], parts[1]) : new NPCChecks(CheckType.CheckHour, parts[1], "=="));
                    break;

                case "MIN":
                    if (parts.Length < 2) return;

                    CheckList.Add(parts.Length > 2 ? new NPCChecks(CheckType.CheckMinute, parts[2], parts[1]) : new NPCChecks(CheckType.CheckMinute, parts[1], "=="));
                    break;

                case "CHECKNAMELIST":
                case "CHECKGUILDNAMELIST":
                    if (!FileFields(line, 1, out var list))
                    {
                        CheckList.Add(new NPCChecks(CheckType.Invalid));
                        return;
                    }
                    CheckList.Add(new NPCChecks(parts[0].Equals("CHECKNAMELIST", StringComparison.OrdinalIgnoreCase)
                        ? CheckType.CheckNameList : CheckType.CheckGuildNameList, DataFile(Settings.NameListPath, list[0], false)));
                    break;
                case "ISADMIN":
                    CheckList.Add(new NPCChecks(CheckType.IsAdmin));
                    break;

                case "CHECKPKPOINT":
                    if (parts.Length < 3) return;

                    CheckList.Add(new NPCChecks(CheckType.CheckPkPoint, parts[1], parts[2]));
                    break;

                case "CHECKRANGE":
                    if (parts.Length < 4) return;

                    CheckList.Add(new NPCChecks(CheckType.CheckRange, parts[1], parts[2], parts[3]));
                    break;

                case "CHECKMAP":
                    if (parts.Length < 2) return;

                    CheckList.Add(new NPCChecks(CheckType.CheckMap, parts[1]));
                    break;

                case "MAPLIGHT":
                    if (parts.Length < 2) return;
                    CheckList.Add(new NPCChecks(CheckType.CheckMapLight, parts[1]));
                    break;

                //cant use stored var
                case "CHECK":
                    if (parts.Length < 3) return;
                    var match = regexFlag.Match(parts[1]);
                    if (match.Success)
                    {
                        string flagIndex = match.Groups[1].Captures[0].Value;
                        CheckList.Add(new NPCChecks(CheckType.Check, flagIndex, parts[2]));
                    }
                    break;

                case "CHECKHUM":
                    if (parts.Length < 4) return;

                    tempString = parts.Length < 5 ? "1" : parts[4];
                    CheckList.Add(new NPCChecks(CheckType.CheckHum, parts[1], parts[2], parts[3], tempString));
                    break;

                case "CHECKMON":
                    if (parts.Length < 4) return;

                    tempString = parts.Length < 5 ? "1" : parts[4];
                    CheckList.Add(new NPCChecks(CheckType.CheckMon, parts[1], parts[2], parts[3], tempString));
                    break;

                case "CHECKEXACTMON":
                    if (parts.Length < 5) return;

                    tempString = parts.Length < 6 ? "1" : parts[5];
                    CheckList.Add(new NPCChecks(CheckType.CheckExactMon, parts[1], parts[2], parts[3], parts[4], tempString));
                    break;

                case "RANDOM":
                    if (parts.Length < 2) return;

                    CheckList.Add(new NPCChecks(CheckType.Random, parts[1]));
                    break;

                case "GROUPLEADER":
                    CheckList.Add(new NPCChecks(CheckType.Groupleader));
                    break;

                case "GROUPCOUNT":
                    if (parts.Length < 3) return;

                    CheckList.Add(new NPCChecks(CheckType.GroupCount, parts[1], parts[2]));
                    break;

                case "GROUPCHECKNEARBY":
                    CheckList.Add(new NPCChecks(CheckType.GroupCheckNearby));
                    break;

                case "PETCOUNT":
                    if (parts.Length < 3) return;

                    CheckList.Add(new NPCChecks(CheckType.PetCount, parts[1], parts[2]));
                    break;

                case "PETLEVEL":
                    if (parts.Length < 3) return;

                    CheckList.Add(new NPCChecks(CheckType.PetLevel, parts[1], parts[2]));
                    break;

                case "HEROLEVEL":
                    if (parts.Length < 3) return;

                    CheckList.Add(new NPCChecks(CheckType.HeroLevel, parts[1], parts[2]));
                    break;

                case "CHECKHEROCLASS":
                    if (parts.Length < 2) return;

                    CheckList.Add(new NPCChecks(CheckType.CheckHeroClass, parts[1]));
                    break;

                case "CHECKHEROGENDER":
                    if (parts.Length < 2) return;

                    CheckList.Add(new NPCChecks(CheckType.CheckHeroGender, parts[1]));
                    break;

                case "CHECKHEROITEM":
                    if (parts.Length < 2) return;

                    tempString = parts.Length < 3 ? "1" : parts[2];
                    tempString2 = parts.Length > 3 ? parts[3] : "";

                    CheckList.Add(new NPCChecks(CheckType.CheckHeroItem, parts[1], tempString, tempString2));
                    break;

                case "CHECKCALC":
                    if (parts.Length != 4)
                    {
                        ScriptPoint.Reject("应写 CHECKCALC 左值 比较符 右值");
                        CheckList.Add(new NPCChecks(CheckType.Invalid));
                        return;
                    }
                    CheckList.Add(new NPCChecks(CheckType.CheckCalc, parts[1], parts[2], parts[3]));
                    break;

                case "INGUILD":
                    string guildName = string.Empty;

                    if (parts.Length > 1) guildName = parts[1];

                    CheckList.Add(new NPCChecks(CheckType.InGuild, guildName));
                    break;

                case "CHECKQUEST":
                    if (parts.Length < 3) return;

                    CheckList.Add(new NPCChecks(CheckType.CheckQuest, parts[1], parts[2]));
                    break;
                case "CHECKRELATIONSHIP":
                    CheckList.Add(new NPCChecks(CheckType.CheckRelationship));
                    break;
                case "CHECKWEDDINGRING":
                    CheckList.Add(new NPCChecks(CheckType.CheckWeddingRing));
                    break;

                case "CHECKPET":
                    if (parts.Length < 2) return;

                    CheckList.Add(new NPCChecks(CheckType.CheckPet, parts[1]));
                    break;

                case "HASBAGSPACE":
                    if (parts.Length < 3) return;

                    CheckList.Add(new NPCChecks(CheckType.HasBagSpace, parts[1], parts[2]));
                    break;
                case "ISNEWHUMAN":
                    CheckList.Add(new NPCChecks(CheckType.IsNewHuman));
                    break;
                case "CHECKCONQUEST":
                    if (parts.Length != 2)
                    {
                        ScriptPoint.Reject("参数数量不符，应写 CHECKCONQUEST 城堡编号");
                        CheckList.Add(new NPCChecks(CheckType.CheckConquest));
                        return;
                    }

                    CheckList.Add(new NPCChecks(CheckType.CheckConquest, parts[1]));
                    break;
                case "AFFORDGUARD":
                    if (parts.Length < 3) return;

                    CheckList.Add(new NPCChecks(CheckType.AffordGuard, parts[1], parts[2]));
                    break;
                case "AFFORDGATE":
                    if (parts.Length < 3) return;

                    CheckList.Add(new NPCChecks(CheckType.AffordGate, parts[1], parts[2]));
                    break;
                case "AFFORDWALL":
                    if (parts.Length < 3) return;

                    CheckList.Add(new NPCChecks(CheckType.AffordWall, parts[1], parts[2]));
                    break;
                case "AFFORDSIEGE":
                    if (parts.Length < 3) return;

                    CheckList.Add(new NPCChecks(CheckType.AffordSiege, parts[1], parts[2]));
                    break;
                case "CHECKPERMISSION":
                    if (parts.Length < 2) return;

                    CheckList.Add(new NPCChecks(CheckType.CheckPermission, parts[1]));
                    break;
                case "CONQUESTAVAILABLE":
                    if (parts.Length != 2)
                    {
                        ScriptPoint.Reject("参数数量不符，应写 CONQUESTAVAILABLE 城堡编号");
                        CheckList.Add(new NPCChecks(CheckType.ConquestAvailable));
                        return;
                    }

                    CheckList.Add(new NPCChecks(CheckType.ConquestAvailable, parts[1]));
                    break;
                case "CONQUESTOWNER":
                    if (parts.Length != 2)
                    {
                        ScriptPoint.Reject("参数数量不符，应写 CONQUESTOWNER 城堡编号");
                        CheckList.Add(new NPCChecks(CheckType.ConquestOwner));
                        return;
                    }

                    CheckList.Add(new NPCChecks(CheckType.ConquestOwner, parts[1]));
                    break;
                case "CHECKTIMER":
                    if (parts.Length < 4) return;

                    CheckList.Add(new NPCChecks(CheckType.CheckTimer, parts[1], parts[2], parts[3]));
                    break;

                case "HASGT":
                    if (parts.Length < 1)
                    {
                        return;
                    }

                    CheckList.Add(new NPCChecks(CheckType.HasGT));
                    break;
                case "CHECKBUFF":
                    if (parts.Length < 2) return;

                    CheckList.Add(new NPCChecks(CheckType.CheckBuff, parts[1]));
                    break;
            }

        }
        // 参数错误也要保留一个动作位置，避免运行时越过收取步骤。
        private static bool InvalidCost(List<NPCActions> acts, string reason)
        {
            ScriptPoint.Reject(reason);
            acts.Add(new NPCActions(ActionType.InvalidCost));
            return true;
        }

        public void ParseAct(List<NPCActions> acts, string line)
        {
            var parts = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length > 0 && parts[0].Equals("SETRANKLEVELNAME", StringComparison.OrdinalIgnoreCase))
            {
                RankNameTemplate.Parse(acts, parts);
                return;
            }

            parts = ParseArguments(parts);

            if (parts.Length == 0) return;

            if (ParseOldGomAct(acts, parts[0], line)) return; //老 GOM 命令（claude/gom-old-commands，见 NPCSegment.OldGom.cs）
            if (ParseClassicGom(line, acts)) return; //老 GOM 常用命令第二批（claude/gom-cmd2-basic，见 NPCSegment.ClassicGom.cs）
            if (ParseInstanceItemAct(acts, line, parts)) return;
            if (ParseMailAction(acts, line, parts)) return;
            if (parts[0].ToUpperInvariant() is "JOINNATIONAL" or "SETSENDMSGFLAG")
            {
                acts.Add(new NPCActions(ActionType.NationOrBlessing, parts));
                return;
            }
            if (ParseEtInputAct(acts, parts)) return;
            if (ParseNoticeAction(acts, line, parts)) return;
            if (ParseVisualAct(acts, parts)) return;
            if (ParseCustomTooltipAct(acts, parts)) return;
            if (ParseMonsterExtension(acts, parts)) return;
            if (ParseGomMovePetAct(acts, parts, line)) return; //传送放物、技能宝宝（claude/gom-move-magic-pet，见 NPCSegment.GomMovePet.cs）
            if (ParseScriptVarAct(acts, parts, line)) return; //持久变量（feature-script-vars）
            if (ParseCurrencyAct(acts, parts, line)) return;
            if (ParseBossTimerAct(acts, parts)) return; //BOSS 刷新倒计时（claude/boss-timer）
            if (ParseNewStatAct(acts, parts, line)) return; //新属性（claude/new-stats，见 NPCSegment.NewStats.cs）
            if (ParseDungeonAct(acts, parts)) return; //副本计时结算（feature-dungeon）
            if (ParseItemBoxAct(acts, parts, line)) return; //物品附加属性 + 物品框（claude/item-attr，见 NPCSegment.ItemBox.cs）
            if (ParsePlayerAttrAct(acts, parts, line)) return; //人物属性和自定义BUFF（claude/player-attr-buff，见 NPCSegment.PlayerAttr.cs）
            if (ParseInterceptAct(acts, parts)) return; //拦截触发点（claude/script-triggers）
            if (ParseScriptLangAct(acts, parts, line)) return; //脚本语言补强（claude/script-lang，见 NPCSegment.ScriptLang.cs）
            if (ParseMainButtonAct(acts, parts)) return; //主界面常驻按钮（claude/main-buttons）
            if (GomMessageCommands.Parse(acts, parts, line)) return;
            if (ParseBagSlotAct(acts, parts)) return; //背包侧边专属格（claude/bag-side-slots）
            if (ParseGomAdminAct(acts, parts, line)) return; //管人和倍率（claude/gom-admin-rates）
            if (ParseGomAct(acts, parts, line)) return; //新 GOM 写法的流程命令（claude/gom-check-flow，见 NPCSegment.GomCheck.cs）
            if (ParseVarsFetchAct(acts, parts, line)) return; //取数到变量、读写别人变量（claude/gom-vars-fetch，见 NPCSegment.VarsFetch.cs）
            if (ParseMapMonster(line, acts)) return;
            if (ParseGuildCastle(line, acts)) return;
            if (ParseSlaveRest(line, acts)) return;
            if (ParseFlowFiles(line, acts)) return;
            if (ParseHeroScript(line, acts)) return;
            if (ParseGomFileAct(acts, parts, line)) return; //文本读写、名单、触发页面命令（claude/gom-file-triggers，见 NPCSegment.GomFile.cs）
            if (ParseDynamicNpcRoute(acts, parts, line)) return;
            if (ParseExternalData(acts, parts, line)) return;
            if (parts[0].Equals("SHOWGAMEVALIDATEDLG", StringComparison.OrdinalIgnoreCase))
            {
                if (parts.Length == 2) acts.Add(new NPCActions(ActionType.ShowGameValidation, parts[1]));
                else MessageQueue.Enqueue($"验证码：页面 {Key} 的 SHOWGAMEVALIDATEDLG 参数数量不正确。");
                return;
            }

            if (ParseClientConvenience(acts, parts)) return;
            if (ParseScriptCombat(acts, parts, line)) return;
            if (ParseGomPlayerAct(acts, parts[0], line)) return;

            string fileName;
            var regexQuote = new Regex("\"([^\"]*)\"");
            var regexFlag = new Regex(@"\[(.*?)\]");

            Match quoteMatch = null;

            switch (parts[0].ToUpper())
            {
                //转生 / 称号 / 时装 / 翅膀（feature-rebirth-title）
                case "REBIRTH":
                    acts.Add(new NPCActions(ActionType.Rebirth));
                    break;
                case "RENEWLEVEL": //996/GOM 写法：RENEWLEVEL 转生次数 转后等级 [属性点(本引擎无属性点，忽略)]
                    if (parts.Length < 3) return;
                    acts.Add(new NPCActions(ActionType.RenewLevel, parts[1], parts[2]));
                    break;
                case "NOTIFYONLINE":
                    acts.Add(new NPCActions(ActionType.NotifyOnline, parts[1..]));
                    break;
                case "CONFERTITLE":
                    if (parts.Length == 2)
                        acts.Add(new NPCActions(ActionType.GiveExtraLook, "0", parts[1]));
                    else if (parts.Length == 3 && parts[2] == "1")
                        acts.Add(new NPCActions(ActionType.GiveExtraLook, "0", parts[1], "1"));
                    else
                    {
                        ScriptPoint.Reject("CONFERTITLE 要写称号名称或编号，后面可写 1 立即佩戴");
                        acts.Add(new NPCActions(ActionType.GiveExtraLook, "0", string.Empty, "invalid"));
                    }
                    break;
                case "DELTITLE": //996 写法：删称号
                    if (parts.Length < 2) return;
                    acts.Add(new NPCActions(ActionType.TakeExtraLook, "0", parts[1]));
                    break;
                case "SETREBIRTH":
                    if (parts.Length < 2) return;
                    acts.Add(new NPCActions(ActionType.SetRebirth, parts[1]));
                    break;
                case "MERGERENAME":
                case "MERGEGUILDRENAME":
                    if (parts.Length < 2) return;
                    acts.Add(new NPCActions(ActionType.MergeRename, parts[1], parts[0].ToUpperInvariant()));
                    break;
                case "GIVETITLE": case "GIVEFASHION": case "GIVEWING":
                case "TAKETITLE": case "TAKEFASHION": case "TAKEWING":
                case "WEARTITLE": case "WEARFASHION": case "WEARWING":
                    {
                        if (parts.Length < 2) return;
                        string cmd = parts[0].ToUpper();
                        string kind = cmd.EndsWith("TITLE") ? "0" : cmd.EndsWith("FASHION") ? "1" : "2";
                        ActionType lookAct = cmd.StartsWith("GIVE") ? ActionType.GiveExtraLook : cmd.StartsWith("TAKE") ? ActionType.TakeExtraLook : ActionType.WearExtraLook;
                        acts.Add(new NPCActions(lookAct, kind, parts[1]));
                    }
                    break;

                //全部位强化（claude/strengthen）
                case "OPENSTRENGTHEN":
                    acts.Add(new NPCActions(ActionType.OpenStrengthen));
                    break;
                case "SETSTRENGTHEN":
                    if (parts.Length < 3) return;
                    acts.Add(new NPCActions(ActionType.SetStrengthen, parts[1], parts[2]));
                    break;

                //红名PK规则（feature-pk-rules）：PKTOJAIL 把玩家送进 PKRules.ini 里配置的监狱
                case "PKTOJAIL":
                    acts.Add(new NPCActions(ActionType.PkToJail));
                    break;

                case "MAP":
                case "MAPMOVE":
                case "MOVE":
                    if (parts.Length < 2) return;

                    string tempx = parts.Length > 3 ? parts[2] : "0";
                    string tempy = parts.Length > 3 ? parts[3] : "0";

                    acts.Add(new NPCActions(ActionType.Move, parts[1], tempx, tempy));
                    break;

                case "INSTANCEMOVE":
                    if (parts.Length < 5) return;

                    acts.Add(new NPCActions(ActionType.InstanceMove, parts[1], parts[2], parts[3], parts[4]));
                    break;

                case "GIVEGOLD":
                    if (parts.Length < 2) return;

                    acts.Add(new NPCActions(ActionType.GiveGold, parts[1]));
                    break;

                case "TAKEGOLD":
                    if (parts.Length != 2)
                    {
                        InvalidCost(acts, "收取金币需要一个数量");
                        return;
                    }

                    acts.Add(new NPCActions(ActionType.TakeGold, parts[1]));
                    break;
                case "GIVEGUILDGOLD":
                    if (parts.Length < 2) return;

                    acts.Add(new NPCActions(ActionType.GiveGuildGold, parts[1]));
                    break;
                case "TAKEGUILDGOLD":
                    if (parts.Length != 2)
                    {
                        InvalidCost(acts, "收取行会资金需要一个数量");
                        return;
                    }

                    acts.Add(new NPCActions(ActionType.TakeGuildGold, parts[1]));
                    break;
                case "GIVECREDIT":
                    if (parts.Length < 2) return;

                    acts.Add(new NPCActions(ActionType.GiveCredit, parts[1]));
                    break;
                case "TAKECREDIT":
                    if (parts.Length != 2)
                    {
                        InvalidCost(acts, "收取元宝需要一个数量");
                        return;
                    }

                    acts.Add(new NPCActions(ActionType.TakeCredit, parts[1]));
                    break;

                case "GIVEPEARLS":
                    if (parts.Length < 2) return;

                    acts.Add(new NPCActions(ActionType.GivePearls, parts[1]));
                    break;

                case "TAKEPEARLS":
                    if (parts.Length != 2)
                    {
                        InvalidCost(acts, "收取珍珠需要一个数量");
                        return;
                    }

                    acts.Add(new NPCActions(ActionType.TakePearls, parts[1]));
                    break;

                case "GIVE":
                case "GIVEITEM":
                    if (parts.Length < 2)
                    {
                        ScriptPoint.Reject("发物品缺少名称");
                        return;
                    }

                    acts.Add(new NPCActions(ActionType.GiveItem, parts[1..]));
                    break;

                case "TAKEITEM":
                    if (parts.Length is < 3 or > 4)
                    {
                        InvalidCost(acts, "应写 TAKEITEM 物品名 数量 [持久]");
                        return;
                    }

                    string count = parts[2];
                    string dura = parts.Length > 3 ? parts[3] : "";

                    acts.Add(new NPCActions(ActionType.TakeItem, parts[1], count, dura));
                    break;

                case "GIVEEXP":
                    if (parts.Length < 2) return;

                    acts.Add(new NPCActions(ActionType.GiveExp, parts[1]));
                    break;

                case "GIVEPET":
                    if (parts.Length < 2) return;

                    string petcount = parts.Length > 2 ? parts[2] : "1";
                    string petlevel = parts.Length > 3 ? parts[3] : "0";

                    acts.Add(new NPCActions(ActionType.GivePet, parts[1], petcount, petlevel));
                    break;
                case "REMOVEPET":
                    if (parts.Length < 2) return;

                    acts.Add(new NPCActions(ActionType.RemovePet, parts[1]));
                    break;
                case "CLEARPETS":
                    acts.Add(new NPCActions(ActionType.ClearPets));
                    break;

                case "GOTO":
                    if (parts.Length < 2) return;

                    acts.Add(new NPCActions(ActionType.Goto, ScriptLangTokens(line)[1]));
                    break;

                case "CALL":
                    if (!FileFields(line, 1, out var target)) return;
                    var script = NPCScript.ResolveCall(target[0]);
                    if (script == null) return;
                    Page.ScriptCalls.Add(script.ScriptID);
                    acts.Add(new NPCActions(ActionType.Call, script.ScriptID.ToString()));
                    break;

                case "BREAK":
                    acts.Add(new NPCActions(ActionType.Break));
                    break;

                case "CLOSE": //关掉 NPC 对话框
                    acts.Add(new NPCActions(ActionType.CloseNpcDialog));
                    break;

                case "ADDNAMELIST":
                case "ADDGUILDNAMELIST":
                case "DELNAMELIST":
                case "DELGUILDNAMELIST":
                case "CLEARNAMELIST":
                case "CLEARGUILDNAMELIST":
                    if (!FileFields(line, 1, out var listFields)) return;
                    var listAction = parts[0].ToUpperInvariant() switch
                    {
                        "ADDNAMELIST" => ActionType.AddNameList,
                        "ADDGUILDNAMELIST" => ActionType.AddGuildNameList,
                        "DELNAMELIST" => ActionType.DelNameList,
                        "DELGUILDNAMELIST" => ActionType.DelGuildNameList,
                        "CLEARNAMELIST" => ActionType.ClearNameList,
                        _ => ActionType.ClearGuildNameList
                    };
                    fileName = DataFile(Settings.NameListPath, listFields[0],
                        listAction is ActionType.AddNameList or ActionType.AddGuildNameList);
                    acts.Add(new NPCActions(listAction, fileName)); //名单可能以后才建，删和清空时再看有没有
                    break;

                case "GIVEHP":
                    if (parts.Length < 2) return;

                    acts.Add(new NPCActions(ActionType.GiveHP, parts[1]));
                    break;

                case "GIVEMP":
                    if (parts.Length < 2) return;
                    acts.Add(new NPCActions(ActionType.GiveMP, parts[1]));
                    break;

                case "CHANGELEVEL":
                    if (parts.Length != 2)
                    {
                        ScriptPoint.Reject("应写 CHANGELEVEL 目标等级");
                        return;
                    }
                    acts.Add(new NPCActions(ActionType.ChangeLevel, parts[1]));
                    break;

                case "SETPKPOINT":
                    if (parts.Length < 2) return;

                    acts.Add(new NPCActions(ActionType.SetPkPoint, parts[1]));
                    break;

                case "REDUCEPKPOINT":
                    if (parts.Length < 2) return;

                    acts.Add(new NPCActions(ActionType.ReducePkPoint, parts[1]));
                    break;

                case "INCREASEPKPOINT":
                    if (parts.Length < 2) return;

                    acts.Add(new NPCActions(ActionType.IncreasePkPoint, parts[1]));
                    break;

                case "CHANGEGENDER":
                    acts.Add(new NPCActions(ActionType.ChangeGender));
                    break;

                case "CHANGECLASS":
                    if (parts.Length < 2) return;

                    acts.Add(new NPCActions(ActionType.ChangeClass, parts[1]));
                    break;

                case "CHANGEHAIR":
                    if (parts.Length < 2)
                    {
                        acts.Add(new NPCActions(ActionType.ChangeHair));
                    }
                    else
                    {
                        acts.Add(new NPCActions(ActionType.ChangeHair, parts[1]));
                    }
                    break;

                case "LOCALMESSAGE":
                    var match = regexQuote.Match(line);
                    if (match.Success)
                    {
                        var message = match.Groups[1].Captures[0].Value;

                        var last = parts.Count() - 1;
                        acts.Add(new NPCActions(ActionType.LocalMessage, Server.MirEnvir.DisplayNames.Text(message), parts[last]));
                    }
                    break;

                case "GLOBALMESSAGE":
                    match = regexQuote.Match(line);
                    if (match.Success)
                    {
                        var message = match.Groups[1].Captures[0].Value;

                        var last = parts.Count() - 1;
                        acts.Add(new NPCActions(ActionType.GlobalMessage, Server.MirEnvir.DisplayNames.Text(message), parts[last]));
                    }
                    break;

                case "GIVESKILL":
                    if (parts.Length < 3) return;

                    string spelllevel = parts.Length > 2 ? parts[2] : "0";
                    acts.Add(new NPCActions(ActionType.GiveSkill, parts[1], spelllevel));
                    break;

                case "REMOVESKILL":
                    if (parts.Length < 2) return;

                    acts.Add(new NPCActions(ActionType.RemoveSkill, parts[1]));
                    break;

                //cant use stored var
                case "SET":
                    if (parts.Length < 3) return;
                    match = regexFlag.Match(parts[1]);
                    if (match.Success)
                    {
                        string flagIndex = match.Groups[1].Captures[0].Value;
                        acts.Add(new NPCActions(ActionType.Set, flagIndex, parts[2]));
                    }
                    break;

                case "PARAM1":
                    if (parts.Length < 2) return;

                    string instanceId = parts.Length < 3 ? "1" : parts[2];
                    acts.Add(new NPCActions(ActionType.Param1, parts[1], instanceId));
                    break;

                case "PARAM2":
                    if (parts.Length < 2) return;

                    acts.Add(new NPCActions(ActionType.Param2, parts[1]));
                    break;

                case "PARAM3":
                    if (parts.Length < 2) return;

                    acts.Add(new NPCActions(ActionType.Param3, parts[1]));
                    break;

                case "MONGEN":
                    if (parts.Length < 2) return;

                    count = parts.Length < 3 ? "1" : parts[2];
                    acts.Add(new NPCActions(ActionType.Mongen, parts[1], count));
                    break;

                case "TIMERECALL":
                    if (parts.Length < 2) return;

                    string page = parts.Length > 2 ? parts[2] : "";

                    acts.Add(new NPCActions(ActionType.TimeRecall, parts[1], page));
                    break;

                case "TIMERECALLGROUP":
                    if (parts.Length < 2) return;

                    page = parts.Length > 2 ? parts[2] : "";

                    acts.Add(new NPCActions(ActionType.TimeRecallGroup, parts[1], page));
                    break;

                case "BREAKTIMERECALL":
                    acts.Add(new NPCActions(ActionType.BreakTimeRecall));
                    break;

                case "DELAYGOTO":
                    if (parts.Length < 3) return;

                    acts.Add(new NPCActions(ActionType.DelayGoto, parts[1], parts[2]));
                    break;

                case "MONCLEAR":
                    if (parts.Length < 2) return;

                    instanceId = parts.Length < 3 ? "1" : parts[2];

                    string mobName = parts.Length < 4 ? "" : parts[3];

                    acts.Add(new NPCActions(ActionType.MonClear, parts[1], instanceId, mobName));
                    break;

                case "GROUPRECALL":
                    acts.Add(new NPCActions(ActionType.GroupRecall));
                    break;

                case "GROUPTELEPORT":
                    if (parts.Length < 2) return;
                    string x;
                    string y;

                    if (parts.Length == 4)
                    {
                        instanceId = "1";
                        x = parts[2];
                        y = parts[3];
                    }
                    else
                    {
                        instanceId = parts.Length < 3 ? "1" : parts[2];
                        x = parts.Length < 4 ? "0" : parts[3];
                        y = parts.Length < 5 ? "0" : parts[4];
                    }

                    acts.Add(new NPCActions(ActionType.GroupTeleport, parts[1], instanceId, x, y));
                    break;

                case "MOV":
                    if (parts.Length < 3) return;
                    match = Regex.Match(parts[1], @"[A-Z][0-9]", RegexOptions.IgnoreCase);

                    quoteMatch = regexQuote.Match(line);

                    string valueToStore = parts[2];

                    if (quoteMatch.Success)
                        valueToStore = quoteMatch.Groups[1].Captures[0].Value;

                    if (match.Success)
                        acts.Add(new NPCActions(ActionType.Mov, parts[1], valueToStore));

                    break;
                case "CALC":
                    if (parts.Length < 4) return;

                    match = Regex.Match(parts[1], @"[A-Z][0-9]", RegexOptions.IgnoreCase);

                    quoteMatch = regexQuote.Match(line);

                    valueToStore = parts[3];

                    if (quoteMatch.Success)
                        valueToStore = quoteMatch.Groups[1].Captures[0].Value;

                    if (match.Success)
                        acts.Add(new NPCActions(ActionType.Calc, "%" + parts[1], parts[2], valueToStore, parts[1].Insert(1, "-")));

                    break;
                case "GIVEBUFF":
                    if (parts.Length < 4) return;

                    string visible = "";
                    string infinite = "";
                    string stackable = "";

                    if (parts.Length > 3) visible = parts[3];
                    if (parts.Length > 4) infinite = parts[4];
                    if (parts.Length > 5) stackable = parts[5];

                    acts.Add(new NPCActions(ActionType.GiveBuff, parts[1], parts[2], visible, infinite, stackable));
                    break;

                case "REMOVEBUFF":
                    if (parts.Length < 2) return;

                    acts.Add(new NPCActions(ActionType.RemoveBuff, parts[1]));
                    break;

                case "ADDTOGUILD":
                    if (parts.Length < 2) ScriptPoint.Reject("ADDTOGUILD 需要一个行会名");
                    else if (FileFields(line, 1, out var guildName))
                    {
                        acts.Add(new NPCActions(ActionType.AddToGuild, guildName[0]));
                        break;
                    }
                    // 报过错也要保留这一步，执行时拦住本段后面的登记和成功提示。
                    acts.Add(new NPCActions(ActionType.AddToGuild));
                    break;

                case "REMOVEFROMGUILD":
                    if (parts.Length < 2) return;
                    acts.Add(new NPCActions(ActionType.RemoveFromGuild, parts[1]));
                    break;

                case "REFRESHEFFECTS":
                    acts.Add(new NPCActions(ActionType.RefreshEffects));
                    break;

                case "CANGAINEXP":
                    if (parts.Length < 2) return;
                    acts.Add(new NPCActions(ActionType.CanGainExp, parts[1]));
                    break;

                case "COMPOSEMAIL":
                    var draftFields = SplitMailArguments(line);
                    if (draftFields.Length == 3 && regexQuote.IsMatch(line))
                        acts.Add(new NPCActions(ActionType.ComposeMail, draftFields[1], draftFields[2]));
                    else
                    {
                        ScriptPoint.Reject("COMPOSEMAIL 需要带双引号的正文及发件人");
                        acts.Add(new NPCActions(ActionType.ComposeMail));
                    }
                    break;

                case "ADDMAILGOLD":
                    acts.Add(new NPCActions(ActionType.AddMailGold, parts[1..]));
                    break;

                case "ADDMAILITEM":
                    acts.Add(new NPCActions(ActionType.AddMailItem, SplitMailArguments(line)[1..]));
                    break;

                case "SENDMAIL":
                    acts.Add(new NPCActions(ActionType.SendMail));
                    break;

                case "GROUPGOTO":
                    if (parts.Length < 2) return;
                    acts.Add(new NPCActions(ActionType.GroupGoto, parts[1]));
                    break;

                case "ENTERMAP":
                    acts.Add(new NPCActions(ActionType.EnterMap));
                    break;
                case "MAKEWEDDINGRING":
                    acts.Add(new NPCActions(ActionType.MakeWeddingRing));
                    break;
                case "FORCEDIVORCE":
                    acts.Add(new NPCActions(ActionType.ForceDivorce));
                    break;

                case "LOADVALUE":
                    if (!FileFields(line, 4, out var readFields)) return;
                    fileName = DataFile(Settings.ValuePath, readFields[1], true);
                    acts.Add(new NPCActions(ActionType.LoadValue, readFields[0], fileName, readFields[2], readFields[3]));
                    break;

                case "SAVEVALUE":
                    if (!FileFields(line, 4, out var writeFields, emptyLast: true)) return;
                    fileName = DataFile(Settings.ValuePath, writeFields[0], true);
                    acts.Add(new NPCActions(ActionType.SaveValue, fileName, writeFields[1], writeFields[2], writeFields[3]));
                    break;
                case "CONQUESTGUARD":
                    if (parts.Length < 3) return;
                    acts.Add(new NPCActions(ActionType.ConquestGuard, parts[1], parts[2]));
                    break;
                case "CONQUESTGATE":
                    if (parts.Length < 3) return;
                    acts.Add(new NPCActions(ActionType.ConquestGate, parts[1], parts[2]));
                    break;
                case "CONQUESTWALL":
                    if (parts.Length < 3) return;
                    acts.Add(new NPCActions(ActionType.ConquestWall, parts[1], parts[2]));
                    break;
                case "CONQUESTSIEGE":
                    if (parts.Length != 3)
                    {
                        ScriptPoint.Reject("修理攻城器械需要城堡编号和器械编号");
                        return;
                    }
                    acts.Add(new NPCActions(ActionType.ConquestSiege, parts[1], parts[2]));
                    break;
                case "TAKECONQUESTGOLD":
                    if (parts.Length != 2)
                    {
                        ScriptPoint.Reject("参数数量不符，需要城堡编号");
                        return;
                    }
                    acts.Add(new NPCActions(ActionType.TakeConquestGold, parts[1]));
                    break;
                case "SETCONQUESTRATE":
                    if (parts.Length != 3)
                    {
                        ScriptPoint.Reject("参数数量不符，需要城堡编号和税率");
                        return;
                    }
                    acts.Add(new NPCActions(ActionType.SetConquestRate, parts[1], parts[2]));
                    break;
                case "STARTCONQUEST":
                    if (parts.Length != 2)
                    {
                        ScriptPoint.Reject("参数数量不符，需要城堡编号");
                        return;
                    }
                    acts.Add(new NPCActions(ActionType.StartConquest, parts[1]));
                    break;
                case "SCHEDULECONQUEST":
                    if (parts.Length != 2)
                    {
                        ScriptPoint.Reject("参数数量不符，需要城堡编号");
                        return;
                    }
                    acts.Add(new NPCActions(ActionType.ScheduleConquest, parts[1]));
                    break;
                case "OPENGATE":
                    if (parts.Length < 3) return;
                    acts.Add(new NPCActions(ActionType.OpenGate, parts[1], parts[2]));
                    break;
                case "CLOSEGATE":
                    if (parts.Length < 3) return;
                    acts.Add(new NPCActions(ActionType.CloseGate, parts[1], parts[2]));
                    break;
                case "OPENBROWSER":
                    if (parts.Length < 2) return;
                    acts.Add(new NPCActions(ActionType.OpenBrowser, parts[1]));
                    break;
                case "GETRANDOMTEXT":
                    if (parts.Length < 3) return;
                    match = Regex.Match(parts[2], @"[A-Z][0-9]", RegexOptions.IgnoreCase);
                    if (match.Success)
                        acts.Add(new NPCActions(ActionType.GetRandomText, parts[1], parts[2]));
                    break;
                case "PLAYSOUND":
                    if (parts.Length < 2) return;
                    acts.Add(new NPCActions(ActionType.PlaySound, parts[1]));
                    break;
                case "SETTIMER":
                    {
                        if (parts.Length < 4) return;

                        string global = parts.Length < 5 ? "" : parts[4];

                        acts.Add(new NPCActions(ActionType.SetTimer, parts[1], parts[2], parts[3], global));
                    }
                    break;
                case "EXPIRETIMER":
                    {
                        if (parts.Length < 2) return;

                        acts.Add(new NPCActions(ActionType.ExpireTimer, parts[1]));
                    }
                    break;

                case "UNEQUIPITEM":
                    var type = "";

                    if (parts.Length >= 2)
                    {
                        type = parts[1];
                    }

                    acts.Add(new NPCActions(ActionType.UnequipItem, type));
                    break;
                case "ROLLDIE":
                    if (parts.Length < 3) return;

                    acts.Add(new NPCActions(ActionType.RollDie, parts[1], parts[2]));
                    break;
                case "ROLLYUT":
                    if (parts.Length < 3) return;

                    acts.Add(new NPCActions(ActionType.RollYut, parts[1], parts[2]));
                    break;

                case "DROP":
                    if (parts.Length < 2) return;

                    quoteMatch = regexQuote.Match(line);

                    string listPath = parts[1];

                    if (quoteMatch.Success)
                        listPath = quoteMatch.Groups[1].Captures[0].Value;

                    fileName = Path.Combine(Settings.DropPath, listPath);

                    acts.Add(new NPCActions(ActionType.Drop, fileName));
                    break;

                case "REVIVEHERO":
                    acts.Add(new NPCActions(ActionType.ReviveHero));
                    break;

                case "SEALHERO":
                    acts.Add(new NPCActions(ActionType.SealHero));
                    break;

                case "DELETEHERO":
                    acts.Add(new NPCActions(ActionType.DeleteHero));
                    break;

                case "CONQUESTREPAIRALL":
                    if (parts.Length < 2) return;
                    acts.Add(new NPCActions(ActionType.ConquestRepairAll, parts[1]));
                    break;

                case "BUYGT":
                    if (parts.Length < 1)
                    {
                        return;
                    }

                    acts.Add(new NPCActions(ActionType.BuyGT));
                    break;

                case "TELEPORTGT":
                    if (parts.Length < 1)
                    {
                        return;
                    }

                    acts.Add(new NPCActions(ActionType.TeleportGT));
                    break;

                case "EXTENDGT":
                    if (parts.Length < 1)
                    {
                        return;
                    }

                    acts.Add(new NPCActions(ActionType.ExtendGT));
                    break;

                case "GTRECALL":
                    if (parts.Length < 2) { ScriptPoint.Reject("GTRECALL 缺少参数"); return; }
                    acts.Add(new NPCActions(ActionType.GTRecall, parts[1]));
                    break;

                case "GTALLRECALL":
                    acts.Add(new NPCActions(ActionType.GTAllRecall));
                    break;

                case "GTSALE":
                    if (parts.Length < 2) { ScriptPoint.Reject("GTSALE 缺少参数"); return; }
                    acts.Add(new NPCActions(ActionType.GTSale, parts[1]));
                    break;

                case "CANCELGTSALE":
                    acts.Add(new NPCActions(ActionType.GTCancelSale));
                    break;
                case "HEROGIVESKILL":
                    if (parts.Length < 3) return;

                    spelllevel = parts.Length > 2 ? parts[2] : "0";
                    acts.Add(new NPCActions(ActionType.HeroGiveSkill, parts[1], spelllevel));
                    break;
                case "HEROREMOVESKILL":
                    if (parts.Length < 2) return;

                    acts.Add(new NPCActions(ActionType.HeroRemoveSkill, parts[1]));
                    break;
            }
        }

        public List<string> ParseSay(PlayerObject player, List<string> speech)
        {
            for (var i = 0; i < speech.Count; i++)
            {
                //排版标签里的 <$变量> 先逐个换掉，免得整段标签被当成一个变量（claude/npc-text-layout）
                speech[i] = CurrencySystem.ReplaceTokens(player, speech[i], display: true);
                speech[i] = NpcLayout.ReplaceVarsInTags(speech[i], token => ReplaceValue(player, token));
                if (NpcAdvancedLayout.HasWidgets(speech[i]))
                    speech[i] = NpcAdvancedLayout.ReplaceWidgetVariables(speech[i], token => ReplaceValue(player, token));

                var parts = speech[i].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                
                if (parts.Length == 0) continue;

                foreach (var part in parts)
                {
                    speech[i] = speech[i].Replace(part, ReplaceValue(player, part));
                }
            }

            return LinkFormatter.ReplacePlaceholders(speech, (type, index) => EnsureLinkInfo(player, type, index)) ?? speech;
        }

        private static void EnsureLinkInfo(PlayerObject player, string linkType, int index)
        {
            if (player?.Connection == null) return;

            switch (linkType)
            {
                case "ITEM":
                    var itemInfo = Envir.GetItemInfo(index);
                    if (itemInfo != null)
                        player.Connection.CheckItemInfo(itemInfo);
                    break;
                case "MONSTER":
                    player.Connection.CheckMonsterInfo(index);
                    break;
                case "NPC":
                    player.Connection.CheckNPCInfo(index);
                    break;
            }
        }

        public string ReplaceValue(PlayerObject player, string param)
        {
            param = ReplaceClassicGomConst(param);
            param = ReplaceOppositeTokens(player, param); //<$C.USERNAME> <$CSTR(S1)> 当前对象的内容（claude/gom-cmd3-combat）。放最前面，玩家填的内容里写了也不会换
            param = ScriptUiRuntime.ReplaceFormValues(player,param);
            param = ReplaceEtBagLists(player, param);
            param = NPCScript.ReplaceFlowTokens(player, param);
            param = GomScriptValues.ReplaceTokens(player, param);
            param = player == null ? param : player.ReplaceNpcFormValues(param);
            param = CurrencySystem.ReplaceTokens(player, param);
            param = ScriptVars.ReplaceTokens(player, param); //<$STR(U1)> <$HUMAN(名字)> 触发参数（feature-script-vars）
            param = ScriptExternalData.ReplaceTokens(player, param);
            param = BossTimer.ReplaceTokens(param); //<$BOSSTIME(名字)> 等（claude/boss-timer）
            param = DungeonSystem.ReplaceTokens(player, param); //<$DUNGEONGRADE> 等（feature-dungeon）
            param = ItemBoxSystem.ReplaceTokens(player, param); //<$OKITEMNAME> <$ITEMADDVALUE(位置,属性)> 等（claude/item-attr）
            param = PlayerAttrSystem.ReplaceTokens(player, param); //<$STAT(属性)> <$BUFFTIME(编号)> 等（claude/player-attr-buff）
            param = BagSlotConfig.ReplaceTokens(player, param); //<$BAGSLOT(位置)> <$BAGSLOTCOUNT>（claude/bag-side-slots）
            param = ScriptLang.ReplaceTokens(param); //<$TIME(格式)>（claude/script-lang）
            param = GomAdminRates.ReplaceTokens(player, param); //<$KILLMONEXPRATE> <$POWERRATE> 等（claude/gom-admin-rates）
            param = ScriptTriggers.ReplaceGomArgs(player, param); //<$G_CurItemName> <$H.CurItemName> 等 GOM 写法参数（claude/gom-file-triggers）
            param = ReplaceOldGomValues(player, param); //<$DRESS> <$BW> <$OWNERGUILD> 等老 GOM 变量（claude/gom-triggers-values）
            param = ReplaceClassicGomTokens(player, param); //<$TAGMAPNAME1> <$BONUSPOINT> 等老 GOM 变量（claude/gom-cmd2-basic）

            if (!param.Contains("<$", StringComparison.Ordinal)) return param;
            // 一次只取一个原有占位符。返回值中的文本不再当作下一条指令。
            return RolePlaceholder.Replace(param, match => RoleValue(player, match));
        }

        private static readonly Regex RolePlaceholder = new(@"<\$([^<>]+)>");

        private static readonly Regex RoleVariable = new(@"(.*?)\(([A-Z][0-9])\)");
        private static readonly Regex RoleSingle = new(@"(.*?)\(((.*?))\)");
        private static readonly Regex RoleDouble = new(@"(.*?)\(((.*?),(.*?))\)");

        private string RoleValue(PlayerObject player, Match match)
        {
            ConquestObject Conquest;
            ConquestGuildArcherInfo Archer;
            ConquestGuildGateInfo Gate;
            ConquestGuildWallInfo Wall;
            ConquestGuildSiegeInfo Siege;

            string innerMatch = match.Groups[1].Captures[0].Value.ToUpper();

            bool withArguments = innerMatch.Contains('(');
            Match varMatch = withArguments ? RoleVariable.Match(innerMatch) : Match.Empty;
            Match oneValMatch = withArguments ? RoleSingle.Match(innerMatch) : Match.Empty;
            Match twoValMatch = withArguments ? RoleDouble.Match(innerMatch) : Match.Empty;

            if (varMatch.Success)
                innerMatch = innerMatch.Replace(varMatch.Groups[2].Captures[0].Value.ToUpper(), "");
            else if (twoValMatch.Success)
                innerMatch = innerMatch.Replace(twoValMatch.Groups[2].Captures[0].Value.ToUpper(), "");
            else if (oneValMatch.Success)
                innerMatch = innerMatch.Replace(oneValMatch.Groups[2].Captures[0].Value.ToUpper(), "");

            string newValue = string.Empty;

            switch (innerMatch)
            {
                case "EXTRAEQUIP()": //装备栏扩展（claude/extra-equip）：<$EXTRAEQUIP(斗笠)> 显示这个扩展位穿的装备名，没穿显示 无
                    {
                        UserItem extraItem = Server.MirEnvir.ExtraEquipConfig.GetItem(player, oneValMatch.Groups[2].Captures[0].Value);
                        newValue = extraItem == null ? "无" : extraItem.FriendlyName;
                    }
                    break;
                case "MONSTERCOUNT()":
                    Map map = Envir.GetMapByNameAndInstance(oneValMatch.Groups[2].Captures[0].Value.ToUpper());
                    newValue = map == null ? "N/A" : map.MonsterCount.ToString();
                    break;
                case "CONQUESTGUARD()":
                    var val1 = FindVariable(player, "%" + twoValMatch.Groups[3].Captures[0].Value.ToUpper());
                    var val2 = FindVariable(player, "%" + twoValMatch.Groups[4].Captures[0].Value.ToUpper());

                    int intVal1, intVal2;

                    if (int.TryParse(val1.Replace("%", ""), out intVal1) && int.TryParse(val2.Replace("%", ""), out intVal2))
                    {

                        Conquest = Envir.Conquests.FirstOrDefault(x => x.Info.Index == intVal1);
                        if (Conquest == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NotFound);

                        Archer = Conquest.ArcherList.FirstOrDefault(x => x.Index == intVal2);
                        if (Archer == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NotFound);

                        if (Archer.Info.Name == "" || Archer.Info.Name == null)
                            newValue = GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ConquestGuard);
                        else
                            newValue = Archer.Info.Name;

                        if (Archer.GetRepairCost() == 0)
                            newValue += GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.StillAlive);
                        else
                            newValue += GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.GoldCost), Archer.GetRepairCost().ToString("#,##0"));
                    }
                    break;
                case "CONQUESTGATE()":
                    val1 = FindVariable(player, "%" + twoValMatch.Groups[3].Captures[0].Value.ToUpper());
                    val2 = FindVariable(player, "%" + twoValMatch.Groups[4].Captures[0].Value.ToUpper());

                    if (int.TryParse(val1.Replace("%", ""), out intVal1) && int.TryParse(val2.Replace("%", ""), out intVal2))
                    {
                        Conquest = Envir.Conquests.FirstOrDefault(x => x.Info.Index == intVal1);
                        if (Conquest == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NotFound);

                        Gate = Conquest.GateList.FirstOrDefault(x => x.Index == intVal2);
                        if (Gate == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NotFound);

                        if (Gate.Info.Name == "" || Gate.Info.Name == null)
                            newValue = GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ConquestGate);
                        else
                            newValue = Gate.Info.Name;

                        if (!Gate.NeedsRepair)
                            newValue += GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoRepairRequired);
                        else
                            newValue += GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.GoldCost), Gate.GetRepairCost().ToString("#,##0"));
                    }
                    break;
                case "CONQUESTWALL()":
                    val1 = FindVariable(player, "%" + twoValMatch.Groups[3].Captures[0].Value.ToUpper());
                    val2 = FindVariable(player, "%" + twoValMatch.Groups[4].Captures[0].Value.ToUpper());

                    if (int.TryParse(val1.Replace("%", ""), out intVal1) && int.TryParse(val2.Replace("%", ""), out intVal2))
                    {
                        Conquest = Envir.Conquests.FirstOrDefault(x => x.Info.Index == intVal1);
                        if (Conquest == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NotFound);

                        Wall = Conquest.WallList.FirstOrDefault(x => x.Index == intVal2);
                        if (Wall == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NotFound);

                        if (Wall.Info.Name == "" || Wall.Info.Name == null)
                            newValue = GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ConquestWall);
                        else
                            newValue = Wall.Info.Name;

                        if (!Wall.NeedsRepair)
                            newValue += GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoRepairRequired);
                        else
                            newValue += GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.GoldCost), Wall.GetRepairCost().ToString("#,##0"));
                    }
                    break;
                case "CONQUESTSIEGE()":
                    val1 = FindVariable(player, "%" + twoValMatch.Groups[3].Captures[0].Value.ToUpper());
                    val2 = FindVariable(player, "%" + twoValMatch.Groups[4].Captures[0].Value.ToUpper());

                    if (int.TryParse(val1.Replace("%", ""), out intVal1) && int.TryParse(val2.Replace("%", ""), out intVal2))
                    {
                        Conquest = Envir.Conquests.FirstOrDefault(x => x.Info.Index == intVal1);
                        if (Conquest == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NotFound);

                        Siege = Conquest.SiegeList.FirstOrDefault(x => x.Index == intVal2);
                        if (Siege == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NotFound);

                        if (Siege.Info.Name == "" || Siege.Info.Name == null)
                            newValue = GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ConquestSiege);
                        else
                            newValue = Siege.Info.Name;

                        if (!Siege.NeedsRepair)
                            newValue += GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoRepairRequired);
                        else
                            newValue += GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.GoldCost), Siege.GetRepairCost().ToString("#,##0"));
                    }
                    break;
                case "CONQUESTOWNER()":
                    val1 = FindVariable(player, "%" + oneValMatch.Groups[2].Captures[0].Value.ToUpper());

                    if (!TryScriptCastleNumber(val1.Replace("%", ""), out Conquest)) return string.Empty;
                    if (Conquest.Guild == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoOwner);

                    newValue = Conquest.Guild.Name;
                    break;
                case "CONQUESTLEVEL()":
                    val1 = FindVariable(player, "%" + oneValMatch.Groups[2].Captures[0].Value.ToUpper());
                    newValue = TryScriptCastleNumber(val1.Replace("%", ""), out Conquest)
                        ? CastleLevel.Read(Conquest.Info.Index).ActiveLevel.ToString(CultureInfo.InvariantCulture) : "0";
                    break;
                case "CONQUESTGOLD()":
                    val1 = FindVariable(player, "%" + oneValMatch.Groups[2].Captures[0].Value.ToUpper());

                    if (!TryScriptCastleNumber(val1.Replace("%", ""), out Conquest)) return string.Empty;

                    newValue = Conquest.GuildInfo.GoldStorage.ToString();
                    break;
                case "CONQUESTRATE()":
                    val1 = FindVariable(player, "%" + oneValMatch.Groups[2].Captures[0].Value.ToUpper());

                    if (!TryScriptCastleNumber(val1.Replace("%", ""), out Conquest)) return string.Empty;

                    newValue = Conquest.GuildInfo.NPCRate.ToString() + "%";
                    break;
                case "CONQUESTSCHEDULE()":
                    val1 = FindVariable(player, "%" + oneValMatch.Groups[2].Captures[0].Value.ToUpper());

                    if (!TryScriptCastleNumber(val1.Replace("%", ""), out Conquest))
                        return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ConquestNotFound);
                    if (Conquest.GuildInfo.AttackerID == -1) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoWarScheduled);

                    if (Envir.Guilds.FirstOrDefault(x => x.Guildindex == Conquest.GuildInfo.AttackerID) == null)
                    {
                        newValue = GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoWarScheduled);
                    }
                    else
                    {
                        newValue = (Envir.Guilds.FirstOrDefault(x => x.Guildindex == Conquest.GuildInfo.AttackerID).Name);
                    }
                    break;
                case "OUTPUT()":
                    newValue = FindVariable(player, "%" + varMatch.Groups[2].Captures[0].Value.ToUpper());
                    break;
                case "NPCNAME":
                    for (int i = 0; i < player.CurrentMap.NPCs.Count; i++)
                    {
                        NPCObject ob = player.CurrentMap.NPCs[i];
                        if (ob.ObjectID != player.NPCObjectID) continue;
                        newValue = ob.Name.Replace("_", " ");
                    }
                    break;
                case "USERNAME":
                    newValue = player.Name;
                    break;
                case "REBIRTH":
                case "RELEVEL": //996/GOM 写法
                    newValue = player.RebirthLevel.ToString(CultureInfo.InvariantCulture);
                    break;
                case "TITLE":
                    return player.ExtraTitleName ?? string.Empty;
                case "LEVEL":
                    newValue = player.Level.ToString(CultureInfo.InvariantCulture);
                    break;
                case "COMBATPOWER": //战斗力（claude/combat-power）
                case "战斗力":
                    newValue = CombatPowerSystem.Get(player).ToString(CultureInfo.InvariantCulture);
                    break;
                case "HEROCOMBATPOWER":
                case "英雄战斗力":
                    newValue = (player.Hero == null ? 0 : CombatPowerSystem.Get(player.Hero)).ToString(CultureInfo.InvariantCulture);
                    break;
                case "CLASS":
                    newValue = player.Class.ToString();
                    break;
                case "MAP":
                    newValue = player.CurrentMap.Info.ScriptMirrorAlias ?? player.CurrentMap.Info.FileName;
                    break;
                case "X_COORD":
                    newValue = player.CurrentLocation.X.ToString();
                    break;
                case "Y_COORD":
                    newValue = player.CurrentLocation.Y.ToString();
                    break;
                case "HP":
                    newValue = player.HP.ToString(CultureInfo.InvariantCulture);
                    break;
                case "MAXHP":
                    newValue = player.Stats[Stat.HP].ToString(CultureInfo.InvariantCulture);
                    break;
                case "MP":
                    newValue = player.MP.ToString(CultureInfo.InvariantCulture);
                    break;
                case "MAXMP":
                    newValue = player.Stats[Stat.MP].ToString(CultureInfo.InvariantCulture);
                    break;
                case "GAMEGOLD":
                    newValue = player.Account.Gold.ToString(CultureInfo.InvariantCulture);
                    break;
                case "CREDIT":
                    newValue = player.Account.Credit.ToString(CultureInfo.InvariantCulture);
                    break;
                case "ARMOUR":
                    newValue = player.Info.Equipment[(int)EquipmentSlot.Armour] != null ?
                        player.Info.Equipment[(int)EquipmentSlot.Armour].FriendlyName : GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoArmour);
                    break;
                case "WEAPON":
                    newValue = player.Info.Equipment[(int)EquipmentSlot.Weapon] != null ?
                        player.Info.Equipment[(int)EquipmentSlot.Weapon].FriendlyName : GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoWeapon);
                    break;
                case "SWEAPON":
                    int fashionWeaponSlot = GomSlot(player, "18");
                    return fashionWeaponSlot >= 0 && player.Info.Equipment[fashionWeaponSlot]?.Info is { Type: ItemType.FashionWeapon } fashionWeapon
                        ? fashionWeapon.Name : string.Empty;
                case "RING_L":
                    newValue = player.Info.Equipment[(int)EquipmentSlot.RingL] != null ?
                        player.Info.Equipment[(int)EquipmentSlot.RingL].FriendlyName : GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoRing);
                    break;
                case "RING_R":
                    newValue = player.Info.Equipment[(int)EquipmentSlot.RingR] != null ?
                        player.Info.Equipment[(int)EquipmentSlot.RingR].FriendlyName : GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoRing);
                    break;
                case "BRACELET_L":
                    newValue = player.Info.Equipment[(int)EquipmentSlot.BraceletL] != null ?
                        player.Info.Equipment[(int)EquipmentSlot.BraceletL].FriendlyName : GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoBracelet);
                    break;
                case "BRACELET_R":
                    newValue = player.Info.Equipment[(int)EquipmentSlot.BraceletR] != null ?
                        player.Info.Equipment[(int)EquipmentSlot.BraceletR].FriendlyName : GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoBracelet);
                    break;
                case "NECKLACE":
                    newValue = player.Info.Equipment[(int)EquipmentSlot.Necklace] != null ?
                        player.Info.Equipment[(int)EquipmentSlot.Necklace].FriendlyName : GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoNecklace);
                    break;
                case "BELT":
                    newValue = player.Info.Equipment[(int)EquipmentSlot.Belt] != null ?
                        player.Info.Equipment[(int)EquipmentSlot.Belt].FriendlyName : GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoBelt);
                    break;
                case "BOOTS":
                    newValue = player.Info.Equipment[(int)EquipmentSlot.Boots] != null ?
                        player.Info.Equipment[(int)EquipmentSlot.Boots].FriendlyName : GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoBoots);
                    break;
                case "HELMET":
                    newValue = player.Info.Equipment[(int)EquipmentSlot.Helmet] != null ?
                        player.Info.Equipment[(int)EquipmentSlot.Helmet].FriendlyName : GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoHelmet);
                    break;
                case "AMULET":
                    newValue = player.Info.Equipment[(int)EquipmentSlot.Amulet] != null ?
                        player.Info.Equipment[(int)EquipmentSlot.Amulet].FriendlyName : GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoAmulet);
                    break;
                case "STONE":
                    newValue = player.Info.Equipment[(int)EquipmentSlot.Stone] != null ?
                        player.Info.Equipment[(int)EquipmentSlot.Stone].FriendlyName : GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoStone);
                    break;
                case "TORCH":
                    newValue = player.Info.Equipment[(int)EquipmentSlot.Torch] != null ?
                        player.Info.Equipment[(int)EquipmentSlot.Torch].FriendlyName : GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoTorch);
                    break;

                case "DATE":
                    newValue = Envir.Now.ToShortDateString();
                    break;
                case "MAPLIGHT":
                    newValue = Envir.Lights.ToString();
                    break;
                case "USERCOUNT":
                    newValue = Envir.PlayerCount.ToString(CultureInfo.InvariantCulture);
                    break;
                case "PKPOINT":
                    newValue = player.PKPoints.ToString();
                    break;
                case "PKSTATE": //红名PK规则：红名/灰名/黄名/白名
                    newValue = Server.MirEnvir.PKRules.StateName(Server.MirEnvir.PKRules.StateOf(player));
                    break;
                case "GUILDWARTIME":
                    newValue = Settings.Guild_WarTime.ToString();
                    break;
                case "GUILDWARFEE":
                    newValue = Settings.Guild_WarCost.ToString();
                    break;
                case "PARCELAMOUNT":
                    newValue = player.GetMailAwaitingCollectionAmount().ToString();
                    break;
                case "GUILDNAME":
                    if (player.MyGuild == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoGuild);
                    else
                        newValue = string.Format("{0} {1}",player.MyGuild.Name, GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.Guild));
                    break;
                case "ROLLRESULT":
                    newValue = player.NPCData.TryGetValue("NPCRollResult", out object _rollResult) ? _rollResult.ToString() : GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NotRolled);
                    break;
                case "MOUNTLOYALTY":
                    if (!player.Mount.HasMount)
                    {
                        newValue = GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoMount);
                    }
                    else
                    {
                        newValue = $"{player.Info.Equipment[(int)EquipmentSlot.Mount].CurrentDura} ({player.Info.Equipment[(int)EquipmentSlot.Mount].MaxDura})";
                    }
                    break;
                case "MOUNT":
                    if (player.Mount.HasMount)
                    {
                        newValue = player.Info.Equipment[(int)EquipmentSlot.Mount].FriendlyName;
                    }
                    else
                    {
                        newValue = GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoMount);
                    }
                    break;
                default:
                    newValue = string.Empty;
                    break;

                case "GUILDEXTENDFEE":
                    if (player.MyGuild != null && player.MyGuild.HasGT)
                    {
                        newValue = GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ExpireOnExtendFee), player.MyGuild.GTRent.ToString(), Settings.ExtendGT.ToString())

;
                    }
                    else
                    {
                        newValue = GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.None);
                    }
                    break;

                case "GUILDRENTFEE":
                    newValue = Settings.BuyGTGold.ToString();
                    break;

                case "GUILDGTRENTALDAYSLEFT":
                    if (player.MyGuild == null)
                    {
                        newValue = "0";
                        break;
                    }
                    newValue = (player.MyGuild.GTRent - Envir.Now).Days.ToString();
                    break;
                case "AGITGUILDNAME":
                    if (player.MyGuild == null)
                    {
                        newValue = GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.UpperNoGuild);
                        break;
                    }
                    newValue = (player.MyGuild.Name);
                    break;
            }
            return string.IsNullOrEmpty(newValue) ? match.Value : newValue;
        }

        public string ReplaceValue(MonsterObject Monster, string param)
        {
            param = ScriptVars.ReplaceTokens(null, param); //<$STR(G1)> <$GLOBAL(名字)>（feature-script-vars）
            param = ScriptLang.ReplaceTokens(param); //<$TIME(格式)>（claude/script-lang）
            param = BossTimer.ReplaceTokens(param); //<$BOSSTIME(名字)> 等（claude/boss-timer）

            var regex = new Regex(@"\<\$(.*)\>");
            var varRegex = new Regex(@"(.*?)\(([A-Z][0-9])\)");

            var match = regex.Match(param);

            if (!match.Success) return param;

            string innerMatch = match.Groups[1].Captures[0].Value.ToUpper();

            Match varMatch = varRegex.Match(innerMatch);

            if (varRegex.Match(innerMatch).Success)
                innerMatch = innerMatch.Replace(varMatch.Groups[2].Captures[0].Value.ToUpper(), "");

            string newValue = string.Empty;

            switch (innerMatch)
            {
                case "OUTPUT()":
                    newValue = FindVariable(Monster, "%" + varMatch.Groups[2].Captures[0].Value.ToUpper());
                    break;
                case "USERNAME":
                    newValue = Monster.Name;
                    break;
                case "LEVEL":
                    newValue = Monster.Level.ToString(CultureInfo.InvariantCulture);
                    break;
                case "MAP":
                    newValue = Monster.CurrentMap.Info.ScriptMirrorAlias ?? Monster.CurrentMap.Info.FileName;
                    break;
                case "X_COORD":
                    newValue = Monster.CurrentLocation.X.ToString();
                    break;
                case "Y_COORD":
                    newValue = Monster.CurrentLocation.Y.ToString();
                    break;
                case "HP":
                    newValue = Monster.HP.ToString(CultureInfo.InvariantCulture);
                    break;
                case "MAXHP":
                    newValue = Monster.Stats[Stat.HP].ToString(CultureInfo.InvariantCulture);
                    break;
                case "DATE":
                    newValue = Envir.Now.ToShortDateString();
                    break;
                case "MAPLIGHT":
                    newValue = Envir.Lights.ToString();
                    break;
                case "USERCOUNT":
                    newValue = Envir.PlayerCount.ToString(CultureInfo.InvariantCulture);
                    break;
                case "GUILDWARTIME":
                    newValue = Settings.Guild_WarTime.ToString();
                    break;
                case "GUILDWARFEE":
                    newValue = Settings.Guild_WarCost.ToString();
                    break;
                default:
                    newValue = string.Empty;
                    break;
            }

            if (string.IsNullOrEmpty(newValue)) return param;

            return param.Replace(match.Value, newValue);
        }

        public bool Check()
        {
            var failed = false;
            int gomPassed = 0; //#OR / #IF(n) 已满足几条（claude/gom-check-flow）

            for (int i = 0; i < CheckList.Count; i++)
            {
                NPCChecks check = CheckList[i];
                using var scriptLocation = check.Source.Enter();
                ScriptRun.Step();
                failed = false; //每条判断重新算（#OR 时上一条的结果不能带下来；原版写法这里本来就是 false）
                if (check.Type == CheckType.ClassicGom) failed = !check.Not; //没有玩家，写不写 NOT 都不成立（claude/gom-cmd2-basic）
                List<string> param = WorldParams(check.Params);
                using var filled = new ScriptVars.FilledScope(check.Params, param);

                uint tempUint;
                int tempInt;
                int tempInt2;
                Map map;
                switch (check.Type)
                {
                    case CheckType.ScriptVar: //持久变量，只有全局变量有意义（feature-script-vars）
                        failed = !ScriptVars.Check(null, param, Key);
                        break;
                    case CheckType.ScriptLang: //脚本语言补强（claude/script-lang）
                        failed = !RunScriptLangCheck(null, param);
                        break;
                    case CheckType.CustomCurrency:
                    case CheckType.OldGom:
                    case CheckType.GomPlayer:
                    case CheckType.GomCheck: //人物判断只对玩家有意义（claude/gom-check-flow）
                        failed = true;
                        break;
                    case CheckType.VarsFetch: //取数到变量（claude/gom-vars-fetch）
                        failed = !RunVarsFetchCheck(null, param);
                        break;
                    case CheckType.ClassicGomWorld:
                        failed = !RunClassicGomCheck(null, check, param);
                        break;
                    case CheckType.GomMapMonster:
                        failed = !RunMapMonsterCheck(null, param);
                        break;
                    case CheckType.GomGuildCastle:
                        failed = !RunGuildCastleCheck(null, param);
                        break;
                    case CheckType.GomSlaveRest:
                        failed = !RunSlaveRestCheck(null, param);
                        break;
                    case CheckType.GomFlowFiles:
                        failed = !RunFlowFileCheck(null, param);
                        break;
                    case CheckType.GomHero:
                        failed = !CheckHeroScript(null, param);
                        break;
                    case CheckType.GomFile: //文本读写和名单（claude/gom-file-triggers）
                        failed = !RunGomFileCheck(null, param);
                        break;
                    case CheckType.BossTimer: //BOSS 刷新倒计时（claude/boss-timer）
                        failed = !BossTimer.Check(param);
                        break;
                    case CheckType.CheckDay:
                        var day = Envir.Now.DayOfWeek.ToString().ToUpper();
                        var dayToCheck = param[0].ToUpper();

                        failed = day != dayToCheck;
                        break;

                    case CheckType.CheckHour:
                        if (!uint.TryParse(param[0], out tempUint))
                        {
                            ScriptPoint.Reject("后面的值写得不对，这一条按不成立算");
                            failed = true;
                            break;
                        }

                        var hour = Envir.Now.Hour;
                        var hourToCheck = tempUint;

                        failed = !Compare(param[1], (uint)hour, hourToCheck);
                        break;

                    case CheckType.CheckMinute:
                        if (!uint.TryParse(param[0], out tempUint))
                        {
                            ScriptPoint.Reject("后面的值写得不对，这一条按不成立算");
                            failed = true;
                            break;
                        }

                        var minute = Envir.Now.Minute;
                        var minuteToCheck = tempUint;

                        failed = !Compare(param[1], (uint)minute, minuteToCheck);
                        break;
                    case CheckType.CheckMapLight:
                        var globalLight = Envir.Lights.ToString().ToUpperInvariant();
                        var checkValue = param.Count > 0 ? param[0]?.Trim().ToUpperInvariant() : string.Empty;
                        failed = string.IsNullOrEmpty(checkValue) || globalLight != checkValue;
                        break;

                    case CheckType.CheckHum:
                        if (!int.TryParse(param[1], out tempInt) || !int.TryParse(param[3], out tempInt2))
                        {
                            ScriptPoint.Reject("后面的值写得不对，这一条按不成立算");
                            failed = true;
                            break;
                        }

                        map = Envir.GetMapByNameAndInstance(param[2], tempInt2);
                        if (map == null)
                        {
                            failed = true;
                            break;
                        }

                        failed = !Compare(param[0], map.Players.Count(), tempInt);

                        break;

                    case CheckType.CheckMon:
                        if (!int.TryParse(param[1], out tempInt) || !int.TryParse(param[3], out tempInt2))
                        {
                            ScriptPoint.Reject("后面的值写得不对，这一条按不成立算");
                            failed = true;
                            break;
                        }

                        map = Envir.GetMapByNameAndInstance(param[2], tempInt2);
                        if (map == null)
                        {
                            failed = true;
                            break;
                        }

                        failed = !Compare(param[0], map.MonsterCount, tempInt);

                        break;

                    case CheckType.CheckExactMon:
                        if (Envir.GetMonsterInfo(param[0]) == null)
                        {
                            failed = true;
                            break;
                        }

                        if (!int.TryParse(param[2], out tempInt) || !int.TryParse(param[4], out tempInt2))
                        {
                            ScriptPoint.Reject("后面的值写得不对，这一条按不成立算");
                            failed = true;
                            break;
                        }

                        map = Envir.GetMapByNameAndInstance(param[3], tempInt2);
                        if (map == null)
                        {
                            failed = true;
                            break;
                        }

                        failed = (!Compare(param[1], Envir.Objects.Count((
                            d => d.CurrentMap == map &&
                                d.Race == ObjectType.Monster &&
                                string.Equals(d.Name.Replace(" ", ""), param[0], StringComparison.OrdinalIgnoreCase) &&
                                !d.Dead)), tempInt));

                        break;

                    case CheckType.Random:
                        if (!int.TryParse(param[0], out tempInt))
                        {
                            ScriptPoint.Reject("后面的值写得不对，这一条按不成立算");
                            failed = true;
                            break;
                        }

                        failed = !DrawOne(tempInt);
                        break;
                    case CheckType.CheckCalc:
                        failed = !CheckCalculation(param);
                        break;
                    case CheckType.CheckConquest:
                        failed = check.Malformed || !TryScriptCastleNumber(param[0], out var peaceCastle) || peaceCastle.WarIsOn;
                        break;
                    case CheckType.CheckTimer:
                        failed = !CheckTimerLeft(null, param);
                        break;
                    default:
                        if (!check.Malformed) ScriptPoint.Reject("这里没有玩家，看不了这一条，按不成立算");
                        break;
                }

                if (check.Malformed || ScriptPoint.Rejected) failed = true;
                else if (check.Not) failed = !failed; //NOT 取反（claude/gom-check-flow）
                if (CheckNeed > 0) //#OR / #IF(n)：满足够数就成立（claude/gom-check-flow）
                {
                    if (!failed && ++gomPassed >= CheckNeed)
                    {
                        Success();
                        return true;
                    }
                    continue;
                }

                if (!failed) continue;

                Failed();
                return false;
            }

            if (CheckNeed > 0 && CheckList.Count > 0) //#OR / #IF(n) 没满足够数（claude/gom-check-flow）
            {
                Failed();
                return false;
            }

            Success();
            return true;

        }
        public bool Check(MonsterObject monster)
        {
            var failed = false;
            int gomPassed = 0; //#OR / #IF(n) 已满足几条（claude/gom-check-flow）

            for (int i = 0; i < CheckList.Count; i++)
            {
                NPCChecks check = CheckList[i];
                using var scriptLocation = check.Source.Enter();
                ScriptRun.Step();
                failed = false; //每条判断重新算（#OR 时上一条的结果不能带下来；原版写法这里本来就是 false）
                if (check.Type == CheckType.ClassicGom) failed = !check.Not; //没有玩家，写不写 NOT 都不成立（claude/gom-cmd2-basic）
                List<string> param = check.Params.Select(t => FindVariable(monster, t)).ToList();

                for (int j = 0; j < param.Count; j++)
                {
                    var parts = param[j].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

                    if (parts.Length == 0) continue;

                    foreach (var part in parts)
                    {
                        param[j] = param[j].Replace(part, ReplaceValue(monster, part));
                    }
                }

                uint tempUint;
                int tempInt;
                int tempInt2;
                Map map;

                switch (check.Type)
                {
                    case CheckType.ScriptVar: //持久变量，只有全局变量有意义（feature-script-vars）
                        failed = !ScriptVars.Check(null, param, Key);
                        break;
                    case CheckType.ScriptLang: //脚本语言补强（claude/script-lang）
                        failed = !RunScriptLangCheck(null, param);
                        break;
                    case CheckType.CustomCurrency:
                    case CheckType.OldGom:
                    case CheckType.GomPlayer:
                    case CheckType.GomCheck: //人物判断只对玩家有意义（claude/gom-check-flow）
                        failed = true;
                        break;
                    case CheckType.VarsFetch: //取数到变量（claude/gom-vars-fetch）
                        failed = !RunVarsFetchCheck(null, param);
                        break;
                    case CheckType.ClassicGomWorld:
                        failed = !RunClassicGomCheck(null, check, param);
                        break;
                    case CheckType.GomMapMonster:
                        failed = !RunMapMonsterCheck(null, param);
                        break;
                    case CheckType.GomGuildCastle:
                        failed = !RunGuildCastleCheck(null, param);
                        break;
                    case CheckType.GomSlaveRest:
                        failed = !RunSlaveRestCheck(null, param);
                        break;
                    case CheckType.GomFlowFiles:
                        failed = !RunFlowFileCheck(null, param);
                        break;
                    case CheckType.GomHero:
                        failed = !CheckHeroScript(null, param);
                        break;
                    case CheckType.GomFile: //文本读写和名单（claude/gom-file-triggers）
                        failed = !RunGomFileCheck(null, param);
                        break;
                    case CheckType.BossTimer: //BOSS 刷新倒计时（claude/boss-timer）
                        failed = !BossTimer.Check(param);
                        break;
                    case CheckType.Level:
                        {
                            if (!ushort.TryParse(param[1], out ushort level))
                            {
                                ScriptPoint.Reject("后面的值写得不对，这一条按不成立算");
                                failed = true;
                                break;
                            }

                            try
                            {
                                failed = !Compare(param[0], monster.Level, level);
                            }
                            catch (ArgumentException)
                            {
                                MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.IncorrectOperatorPage), param[0], Key));
                                return true;
                            }
                        }
                        break;
                    case CheckType.CheckDay:
                        var day = Envir.Now.DayOfWeek.ToString().ToUpper();
                        var dayToCheck = param[0].ToUpper();

                        failed = day != dayToCheck;
                        break;

                    case CheckType.CheckHour:
                        if (!uint.TryParse(param[0], out tempUint))
                        {
                            ScriptPoint.Reject("后面的值写得不对，这一条按不成立算");
                            failed = true;
                            break;
                        }

                        var hour = Envir.Now.Hour;
                        var hourToCheck = tempUint;

                        failed = !Compare(param[1], (uint)hour, hourToCheck);
                        break;

                    case CheckType.CheckMinute:
                        if (!uint.TryParse(param[0], out tempUint))
                        {
                            ScriptPoint.Reject("后面的值写得不对，这一条按不成立算");
                            failed = true;
                            break;
                        }

                        var minute = Envir.Now.Minute;
                        var minuteToCheck = tempUint;

                        failed = !Compare(param[1], (uint)minute, minuteToCheck);
                        break;

                    case CheckType.CheckRange:
                        int x, y, range;
                        if (!int.TryParse(param[0], out x) || !int.TryParse(param[1], out y) || !int.TryParse(param[2], out range))
                        {
                            ScriptPoint.Reject("后面的值写得不对，这一条按不成立算");
                            failed = true;
                            break;
                        }

                        var target = new Point { X = x, Y = y };

                        failed = !Functions.InRange(monster.CurrentLocation, target, range);
                        break;

                    case CheckType.CheckMap:
                        map = Envir.GetMapByNameAndInstance(param[0]);

                        failed = monster.CurrentMap != map;
                        break;
                    case CheckType.CheckMapLight:
                        var monsterLight = Envir.Lights.ToString().ToUpperInvariant();
                        var monsterCheck = param.Count > 0 ? param[0]?.Trim().ToUpperInvariant() : string.Empty;
                        failed = string.IsNullOrEmpty(monsterCheck) || monsterLight != monsterCheck;
                        break;
                    case CheckType.CheckHum:
                        if (!int.TryParse(param[1], out tempInt) || !int.TryParse(param[3], out tempInt2))
                        {
                            ScriptPoint.Reject("后面的值写得不对，这一条按不成立算");
                            failed = true;
                            break;
                        }

                        map = Envir.GetMapByNameAndInstance(param[2], tempInt2);
                        if (map == null)
                        {
                            failed = true;
                            break;
                        }

                        failed = !Compare(param[0], map.Players.Count(), tempInt);

                        break;

                    case CheckType.CheckMon:
                        if (!int.TryParse(param[1], out tempInt) || !int.TryParse(param[3], out tempInt2))
                        {
                            ScriptPoint.Reject("后面的值写得不对，这一条按不成立算");
                            failed = true;
                            break;
                        }

                        map = Envir.GetMapByNameAndInstance(param[2], tempInt2);
                        if (map == null)
                        {
                            failed = true;
                            break;
                        }

                        failed = !Compare(param[0], map.MonsterCount, tempInt);

                        break;

                    case CheckType.CheckExactMon:
                        if (Envir.GetMonsterInfo(param[0]) == null)
                        {
                            failed = true;
                            break;
                        }

                        if (!int.TryParse(param[2], out tempInt) || !int.TryParse(param[4], out tempInt2))
                        {
                            ScriptPoint.Reject("后面的值写得不对，这一条按不成立算");
                            failed = true;
                            break;
                        }

                        map = Envir.GetMapByNameAndInstance(param[3], tempInt2);
                        if (map == null)
                        {
                            failed = true;
                            break;
                        }

                        failed = (!Compare(param[1], Envir.Objects.Count((
                            d => d.CurrentMap == map &&
                                d.Race == ObjectType.Monster &&
                                string.Equals(d.Name.Replace(" ", ""), param[0], StringComparison.OrdinalIgnoreCase) &&
                                !d.Dead)), tempInt));

                        break;

                    case CheckType.Random:
                        if (!int.TryParse(param[0], out tempInt))
                        {
                            ScriptPoint.Reject("后面的值写得不对，这一条按不成立算");
                            failed = true;
                            break;
                        }

                        failed = !DrawOne(tempInt);
                        break;
                    case CheckType.CheckCalc:
                        failed = !CheckCalculation(param);
                        break;
                    case CheckType.CheckConquest:
                        failed = check.Malformed || !TryScriptCastleNumber(param[0], out var peaceCastle) || peaceCastle.WarIsOn;
                        break;
                    case CheckType.CheckTimer:
                        failed = !CheckTimerLeft(null, param);
                        break;
                    default:
                        if (!check.Malformed) ScriptPoint.Reject("这里没有玩家，看不了这一条，按不成立算");
                        break;
                }

                if (check.Malformed || ScriptPoint.Rejected) failed = true;
                else if (check.Not) failed = !failed; //NOT 取反（claude/gom-check-flow）
                if (CheckNeed > 0) //#OR / #IF(n)：满足够数就成立（claude/gom-check-flow）
                {
                    if (!failed && ++gomPassed >= CheckNeed)
                    {
                        Success(monster);
                        return true;
                    }
                    continue;
                }

                if (!failed) continue;

                Failed(monster);
                return false;
            }

            if (CheckNeed > 0 && CheckList.Count > 0) //#OR / #IF(n) 没满足够数（claude/gom-check-flow）
            {
                Failed(monster);
                return false;
            }

            Success(monster);
            return true;

        }
        public bool Check(PlayerObject player) => Check(player, out _);

        internal bool Check(PlayerObject player, out bool costFailed)
        {
            costFailed = false;
            var failed = false;
            int gomPassed = 0; //#OR / #IF(n) 已满足几条（claude/gom-check-flow）

            for (int i = 0; i < CheckList.Count; i++)
            {
                NPCChecks check = CheckList[i];
                using var scriptLocation = check.Source.Enter();
                ScriptRun.Step();
                failed = false; //每条判断重新算（#OR 时上一条的结果不能带下来；原版写法这里本来就是 false）
                List<string> param = check.Params.Select(t => FindVariable(player, t)).ToList();

                for (int j = 0; j < param.Count; j++)
                {
                    var parts = param[j].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

                    if (parts.Length == 0) continue;

                    foreach (var part in parts)
                    {
                        param[j] = param[j].Replace(part, ReplaceValue(player, part));
                    }
                }

                using var filled = new ScriptVars.FilledScope(check.Params, param);
                uint tempUint;
                int tempInt;
                int tempInt2;

                switch (check.Type)
                {
                    case CheckType.ItemInstanceDetails:
                        failed = !CheckInstanceItem(player, param);
                        break;
                    case CheckType.Nation:
                        failed = !CheckNation(player, param);
                        break;
                    case CheckType.ScriptMail:
                        failed = !CheckUnreadMail(player, param);
                        break;
                    case CheckType.ScriptVar: //持久变量（feature-script-vars）
                        failed = !ScriptVars.Check(player, param, Key);
                        break;
                    case CheckType.ScriptLang: //脚本语言补强（claude/script-lang）
                        failed = !RunScriptLangCheck(player, param);
                        break;
                    case CheckType.GomCheck: //新 GOM 写法的人物判断（claude/gom-check-flow）
                        failed = !RunGomCheck(player, param);
                        break;
                    case CheckType.GomPlayer:
                        failed = !RunGomPlayerCheck(player, param);
                        break;
                    case CheckType.OldGom: //老 GOM 命令（claude/gom-old-commands）
                        failed = !RunOldGomCheck(player, param, check.Params);
                        break;
                    case CheckType.VarsFetch: //取数到变量、在线判断（claude/gom-vars-fetch）
                        failed = !RunVarsFetchCheck(player, param);
                        break;
                    case CheckType.ClassicGom:
                    case CheckType.ClassicGomWorld:
                        failed = !RunClassicGomCheck(player, check, param);
                        break;
                    case CheckType.GomMapMonster:
                        failed = !RunMapMonsterCheck(player, param);
                        break;
                    case CheckType.GomGuildCastle:
                        failed = !RunGuildCastleCheck(player, param);
                        break;
                    case CheckType.GomSlaveRest:
                        failed = !RunSlaveRestCheck(player, param);
                        break;
                    case CheckType.GomFlowFiles:
                        failed = !RunFlowFileCheck(player, param);
                        break;
                    case CheckType.GomHero:
                        failed = !CheckHeroScript(player, param);
                        break;
                    case CheckType.GomFile: //文本读写和名单（claude/gom-file-triggers）
                        failed = !RunGomFileCheck(player, param);
                        break;
                    case CheckType.BossTimer: //BOSS 刷新倒计时（claude/boss-timer）
                        failed = !BossTimer.Check(param);
                        break;
                    case CheckType.CombatPower: //战斗力（claude/combat-power）
                        try
                        {
                            failed = !CheckCombatPower(player, param);
                        }
                        catch (ArgumentException)
                        {
                            MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.IncorrectOperatorPage), param[1], Key));
                            return true;
                        }
                        break;
                    case CheckType.NewStat: //新属性（claude/new-stats）
                        failed = !RunNewStatCheck(player, param);
                        break;
                    case CheckType.Dungeon: //副本计时结算（feature-dungeon）
                        failed = !DungeonSystem.Check(player, param);
                        break;
                    case CheckType.CustomTooltipValue:
                        if (check.Malformed || CheckCustomTooltipValue(player, param) is not bool matches)
                        {
                            costFailed = true;
                            return false;
                        }
                        failed = !matches;
                        break;
                    case CheckType.ItemBox: //物品附加属性 + 物品框（claude/item-attr）
                        failed = !RunItemBoxCheck(player, param);
                        break;
                    case CheckType.PlayerAttr: //人物属性和自定义BUFF（claude/player-attr-buff）
                        failed = !RunPlayerAttrCheck(player, param);
                        break;
                    case CheckType.Intercept: //拦截触发点（claude/script-triggers）
                        failed = !RunInterceptCheck(player, param);
                        break;
                    case CheckType.MainButton: //主界面常驻按钮（claude/main-buttons）
                        failed = !MainButtons.IsVisible(player, param[0]);
                        break;
                    case CheckType.BagSlot: //背包侧边专属格（claude/bag-side-slots）
                        failed = !RunBagSlotCheck(player, param);
                        break;
                    case CheckType.CheckRebirth:
                        {
                            if (!int.TryParse(param[1], out int reb))
                            {
                                ScriptPoint.Reject("后面的值写得不对，这一条按不成立算");
                                failed = true;
                                break;
                            }
                            try
                            {
                                failed = !Compare(param[0], player.RebirthLevel, reb);
                            }
                            catch (ArgumentException)
                            {
                                MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.IncorrectOperatorPage), param[0], Key));
                                return true;
                            }
                        }
                        break;
                    case CheckType.CanRebirth:
                        failed = !player.CanRebirth();
                        break;
                    case CheckType.CheckExtraLook:
                        failed = !(byte.TryParse(param[0], out byte lookKind) && player.HasLook(lookKind, PlayerObject.ResolveLook(lookKind, param[1])));
                        break;
                    case CheckType.CheckStrengthen:
                        {
                            //没穿装备算 -1，所以 "CHECKSTRENGTHEN 武器 > 5" 没穿武器时不成立
                            if (!int.TryParse(param[2], out int strLevel))
                            {
                                ScriptPoint.Reject("后面的值写得不对，这一条按不成立算");
                                failed = true;
                                break;
                            }
                            try
                            {
                                failed = !Compare(param[1], Server.MirEnvir.StrengthenSystem.GetEquippedLevel(player, param[0]), strLevel);
                            }
                            catch (ArgumentException)
                            {
                                MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.IncorrectOperatorPage), param[1], Key));
                                return true;
                            }
                        }
                        break;
                    case CheckType.CheckExtraEquip: //装备栏扩展（claude/extra-equip）
                        {
                            UserItem extraItem = Server.MirEnvir.ExtraEquipConfig.GetItem(player, param[0]);
                            if (string.IsNullOrWhiteSpace(param[1]))
                                failed = extraItem == null;
                            else
                                failed = !Server.MirEnvir.ExtraEquipConfig.NameMatches(extraItem, param[1]);
                        }
                        break;
                    case CheckType.CheckExtraEquipCount: //装备栏扩展（claude/extra-equip）
                        {
                            if (!int.TryParse(param[1], out int extraCount))
                            {
                                ScriptPoint.Reject("后面的值写得不对，这一条按不成立算");
                                failed = true;
                                break;
                            }
                            try
                            {
                                failed = !Compare(param[0], Server.MirEnvir.ExtraEquipConfig.CountWorn(player), extraCount);
                            }
                            catch (ArgumentException)
                            {
                                MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.IncorrectOperatorPage), param[0], Key));
                                return true;
                            }
                        }
                        break;

                    case CheckType.CheckPkState: //红名PK规则
                        {
                            string wantState = Server.MirEnvir.PKRules.NormalizeState(param[0]);
                            if (wantState.Length == 0)
                            {
                                MessageQueue.Enqueue(string.Format("NPC 脚本 CHECKPKSTATE：状态 {0} 写错了（可写 RED/YELLOW/BROWN/WHITE 或 红名/黄名/灰名/白名），页面 {1}", param[0], Key));
                                failed = true;
                                break;
                            }
                            failed = Server.MirEnvir.PKRules.StateOf(player) != wantState;
                        }
                        break;

                    case CheckType.Level:
                        {
                            if (!ushort.TryParse(param[1], out ushort level))
                            {
                                ScriptPoint.Reject("后面的值写得不对，这一条按不成立算");
                                failed = true;
                                break;
                            }

                            try
                            {
                                failed = !Compare(param[0], player.Level, level);
                            }
                            catch (ArgumentException)
                            {
                                MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.IncorrectOperatorPage), param[0], Key));
                                return true;
                            }
                        }
                        break;

                    case CheckType.CustomCurrency:
                        failed = !CompareCurrency(player, param);
                        break;

                    case CheckType.CheckGold:
                        if (!uint.TryParse(param[1], out tempUint))
                        {
                            ScriptPoint.Reject("后面的值写得不对，这一条按不成立算");
                            failed = true;
                            break;
                        }

                        try
                        {
                            failed = !Compare(param[0], player.Account.Gold, tempUint);
                        }
                        catch (ArgumentException)
                        {
                            MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.IncorrectOperatorPage), param[0], Key));
                            return true;
                        }
                        break;
                    case CheckType.CheckGuildGold:
                        if (check.Malformed)
                        {
                            failed = true;
                            break;
                        }
                        if (!uint.TryParse(param[1], out tempUint))
                        {
                            ScriptPoint.Reject("行会金币须为 0 至 4294967295 的整数");
                            failed = true;
                            break;
                        }
                        try
                        {
                            bool enough = Compare(param[0], player.MyGuild?.Gold ?? 0u, tempUint);
                            failed = player.MyGuild == null || !enough;
                        }
                        catch (ArgumentException)
                        {
                            ScriptPoint.Reject("行会金币比较符无效");
                            failed = true;
                        }
                        break;
                    case CheckType.CheckCredit:
                        if (!uint.TryParse(param[1], out tempUint))
                        {
                            ScriptPoint.Reject("后面的值写得不对，这一条按不成立算");
                            failed = true;
                            break;
                        }

                        try
                        {
                            failed = !Compare(param[0], player.Account.Credit, tempUint);
                        }
                        catch (ArgumentException)
                        {
                            MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.IncorrectOperatorPage), param[0], Key));
                            return true;
                        }
                        break;

                    case CheckType.CheckItem:
                        if (check.Malformed || !TryItemAmount(param, out ushort count, out ushort dura))
                        {
                            failed = true;
                            break;
                        }

                        var info = FindGomItemInfo(param[0]);
                        if (info == null)
                        {
                            failed = true;
                            break;
                        }

                        failed = player.MaterialCount(info, minimumDura: dura * 1000) < count;
                        break;

                    case CheckType.CheckGender:
                        MirGender gender;

                        if (!MirGender.TryParse(param[0], false, out gender))
                        {
                            ScriptPoint.Reject("后面的值写得不对，这一条按不成立算");
                            failed = true;
                            break;
                        }

                        failed = player.Gender != gender;
                        break;

                    case CheckType.CheckClass:
                        MirClass mirClass;

                        if (!MirClass.TryParse(param[0], true, out mirClass))
                        {
                            ScriptPoint.Reject("后面的值写得不对，这一条按不成立算");
                            failed = true;
                            break;
                        }

                        failed = player.Class != mirClass;
                        break;

                    case CheckType.CheckDay:
                        var day = Envir.Now.DayOfWeek.ToString().ToUpper();
                        var dayToCheck = param[0].ToUpper();

                        failed = day != dayToCheck;
                        break;

                    case CheckType.CheckHour:
                        if (!uint.TryParse(param[0], out tempUint))
                        {
                            ScriptPoint.Reject("后面的值写得不对，这一条按不成立算");
                            failed = true;
                            break;
                        }

                        var hour = Envir.Now.Hour;
                        var hourToCheck = tempUint;

                        failed = !Compare(param[1], (uint)hour, hourToCheck);
                        break;

                    case CheckType.CheckMinute:
                        if (!uint.TryParse(param[0], out tempUint))
                        {
                            ScriptPoint.Reject("后面的值写得不对，这一条按不成立算");
                            failed = true;
                            break;
                        }

                        var minute = Envir.Now.Minute;
                        var minuteToCheck = tempUint;

                        failed = !Compare(param[1], (uint)minute, minuteToCheck);
                        break;

                    case CheckType.CheckNameList:
                        if (!File.Exists(param[0]))
                        {
                            failed = true;
                            break;
                        }

                        failed = !InNameList(param[0], player.Name);
                        break;

                    case CheckType.CheckGuildNameList:
                        if (!File.Exists(param[0]))
                        {
                            failed = true;
                            break;
                        }

                        failed = player.MyGuild == null || !InNameList(param[0], player.MyGuild.Name);
                        break;

                    case CheckType.IsAdmin:
                        failed = !player.IsGM;
                        break;

                    case CheckType.CheckPkPoint:
                        if (!int.TryParse(param[1], out tempInt))
                        {
                            ScriptPoint.Reject("后面的值写得不对，这一条按不成立算");
                            failed = true;
                            break;
                        }

                        try
                        {
                            failed = !Compare(param[0], player.PKPoints, tempInt);
                        }
                        catch (ArgumentException)
                        {
                            MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.IncorrectOperatorPage), param[0], Key));
                            return true;
                        }
                        break;

                    case CheckType.CheckRange:
                        int x, y, range;
                        if (!int.TryParse(param[0], out x) || !int.TryParse(param[1], out y) || !int.TryParse(param[2], out range))
                        {
                            ScriptPoint.Reject("后面的值写得不对，这一条按不成立算");
                            failed = true;
                            break;
                        }

                        var target = new Point { X = x, Y = y };

                        failed = !Functions.InRange(player.CurrentLocation, target, range);
                        break;

                    case CheckType.CheckMap:
                        Map map = Envir.GetMapByNameAndInstance(param[0]);

                        failed = player.CurrentMap != map;
                        break;
                    case CheckType.CheckMapLight:
                        var playerLight = Envir.Lights.ToString().ToUpperInvariant();
                        var playerCheck = param.Count > 0 ? param[0]?.Trim().ToUpperInvariant() : string.Empty;
                        failed = string.IsNullOrEmpty(playerCheck) || playerLight != playerCheck;
                        break;

                    case CheckType.Check:
                        uint onCheck;

                        if (!uint.TryParse(param[0], out tempUint) || !uint.TryParse(param[1], out onCheck) || tempUint >= Globals.FlagIndexCount)
                        {
                            ScriptPoint.Reject("后面的值写得不对，这一条按不成立算");
                            failed = true;
                            break;
                        }

                        bool tempBool = Convert.ToBoolean(onCheck);

                        bool flag = player.Info.Flags[tempUint];

                        failed = flag != tempBool;
                        break;

                    case CheckType.CheckHum:
                        if (!int.TryParse(param[1], out tempInt) || !int.TryParse(param[3], out tempInt2))
                        {
                            ScriptPoint.Reject("后面的值写得不对，这一条按不成立算");
                            failed = true;
                            break;
                        }

                        map = Envir.GetMapByNameAndInstance(param[2], tempInt2);
                        if (map == null)
                        {
                            failed = true;
                            break;
                        }

                        failed = !Compare(param[0], map.Players.Count(), tempInt);

                        break;

                    case CheckType.CheckMon:
                        if (!int.TryParse(param[1], out tempInt) || !int.TryParse(param[3], out tempInt2))
                        {
                            ScriptPoint.Reject("后面的值写得不对，这一条按不成立算");
                            failed = true;
                            break;
                        }

                        map = Envir.GetMapByNameAndInstance(param[2], tempInt2);
                        if (map == null)
                        {
                            failed = true;
                            break;
                        }

                        failed = !Compare(param[0], map.MonsterCount, tempInt);

                        break;

                    case CheckType.CheckExactMon:
                        if (Envir.GetMonsterInfo(param[0]) == null)
                        {
                            failed = true;
                            break;
                        }

                        if (!int.TryParse(param[2], out tempInt) || !int.TryParse(param[4], out tempInt2))
                        {
                            ScriptPoint.Reject("后面的值写得不对，这一条按不成立算");
                            failed = true;
                            break;
                        }

                        map = Envir.GetMapByNameAndInstance(param[3], tempInt2);
                        if (map == null)
                        {
                            failed = true;
                            break;
                        }

                        failed = (!Compare(param[1], Envir.Objects.Count((
                            d => d.CurrentMap == map &&
                                d.Race == ObjectType.Monster &&
                                string.Equals(d.Name.Replace(" ", ""), param[0], StringComparison.OrdinalIgnoreCase) &&
                                !d.Dead)), tempInt));

                        break;

                    case CheckType.Random:
                        if (!int.TryParse(param[0], out tempInt))
                        {
                            ScriptPoint.Reject("后面的值写得不对，这一条按不成立算");
                            failed = true;
                            break;
                        }

                        failed = !DrawOne(tempInt);
                        break;

                    case CheckType.Groupleader:
                        failed = (player.GroupMembers == null || player.GroupMembers[0] != player);
                        break;

                    case CheckType.GroupCount:
                        if (!int.TryParse(param[1], out tempInt))
                        {
                            ScriptPoint.Reject("后面的值写得不对，这一条按不成立算");
                            failed = true;
                            break;
                        }

                        failed = (player.GroupMembers == null || !Compare(param[0], player.GroupMembers.Count, tempInt));
                        break;
                    case CheckType.GroupCheckNearby:
                        target = new Point(-1, -1);
                        for (int j = 0; j < player.CurrentMap.NPCs.Count; j++)
                        {
                            NPCObject ob = player.CurrentMap.NPCs[j];
                            if (ob.ObjectID != player.NPCObjectID) continue;
                            target = ob.CurrentLocation;
                            break;
                        }
                        if (target.X == -1)
                        {
                            failed = true;
                            break;
                        }
                        if (player.GroupMembers == null)
                            failed = true;
                        else
                        {
                            for (int j = 0; j < player.GroupMembers.Count; j++)
                            {
                                if (player.GroupMembers[j] == null) continue;
                                failed |= !Functions.InRange(player.GroupMembers[j].CurrentLocation, target, 9);
                                if (failed) break;
                            }
                        }
                        break;

                    case CheckType.PetCount:
                        if (!int.TryParse(param[1], out tempInt))
                        {
                            ScriptPoint.Reject("后面的值写得不对，这一条按不成立算");
                            failed = true;
                            break;
                        }

                        failed = !Compare(param[0], player.Pets.Count(), tempInt);
                        break;

                    case CheckType.PetLevel:
                        if (!int.TryParse(param[1], out tempInt))
                        {
                            ScriptPoint.Reject("后面的值写得不对，这一条按不成立算");
                            failed = true;
                            break;
                        }

                        failed = !player.Pets.Any(pet => Compare(param[0], pet.PetLevel, tempInt)); //有一只满足就行，没带宝宝不成立
                        break;

                    case CheckType.CheckCalc:
                        failed = !CheckCalculation(param);
                        break;
                    case CheckType.InGuild:
                        if (param[0].Length > 0)
                        {
                            failed = player.MyGuild == null || player.MyGuild.Name != param[0];
                            break;
                        }

                        failed = player.MyGuild == null;
                        break;

                    case CheckType.CheckQuest:
                        if (!int.TryParse(param[0], out tempInt))
                        {
                            ScriptPoint.Reject("后面的值写得不对，这一条按不成立算");
                            failed = true;
                            break;
                        }

                        string tempString = param[1].ToUpper();

                        if (tempString == "ACTIVE")
                        {
                            failed = !player.CurrentQuests.Any(e => e.Index == tempInt);
                        }
                        else //COMPLETE
                        {
                            failed = !player.CompletedQuests.Contains(tempInt);
                        }
                        break;
                    case CheckType.CheckRelationship:
                        if (player.Info.Married == 0)
                        {
                            failed = true;
                        }
                        break;
                    case CheckType.CheckWeddingRing:
                        failed = !player.CheckMakeWeddingRing();
                        break;
                    case CheckType.CheckPet:

                        bool petMatch = false;
                        for (int c = player.Pets.Count - 1; c >= 0; c--)
                        {
                            if (string.Compare(player.Pets[c].Info.Name, param[0], true) != 0) continue;

                            petMatch = true;
                        }

                        failed = !petMatch;
                        break;

                    case CheckType.HasBagSpace:
                        if (!int.TryParse(param[1], out tempInt))
                        {
                            ScriptPoint.Reject("后面的值写得不对，这一条按不成立算");
                            failed = true;
                            break;
                        }

                        int slotCount = 0;

                        for (int k = 0; k < player.Info.Inventory.Length; k++)
                            if (player.Info.Inventory[k] == null) slotCount++;

                        failed = !Compare(param[0], slotCount, tempInt);
                        break;
                    case CheckType.IsNewHuman:
                        failed = player.Info.AccountInfo.Characters.Count > 1;
                        break;

                    case CheckType.CheckConquest:
                        failed = check.Malformed || !TryScriptCastleNumber(param[0], out var peaceCastle) || peaceCastle.WarIsOn;
                        break;
                    case CheckType.AffordGuard:
                        if (!int.TryParse(param[0], out tempInt) || !int.TryParse(param[1], out tempInt2))
                        {
                            ScriptPoint.Reject("后面的值写得不对，这一条按不成立算");
                            failed = true;
                            break;
                        }

                        try
                        {
                            ConquestObject Conquest = Envir.Conquests.FirstOrDefault(z => z.Info.Index == tempInt);
                            if (Conquest == null)
                            {
                                failed = true;
                                break;
                            }

                            ConquestGuildArcherInfo Archer = Conquest.ArcherList.FirstOrDefault(g => g.Info.Index == tempInt2);
                            if (Archer == null || Archer.GetRepairCost() == 0)
                            {
                                failed = true;
                                break;
                            }
                            if (player.MyGuild != null)
                                failed = (player.MyGuild.Gold < Archer.GetRepairCost());
                            else
                                failed = true;
                        }
                        catch (ArgumentException)
                        {
                            MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.IncorrectOperatorPage), param[0], Key));
                            return true;
                        }
                        break;
                    case CheckType.AffordGate:
                        if (!int.TryParse(param[0], out tempInt) || !int.TryParse(param[1], out tempInt2))
                        {
                            ScriptPoint.Reject("后面的值写得不对，这一条按不成立算");
                            failed = true;
                            break;
                        }

                        try
                        {
                            ConquestObject Conquest = Envir.Conquests.FirstOrDefault(z => z.Info.Index == tempInt);
                            if (Conquest == null)
                            {
                                ScriptPoint.Reject($"找不到城堡编号 {tempInt}");
                                failed = true;
                                break;
                            }

                            var facility = Conquest.GateList.FirstOrDefault(f => f.Index == tempInt2);
                            if (facility == null)
                            {
                                ScriptPoint.Reject($"城堡 {tempInt} 找不到城门编号 {tempInt2}");
                                failed = true;
                                break;
                            }
                            int cost = facility.GetRepairCost();
                            failed = !facility.NeedsRepair || player.MyGuild == null || cost < 0 || player.MyGuild.Gold < cost;
                        }
                        catch (ArgumentException)
                        {
                            MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.IncorrectOperatorPage), param[0], Key));
                            return true;
                        }
                        break;
                    case CheckType.AffordWall:
                        if (!int.TryParse(param[0], out tempInt) || !int.TryParse(param[1], out tempInt2))
                        {
                            ScriptPoint.Reject("后面的值写得不对，这一条按不成立算");
                            failed = true;
                            break;
                        }

                        try
                        {
                            ConquestObject Conquest = Envir.Conquests.FirstOrDefault(z => z.Info.Index == tempInt);
                            if (Conquest == null)
                            {
                                ScriptPoint.Reject($"找不到城堡编号 {tempInt}");
                                failed = true;
                                break;
                            }

                            var facility = Conquest.WallList.FirstOrDefault(f => f.Index == tempInt2);
                            if (facility == null)
                            {
                                ScriptPoint.Reject($"城堡 {tempInt} 找不到城墙编号 {tempInt2}");
                                failed = true;
                                break;
                            }
                            int cost = facility.GetRepairCost();
                            failed = !facility.NeedsRepair || player.MyGuild == null || cost < 0 || player.MyGuild.Gold < cost;
                        }
                        catch (ArgumentException)
                        {
                            MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.IncorrectOperatorPage), param[0], Key));
                            return true;
                        }
                        break;
                    case CheckType.AffordSiege:
                        if (!int.TryParse(param[0], out tempInt) || !int.TryParse(param[1], out tempInt2))
                        {
                            ScriptPoint.Reject("后面的值写得不对，这一条按不成立算");
                            failed = true;
                            break;
                        }

                        try
                        {
                            ConquestObject Conquest = Envir.Conquests.FirstOrDefault(z => z.Info.Index == tempInt);
                            if (Conquest == null)
                            {
                                ScriptPoint.Reject($"找不到城堡编号 {tempInt}");
                                failed = true;
                                break;
                            }

                            var facility = Conquest.SiegeList.FirstOrDefault(f => f.Index == tempInt2);
                            if (facility == null)
                            {
                                ScriptPoint.Reject($"城堡 {tempInt} 找不到器械编号 {tempInt2}");
                                failed = true;
                                break;
                            }
                            int cost = facility.GetRepairCost();
                            failed = !facility.NeedsRepair || player.MyGuild == null || cost < 0 || player.MyGuild.Gold < cost;
                        }
                        catch (ArgumentException)
                        {
                            MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.IncorrectOperatorPage), param[0], Key));
                            return true;
                        }
                        break;
                    case CheckType.CheckPermission:
                        GuildRankOptions guildPermissions;
                        if (!Enum.TryParse(param[0], true, out guildPermissions))
                        {
                            ScriptPoint.Reject("后面的值写得不对，这一条按不成立算");
                            failed = true;
                            break;
                        }

                        if (player.MyGuild == null)
                        {
                            failed = true;
                            break;
                        }

                        failed = !(player.MyGuildRank.Options.HasFlag(guildPermissions));

                        break;
                    case CheckType.ConquestAvailable:
                        failed = check.Malformed || !TryScriptCastleNumber(param[0], out var openCastle) ||
                            player.MyGuild == null || openCastle.GuildInfo.AttackerID != -1;
                        break;
                    case CheckType.ConquestOwner:
                        failed = check.Malformed || !TryScriptCastleNumber(param[0], out var ownerCastle) ||
                            player.MyGuild == null || player.MyGuild.Guildindex != ownerCastle.GuildInfo.Owner;
                        break;
                    case CheckType.CheckTimer:
                        failed = !CheckTimerLeft(player, param);
                        break;

                    case CheckType.HeroLevel:
                        if (!int.TryParse(param[1], out tempInt))
                        {
                            ScriptPoint.Reject("后面的值写得不对，这一条按不成立算");
                            failed = true;
                            break;
                        }
                        if (player.CurrentHero == null)
                        {
                            failed = true;
                        }
                        else
                        {
                            failed = !Compare(param[0], player.CurrentHero.Level, tempInt);
                        }
                        break;

                    case CheckType.CheckHeroClass:
                        MirClass heroClass;
                        if (!MirClass.TryParse(param[0], true, out heroClass))
                        {
                            ScriptPoint.Reject("后面的值写得不对，这一条按不成立算");
                            failed = true;
                            break;
                        }
                        if (player.CurrentHero == null)
                        {
                            failed = true;
                        }
                        else
                        {
                            failed = player.CurrentHero.Class != heroClass;
                        }
                        break;

                    case CheckType.CheckHeroGender:
                        MirGender heroGender;
                        if (!MirGender.TryParse(param[0], false, out heroGender))
                        {
                            ScriptPoint.Reject("后面的值写得不对，这一条按不成立算");
                            failed = true;
                            break;
                        }
                        if (player.CurrentHero == null)
                        {
                            failed = true;
                        }
                        else
                        {
                            failed = player.CurrentHero.Gender != heroGender;
                        }
                        break;

                    case CheckType.CheckHeroItem:
                        ushort heroItemCount;
                        ushort heroItemDura;

                        if (!ushort.TryParse(param[1], out heroItemCount))
                        {
                            ScriptPoint.Reject("后面的值写得不对，这一条按不成立算");
                            failed = true;
                            break;
                        }

                        bool heroCheckDura = ushort.TryParse(param[2], out heroItemDura);

                        var heroItemInfo = Envir.GetItemInfo(param[0]);

                        if (player.CurrentHero == null || player.CurrentHero.Inventory == null)
                        {
                            failed = true;
                            break;
                        }

                        foreach (var item in player.CurrentHero.Inventory.Where(item => item != null && item.Info == heroItemInfo))
                        {
                            if (heroCheckDura)
                                if (item.CurrentDura < (heroItemDura * 1000)) continue;

                            if (heroItemCount > item.Count)
                            {
                                heroItemCount -= item.Count;
                                continue;
                            }
                            heroItemCount = 0;
                            break;
                        }
                        if (heroItemCount > 0)
                            failed = true;
                        break;
                    case CheckType.CheckBuff:
                        {
                            if (!Enum.TryParse(param[0], true, out BuffType buffType))
                            {
                                ScriptPoint.Reject("后面的值写得不对，这一条按不成立算");
                                failed = true;
                                break;
                            }
                            failed = !player.HasBuff(buffType);
                        }
                        break;
                    case CheckType.HasGT:
                        failed = player.MyGuild?.HasGT != true;
                        break;
                    default:
                        if (!check.Malformed) ScriptPoint.Reject("这条判断还没有做，按不成立算");
                        break;
                }

                if (check.Malformed || ScriptPoint.Rejected) failed = true;
                else if (check.Not) failed = !failed; //NOT 取反（claude/gom-check-flow）
                if (CheckNeed > 0) //#OR / #IF(n)：满足够数就成立（claude/gom-check-flow）
                {
                    if (!failed && ++gomPassed >= CheckNeed)
                    {
                        Success(player, out costFailed);
                        return true;
                    }
                    continue;
                }

                if (!failed) continue;

                Failed(player, out costFailed);
                return false;
            }

            if (CheckNeed > 0 && CheckList.Count > 0) //#OR / #IF(n) 没满足够数（claude/gom-check-flow）
            {
                Failed(player, out costFailed);
                return false;
            }

            Success(player, out costFailed);
            return true;

        }

        private void Act(IList<NPCActions> acts)
        {
            ItemInstanceStore.Origin pendingItemOrigin = null;
            for (var i = 0; i < acts.Count; i++)
            {
                string tempString = string.Empty;
                int tempInt;
                byte tempByte;
                Packet p;

                MonsterInfo monInfo;

                NPCActions act = acts[i];
                using var scriptLocation = act.Source.Enter();
                ScriptRun.Step();
                if (act.Type == ActionType.SetRankLevelName)
                {
                    ScriptPoint.Reject("SETRANKLEVELNAME 需要玩家，不能在这里设置名字");
                    continue;
                }
                if (act.Type == ActionType.ClassicGom && !ScriptPoint.Reject("这里没有玩家，这条命令用不了")) continue; //claude/gom-cmd2-basic
                if (act.Type == ActionType.ScriptNotice && !ScriptPoint.Reject("Robot 只支持范围为全服、正文无玩家变量、没有回调的中间公告或滚动公告")) continue;
                List<string> param = act.Type == ActionType.GomGuildCastle ? act.Params.ToList() : WorldParams(act.Params);
                using var filled = new ScriptVars.FilledScope(act.Params, param);
                if (act.Type == ActionType.ScriptVisual)
                {
                    RunVisualAct(null, param);
                    continue;
                }
                if (act.Type == ActionType.MonsterExtension)
                {
                    RunMonsterExtension(null, param);
                    continue;
                }
                Map map;
                ChatType chatType;
                switch (act.Type)
                {
                    case ActionType.NotifyOnline:
                        ScriptTriggers.NotifyOnline(act.Params);
                        break;
                    case ActionType.ScriptVar: //持久变量，只有全局变量有意义（feature-script-vars）
                        ScriptVars.Act(null, param, Key);
                        break;
                    case ActionType.WorldScriptNotice:
                        RunNoticeAction(null, param);
                        break;
                    case ActionType.GomMessage:
                        GomMessageCommands.Run(null, param, Key);
                        break;
                    case ActionType.ShowGameValidation:
                        GameValidation.Show(null, param[0]);
                        break;
                    case ActionType.ScriptLang: //脚本语言补强（claude/script-lang）
                        RunScriptLangAct(null, param);
                        break;
                    case ActionType.VarsFetch: //取数到变量、读写别人变量（claude/gom-vars-fetch）
                        RunVarsFetchAct(null, param);
                        break;
                    case ActionType.ClassicGomWorld:
                        if (!RunClassicGomAct(null, act, param)) return;
                        break;
                    case ActionType.GomMapMonster:
                        RunMapMonsterAct(null, param);
                        break;
                    case ActionType.GomGuildCastle:
                        RunGuildCastleAct(null, param);
                        break;
                    case ActionType.GomSlaveRest:
                        RunSlaveRestAct(null, param);
                        break;
                    case ActionType.GomFlowFiles:
                        if (RunFlowFileAct(null, param)) return;
                        break;
                    case ActionType.GomHero:
                        ActHeroScript(null, param);
                        break;
                    case ActionType.GomFile: //文本读写、名单、触发页面命令（claude/gom-file-triggers）
                        RunGomFileAct(null, param);
                        break;
                    case ActionType.MainButton: //主界面常驻按钮：没有玩家时只能改全服（claude/main-buttons）
                        MainButtons.Act(null, param, Key);
                        break;
                    case ActionType.GomAdmin: //管人和倍率：没有玩家时只能踢人、改地图倍率（claude/gom-admin-rates）
                        RunGomAdminActGlobal(param);
                        break;
                    case ActionType.ClearNameList:
                        tempString = param[0];
                        if (File.Exists(tempString)) File.WriteAllLines(tempString, new string[] { });
                        break;

                    case ActionType.GlobalMessage:
                        if (!Enum.TryParse(param[1], true, out chatType)) { ScriptPoint.Reject($"第 2 个参数「{param[1]}」写错了，这一行不执行"); break; }

                        p = new S.Chat { Message = param[0], Type = chatType };
                        Envir.Broadcast(p);
                        break;

                    case ActionType.Break:
                        Page.BreakFromSegments = true;
                        break;

                    case ActionType.Param1:
                        if (!int.TryParse(param[1], out tempInt)) { ScriptPoint.Reject($"第 2 个参数「{param[1]}」写错了，停在这一行"); return; }

                        Param1 = param[0];
                        Param1Instance = tempInt;
                        break;

                    case ActionType.Param2:
                        if (!int.TryParse(param[0], out tempInt)) { ScriptPoint.Reject($"第 1 个参数「{param[0]}」写错了，停在这一行"); return; }

                        Param2 = tempInt;
                        break;

                    case ActionType.Param3:
                        if (!int.TryParse(param[0], out tempInt)) { ScriptPoint.Reject($"第 1 个参数「{param[0]}」写错了，停在这一行"); return; }

                        Param3 = tempInt;
                        break;

                    case ActionType.Mongen:
                        if (Param1 == null || Param2 == 0 || Param3 == 0) return;
                        if (!byte.TryParse(param[1], out tempByte)) { ScriptPoint.Reject($"第 2 个参数「{param[1]}」写错了，停在这一行"); return; }

                        map = Envir.GetMapByNameAndInstance(Param1, Param1Instance);
                        if (map == null) { ScriptPoint.Reject("没有这张地图，停在这一行"); return; }

                        monInfo = Envir.GetMonsterInfo(param[0]);
                        if (monInfo == null) { ScriptPoint.Reject("没有这种怪，停在这一行"); return; }

                        ScriptPoint.TellWall(map, Param2, Param3, "怪没有刷出来");
                        for (int j = 0; j < tempByte; j++)
                        {
                            MonsterObject monster = MonsterObject.GetMonster(monInfo);
                            if (monster == null) return;
                            monster.Direction = 0;
                            monster.ActionTime = Envir.Time + 1000;
                            monster.Spawn(map, new Point(Param2, Param3));
                        }
                        break;

                    case ActionType.GomMovePet: //传送放物、技能宝宝：没有玩家时只能整图传送、放物品、清物品、改地图名（claude/gom-move-magic-pet）
                        RunGomMovePetActGlobal(null, param, TakeThrowItemOrigin(param, ref pendingItemOrigin));
                        break;
                    case ActionType.ItemInstanceDetails when param[0] == "SETTHROWITEMLY":
                        pendingItemOrigin = ParseItemOrigin(param);
                        break;
                    case ActionType.MonClear:
                        if (!int.TryParse(param[1], out tempInt)) { ScriptPoint.Reject($"第 2 个参数「{param[1]}」写错了，停在这一行"); return; }

                        map = Envir.GetMapByNameAndInstance(param[0], tempInt);
                        if (map == null) { ScriptPoint.Reject("没有这张地图，停在这一行"); return; }

                        foreach (var cell in map.Cells)
                        {
                            if (cell == null || cell.Objects == null) continue;

                            for (int j = 0; j < cell.Objects.Count(); j++)
                            {
                                MapObject ob = cell.Objects[j];

                                if (ob.Race != ObjectType.Monster) continue;
                                if (ob.Dead) continue;
                                ob.Die();
                            }
                        }
                        break;
                }
                if (ScriptPoint.CostFailed) return;
            }
        }
        private void Act(IList<NPCActions> acts, PlayerObject player, out bool costFailed)
        {
            costFailed = false;
            ItemInstanceStore.Origin pendingItemOrigin = null;
            MailInfo mailInfo = null;
            bool invalidDraft = false;
            EtMailDraft etMail = null;
            Dictionary<int, int> gomWhileCount = null; //While 每个循环转了几圈（claude/gom-check-flow）

            bool rewardGiven = false;
            if (!BoxActionsReady(player, acts, out var rankChange) || NothingToTrade(acts, player, out int lastCost, out bool exchange))
            {
                costFailed = true;
                return;
            }
            using var segmentJumps = ScriptRun.BeginSegment();
            int reservedRankSteps = 0;
            if (rankChange is { Paid: true })
            {
                reservedRankSteps = acts.IndexOf(rankChange.Action) + 1;
                using var rankLocation = (rankChange.Action.Source with { Role = player.Name, Page = Page?.Key }).Enter();
                ScriptRun.ReserveSteps(reservedRankSteps);
            }

            for (var i = 0; i < acts.Count; i++)
            {
                NPCActions act = acts[i];
                using var scriptLocation = (act.Source with { Role = player.Name, Page = Page?.Key }).Enter();
                if (i >= reservedRankSteps) ScriptRun.Step();
                if (rankChange != null && ReferenceEquals(rankChange.Action, act))
                {
                    rankChange.Apply(player);
                    continue;
                }
                if (act.Type == ActionType.SetRankLevelName)
                {
                    player.SetRankName(act.RankTemplate);
                    continue;
                }
                bool giftFailed = false;
                if (act.Type == ActionType.InvalidCost)
                {
                    costFailed = true;
                    ScriptRun.DropSegmentJumps();
                    player.ReceiveChat("收取设置有误，请联系管理员。", ChatType.System);
                    return;
                }
                if (act.Type == ActionType.GomGuildCastle && act.Params.Count > 0 && act.Params[0] == "GUILDSAVETOLIST")
                {
                    RunGuildCastleAct(player, act.Params);
                    continue;
                }
                List<string> param = act.Params.Select(t => FindVariable(player, t)).ToList();

                for (int j = 0; j < param.Count; j++)
                {
                    var parts = param[j].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

                    if (parts.Length == 0) continue;

                    foreach (var part in parts)
                    {
                        param[j] = param[j].Replace(part, ReplaceValue(player, part));
                    }

                    if (player.NPCData.TryGetValue("NPCInputStr", out object _npcInputStr))
                    {
                        param[j] = param[j].Replace("%INPUTSTR", (string)_npcInputStr);
                    }
                }

                using var filled = new ScriptVars.FilledScope(act.Params, param);
                if (act.Type == ActionType.ScriptVisual)
                {
                    RunVisualAct(player, param);
                    continue;
                }
                if (act.Type == ActionType.CustomItemTooltip)
                {
                    RunCustomTooltipAct(player, param);
                    continue;
                }
                if (act.Type == ActionType.MonsterExtension)
                {
                    RunMonsterExtension(player, param);
                    continue;
                }
                switch (act.Type)
                {
                    case ActionType.ItemInstanceDetails:
                        if (param[0] == "SETTHROWITEMLY")
                            pendingItemOrigin = ParseItemOrigin(param);
                        else if (param[0] == "CHANGEMAKEITEMINFO")
                            ChangeItemOrigin(player, param, TakeItemOrigin(ref pendingItemOrigin));
                        else if (param[0] is "GIVEEX" or "ETGIVEEX" or "ETGIVEEXA")
                        {
                            TakeItemOrigin(ref pendingItemOrigin);
                            GiveEtItems(player, param);
                        }
                        else
                            RunInstanceItemAction(player, param);
                        break;
                    case ActionType.NationOrBlessing:
                        RunNationOrBlessing(player, param);
                        break;
                    case ActionType.EtNpcInput:
                        NPCScript.Get(player.NPCScriptID).RequestEtInput(player, player.NPCObjectID, Page, param[0]);
                        break;
                    case ActionType.ScriptMail:
                        if (invalidDraft && param[0] is ("COMPOSED" or "GOM" or "AUTO" or "INVALID"))
                        {
                            mailInfo = null;
                            invalidDraft = false;
                            etMail = null;
                            break;
                        }
                        RunMailAction(player, param, mailInfo, ref etMail);
                        break;
                    case ActionType.GomMessage:
                        GomMessageCommands.Run(player, param, Key);
                        break;
                    case ActionType.ScriptNotice:
                    case ActionType.WorldScriptNotice:
                        RunNoticeAction(player, param);
                        break;
                    case ActionType.ScriptVar: //持久变量（feature-script-vars）
                        ScriptVars.Act(player, param, Key);
                        break;
                    case ActionType.DynamicNpcRoute:
                        RunDynamicNpcRoute(player, param);
                        break;
                    case ActionType.ScriptExternalData:
                        RunExternalData(player, param);
                        break;
                    case ActionType.ShowGameValidation:
                        GameValidation.Show(player, param[0]);
                        break;
                    case ActionType.ClientConvenience:
                        RunClientConvenience(player, param);
                        break;
                    case ActionType.ScriptCombat:
                        RunScriptCombat(player, param);
                        break;
                    case ActionType.ScriptLang: //脚本语言补强（claude/script-lang）
                        RunScriptLangAct(player, param);
                        break;
                    case ActionType.GomFlow: //新 GOM 写法的流程命令（claude/gom-check-flow）
                        RunGomFlowAct(player, acts, ref i, param, ref gomWhileCount);
                        break;
                    case ActionType.GomPlayer:
                        RunGomPlayerAct(player, param, act.Params);
                        break;
                    case ActionType.OldGom: //老 GOM 命令（claude/gom-old-commands）
                        if (!RunOldGomAct(player, param, act.Params)) i = acts.Count; //没收到东西就到此为止
                        break;
                    case ActionType.VarsFetch: //取数到变量、读写别人变量（claude/gom-vars-fetch）
                        RunVarsFetchAct(player, param);
                        break;
                    case ActionType.ClassicGom:
                    case ActionType.ClassicGomWorld:
                        if (!RunClassicGomAct(player, act, param))
                        {
                            if (param[0] is "DELBOXITEM" or "DELLINKITEM" or "TAKEDLGITEM")
                            {
                                costFailed = true;
                                ScriptRun.DropSegmentJumps();
                            }
                            return;
                        }
                        break;
                    case ActionType.GomMapMonster:
                        RunMapMonsterAct(player, param);
                        break;
                    case ActionType.GomGuildCastle:
                        RunGuildCastleAct(player, param);
                        break;
                    case ActionType.GomSlaveRest:
                        RunSlaveRestAct(player, param);
                        break;
                    case ActionType.GomFlowFiles:
                        if (RunFlowFileAct(player, param)) return;
                        break;
                    case ActionType.GomHero:
                        ActHeroScript(player, param);
                        break;
                    case ActionType.GomFile: //文本读写、名单、触发页面命令（claude/gom-file-triggers）
                        RunGomFileAct(player, param);
                        break;
                    case ActionType.NewStat: //新属性（claude/new-stats）
                        RunNewStatAct(player, param);
                        break;
                    case ActionType.Dungeon: //副本计时结算（feature-dungeon）
                        DungeonSystem.Act(player, param);
                        break;
                    case ActionType.ItemBox: //物品附加属性 + 物品框（claude/item-attr）
                        RunItemBoxAct(player, param);
                        break;
                    case ActionType.PlayerAttr: //人物属性和自定义BUFF（claude/player-attr-buff）
                        RunPlayerAttrAct(player, param);
                        break;
                    case ActionType.Intercept: //拦截触发点（claude/script-triggers）
                        RunInterceptAct(player, param);
                        break;
                    case ActionType.MainButton: //主界面常驻按钮（claude/main-buttons）
                        MainButtons.Act(player, param, Key);
                        break;
                    case ActionType.BagSlot: //背包侧边专属格（claude/bag-side-slots）
                        BagSlotConfig.Act(player, param, Key);
                        break;
                    case ActionType.CustomCurrency:
                        RunCurrencyAct(player, param);
                        break;

                    case ActionType.GomAdmin: //管人和倍率（claude/gom-admin-rates）
                        RunGomAdminAct(player, param);
                        break;
                    case ActionType.Rebirth:
                        player.TryRebirth();
                        break;
                    case ActionType.SetRebirth:
                        if (int.TryParse(param[0], out int setReb)) player.SetRebirth(setReb);
                        break;
                    case ActionType.MergeRename:
                        Server.WorldMerge.MergeNames.Rename(player, param[1] == "MERGEGUILDRENAME", param[0]);
                        break;
                    case ActionType.RenewLevel:
                        if (int.TryParse(param[0], out int renew) && ushort.TryParse(param[1], out ushort renewLevel))
                            player.RenewLevel(renew, renewLevel);
                        break;
                    case ActionType.GiveExtraLook:
                    case ActionType.TakeExtraLook:
                    case ActionType.WearExtraLook:
                        {
                            if (!byte.TryParse(param[0], out byte lookKind)) break;
                            short lookIndex = PlayerObject.ResolveLook(lookKind, param[1]);
                            if (act.Type == ActionType.GiveExtraLook)
                            {
                                bool wearTitle = lookKind == 0 && param.Count == 3;
                                if (wearTitle && (param[2] != "1" || !RebirthTitleConfig.TitleEnabled || lookIndex <= 0))
                                {
                                    ScriptPoint.RejectCost("CONFERTITLE 称号未启用或名称无效");
                                    costFailed = true;
                                    return;
                                }
                                if (!player.GiveLook(lookKind, lookIndex, autoWear: !wearTitle))
                                    ScriptPoint.Reject("脚本给的称号、时装或翅膀编号不存在");
                                else if (wearTitle)
                                    player.WearLook(lookKind, lookIndex);
                            }
                            else if (act.Type == ActionType.TakeExtraLook) player.TakeLook(lookKind, lookIndex);
                            else if (lookIndex > 0 || param[1].Trim() == "0")
                                player.WearLook(lookKind, lookIndex);
                            else
                                GomParseError($"佩戴称号、时装或翅膀的名称或编号无效。只有 0 表示卸下（{Key}）");
                        }
                        break;
                    case ActionType.OpenStrengthen:
                        Server.MirEnvir.StrengthenSystem.OpenDialog(player);
                        break;
                    case ActionType.OpenBossTimer: //BOSS 刷新倒计时（claude/boss-timer）
                        BossTimer.OpenWindow(player);
                        break;
                    case ActionType.SetStrengthen:
                        if (int.TryParse(param[1], out int setStr) && !Server.MirEnvir.StrengthenSystem.SetEquippedLevel(player, param[0], setStr))
                            MessageQueue.Enqueue(string.Format("NPC 脚本 SETSTRENGTHEN：位置 {0} 没有装备或位置写错，页面 {1}", param[0], Key));
                        break;
                    case ActionType.PkToJail: //红名PK规则
                        Server.MirEnvir.PKRules.SendToJail(player);
                        break;

                    case ActionType.Move:
                        {
                            if (RefuseDead(player)) break;
                            Map targetmap = Envir.GetMapByNameAndInstance(param[0]);
                            if (targetmap == null) { ScriptPoint.Reject("没有这张地图，停在这一行"); return; }

                            if (!int.TryParse(param[1], out int x)) { ScriptPoint.Reject($"第 2 个参数「{param[1]}」写错了，停在这一行"); return; }
                            if (!int.TryParse(param[2], out int y)) { ScriptPoint.Reject($"第 3 个参数「{param[2]}」写错了，停在这一行"); return; }

                            var coords = new Point(x, y);
                            if (coords.X > 0 && coords.Y > 0) ScriptPoint.TellMoveWall(targetmap, x, y);

                            player.RequestEtTeleport(targetmap, coords.X > 0 && coords.Y > 0 ? coords : null, "脚本");
                        }
                        break;

                    case ActionType.InstanceMove:
                        {
                            if (RefuseDead(player)) break;
                            if (!int.TryParse(param[1], out int instanceId)) { ScriptPoint.Reject($"第 2 个参数「{param[1]}」写错了，停在这一行"); return; }
                            if (!int.TryParse(param[2], out int x)) { ScriptPoint.Reject($"第 3 个参数「{param[2]}」写错了，停在这一行"); return; }
                            if (!int.TryParse(param[3], out int y)) { ScriptPoint.Reject($"第 4 个参数「{param[3]}」写错了，停在这一行"); return; }

                            var targetmap = Envir.GetMapByNameAndInstance(param[0], instanceId);
                            if (targetmap == null) { ScriptPoint.Reject("没有这张地图，停在这一行"); return; }
                            ScriptPoint.TellMoveWall(targetmap, x, y);
                            player.RequestEtTeleport(targetmap, new Point(x, y), "脚本实例");
                        }
                        break;

                    case ActionType.BuyGT:
                        if (player.MyGuild == null || player.MyGuildRank == null) return;
                        if (player.MyGuildRank != player.MyGuild.Ranks[0])
                        {
                            player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouNeedGuildLeader), ChatType.System);
                            return;
                        }

                        if (player.MyGuild.Gold < Settings.BuyGTGold)
                        {
                            player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GuildFundsInsufficient), ChatType.System);
                            return;
                        }

                        if (player.MyGuild.HasGT)
                        {
                            player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouAlreadyOwnGuildTerritory), ChatType.System);
                            return;
                        }

                        GTMap GTmap = null;
                        foreach (var gt in Envir.GTMapList)
                        {
                            if (gt.Owner == "None")
                            {
                                GTmap = gt;
                                break;
                            }
                        }

                        if (GTmap == null)
                        {
                            player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoGuildTerritoryAvailable), ChatType.System);
                            return;
                        }

                        player.MyGuild.Gold -= (uint)Settings.BuyGTGold;
                        player.MyGuild.SendServerPacket(new S.GuildStorageGoldChange() { Type = 2, Amount = (uint)Settings.BuyGTGold });
                        player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouRentedGuildTerritory), ChatType.System);
                        player.MyGuild.GTIndex = GTmap.Index;
                        player.MyGuild.GTRent = DateTime.Now.AddDays(Settings.GTDays);
                        player.MyGuild.GTKey = Envir.Random.Next(100, int.MaxValue - 100);
                        player.MyGuild.GTPrice = 0;
                        GTmap.Owner = player.MyGuild.Name;
                        GTmap.Leader = player.MyGuild.Ranks[0].Members[0].Name;
                        if (player.MyGuild.Ranks[0].Members.Count > 1)
                            GTmap.Leader = player.MyGuild.Ranks[0].Members[1].Name;
                        GTmap.Price = 0;
                        GTmap.Key = player.MyGuild.GTKey;

                        break;

                    case ActionType.TeleportGT:
                        if (player.MyGuild == null)
                        {
                            player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouNeedGuild), ChatType.System);
                            return;
                        }

                        if (!player.MyGuild.HasGT)
                        {
                            player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouDontOwnGuildTerritory), ChatType.System);
                            return;
                        }

                        GTmap = null;
                        foreach (var gt in Envir.GTMapList)
                        {
                            if (gt.Index == player.MyGuild.GTIndex)
                            {
                                GTmap = gt;
                                break;
                            }
                        }

                        if (GTmap == null)
                        {
                            player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoGTFoundContactGM), ChatType.System);
                            return;
                        }

                        if (!(GTmap.Maps.Count > 0))
                        {
                            player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoGTMapsContactGM), ChatType.System);
                            return;
                        }

                        if (player.MyGuild.GTBegin > Envir.Now)
                        {
                            player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.RecentSalePending), ChatType.System);
                            return;
                        }

                        var map = GTmap.Maps[0];

                        if (map == null || map.Info.SafeZones == null || map.Info.SafeZones.Count == 0)
                        {
                            player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoSafezoneContactGM), ChatType.System);
                            return;
                        }

                        player.Teleport(map, map.Info.SafeZones[0].Location);

                        break;

                    case ActionType.ExtendGT:
                        if (player.MyGuild == null || player.MyGuildRank == null) return;
                        if (player.MyGuildRank != player.MyGuild.Ranks[0])
                        {
                            player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouNeedGuildLeader), ChatType.System);
                            return;
                        }

                        if (player.MyGuild.Gold < Settings.ExtendGT)
                        {
                            player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.InsufficientFunds), ChatType.System);
                            return;
                        }

                        GTmap = null;
                        foreach (var gt in Envir.GTMapList)
                        {
                            if (gt.Owner == player.MyGuild.Name)
                            {
                                GTmap = gt;
                                break;
                            }
                        }

                        if (GTmap == null)
                        {
                            player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouDontOwnGT), ChatType.System);
                            return;
                        }

                        player.MyGuild.Gold -= (uint)Settings.ExtendGT;
                        player.MyGuild.SendServerPacket(new S.GuildStorageGoldChange() { Type = 2, Amount = (uint)Settings.ExtendGT });

                        player.MyGuild.GTRent = player.MyGuild.GTRent.AddDays(Settings.GTDays);
                        break;

                    case ActionType.GiveGold:
                        {
                            if (!uint.TryParse(param[0], out uint gold)) { ScriptPoint.Reject($"第 1 个参数「{param[0]}」写错了，停在这一行"); return; }

                            if (gold + player.Account.Gold >= uint.MaxValue)
                                gold = uint.MaxValue - player.Account.Gold;

                            player.GainGold(gold);
                        }
                        break;

                    case ActionType.TakeGold:
                        {
                            if (!uint.TryParse(param[0], out uint gold) || gold > player.Account.Gold)
                            {
                                ScriptPoint.RejectCost("金币数量须为 0 或正整数且不超过可用余额");
                                break;
                            }

                            if (gold == 0) break; // 0 就是不收，照常往下走
                            player.Account.Gold -= gold;
                            player.Enqueue(new S.LoseGold { Gold = gold });
                        }
                        break;
                    case ActionType.GiveGuildGold:
                        {
                            if (player.MyGuild is not { } guild || !uint.TryParse(param[0], out uint gold)) break;

                            gold = Math.Min(gold, uint.MaxValue - guild.Gold);
                            guild.Gold += gold;
                            guild.SendServerPacket(new S.GuildStorageGoldChange { Type = 3, Amount = gold });
                        }
                        break;
                    case ActionType.TakeGuildGold:
                        {
                            bool valid = uint.TryParse(param[0], out uint gold);
                            if (valid && gold == 0) break;
                            if (player.MyGuild is not { } guild)
                            {
                                ScriptPoint.RejectCost("角色未加入行会，不能扣除行会资金");
                                break;
                            }
                            if (!valid || gold > guild.Gold)
                            {
                                ScriptPoint.RejectCost("行会资金数量须为 0 或正整数且不超过可用余额");
                                break;
                            }
                            guild.Gold -= gold;
                            guild.SendServerPacket(new S.GuildStorageGoldChange { Type = 2, Amount = gold });
                        }
                        break;
                    case ActionType.GiveCredit:
                        {
                            if (!uint.TryParse(param[0], out uint credit)) { ScriptPoint.Reject($"第 1 个参数「{param[0]}」写错了，停在这一行"); return; }

                            if (credit + player.Account.Credit >= uint.MaxValue)
                                credit = uint.MaxValue - player.Account.Credit;

                            player.GainCredit(credit);
                        }
                        break;

                    case ActionType.TakeCredit:
                        {
                            if (!uint.TryParse(param[0], out uint credit) || credit > player.Account.Credit)
                            {
                                ScriptPoint.RejectCost("元宝数量须为 0 或正整数且不超过可用余额");
                                break;
                            }

                            if (credit == 0) break;
                            player.Account.Credit -= credit;
                            player.Enqueue(new S.LoseCredit { Credit = credit });
                        }
                        break;

                    case ActionType.GivePearls:
                        {
                            if (!uint.TryParse(param[0], out uint pearls)) { ScriptPoint.Reject($"第 1 个参数「{param[0]}」写错了，停在这一行"); return; }

                            if (pearls + player.Info.PearlCount >= int.MaxValue)
                                pearls = (uint)(int.MaxValue - player.Info.PearlCount);

                            player.IntelligentCreatureGainPearls((int)pearls);
                        }
                        break;

                    case ActionType.TakePearls:
                        {
                            if (!uint.TryParse(param[0], out uint pearls) || pearls > player.Info.PearlCount)
                            {
                                ScriptPoint.RejectCost("珍珠数量须为 0 或正整数且不超过可用余额");
                                break;
                            }

                            if (pearls > 0) player.IntelligentCreatureLosePearls((int)pearls);
                        }
                        break;

                    case ActionType.GiveItem:
                        giftFailed = !GiveScriptItems(player, param, TakeItemOrigin(ref pendingItemOrigin));
                        rewardGiven |= !giftFailed;
                        break;

                    case ActionType.TakeItem:
                        {
                            if (NoItemNeeded(param[1]) && FindGomItemInfo(param[0]) != null) break;
                            if (!TryItemAmount(param, out ushort count, out ushort dura) ||
                                FindGomItemInfo(param[0]) is not { } info ||
                                !player.GomTakeItems(item => item.Info.Index == info.Index &&
                                    item.CurrentDura >= dura * 1000, count, false))
                                ScriptPoint.RejectCost("符合名称和持久要求的可用物品不足");
                            else player.RefreshStats();
                        }
                        break;

                    case ActionType.GiveExp:
                        {
                            uint tempUint;
                            if (!uint.TryParse(param[0], out tempUint)) { ScriptPoint.Reject($"第 1 个参数「{param[0]}」写错了，停在这一行"); return; }
                            player.GainExp(tempUint);
                        }
                        break;

                    case ActionType.GivePet:
                        {
                            byte petcount = 0;
                            byte petlevel = 0;

                            var monInfo = Envir.GetMonsterInfo(param[0]);
                            if (monInfo == null)
                            {
                                if (!exchange) { ScriptPoint.Reject("没有这种怪，停在这一行"); return; }
                                ScriptPoint.Reject("没有这种怪，未发宝宝");
                                giftFailed = true;
                                break;
                            }

                            if (exchange && PetAmountError(param[1], out petcount) is { } reason)
                            {
                                giftFailed = true;
                                ScriptPoint.Reject(reason);
                                break;
                            }
                            if (!exchange && param.Count > 1)
                                petcount = byte.TryParse(param[1], out petcount) ? Math.Min((byte)5, petcount) : (byte)1;

                            if (param.Count > 2)
                                petlevel = byte.TryParse(param[2], out petlevel) ? Math.Min((byte)7, petlevel) : (byte)0;

                            for (int j = 0; j < petcount; j++)
                            {
                                MonsterObject monster = MonsterObject.GetMonster(monInfo);
                                if (monster == null)
                                {
                                    if (!exchange) return;
                                    ScriptPoint.Reject("无法生成宝宝");
                                    giftFailed = true;
                                    break;
                                }
                                monster.PetLevel = petlevel;
                                monster.Master = player;
                                monster.MaxPetLevel = 7;
                                monster.Direction = player.Direction;
                                monster.ActionTime = Envir.Time + 1000;
                                if (!monster.Spawn(player.CurrentMap, player.CurrentLocation) && exchange)
                                {
                                    ScriptPoint.Reject("宝宝不能在当前位置出现");
                                    giftFailed = true;
                                    break;
                                }
                                player.Pets.Add(monster);
                                rewardGiven = true;
                                ScriptTriggers.PetSocialEvent("GetSlave", player, monster);
                            }
                        }
                        break;

                    case ActionType.RemovePet:
                        {
                            for (int c = player.Pets.Count - 1; c >= 0; c--)
                            {
                                if (string.Compare(player.Pets[c].Info.Name, param[0], true) != 0) continue;

                                player.Pets[c].Die();
                            }
                        }
                        break;

                    case ActionType.ClearPets:
                        {
                            for (int c = player.Pets.Count - 1; c >= 0; c--)
                            {
                                player.Pets[c].DieNextTurn = true;
                            }
                        }
                        break;

                    case ActionType.AddNameList:
                        {
                            EditNameList(param[0], player.Name, add: true);
                        }
                        break;


                    case ActionType.AddGuildNameList:
                        {
                            if (player.MyGuild == null) break;
                            EditNameList(param[0], player.MyGuild.Name, add: true);
                        }
                        break;
                    case ActionType.DelNameList:
                        {
                            var tempString = param[0];
                            if (!File.Exists(tempString)) break;
                            EditNameList(tempString, player.Name, add: false);
                        }
                        break;

                    case ActionType.DelGuildNameList:
                        {
                            if (player.MyGuild == null) break;
                            var tempString = param[0];
                            if (!File.Exists(tempString)) break;
                            EditNameList(tempString, player.MyGuild.Name, add: false);
                        }
                        break;
                    case ActionType.ClearNameList:
                        {
                            var tempString = param[0];
                            if (File.Exists(tempString)) File.WriteAllLines(tempString, new string[] { });
                        }
                        break;
                    case ActionType.ClearGuildNameList:
                        {
                            if (player.MyGuild == null) break;
                            var tempString = param[0];
                            if (File.Exists(tempString)) File.WriteAllLines(tempString, new string[] { });
                        }
                        break;

                    case ActionType.GiveHP:
                        {
                            if (RefuseDead(player)) break;
                            if (!int.TryParse(param[0], out int tempInt)) { ScriptPoint.Reject($"第 1 个参数「{param[0]}」写错了，停在这一行"); return; }
                            player.ChangeHP(tempInt);
                        }
                        break;

                    case ActionType.GiveMP:
                        {
                            if (!int.TryParse(param[0], out int tempInt)) { ScriptPoint.Reject($"第 1 个参数「{param[0]}」写错了，停在这一行"); return; }
                            player.ChangeMP(tempInt);
                        }
                        break;

                    case ActionType.ChangeLevel:
                        {
                            int highest = Math.Min(ushort.MaxValue, Settings.ExperienceList.Count);
                            if (!ushort.TryParse(param[0], out ushort level) || level == 0 || level > highest)
                            {
                                ScriptPoint.Reject($"目标等级必须为 1 至 {highest} 的整数");
                                break;
                            }
                            player.Level = level;
                            player.Experience = 0;
                            player.LevelUp();
                        }
                        break;

                    case ActionType.SetPkPoint:
                        {
                            if (!int.TryParse(param[0], out int tempInt)) { ScriptPoint.Reject($"第 1 个参数「{param[0]}」写错了，停在这一行"); return; }
                            player.PKPoints = Math.Max(0, tempInt);
                        }
                        break;

                    case ActionType.ReducePkPoint:
                        {
                            if (!int.TryParse(param[0], out int tempInt)) { ScriptPoint.Reject($"第 1 个参数「{param[0]}」写错了，停在这一行"); return; }

                            player.PKPoints = (int)Math.Clamp((long)player.PKPoints - tempInt, 0, int.MaxValue);
                        }
                        break;

                    case ActionType.IncreasePkPoint:
                        {
                            if (!int.TryParse(param[0], out int tempInt)) { ScriptPoint.Reject($"第 1 个参数「{param[0]}」写错了，停在这一行"); return; }
                            player.PKPoints = (int)Math.Clamp((long)player.PKPoints + tempInt, 0, int.MaxValue);
                        }
                        break;

                    case ActionType.ChangeGender:
                        {
                            switch (player.Info.Gender)
                            {
                                case MirGender.Male:
                                    player.Info.Gender = MirGender.Female;
                                    break;
                                case MirGender.Female:
                                    player.Info.Gender = MirGender.Male;
                                    break;
                            }
                        }
                        break;

                    case ActionType.ChangeHair:
                        {
                            if (param.Count < 1)
                            {
                                player.Info.Hair = (byte)Envir.Random.Next(0, 9);
                            }
                            else
                            {
                                byte.TryParse(param[0], out byte tempByte);

                                if (tempByte >= 0 && tempByte <= 9)
                                {
                                    player.Info.Hair = tempByte;
                                }
                            }
                        }
                        break;

                    case ActionType.ChangeClass:
                        {
                            if (!Enum.TryParse(param[0], true, out MirClass mirClass)) { ScriptPoint.Reject($"第 1 个参数「{param[0]}」写错了，停在这一行"); return; }

                            switch (mirClass)
                            {
                                case MirClass.Warrior:
                                    player.Info.Class = MirClass.Warrior;
                                    break;
                                case MirClass.Taoist:
                                    player.Info.Class = MirClass.Taoist;
                                    break;
                                case MirClass.Wizard:
                                    player.Info.Class = MirClass.Wizard;
                                    break;
                                case MirClass.Assassin:
                                    player.Info.Class = MirClass.Assassin;
                                    break;
                                case MirClass.Archer:
                                    player.Info.Class = MirClass.Archer;
                                    break;
                            }
                        }
                        break;

                    case ActionType.LocalMessage:
                        {
                            ChatType chatType;
                            if (!Enum.TryParse(param[1], true, out chatType)) { ScriptPoint.Reject($"第 2 个参数「{param[1]}」写错了，这一行不执行"); break; }
                            player.ReceiveChat(param[0], chatType);
                        }
                        break;

                    case ActionType.GlobalMessage:
                        {
                            if (!Enum.TryParse(param[1], true, out ChatType chatType)) { ScriptPoint.Reject($"第 2 个参数「{param[1]}」写错了，这一行不执行"); break; }

                            var p = new S.Chat { Message = param[0], Type = chatType };
                            Envir.Broadcast(p);
                        }
                        break;

                    case ActionType.GiveSkill:
                        {
                            byte spellLevel = 0;

                            Spell skill;
                            if (!Enum.TryParse(param[0], true, out skill)) { ScriptPoint.Reject($"第 1 个参数「{param[0]}」写错了，停在这一行"); return; }

                            if (player.Info.Magics.Any(e => e.Spell == skill)) break;

                            if (param.Count > 1)
                                spellLevel = byte.TryParse(param[1], out spellLevel) ? Math.Min((byte)3, spellLevel) : (byte)0;

                            var magic = new UserMagic(skill) { Level = spellLevel };

                            if (magic.Info == null) return;

                            player.Info.Magics.Add(magic);
                            player.SendMagicInfo(magic);
                        }
                        break;

                    case ActionType.RemoveSkill:
                        {
                            if (!Enum.TryParse(param[0], true, out Spell skill)) { ScriptPoint.Reject($"第 1 个参数「{param[0]}」写错了，停在这一行"); return; }

                            if (!player.Info.Magics.Any(e => e.Spell == skill)) break;

                            for (var j = player.Info.Magics.Count - 1; j >= 0; j--)
                            {
                                if (player.Info.Magics[j].Spell != skill) continue;

                                player.Info.Magics.RemoveAt(j);
                                player.Enqueue(new S.RemoveMagic { PlaceId = j });
                            }
                        }
                        break;

                    case ActionType.Goto:
                        {
                            if (NPCScript.TryFlowTarget(param[0], false, out var call) && call.Result.Length > 0)
                            {
                                InvokeFlowSubpage(player, call, null);
                                break;
                            }
                            DelayedAction action = new DelayedAction(DelayedType.NPC, -1, player.NPCObjectID, player.NPCScriptID, "[" + param[0] + "]");
                            ScriptRun.Queue(player, action);
                        }
                        break;

                    case ActionType.Call:
                        {
                            if (!int.TryParse(param[0], out int scriptID)) { ScriptPoint.Reject($"第 1 个参数「{param[0]}」写错了，停在这一行"); return; }

                            var action = new DelayedAction(DelayedType.NPC, -1, player.NPCObjectID, scriptID, "[@MAIN]");
                            ScriptRun.Queue(player, action);
                        }
                        break;

                    case ActionType.Break:
                        {
                            Page.BreakFromSegments = true;
                        }
                        break;

                    case ActionType.CloseNpcDialog:
                        player.Enqueue(new S.NPCResponse { Page = [] });
                        break;

                    case ActionType.Set:
                        {
                            int flagIndex;
                            uint onCheck;
                            if (!int.TryParse(param[0], out flagIndex)) { ScriptPoint.Reject($"第 1 个参数「{param[0]}」写错了，停在这一行"); return; }
                            if (!uint.TryParse(param[1], out onCheck)) { ScriptPoint.Reject($"第 2 个参数「{param[1]}」写错了，停在这一行"); return; }

                            if (flagIndex < 0 || flagIndex >= Globals.FlagIndexCount) { ScriptPoint.Reject($"标记号要在 0 到 {Globals.FlagIndexCount - 1} 之间，停在这一行"); return; }
                            var flagIsOn = Convert.ToBoolean(onCheck);

                            player.Info.Flags[flagIndex] = flagIsOn;

                            for (int f = player.CurrentMap.NPCs.Count - 1; f >= 0; f--)
                            {
                                if (Functions.InRange(player.CurrentMap.NPCs[f].CurrentLocation, player.CurrentLocation, Globals.DataRange))
                                    player.CurrentMap.NPCs[f].CheckVisible(player);
                            }

                            if (flagIsOn) player.CheckNeedQuestFlag(flagIndex);
                        }
                        break;

                    case ActionType.Param1:
                        {
                            if (!int.TryParse(param[1], out int tempInt)) { ScriptPoint.Reject($"第 2 个参数「{param[1]}」写错了，停在这一行"); return; }

                            Param1 = param[0];
                            Param1Instance = tempInt;
                        }
                        break;

                    case ActionType.Param2:
                        {
                            if (!int.TryParse(param[0], out int tempInt)) { ScriptPoint.Reject($"第 1 个参数「{param[0]}」写错了，停在这一行"); return; }

                            Param2 = tempInt;
                        }
                        break;

                    case ActionType.Param3:
                        {
                            if (!int.TryParse(param[0], out int tempInt)) { ScriptPoint.Reject($"第 1 个参数「{param[0]}」写错了，停在这一行"); return; }

                            Param3 = tempInt;
                        }
                        break;

                    case ActionType.Mongen:
                        {
                            if (Param1 == null || Param2 == 0 || Param3 == 0) return;
                            if (!byte.TryParse(param[1], out byte tempByte)) { ScriptPoint.Reject($"第 2 个参数「{param[1]}」写错了，停在这一行"); return; }

                            Map targetmap = Envir.GetMapByNameAndInstance(Param1, Param1Instance);
                            if (targetmap == null) { ScriptPoint.Reject("没有这张地图，停在这一行"); return; }

                            var monInfo = Envir.GetMonsterInfo(param[0]);
                            if (monInfo == null) { ScriptPoint.Reject("没有这种怪，停在这一行"); return; }

                            ScriptPoint.TellWall(targetmap, Param2, Param3, "怪没有刷出来");
                            for (int j = 0; j < tempByte; j++)
                            {
                                MonsterObject monster = MonsterObject.GetMonster(monInfo);
                                if (monster == null) return;
                                monster.Direction = 0;
                                monster.ActionTime = Envir.Time + 1000;
                                monster.Spawn(targetmap, new Point(Param2, Param3));
                            }
                        }
                        break;

                    case ActionType.TimeRecall:
                        {
                            var tempString = "";
                            if (!long.TryParse(param[0], out long tempLong)) { ScriptPoint.Reject($"第 1 个参数「{param[0]}」写错了，停在这一行"); return; }

                            if (param[1].Length > 0) tempString = "[" + param[1] + "]";

                            Map tempMap = player.CurrentMap;
                            Point tempPoint = player.CurrentLocation;

                            var action = new DelayedAction(DelayedType.NPC, Envir.Time + (tempLong * 1000), player.NPCObjectID, player.NPCScriptID, tempString, tempMap, tempPoint);
                            ReplaceTimeRecall(player, action);
                        }
                        break;

                    case ActionType.TimeRecallGroup:
                        {
                            var tempString = "";
                            if (player.GroupMembers == null) return;
                            if (!long.TryParse(param[0], out long tempLong)) { ScriptPoint.Reject($"第 1 个参数「{param[0]}」写错了，停在这一行"); return; }
                            if (param[1].Length > 0) tempString = "[" + param[1] + "]";

                            for (int j = 0; j < player.GroupMembers.Count(); j++)
                            {
                                var groupMember = player.GroupMembers[j];

                                var action = new DelayedAction(DelayedType.NPC, Envir.Time + (tempLong * 1000), player.NPCObjectID, player.NPCScriptID, tempString, player.CurrentMap, player.CurrentLocation);
                                ReplaceTimeRecall(groupMember, action);
                            }
                        }
                        break;

                    case ActionType.BreakTimeRecall:
                        {
                            foreach (DelayedAction ac in player.ActionList.Where(u => u.Type == DelayedType.NPC))
                            {
                                ac.FlaggedToRemove = true;
                            }
                        }
                        break;

                    case ActionType.DelayGoto:
                        {
                            if (!long.TryParse(param[0], out long tempLong)) { ScriptPoint.Reject($"第 1 个参数「{param[0]}」写错了，停在这一行"); return; }

                            var action = new DelayedAction(DelayedType.NPC, Envir.Time + (tempLong * 1000), player.NPCObjectID, player.NPCScriptID, "[" + param[1] + "]", new NPCScript.EtDelay(null, false));
                            ScriptRun.Queue(player, action, Page);
                        }
                        break;

                    case ActionType.GomMovePet: //传送放物、技能宝宝（claude/gom-move-magic-pet）
                        RunGomMovePetAct(player, param, TakeThrowItemOrigin(param, ref pendingItemOrigin));
                        break;
                    case ActionType.MonClear:
                        {
                            if (!int.TryParse(param[1], out int tempInt)) { ScriptPoint.Reject($"第 2 个参数「{param[1]}」写错了，停在这一行"); return; }

                            var targetmap = Envir.GetMapByNameAndInstance(param[0], tempInt);
                            if (targetmap == null) { ScriptPoint.Reject("没有这张地图，停在这一行"); return; }

                            foreach (var cell in targetmap.Cells)
                            {
                                if (cell == null || cell.Objects == null) continue;

                                for (int j = 0; j < cell.Objects.Count(); j++)
                                {
                                    MapObject ob = cell.Objects[j];

                                    if (ob.Race != ObjectType.Monster) continue;
                                    if (ob.Dead) continue;

                                    if (!string.IsNullOrEmpty(param[2]) && string.Compare(param[2], ((MonsterObject)ob).Info.Name, true) != 0)
                                        continue;

                                    ob.Die();
                                }
                            }
                        }
                        break;
                    case ActionType.GroupRecall:
                        {
                            if (player.GroupMembers == null) return;

                            // 进图规则可能当场解散队伍，按出发时的名单走完。
                            foreach (var member in player.GroupMembers.ToArray())
                                member.Teleport(player.CurrentMap, player.CurrentLocation);
                        }
                        break;

                    case ActionType.GroupTeleport:
                        {
                            if (player.GroupMembers == null) return;
                            if (!int.TryParse(param[1], out int tempInt)) { ScriptPoint.Reject($"第 2 个参数「{param[1]}」写错了，停在这一行"); return; }
                            if (!int.TryParse(param[2], out int x)) { ScriptPoint.Reject($"第 3 个参数「{param[2]}」写错了，停在这一行"); return; }
                            if (!int.TryParse(param[3], out int y)) { ScriptPoint.Reject($"第 4 个参数「{param[3]}」写错了，停在这一行"); return; }

                            var targetmap = Envir.GetMapByNameAndInstance(param[0], tempInt);
                            if (targetmap == null) { ScriptPoint.Reject("没有这张地图，停在这一行"); return; }

                            if (x != 0 && y != 0) ScriptPoint.TellMoveWall(targetmap, x, y);
                            foreach (var member in player.GroupMembers.ToArray())
                            {
                                if (x == 0 || y == 0)
                                    member.TeleportRandom(200, 0, targetmap);
                                else
                                    member.Teleport(targetmap, new Point(x, y));
                            }
                        }
                        break;

                    case ActionType.Mov:
                        {
                            string value = param[0];
                            AddVariable(player, value, param[1]);
                        }
                        break;

                    case ActionType.Calc:
                        {
                            int left;
                            int right;

                            bool resultLeft = int.TryParse(param[0], out left);
                            bool resultRight = int.TryParse(param[2], out right);

                            if (resultLeft && resultRight)
                            {
                                try
                                {
                                    if (param[1] == "/" && (right == 0 || (right == -1 && left == int.MinValue)))
                                        throw new ScriptStopException($"除数不能是 {right}，只停这一次");
                                    int result = Calculate(param[1], left, right);
                                    AddVariable(player, param[3].Replace("-", ""), result.ToString());
                                }
                                catch (OverflowException)
                                {
                                    ScriptPoint.RejectNumber(ScriptVars.TooLarge);
                                }
                                catch (ArgumentException)
                                {
                                    MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.IncorrectOperatorPage), param[1], Key));
                                }
                            }
                            else if (IsWholeNumber(param[0]) && IsWholeNumber(param[2]))
                            {
                                ScriptPoint.RejectNumber(ScriptVars.TooLarge); //两边都是数，但超过 21 亿，不能当文字接起来
                            }
                            else
                            {
                                AddVariable(player, param[3].Replace("-", ""), param[0] + param[2]);
                            }
                        }
                        break;

                    case ActionType.GiveBuff:
                        {
                            if (!Enum.IsDefined(typeof(BuffType), param[0])) { ScriptPoint.Reject($"第 1 个参数「{param[0]}」写错了，停在这一行"); return; }

                            int.TryParse(param[1], out int duration);
                            bool.TryParse(param[2], out bool infinite);
                            bool.TryParse(param[3], out bool visible);
                            bool.TryParse(param[4], out bool stackable);

                            player.AddBuff((BuffType)(byte)Enum.Parse(typeof(BuffType), param[0], true), player, (long)Settings.Second * duration, new Stats(), visible);
                        }
                        break;

                    case ActionType.RemoveBuff:
                        {
                            if (!Enum.IsDefined(typeof(BuffType), param[0])) { ScriptPoint.Reject($"第 1 个参数「{param[0]}」写错了，停在这一行"); return; }

                            BuffType bType = (BuffType)(byte)Enum.Parse(typeof(BuffType), param[0]);

                            player.RemoveBuff(bType);
                        }
                        break;

                    case ActionType.AddToGuild:
                        {
                            if (param.Count == 0)
                                player.ReceiveChat("招募的行会名设置有误，你未加入行会。请联系管理员。", ChatType.System);
                            else if (player.MyGuild != null)
                                player.ReceiveChat("你已经有行会了。", ChatType.System);
                            else if (Envir.GetGuild(param[0]) is not { } guild)
                            {
                                ScriptPoint.Reject(string.IsNullOrWhiteSpace(param[0]) ? "招募的行会名为空" : $"找不到行会「{param[0]}」");
                                player.ReceiveChat("招募的行会不存在，你未加入行会。请联系管理员。", ChatType.System);
                            }
                            else
                            {
                                player.PendingGuildInvite = guild;
                                player.GuildInvite(true);
                                if (player.MyGuild == guild && player.Info.GuildIndex == guild.Guildindex) break;
                            }

                            // 未入会时，名单、成功对话和本段预排的跳转都不能生效。正常的满员、行会战等提示由 GuildInvite 发送。
                            costFailed = true;
                            ScriptRun.DropSegmentJumps();
                            return;
                        }

                    case ActionType.RemoveFromGuild:
                        {
                            if (player.MyGuild == null) return;

                            if (player.MyGuildRank == null) return;

                            if (player.MyGuild.Name == Settings.NewbieGuild) player.RemoveBuff(BuffType.Newbie);
                            if (player.HasBuff(BuffType.Guild)) player.RemoveBuff(BuffType.Guild);

                            player.MyGuild.DeleteMember(player, player.Name);
                        }
                        break;

                    case ActionType.RefreshEffects:
                        {
                            player.SetLevelEffects();
                            var p = new S.ObjectLevelEffects { ObjectID = player.ObjectID, LevelEffects = player.LevelEffects };
                            player.Enqueue(p);
                            player.Broadcast(p);
                        }
                        break;

                    case ActionType.CanGainExp:
                        {
                            if (bool.TryParse(param[0], out bool allowed))
                                player.CanGainExp = allowed;
                            else if (param[0] is "0" or "1")
                                player.CanGainExp = param[0] == "1";
                        }
                        break;

                    case ActionType.ComposeMail:
                        {
                            invalidDraft = param.Count != 2;
                            mailInfo = null;
                            if (invalidDraft) break;
                            if (string.IsNullOrWhiteSpace(param[0]) || string.IsNullOrWhiteSpace(param[1]) || param[0].Length > 500)
                            {
                                invalidDraft = true;
                                ScriptPoint.Reject("草稿发件人和正文不能为空，正文最多 500 字");
                                break;
                            }
                            mailInfo = new MailInfo(player.Info.Index, false) { Sender = param[1], Message = param[0] };
                        }
                        break;
                    case ActionType.AddMailGold:
                    case ActionType.AddMailItem:
                        if (!AppendMailReward(mailInfo, param, act.Type == ActionType.AddMailItem))
                            invalidDraft = true;
                        break;

                    case ActionType.SendMail:
                        {
                            if (etMail != null)
                            {
                                etMail = null;
                                SendEtMail(player, new(), null);
                                break;
                            }
                            if (invalidDraft)
                            {
                                mailInfo = null;
                                invalidDraft = false;
                                break;
                            }
                            if (mailInfo == null || mailInfo.Sent)
                            {
                                ScriptPoint.Reject("SENDMAIL 需要一封尚未发出的 COMPOSEMAIL 草稿");
                                break;
                            }
                            mailInfo.Send();
                        }
                        break;

                    case ActionType.GroupGoto:
                        {
                            if (player.GroupMembers == null) return;

                            for (int j = 0; j < player.GroupMembers.Count(); j++)
                            {
                                var action = new DelayedAction(DelayedType.NPC, Envir.Time, player.NPCObjectID, player.NPCScriptID, "[" + param[0] + "]");
                                ScriptRun.Queue(player.GroupMembers[j], action, Page);
                            }
                        }
                        break;

                    case ActionType.EnterMap:
                        {
                            if (!player.NPCData.TryGetValue("NPCMoveMap", out object _npcMoveMap) || !player.NPCData.TryGetValue("NPCMoveCoord", out object _npcMoveCoord)) return;

                            player.Teleport((Map)_npcMoveMap, (Point)_npcMoveCoord, false);

                            player.NPCData.Remove("NPCMoveMap");
                            player.NPCData.Remove("NPCMoveCoord");
                        }
                        break;

                    case ActionType.MakeWeddingRing:
                        {
                            player.MakeWeddingRing();
                        }
                        break;

                    case ActionType.ForceDivorce:
                        {
                            player.NPCDivorce();
                        }
                        break;

                    case ActionType.LoadValue:
                        {
                            string val = param[0];
                            string filePath = param[1];
                            string header = param[2];
                            string key = param[3];

                            InIReader reader = new InIReader(filePath);
                            string loadedString = reader.ReadString(header, key, "");

                            if (loadedString == "") break;
                            AddVariable(player, val, loadedString);
                        }
                        break;

                    case ActionType.SaveValue:
                        {
                            string filePath = param[0];
                            string header = param[1];
                            string key = param[2];
                            string val = param[3];

                            InIReader reader = new InIReader(filePath);
                            reader.Write(header, key, val);
                        }
                        break;
                    case ActionType.ConquestGuard:
                        {
                            if (!int.TryParse(param[0], out int tempInt)) { ScriptPoint.Reject($"第 1 个参数「{param[0]}」写错了，停在这一行"); return; }
                            var conquest = Envir.Conquests.FirstOrDefault(z => z.Info.Index == tempInt);
                            if (conquest == null) { ScriptPoint.Reject($"找不到城堡编号 {tempInt}"); return; }

                            if (!int.TryParse(param[1], out tempInt)) { ScriptPoint.Reject($"第 2 个参数「{param[1]}」写错了，停在这一行"); return; }
                            ConquestGuildArcherInfo conquestArcher = conquest.ArcherList.FirstOrDefault(z => z.Index == tempInt);
                            if (conquestArcher == null) { ScriptPoint.Reject($"城堡 {conquest.Info.Index} 找不到守兵编号 {tempInt}"); return; }

                            if (conquestArcher.ArcherMonster != null)
                                if (!conquestArcher.ArcherMonster.Dead) return;

                            if (player.IsGM)
                            {
                                conquestArcher.Spawn(true);
                            }
                            else
                            {
                                if (!TryPayCastleRepair(player, conquest, conquestArcher.GetRepairCost(),
                                    () => conquestArcher.Spawn(true), () => conquestArcher.ArcherMonster is { Dead: false, Node: not null })) return;
                            }
                        }
                        break;
                    case ActionType.ConquestGate:
                        {
                            if (!int.TryParse(param[0], out int tempInt)) { ScriptPoint.Reject($"第 1 个参数「{param[0]}」写错了，停在这一行"); return; }
                            var conquest = Envir.Conquests.FirstOrDefault(z => z.Info.Index == tempInt);
                            if (conquest == null) { ScriptPoint.Reject($"找不到城堡编号 {tempInt}"); return; }

                            if (!int.TryParse(param[1], out tempInt)) { ScriptPoint.Reject($"第 2 个参数「{param[1]}」写错了，停在这一行"); return; }
                            ConquestGuildGateInfo conquestGate = conquest.GateList.FirstOrDefault(z => z.Index == tempInt);
                            if (conquestGate == null) { ScriptPoint.Reject($"城堡 {conquest.Info.Index} 找不到城门编号 {tempInt}"); return; }
                            if (!conquestGate.NeedsRepair) break;

                            if (player.IsGM)
                                conquestGate.Repair();
                            else if (!TryPayCastleRepair(player, conquest, conquestGate.GetRepairCost(), conquestGate.Repair,
                                () => !conquestGate.NeedsRepair && conquestGate.Gate?.Node != null))
                                return;
                        }
                        break;
                    case ActionType.ConquestWall:
                        {
                            if (!int.TryParse(param[0], out int tempInt)) { ScriptPoint.Reject($"第 1 个参数「{param[0]}」写错了，停在这一行"); return; }
                            var conquest = Envir.Conquests.FirstOrDefault(z => z.Info.Index == tempInt);
                            if (conquest == null) { ScriptPoint.Reject($"找不到城堡编号 {tempInt}"); return; }

                            if (!int.TryParse(param[1], out tempInt)) { ScriptPoint.Reject($"第 2 个参数「{param[1]}」写错了，停在这一行"); return; }
                            ConquestGuildWallInfo conquestWall = conquest.WallList.FirstOrDefault(z => z.Index == tempInt);
                            if (conquestWall == null) { ScriptPoint.Reject($"城堡 {conquest.Info.Index} 找不到城墙编号 {tempInt}"); return; }
                            if (!conquestWall.NeedsRepair) break;

                            if (player.IsGM)
                                conquestWall.Repair();
                            else if (!TryPayCastleRepair(player, conquest, conquestWall.GetRepairCost(), conquestWall.Repair,
                                () => !conquestWall.NeedsRepair && conquestWall.Wall?.Node != null))
                                return;
                        }
                        break;
                    case ActionType.ConquestSiege:
                        {
                            if (!int.TryParse(param[0], out int tempInt)) { ScriptPoint.Reject($"第 1 个参数「{param[0]}」写错了，停在这一行"); return; }
                            var conquest = Envir.Conquests.FirstOrDefault(z => z.Info.Index == tempInt);
                            if (conquest == null) { ScriptPoint.Reject($"找不到城堡编号 {tempInt}"); return; }

                            if (!int.TryParse(param[1], out tempInt)) { ScriptPoint.Reject($"第 2 个参数「{param[1]}」写错了，停在这一行"); return; }
                            ConquestGuildSiegeInfo conquestSiege = conquest.SiegeList.FirstOrDefault(z => z.Index == tempInt);
                            if (conquestSiege == null) { ScriptPoint.Reject($"城堡 {conquest.Info.Index} 找不到器械编号 {tempInt}"); return; }
                            if (!conquestSiege.NeedsRepair) break;

                            if (player.IsGM)
                                conquestSiege.Repair();
                            else if (!TryPayCastleRepair(player, conquest, conquestSiege.GetRepairCost(), conquestSiege.Repair,
                                () => !conquestSiege.NeedsRepair && conquestSiege.Gate?.Node != null))
                                return;
                        }
                        break;
                    case ActionType.TakeConquestGold:
                        {
                            if (!TryScriptCastleNumber(param[0], out var conquest)) return;

                            if (player.MyGuild != null && player.MyGuild.Guildindex == conquest.GuildInfo.Owner)
                            {
                                if (conquest.TreasuryLocked(player)) return;
                                uint withdraw = Math.Min(conquest.GuildInfo.GoldStorage, uint.MaxValue - player.MyGuild.Gold);
                                if (withdraw == 0) return;

                                player.MyGuild.Gold += withdraw;
                                conquest.GuildInfo.GoldStorage -= withdraw;
                                player.MyGuild.NeedSave = true;
                                conquest.GuildInfo.NeedSave = true;
                                player.MyGuild.SendServerPacket(new S.GuildStorageGoldChange { Type = 3, Amount = withdraw });
                            }
                        }
                        break;
                    case ActionType.SetConquestRate:
                        {
                            if (!TryScriptCastleNumber(param[0], out var conquest)) return;
                            if (!byte.TryParse(param[1], out byte tempByte))
                            {
                                ScriptPoint.Reject("城堡税率须为 0 至 255 的整数");
                                return;
                            }
                            if (player.MyGuild != null && player.MyGuild.Guildindex == conquest.GuildInfo.Owner)
                            {
                                conquest.GuildInfo.NPCRate = tempByte;
                                conquest.GuildInfo.NeedSave = true;
                            }
                        }
                        break;
                    case ActionType.StartConquest:
                        {
                            if (!TryScriptCastleNumber(param[0], out var conquest)) return;

                            if (!conquest.WarIsOn)
                            {
                                conquest.StartType = ConquestType.Forced;
                                conquest.StartWar(conquest.GameType);

                                MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.WarStarted), conquest.Info.Name));

                            }
                            else
                            {
                                conquest.WarIsOn = false;

                                MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.WarStopped), conquest.Info.Name));
                            }

                            foreach (var pl in Envir.Players)
                            {
                                if (conquest.WarIsOn)
                                {
                                    pl.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.WarStarted), conquest.Info.Name), ChatType.System);
                                }
                                else
                                {
                                    pl.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.WarStopped), conquest.Info.Name), ChatType.System);
                                }

                                pl.BroadcastInfo();
                            }

                        }
                        break;
                    case ActionType.ScheduleConquest:
                        {
                            if (!TryScriptCastleNumber(param[0], out var conquest)) return;

                            if (player.MyGuild != null && player.MyGuild.Guildindex != conquest.GuildInfo.Owner && !conquest.WarIsOn)
                            {
                                conquest.GuildInfo.AttackerID = player.MyGuild.Guildindex;
                                conquest.GuildInfo.NeedSave = true;
                            }
                        }
                        break;
                    case ActionType.OpenGate:
                        {
                            if (!int.TryParse(param[0], out int tempInt)) { ScriptPoint.Reject($"第 1 个参数「{param[0]}」写错了，停在这一行"); return; }
                            var Conquest = Envir.Conquests.FirstOrDefault(z => z.Info.Index == tempInt);
                            if (Conquest == null) return;

                            if (!int.TryParse(param[1], out tempInt)) { ScriptPoint.Reject($"第 2 个参数「{param[1]}」写错了，停在这一行"); return; }
                            ConquestGuildGateInfo OpenGate = Conquest.GateList.FirstOrDefault(z => z.Index == tempInt);
                            if (OpenGate == null) return;
                            if (OpenGate.Gate == null) return;
                            OpenGate.Gate.OpenDoor();
                        }
                        break;
                    case ActionType.CloseGate:
                        {
                            if (!int.TryParse(param[0], out int tempInt)) { ScriptPoint.Reject($"第 1 个参数「{param[0]}」写错了，停在这一行"); return; }
                            var conquest = Envir.Conquests.FirstOrDefault(z => z.Info.Index == tempInt);
                            if (conquest == null) return;

                            if (!int.TryParse(param[1], out tempInt)) { ScriptPoint.Reject($"第 2 个参数「{param[1]}」写错了，停在这一行"); return; }
                            ConquestGuildGateInfo CloseGate = conquest.GateList.FirstOrDefault(z => z.Index == tempInt);
                            if (CloseGate == null) return;
                            if (CloseGate.Gate == null) return;
                            CloseGate.Gate.CloseDoor();
                        }
                        break;
                    case ActionType.OpenBrowser:
                        {
                            player.Enqueue(new S.OpenBrowser { Url = param[0] });
                        }
                        break;
                    case ActionType.GetRandomText:
                        {
                            string randomTextPath = Path.Combine(Settings.NPCPath, param[0]);
                            if (!File.Exists(randomTextPath))
                            {
                                MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.RandomTextFileNotExist), randomTextPath));
                            }
                            else
                            {
                                var lines = File.ReadAllLines(randomTextPath);
                                if (lines.Length == 0)
                                {
                                    ScriptPoint.Reject($"随机文本是空的：{param[0]}");
                                    break;
                                }
                                int index = Envir.Random.Next(0, lines.Length);
                                string randomText = lines[index];
                                AddVariable(player, param[1], randomText);
                            }
                        }
                        break;
                    case ActionType.PlaySound:
                        {
                            if (!int.TryParse(param[0], out int soundID)) { ScriptPoint.Reject($"第 1 个参数「{param[0]}」写错了，这一行不执行"); break; }
                            player.Enqueue(new S.PlaySound { Sound = soundID });
                        }
                        break;

                    case ActionType.SetTimer:
                        {
                            if (!int.TryParse(param[1], out int seconds) || !byte.TryParse(param[2], out byte type)) { ScriptPoint.Reject($"第 3 个参数「{param[2]}」写错了，停在这一行"); return; }

                            bool.TryParse(param[3], out bool global);

                            if (seconds < 0) seconds = 0;

                            if (global)
                            {
                                var timerKey = "_-" + param[0];

                                Envir.Timers[timerKey] = new Timer(timerKey, seconds, type);
                            }
                            else
                            {
                                player.SetTimer(param[0], seconds, type);
                            }
                        }
                        break;
                    case ActionType.ExpireTimer:
                        {
                            var globalTimerKey = "_-" + param[0];

                            if (Envir.Timers.ContainsKey(globalTimerKey))
                            {
                                Envir.Timers.Remove(globalTimerKey);
                            }

                            player.ExpireTimer(param[0]);
                        }
                        break;
                    case ActionType.UnequipItem:
                        {
                            var slot = param[0];

                            for (int e = 0; e < player.Info.Equipment.Length; e++)
                            {
                                var item = player.Info.Equipment[e];

                                if (item == null) continue;

                                var slotName = (EquipmentSlot)e;

                                if (!string.IsNullOrEmpty(slot) && slot.ToLower() != slotName.ToString().ToLower()) continue;

                                if (!player.CanRemoveItem(MirGridType.Inventory, item) || item.Cursed || item.WeddingRing != -1) continue;

                                for (int k = 0; k < player.Info.Inventory.Length; k++)
                                {
                                    var freeSlot = player.Info.Inventory[k];

                                    if (freeSlot != null) continue;

                                    player.Info.Equipment[e] = null;
                                    player.Info.Inventory[k] = item;

                                    player.Report.ItemMoved(item, MirGridType.Equipment, MirGridType.Inventory, e, k);

                                    break;
                                }
                            }

                            S.UserSlotsRefresh packet = new S.UserSlotsRefresh
                            {
                                Inventory = new UserItem[player.Info.Inventory.Length],
                                Equipment = new UserItem[player.Info.Equipment.Length],
                            };

                            player.Info.Inventory.CopyTo(packet.Inventory, 0);
                            player.Info.Equipment.CopyTo(packet.Equipment, 0);

                            player.Enqueue(packet);

                            player.RefreshStats();
                        }
                        break;

                    case ActionType.GTAllRecall:
                        if (player.MyGuild == null)
                        {
                            player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.SummonGuildMembersMustBeInGuild), ChatType.System);
                            return;
                        }
                        if (player.MyGuildRank.Index != 0)
                        {
                            player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.GuildLeaderSummonMembers), player.MyGuild.Name), ChatType.System);
                            return;
                        }
                        //ok were confident the player has a guild and is rank 0 (which we assume is leader)
                        foreach (PlayerObject ob in Envir.Players) //thers no accessable member list from the player.myguild....hmmm ok we will look at all players curently online
                        {
                            if (ob == null)
                            {
                                continue;//ignore people that dont exist, shouldnt happen but lets check for it
                            }
                            if (ob.Connection == null)
                            {
                                continue; //really shouldnt be needed but better safe than sorry
                            }
                            if (ob.Connection.Stage != GameStage.Game)
                            {
                                continue; //shouldnt be needed but lets make sure the player is in game
                            }
                            if (ob.MyGuild == null)
                            {
                                continue; //they aint in a guild? lets not check them further (oops)
                            }
                            if (ob.MyGuild.Name != player.MyGuild.Name)
                            {
                                continue; //not in my guild?who wants you!?
                            }
                            if (ob.Name == player.Name)
                            {
                                continue;//dont try to recall yourself
                            }
                            ob.Teleport(player.CurrentMap, new Point(player.CurrentLocation.X + Envir.Random.Next(4), player.CurrentLocation.Y + Envir.Random.Next(4)));
                            ob.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouHaveBeenSummoned)+player.Name, ChatType.System);
                        }
                        break;

                    case ActionType.GTRecall:
                        if (player.MyGuild == null)
                        {
                            player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.SummonGuildMemberRequiresGuild), ChatType.System);
                            return;
                        }
                        if (player.MyGuildRank.Index != 0)
                        {
                            player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.LeaderMaySummonMembers), player.MyGuild.Name), ChatType.System);
                            return;
                        }
                        PlayerObject guildmember = Envir.GetPlayer(param[0]);
                        if (guildmember == null)
                        {
                            player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ICanNotSummonNotExist), param[0]), ChatType.System);
                            return;
                        }
                        if (guildmember.Connection == null)
                        {
                            player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ICannotSummon), param[0]), ChatType.System);
                            continue; //really shouldnt be needed but better safe than sorry
                        }
                        if (guildmember.Connection.Stage != GameStage.Game)
                        {
                            player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerNotInGame), param[0]), ChatType.System);
                            return;
                        }
                        if (guildmember.MyGuild == null)
                        {
                            player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerNotInGuild), param[0]), ChatType.System);
                            return;
                        }
                        if (guildmember.MyGuild.Name != player.MyGuild.Name)
                        {
                            player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerNotInGuildButInAnother), param[0], player.MyGuild.Name, guildmember.MyGuild.Name), ChatType.System);
                            return;
                        }
                        guildmember.Teleport(player.CurrentMap, new Point(player.CurrentLocation.X + Envir.Random.Next(4), player.CurrentLocation.Y + Envir.Random.Next(4)));
                        guildmember.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.YouHaveBeenSummonedBy), player.Name), ChatType.System);
                        break;

                    case ActionType.GTSale:
                        if (player.MyGuild == null)
                            return;

                        if (player.MyGuildRank.Index != 0 || player.CurrentMap.Info.GTIndex != player.MyGuild.GTIndex)
                        {
                            player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.LeaderInitiateSale), player.MyGuild.Name), ChatType.System);
                            return;
                        }

                        if (!int.TryParse(param[0], out int saleprice))
                            return;


                        if (saleprice < 2000000)
                        {
                            player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.MinimumSalePriceMustBe2000000), ChatType.System);
                            return;
                        }

                        if (!player.MyGuild.GTForSale(player, saleprice))
                            return;

                        player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.TerritoryListedForSale), ChatType.System);
                        break;

                    case ActionType.GTCancelSale:
                        if (player.MyGuild == null)
                            return;

                        if (player.MyGuildRank.Index != 0 || player.CurrentMap.Info.GTIndex != player.MyGuild.GTIndex)
                        {
                            player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.OnlyLeaderMayCancelSale), player.MyGuild.Name), ChatType.System);
                            return;
                        }

                        if (!player.MyGuild.EndGTSale(player))
                            return;

                        player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.TerritorySaleCancelled), ChatType.System);
                        break;

                    case ActionType.RollDie:
                        {
                            bool.TryParse(param[1], out bool autoRoll);

                            var result = Envir.Random.Next(1, 7);

                            S.Roll p = new S.Roll { Type = 0, Page = param[0], AutoRoll = autoRoll, Result = result };

                            player.NPCData["NPCRollResult"] = result;
                            player.Enqueue(p);
                            player.NpcAwaitsReply = true;
                        }
                        break;
                    case ActionType.RollYut:
                        {
                            bool.TryParse(param[1], out bool autoRoll);

                            var result = Envir.Random.Next(1, 7);

                            S.Roll p = new S.Roll { Type = 1, Page = param[0], AutoRoll = autoRoll, Result = result };

                            player.NPCData["NPCRollResult"] = result;
                            player.Enqueue(p);
                            player.NpcAwaitsReply = true;
                        }
                        break;
                    case ActionType.Drop:
                        {
                            var path = param[0];
                            var drops = new List<DropInfo>();
                            DropInfo.Load(drops, "NPC", path, 0, false);

                            foreach (var drop in drops)
                            {
                                var reward = drop.AttemptDrop(player?.Stats[Stat.ItemDropRatePercent] ?? 0, player?.Stats[Stat.GoldDropRatePercent] ?? 0, 1, player);

                                if (reward != null)
                                {
                                    if (reward.Gold > 0)
                                    {
                                        player.GainGold(reward.Gold);
                                    }

                                    foreach (var dropItem in reward.Items)
                                    {
                                        UserItem item = Envir.CreateDropItem(dropItem);

                                        if (item == null) continue;

                                        if (player != null && player.Race == ObjectType.Player)
                                        {
                                            PlayerObject ob = (PlayerObject)player;

                                            if (ob.CheckGroupQuestItem(item))
                                            {
                                                continue;
                                            }
                                        }

                                        if (drop.QuestRequired) continue;

                                        if (player is PlayerObject receiver)
                                        {
                                            receiver.GainOrMail([item]);
                                        }
                                        else if (player.CanGainItem(item))
                                        {
                                            player.GainItem(item);
                                        }
                                    }
                                }
                            }
                        }
                        break;
                    case ActionType.ReviveHero:
                        player.ReviveHero();
                        break;
                    case ActionType.SealHero:
                        player.SealHero();
                        break;
                    case ActionType.DeleteHero:
                        player.DeleteHero();
                        break;
                    case ActionType.HeroGiveSkill:
                        {
                            if (player.Hero == null || player.Hero.Info == null) return;

                            byte spellLevel = 0;

                            Spell skill;
                            if (!Enum.TryParse(param[0], true, out skill)) return;

                            if (player.Hero.Info.Magics.Any(e => e.Spell == skill)) break;

                            if (param.Count > 1)
                                spellLevel = byte.TryParse(param[1], out spellLevel) ? Math.Min((byte)3, spellLevel) : (byte)0;

                            var magic = new UserMagic(skill) { Level = spellLevel };

                            if (magic.Info == null) return;

                            player.Hero.Info.Magics.Add(magic);
                            player.Hero.SendMagicInfo(magic);
                        }
                        break;
                    case ActionType.HeroRemoveSkill:
                        {
                            if (player.Hero == null || player.Hero.Info == null) return;

                            if (!Enum.TryParse(param[0], true, out Spell skill)) return;

                            if (!player.Hero.Info.Magics.Any(e => e.Spell == skill)) break;

                            for (var j = player.Hero.Info.Magics.Count - 1; j >= 0; j--)
                            {
                                if (player.Hero.Info.Magics[j].Spell != skill) continue;

                                player.Hero.Info.Magics.RemoveAt(j);
                                player.Hero.Enqueue(new S.RemoveMagic { PlaceId = j });
                            }
                        }
                        break;
                    case ActionType.ConquestRepairAll:
                        {
                            if (!player.IsGM)
                            {
                                player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouNotGMCommandDisabled), ChatType.System);
                                MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.GMCommandConquestRepairAllNonGMInvoked), player.Name));
                                return;
                            }

                            if (!int.TryParse(param[0], out int tempInt)) { ScriptPoint.Reject($"第 1 个参数「{param[0]}」写错了，停在这一行"); return; }
                            var conquest = Envir.Conquests.FirstOrDefault(z => z.Info.Index == tempInt);
                            if (conquest == null) return;

                            MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ConquestRepairAllInvokedByGM), player.Name, player.Info.AccountInfo.Index));
                            MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.Conquest), conquest.Info.Name));

                            if (conquest.Guild != null)
                            {
                                MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.OwnerName), conquest.Guild.Name));
                            }
                            else
                            {
                                MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoCurrentOwner));
                            }

                            int _fixed = 0;
                            foreach (ConquestGuildArcherInfo archer in conquest.ArcherList)
                            {
                                if (archer.ArcherMonster != null &&
                                    archer.ArcherMonster.Dead)
                                {
                                    archer.Spawn(true);
                                    _fixed++;
                                }
                            }
                            player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ArchersRepaired), _fixed, conquest.ArcherList.Count), ChatType.System);
                            MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ArchersRepaired), _fixed, conquest.ArcherList.Count));

                            _fixed = 0;
                            foreach (ConquestGuildGateInfo conquestGate in conquest.GateList)
                            {
                                if (conquestGate != null)
                                {
                                    conquestGate.Repair();
                                    _fixed++;
                                }
                            }
                            player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.GatesRepaired), _fixed, conquest.GateList.Count), ChatType.System);
                            MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.GatesRepaired), _fixed, conquest.GateList.Count));

                            _fixed = 0;
                            foreach (ConquestGuildWallInfo conquestWall in conquest.WallList)
                            {
                                if (conquestWall != null)
                                {
                                    conquestWall.Repair();
                                    _fixed++;
                                }
                            }
                            player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.WallsRepaired), _fixed, conquest.WallList.Count), ChatType.System);
                            MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.WallsRepaired), _fixed, conquest.WallList.Count));

                            _fixed = 0;
                            foreach (ConquestGuildSiegeInfo conquestSiege in conquest.SiegeList)
                            {
                                if (conquestSiege != null)
                                {
                                    conquestSiege.Repair();
                                    _fixed++;
                                }
                            }
                            player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.SiegesRepaired), _fixed, conquest.SiegeList.Count), ChatType.System);
                            MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.SiegesRepaired), _fixed, conquest.SiegeList.Count));

                            break;
                        }
                }
                // 同段已经给出过东西或宝宝时，不能因后一样失败而免掉后面的收取。
                if (giftFailed && !rewardGiven && i < lastCost)
                {
                    costFailed = true;
                    ScriptRun.DropSegmentJumps();
                    player.ReceiveChat("奖励没能发放，后面的收取已停止，请联系管理员。", ChatType.System);
                    return;
                }
                if (ScriptPoint.CostFailed)
                {
                    costFailed = true;
                    ScriptRun.DropSegmentJumps();
                    player.ReceiveChat(ScriptPoint.StopTip, ChatType.System);
                    return;
                }
            }
        }
        private void Act(IList<NPCActions> acts, MonsterObject monster)
        {
            ItemInstanceStore.Origin pendingItemOrigin = null;
            for (var i = 0; i < acts.Count; i++)
            {
                NPCActions act = acts[i];
                using var scriptLocation = act.Source.Enter();
                ScriptRun.Step();
                if (act.Type == ActionType.SetRankLevelName)
                {
                    ScriptPoint.Reject("SETRANKLEVELNAME 需要玩家，不能在这里设置名字");
                    continue;
                }
                if (act.Type == ActionType.ClassicGom && !ScriptPoint.Reject("这里没有玩家，这条命令用不了")) continue; //claude/gom-cmd2-basic
                List<string> param = act.Params.Select(t => FindVariable(monster, t)).ToList();

                for (int j = 0; j < param.Count; j++)
                {
                    var parts = param[j].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

                    if (parts.Length == 0) continue;

                    foreach (var part in parts)
                    {
                        param[j] = param[j].Replace(part, ReplaceValue(monster, part));
                    }
                }

                if (act.Type == ActionType.ScriptVisual)
                {
                    RunVisualAct(null, param, monster);
                    continue;
                }
                if (act.Type == ActionType.MonsterExtension)
                {
                    RunMonsterExtension(null, param, monster);
                    continue;
                }
                switch (act.Type)
                {
                    case ActionType.ScriptVar: //持久变量，只有全局变量有意义（feature-script-vars）
                        ScriptVars.Act(null, param, Key);
                        break;
                    case ActionType.ScriptLang: //脚本语言补强（claude/script-lang）
                        RunScriptLangAct(null, param);
                        break;
                    case ActionType.VarsFetch: //取数到变量、读写别人变量（claude/gom-vars-fetch）
                        RunVarsFetchAct(null, param);
                        break;
                    case ActionType.ClassicGomWorld:
                        if (!RunClassicGomAct(null, act, param)) return;
                        break;
                    case ActionType.GomMapMonster:
                        RunMapMonsterAct(null, param);
                        break;
                    case ActionType.GomGuildCastle:
                        RunGuildCastleAct(null, param);
                        break;
                    case ActionType.GomSlaveRest:
                        RunSlaveRestAct(null, param);
                        break;
                    case ActionType.GomFlowFiles:
                        if (RunFlowFileAct(null, param)) return;
                        break;
                    case ActionType.GomHero:
                        ActHeroScript(null, param);
                        break;
                    case ActionType.GomFile: //文本读写、名单、触发页面命令（claude/gom-file-triggers）
                        RunGomFileAct(null, param);
                        break;
                    case ActionType.MainButton: //主界面常驻按钮：没有玩家时只能改全服（claude/main-buttons）
                        MainButtons.Act(null, param, Key);
                        break;
                    case ActionType.GomAdmin: //管人和倍率：没有玩家时只能踢人、改地图倍率（claude/gom-admin-rates）
                        RunGomAdminActGlobal(param);
                        break;
                    case ActionType.GiveHP:
                        {
                            if (!int.TryParse(param[0], out int tempInt)) { ScriptPoint.Reject($"第 1 个参数「{param[0]}」写错了，停在这一行"); return; }
                            monster.ChangeHP(tempInt);
                        }
                        break;
                    case ActionType.GlobalMessage:
                        {
                            if (!Enum.TryParse(param[1], true, out ChatType chatType)) { ScriptPoint.Reject($"第 2 个参数「{param[1]}」写错了，这一行不执行"); break; }

                            var p = new S.Chat { Message = param[0], Type = chatType };
                            Envir.Broadcast(p);
                        }
                        break;

                    /* //mobs have no real "delayed" npc code so not added this yet
                                        case ActionType.Goto:
                                            DelayedAction action = new DelayedAction(DelayedType.NPC, -1, player.NPCID, "[" + param[0] + "]");
                                            player.ActionList.Add(action);
                                            break;
                    */
                    case ActionType.Break:
                        {
                            Page.BreakFromSegments = true;
                        }
                        break;

                    case ActionType.Param1:
                        {
                            if (!int.TryParse(param[1], out int tempInt)) { ScriptPoint.Reject($"第 2 个参数「{param[1]}」写错了，停在这一行"); return; }

                            Param1 = param[0];
                            Param1Instance = tempInt;
                        }
                        break;

                    case ActionType.Param2:
                        {
                            if (!int.TryParse(param[0], out int tempInt)) { ScriptPoint.Reject($"第 1 个参数「{param[0]}」写错了，停在这一行"); return; }

                            Param2 = tempInt;
                        }
                        break;

                    case ActionType.Param3:
                        {
                            if (!int.TryParse(param[0], out int tempInt)) { ScriptPoint.Reject($"第 1 个参数「{param[0]}」写错了，停在这一行"); return; }

                            Param3 = tempInt;
                        }
                        break;

                    case ActionType.Mongen:
                        {
                            if (Param1 == null || Param2 == 0 || Param3 == 0) return;
                            if (!byte.TryParse(param[1], out byte tempByte)) { ScriptPoint.Reject($"第 2 个参数「{param[1]}」写错了，停在这一行"); return; }

                            var map = Envir.GetMapByNameAndInstance(Param1, Param1Instance);
                            if (map == null) { ScriptPoint.Reject("没有这张地图，停在这一行"); return; }

                            var monInfo = Envir.GetMonsterInfo(param[0]);
                            if (monInfo == null) { ScriptPoint.Reject("没有这种怪，停在这一行"); return; }

                            ScriptPoint.TellWall(map, Param2, Param3, "怪没有刷出来");
                            for (int j = 0; j < tempByte; j++)
                            {
                                MonsterObject mob = MonsterObject.GetMonster(monInfo);
                                if (mob == null) return;
                                mob.Direction = 0;
                                mob.ActionTime = Envir.Time + 1000;
                                mob.Spawn(map, new Point(Param2, Param3));
                            }
                        }
                        break;
                    case ActionType.GomMovePet: //传送放物、技能宝宝：没有玩家时只能整图传送、放物品、清物品、改地图名（claude/gom-move-magic-pet）
                        RunGomMovePetActGlobal(null, param, TakeThrowItemOrigin(param, ref pendingItemOrigin));
                        break;
                    case ActionType.ItemInstanceDetails when param[0] == "SETTHROWITEMLY":
                        pendingItemOrigin = ParseItemOrigin(param);
                        break;
                    case ActionType.MonClear:
                        {
                            if (!int.TryParse(param[1], out int tempInt)) { ScriptPoint.Reject($"第 2 个参数「{param[1]}」写错了，停在这一行"); return; }

                            var map = Envir.GetMapByNameAndInstance(param[0], tempInt);
                            if (map == null) { ScriptPoint.Reject("没有这张地图，停在这一行"); return; }

                            foreach (var cell in map.Cells)
                            {
                                if (cell == null || cell.Objects == null) continue;

                                for (int j = 0; j < cell.Objects.Count(); j++)
                                {
                                    MapObject ob = cell.Objects[j];

                                    if (ob.Race != ObjectType.Monster) continue;
                                    if (ob.Dead) continue;
                                    ob.Die();
                                }
                            }
                        }
                        break;

                    case ActionType.Mov:
                        {
                            string value = param[0];
                            AddVariable(monster, value, param[1]);
                        }
                        break;

                    case ActionType.Calc:
                        {
                            int left;
                            int right;

                            bool resultLeft = int.TryParse(param[0], out left);
                            bool resultRight = int.TryParse(param[2], out right);

                            if (resultLeft && resultRight)
                            {
                                try
                                {
                                    if (param[1] == "/" && (right == 0 || (right == -1 && left == int.MinValue)))
                                        throw new ScriptStopException($"除数不能是 {right}，只停这一次");
                                    int result = Calculate(param[1], left, right);
                                    AddVariable(monster, param[3].Replace("-", ""), result.ToString());
                                }
                                catch (OverflowException)
                                {
                                    ScriptPoint.RejectNumber(ScriptVars.TooLarge);
                                }
                                catch (ArgumentException)
                                {
                                    MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.IncorrectOperatorPage), param[1], Key));
                                }
                            }
                            else if (IsWholeNumber(param[0]) && IsWholeNumber(param[2]))
                            {
                                ScriptPoint.RejectNumber(ScriptVars.TooLarge); //两边都是数，但超过 21 亿，不能当文字接起来
                            }
                            else
                            {
                                AddVariable(monster, param[3].Replace("-", ""), param[0] + param[2]);
                            }
                        }
                        break;

                    case ActionType.GiveBuff:
                        {
                            if (!Enum.IsDefined(typeof(BuffType), param[0])) return;

                            int.TryParse(param[1], out int tempInt);
                            bool.TryParse(param[2], out bool infinite);
                            bool.TryParse(param[3], out bool visible);
                            bool.TryParse(param[4], out bool stackable);

                            monster.AddBuff((BuffType)(byte)Enum.Parse(typeof(BuffType), param[0], true), monster, Settings.Second * tempInt, new Stats(), visible);
                        }
                        break;

                    case ActionType.RemoveBuff:
                        {
                            if (!Enum.IsDefined(typeof(BuffType), param[0])) return;

                            BuffType bType = (BuffType)(byte)Enum.Parse(typeof(BuffType), param[0]);

                            monster.RemoveBuff(bType);
                        }
                        break;

                    case ActionType.LoadValue:
                        {
                            string val = param[0];
                            string filePath = param[1];
                            string header = param[2];
                            string key = param[3];

                            var reader = new InIReader(filePath);
                            string loadedString = reader.ReadString(header, key, "");

                            if (loadedString == "") break;
                            AddVariable(monster, val, loadedString);
                        }
                        break;

                    case ActionType.SaveValue:
                        {
                            string filePath = param[0];
                            string header = param[1];
                            string key = param[2];
                            string val = param[3];

                            var reader = new InIReader(filePath);
                            reader.Write(header, key, val);
                        }
                        break;
                }
                if (ScriptPoint.CostFailed) return;
            }
        }

        /// <summary>同一个人只留一个限时返回，新的盖掉旧的。</summary>
        private void ReplaceTimeRecall(PlayerObject player, DelayedAction action)
        {
            foreach (var old in player.ActionList)
                if (old.Type == DelayedType.NPC && old.Params.Length == 5) old.FlaggedToRemove = true;
            ScriptRun.Queue(player, action, Page);
        }

        /// <summary>加生命、移动只对活人有效。</summary>
        private static bool RefuseDead(PlayerObject player) =>
            player.Dead && !ScriptPoint.Reject("角色已经死亡，这一条不执行");

        private void Success(PlayerObject player, out bool costFailed)
        {
            Act(ActList, player, out costFailed);
            if (costFailed) return;

            var parseSay = new List<String>(Say);
            parseSay = ParseSay(player, parseSay);

            player.NPCSpeech.AddRange(parseSay);
        }

        private void Failed(PlayerObject player, out bool costFailed)
        {
            Act(ElseActList, player, out costFailed);
            if (costFailed) return;

            var parseElseSay = new List<String>(ElseSay);
            parseElseSay = ParseSay(player, parseElseSay);

            player.NPCSpeech.AddRange(parseElseSay);
        }

        private void Success(MonsterObject Monster)
        {
            Act(ActList, Monster);
        }

        private void Failed(MonsterObject Monster)
        {
            Act(ElseActList, Monster);
        }

        private void Success()
        {
            Act(ActList);
        }

        private void Failed()
        {
            Act(ElseActList);
        }

        /// <summary>CHECKTIMER 名字 比较符 秒数：看还剩几秒，没有这个计时器算 0。没有玩家时只看全服计时器。</summary>
        private static bool CheckTimerLeft(PlayerObject player, IList<string> param)
        {
            if (!long.TryParse(param[2], out long time)) return ScriptPoint.Reject("秒数应写整数");
            if (!Envir.Timers.TryGetValue("_-" + param[0], out Timer timer)) timer = player?.GetTimer(param[0]);
            long left = timer == null ? 0 : Math.Max(0, (timer.RelativeTime - Envir.Time + Settings.Second - 1) / Settings.Second);
            return Compare(param[1], left, time);
        }

        public static bool Compare<T>(string op, T left, T right) where T : IComparable<T>
        {
            switch (op)
            {
                case "<": return left.CompareTo(right) < 0;
                case ">": return left.CompareTo(right) > 0;
                case "<=": return left.CompareTo(right) <= 0;
                case ">=": return left.CompareTo(right) >= 0;
                case "=":
                case "==": return left.Equals(right);
                case "<>":
                case "!=": return !left.Equals(right);
                default: return ScriptPoint.Reject($"比较符「{op}」不对，只能写 > < >= <= == !=，这一条按不成立算");
            }
        }

        private static bool IsWholeNumber(string text)
        {
            text = text.Trim();
            int start = text.Length > 1 && text[0] is '-' or '+' ? 1 : 0;
            return text.Length > start && text.AsSpan(start).IndexOfAnyExceptInRange('0', '9') < 0;
        }

        public static int Calculate(string op, int left, int right)
        {
            switch (op)
            {
                case "+": return checked(left + right);
                case "-": return checked(left - right);
                case "*": return checked(left * right);
                case "/": return left / right;
                default: throw new ArgumentException("Invalid sum operator: {0}", op);
            }
        }
    }
}
