using Server.MirEnvir;

namespace Server.MirObjects
{
    //老 GOM 命令：结婚、离婚、拜师、出师。仪式页面由脚本写，条件、冷却和结果都用引擎自己的结婚和师徒
    public partial class NPCSegment
    {
        private const string MarryPages = "StartMarry WateMarry RevMarry EndMarry EndMarryFail MarryCheckDir MarryDirErr HumanTypeErr MarrySexErr";
        private const string UnMarryPages = "StartUnMarry WateUnMarry RevUnMarry UnMarryEnd UnMarryCheckDir UnMarryTypeErr ExeMarryFail";
        private const string MasterPages = "StartGetMaster StartMaster WateMaster RevMaster EndMaster EndMasterFail MasterCheckDir MasterDirErr HumanTypeErr";
        private const string UnMasterPages = "StartUnMaster WateUnMaster RevUnMaster UnMasterEnd UnMasterCheckDir UnMasterTypeErr UnIsMaster UnMasterError ExeMasterFail";

        #region 判断

        private static bool IsPupil(PlayerObject player) => player.Info.Mentor != 0 && !player.Info.IsMentor;

        [OldGomCommand("CHECKMARRY", 0, 0, "CHECKMARRY")]
        private bool OldGomMarried(PlayerObject player, string[] p, string[] raw) => player.Info.Married != 0;

        [OldGomCommand("CHECKPOSEMARRY", 0, 0, "CHECKPOSEMARRY")]
        private bool OldGomPoseMarried(PlayerObject player, string[] p, string[] raw) => FrontPlayer(player, out _)?.Info.Married is > 0;

        [OldGomCommand("CHECKMASTER", 0, 0, "CHECKMASTER")]
        private bool OldGomHasMaster(PlayerObject player, string[] p, string[] raw) => IsPupil(player);

        [OldGomCommand("CHECKISMASTER", 0, 0, "CHECKISMASTER")]
        private bool OldGomIsMaster(PlayerObject player, string[] p, string[] raw) => player.Info.Mentor != 0 && player.Info.IsMentor;

        [OldGomCommand("HAVEMASTER", 0, 0, "HAVEMASTER")]
        private bool OldGomHaveMaster(PlayerObject player, string[] p, string[] raw) => player.Info.Mentor != 0;

        [OldGomCommand("CHECKPOSEMASTER", 0, 0, "CHECKPOSEMASTER")]
        private bool OldGomPoseHasMaster(PlayerObject player, string[] p, string[] raw) => FrontPlayer(player, out _) is { } other && IsPupil(other);

        [OldGomCommand("CHECKPOSEDIR", 1, 1, "CHECKPOSEDIR 1 或 2（1 要同性别，2 要不同性别）", Shared = true)]
        private bool OldGomPoseDir(PlayerObject player, string[] p, string[] raw)
        {
            if (p[1] is not ("1" or "2")) return ScriptPoint.Reject($"只能写 1（同性别）或 2（不同性别），现在是“{p[1]}”");
            return FacingPlayer(player) is { } other && (other.Gender == player.Gender) == (p[1] == "1");
        }

        #endregion

        #region 走仪式

        /// <summary>正前方那一格的活人。blocked：那里站的不是人物。</summary>
        private static PlayerObject FrontPlayer(PlayerObject player, out bool blocked)
        {
            blocked = false;
            if (player.CurrentMap == null || !player.CurrentMap.ValidPoint(player.Front)) return null;
            var objects = player.CurrentMap.GetCell(player.Front)?.Objects;
            if (objects == null) return null;
            foreach (MapObject ob in objects)
            {
                if (ob is PlayerObject other && other != player && !other.Dead) return other;
                blocked |= ob.Blocking;
            }
            return null;
        }

        private static bool FacesBack(PlayerObject player, PlayerObject other) =>
            Functions.FacingEachOther(player.Direction, player.CurrentLocation, other.Direction, other.CurrentLocation);

        /// <summary>打开这个 NPC 脚本里的一页。脚本没写这一页就什么都不做，返回 false。</summary>
        private static bool OpenPage(PlayerObject actor, PlayerObject target, string page)
        {
            string key = "[@" + page + "]";
            if (NPCScript.Get(actor.NPCScriptID)?.NPCPages.Any(p => p.Key.Equals(key, StringComparison.OrdinalIgnoreCase) && p.SegmentList.Count > 0) != true) return false;
            target.ActionList.Add(new DelayedAction(DelayedType.NPC, Envir.Time, actor.NPCObjectID, actor.NPCScriptID, key));
            return true;
        }

        private static void OpenBoth(PlayerObject player, PlayerObject other, string page)
        {
            OpenPage(player, player, page);
            OpenPage(player, other, page);
        }

        /// <summary>找到对面站好的人。没站好就打开对应的提示页，返回 null。</summary>
        private static PlayerObject Partner(PlayerObject player, string stand, string turn, string notHuman)
        {
            PlayerObject other = FrontPlayer(player, out bool blocked);
            if (other == null) OpenPage(player, player, blocked ? notHuman : stand);
            else if (FacesBack(player, other)) return other;
            else if (!OpenPage(player, player, turn)) OpenPage(player, player, stand);
            return null;
        }

        private static bool Online(PlayerObject other) => other?.Info != null && other.Node != null && Envir.GetPlayer(other.Name) == other;

        /// <summary>脚本写了问对方的那一页，就由那一页来问；没写就用引擎自己的弹窗。</summary>
        private static void Ask(PlayerObject player, string askPage, Action request)
        {
            string key = "[@" + askPage + "]";
            player.ScriptAsks = NPCScript.Get(player.NPCScriptID)?.NPCPages.Any(p => p.Key.Equals(key, StringComparison.OrdinalIgnoreCase) && p.SegmentList.Count > 0) == true;
            try { request(); }
            finally { player.ScriptAsks = false; }
        }

        /// <summary>回应只认不写、OK、FAIL。写错字不能当成同意。</summary>
        private static bool ReadAnswer(string[] p, bool blankIsYes, out bool yes)
        {
            string answer = Step(p, 2);
            yes = answer == "OK" || answer.Length == 0 && blankIsYes;
            return yes || answer is "FAIL" or "" || ScriptPoint.Reject($"回应只能写 OK 或 FAIL，现在是“{p[2]}”，这一次没有执行");
        }

        private static string Step(string[] p, int i) => p.Length > i ? p[i].ToUpperInvariant() : string.Empty;

        #endregion

        #region 结婚

        [OldGomCommand("MARRY", 0, 2, "MARRY、MARRY REQUESTMARRY 或 MARRY RESPONSEMARRY OK", Pages = MarryPages)]
        private void OldGomMarry(PlayerObject player, string[] p, string[] raw)
        {
            PlayerObject other;
            switch (Step(p, 1))
            {
                case "":
                    if ((other = Partner(player, "MarryCheckDir", "MarryDirErr", "HumanTypeErr")) == null) return;
                    if (other.Gender == player.Gender && OpenPage(player, player, "MarrySexErr")) return; //脚本没写这一页就不管性别，和引擎一致
                    if (OpenPage(player, player, "StartMarry")) OpenPage(player, other, "StartMarry");
                    else RequestMarriage(player, other);
                    return;
                case "REQUESTMARRY":
                    if ((other = Partner(player, "MarryCheckDir", "MarryDirErr", "HumanTypeErr")) != null) RequestMarriage(player, other);
                    return;
                case "RESPONSEMARRY":
                    PlayerObject proposer = player.MarriageProposal;
                    if (!Online(proposer))
                    {
                        player.MarriageProposal = null;
                        ScriptPoint.Reject("没有人在向这个人求婚");
                        return;
                    }
                    if (!ReadAnswer(p, false, out bool marry)) return;
                    if (!player.AskStands("MARRY", proposer))
                    {
                        player.MarriageProposal = null;
                        ScriptPoint.Reject("求婚过了 60 秒，或者对方已经走远，这次不算数");
                        OpenBoth(player, proposer, "EndMarryFail");
                        return;
                    }
                    bool free = player.Info.Married == 0 && proposer.Info.Married == 0;
                    player.MarriageReply(marry);
                    bool married = marry && free && player.Info.Married == proposer.Info.Index; //只有这一次答应、这一次结成的才算
                    if (married) player.MarriageProposal = proposer.MarriageProposal = null;
                    OpenBoth(player, proposer, married ? "EndMarry" : "EndMarryFail");
                    return;
                default:
                    ScriptPoint.Reject($"不认识“{p[1]}”，应写 MARRY、MARRY REQUESTMARRY 或 MARRY RESPONSEMARRY OK");
                    return;
            }
        }

        private static void RequestMarriage(PlayerObject player, PlayerObject other)
        {
            PlayerObject earlier = other.MarriageProposal;
            if (!Online(earlier) || !other.AskStands("MARRY", earlier)) other.MarriageProposal = null; //求婚的人下线了、走远了，或者过了 60 秒，不能一直占着
            Ask(player, "RevMarry", player.MarriageRequest); //等级、冷却、已婚这些条件由引擎判断并提示
            if (other.MarriageProposal != player) return;
            other.RememberAsk("MARRY", player);
            OpenPage(player, player, "WateMarry");
            OpenPage(player, other, "RevMarry");
        }

        [OldGomCommand("UNMARRY", 0, 2, "UNMARRY、UNMARRY REQUESTUNMARRY [FORCE] 或 UNMARRY RESPONSEUNMARRY", Pages = UnMarryPages)]
        private void OldGomUnMarry(PlayerObject player, string[] p, string[] raw)
        {
            string step = Step(p, 1);
            if (step is not ("" or "REQUESTUNMARRY" or "RESPONSEUNMARRY"))
            {
                ScriptPoint.Reject($"不认识“{p[1]}”，应写 UNMARRY、UNMARRY REQUESTUNMARRY [FORCE] 或 UNMARRY RESPONSEUNMARRY");
                return;
            }
            if (player.Info.Married == 0)
            {
                OpenPage(player, player, "ExeMarryFail");
                return;
            }
            if (step == "REQUESTUNMARRY" && Step(p, 2) == "FORCE")
            {
                player.NPCDivorce(); //一个人也能离，和引擎原来的强制离婚一样
                OpenPage(player, player, "UnMarryEnd");
                return;
            }

            //对方已经提出来了：同意。说明书的脚本里，对方点的也是“发出请求”
            PlayerObject asked = player.DivorceProposal;
            if (step.Length > 0 && Online(asked) && asked.Info.Index == player.Info.Married)
            {
                if (!ReadAnswer(p, true, out bool part)) return;
                if (player.AskStands("UNMARRY", asked))
                {
                    player.DivorceReply(part);
                    if (player.Info.Married == 0) OpenBoth(player, asked, "UnMarryEnd");
                    return;
                }
                player.DivorceProposal = null; //过期了：回应不算数，自己提就当重新提
                if (step == "RESPONSEUNMARRY")
                {
                    ScriptPoint.Reject("离婚的请求过了 60 秒，或者对方已经走远，这次不算数");
                    return;
                }
            }
            if (step == "RESPONSEUNMARRY")
            {
                ScriptPoint.Reject("对方没有提出离婚");
                return;
            }

            PlayerObject other = Partner(player, "UnMarryCheckDir", "UnMarryCheckDir", "UnMarryTypeErr");
            if (other == null) return;
            if (other.Info.Index != player.Info.Married) OpenPage(player, player, "UnMarryCheckDir");
            else if (step.Length == 0 && OpenPage(player, player, "StartUnMarry")) OpenPage(player, other, "StartUnMarry");
            else
            {
                Ask(player, "RevUnMarry", player.DivorceRequest);
                if (other.DivorceProposal != player) return;
                other.RememberAsk("UNMARRY", player);
                OpenPage(player, player, "WateUnMarry");
                OpenPage(player, other, "RevUnMarry");
            }
        }

        [OldGomCommand("DELMARRY", 0, 0, "DELMARRY")]
        private void OldGomDelMarry(PlayerObject player, string[] p, string[] raw)
        {
            if (player.Info.Married != 0) player.NPCDivorce();
        }

        #endregion

        #region 师徒

        [OldGomCommand("MASTER", 0, 2, "MASTER、MASTER REQUESTMASTER 或 MASTER RESPONSEMASTER OK", Pages = MasterPages)]
        private void OldGomMaster(PlayerObject player, string[] p, string[] raw)
        {
            PlayerObject other;
            switch (Step(p, 1))
            {
                case "":
                    if ((other = Partner(player, "MasterCheckDir", "MasterDirErr", "HumanTypeErr")) == null) return;
                    if (OpenPage(player, player, "StartGetMaster")) OpenPage(player, other, "StartMaster");
                    else RequestMaster(player, other);
                    return;
                case "REQUESTMASTER":
                    if ((other = Partner(player, "MasterCheckDir", "MasterDirErr", "HumanTypeErr")) != null) RequestMaster(player, other);
                    return;
                case "RESPONSEMASTER":
                    PlayerObject pupil = player.MentorRequest;
                    if (!Online(pupil))
                    {
                        player.MentorRequest = null;
                        ScriptPoint.Reject("没有人在向这个人拜师");
                        return;
                    }
                    if (!ReadAnswer(p, false, out bool teach)) return;
                    if (!player.AskStands("MASTER", pupil))
                    {
                        player.MentorRequest = null;
                        ScriptPoint.Reject("拜师的请求过了 60 秒，或者对方已经走远，这次不算数");
                        OpenBoth(player, pupil, "EndMasterFail");
                        return;
                    }
                    bool single = player.Info.Mentor == 0 && pupil.Info.Mentor == 0;
                    player.MentorReply(teach);
                    bool joined = teach && single && player.Info.Mentor == pupil.Info.Index;
                    if (joined) player.MentorRequest = pupil.MentorRequest = null;
                    OpenBoth(player, pupil, joined ? "EndMaster" : "EndMasterFail");
                    return;
                default:
                    ScriptPoint.Reject($"不认识“{p[1]}”，应写 MASTER、MASTER REQUESTMASTER 或 MASTER RESPONSEMASTER OK");
                    return;
            }
        }

        private static void RequestMaster(PlayerObject player, PlayerObject other)
        {
            Ask(player, "RevMaster", () => player.AddMentor(other.Name)); //职业、等级差、冷却由引擎判断并提示
            if (other.MentorRequest != player) return;
            other.RememberAsk("MASTER", player);
            OpenPage(player, player, "WateMaster");
            OpenPage(player, other, "RevMaster");
        }

        [OldGomCommand("UNMASTER", 0, 2, "UNMASTER、UNMASTER REQUESTUNMASTER [FORCE] 或 UNMASTER RESPONSEUNMASTER", Pages = UnMasterPages)]
        private void OldGomUnMaster(PlayerObject player, string[] p, string[] raw)
        {
            string step = Step(p, 1);
            if (step is not ("" or "REQUESTUNMASTER" or "RESPONSEUNMASTER"))
            {
                ScriptPoint.Reject($"不认识“{p[1]}”，应写 UNMASTER、UNMASTER REQUESTUNMASTER [FORCE] 或 UNMASTER RESPONSEUNMASTER");
                return;
            }
            if (player.Info.Mentor == 0)
            {
                OpenPage(player, player, "ExeMasterFail");
                return;
            }
            bool ready = GraduateReady(player);
            if (step == "REQUESTUNMASTER" && Step(p, 2) == "FORCE")
            {
                player.MentorBreak(true); //强行解除，自己按引擎的规矩进入冷却
                DateTime until = Envir.Now.AddDays(OldGomMasterRules.CoolDays);
                if (ready && until > player.Info.MentorDate) player.Info.MentorDate = until; //算出师的，冷却不能比双方同意的短
                if (ready) OpenPage(player, player, "UnMasterEnd"); //等级没到只解除关系，不算出师
                else player.ReceiveChat($"徒弟没到 {OldGomMasterRules.MinLevel} 级，只解除师徒关系，不算出师。", ChatType.System);
                return;
            }

            PlayerObject asked = player.LeaveMasterAsked;
            if (step.Length > 0 && Online(asked) && asked.Info.Index == player.Info.Mentor)
            {
                if (!ReadAnswer(p, true, out bool leave)) return;
                player.LeaveMasterAsked = null;
                if (player.AskStands("UNMASTER", asked))
                {
                    if (!leave) return;
                    if (!ready)
                    {
                        TooYoung(player);
                        return;
                    }
                    player.MentorBreak();
                    //双方都进冷却，不然来回拜师出师就能一直领出师的奖励
                    player.Info.MentorDate = asked.Info.MentorDate = Envir.Now.AddDays(OldGomMasterRules.CoolDays);
                    OpenBoth(player, asked, "UnMasterEnd");
                    return;
                }
                if (step == "RESPONSEUNMASTER")
                {
                    ScriptPoint.Reject("出师的请求过了 60 秒，或者对方已经走远，这次不算数");
                    return;
                }
            }
            if (step == "RESPONSEUNMASTER")
            {
                ScriptPoint.Reject("对方没有提出出师");
                return;
            }

            if (player.Info.IsMentor && OpenPage(player, player, "UnIsMaster")) return; //要由徒弟提出
            PlayerObject other = Partner(player, "UnMasterCheckDir", "UnMasterCheckDir", "UnMasterTypeErr");
            if (other == null) return;
            if (other.Info.Index != player.Info.Mentor) OpenPage(player, player, "UnMasterCheckDir");
            else if (!ready) TooYoung(player);
            else if (step.Length == 0 && OpenPage(player, player, "StartUnMaster")) OpenPage(player, other, "StartUnMaster");
            else
            {
                other.LeaveMasterAsked = player;
                other.RememberAsk("UNMASTER", player);
                OpenPage(player, player, "WateUnMaster");
                OpenPage(player, other, "RevUnMaster");
            }
        }

        /// <summary>徒弟的等级够不够出师。师父来问也看徒弟的。</summary>
        private static bool GraduateReady(PlayerObject player) =>
            (player.Info.IsMentor ? Envir.GetCharacterInfo(player.Info.Mentor)?.Level ?? 0 : player.Level) >= OldGomMasterRules.MinLevel;

        private static void TooYoung(PlayerObject player)
        {
            player.ReceiveChat($"徒弟要到 {OldGomMasterRules.MinLevel} 级才能出师。", ChatType.System);
            OpenPage(player, player, "UnMasterError");
        }

        #endregion
    }
}
