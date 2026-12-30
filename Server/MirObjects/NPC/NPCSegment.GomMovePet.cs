using System.Globalization;
using System.Text.RegularExpressions;
using Server.MirDatabase;
using Server.MirEnvir;

namespace Server.MirObjects
{
    /// <summary>
    /// 传送放物、技能宝宝命令的脚本解析和执行（claude/gom-move-magic-pet）。逻辑在 Server\MirEnvir\GomMovePet.cs。
    /// 命令名照新 GOM：
    ///   MoveMapPlay GUILDMAPMOVE GUILDMOVE GROUPMAPMOVE GROUPMOVE ChangeMapDesc THROWITEM CLEARITEMMAP
    ///   ClearSkillWaitTime SetSkillDecCD GetSkillDecCD GetSkillCD SKILLLEVEL CHANGETRANPOINT DELNOJOBSKILL CLEARSKILL
    ///   ChangeSlaveLevel ChangeSlaveAbility GetSlaveAbility ChangeSlavePowerRate MOVESLAVE KillCallMob
    /// 数字参数都可以写变量（U1、&lt;$STR(N1)&gt;）。取值命令的“变量”参数写变量名（N1、U1，或 GOM 的 &lt;$STR(N1)&gt; 写法）。
    /// </summary>
    public partial class NPCSegment
    {
        private static readonly Regex GmpStrVar = new Regex(@"^<\$STR\((.+)\)>$", RegexOptions.IgnoreCase);

        private bool ParseGomMovePetAct(List<NPCActions> acts, string[] parts, string line)
        {
            string cmd = parts[0].ToUpper();
            string P(int i, string def = "") => parts.Length > i ? parts[i] : def;

            switch (cmd)
            {
                //---------------- 传送 ----------------
                case "MOVEMAPPLAY":
                    if (parts.Length < 3) return GmpBad(line);
                    acts.Add(new NPCActions(ActionType.GomMovePet, "MOVEMAPPLAY", P(1), P(2), P(3, "0"), P(4, "0")));
                    return true;

                case "GUILDMAPMOVE":
                    if (parts.Length < 4) return GmpBad(line);
                    acts.Add(new NPCActions(ActionType.GomMovePet, "GUILDMOVE", P(1), P(2), P(3), P(4, "0")));
                    return true;
                case "GUILDMOVE":
                    if (parts.Length < 2) return GmpBad(line);
                    acts.Add(new NPCActions(ActionType.GomMovePet, "GUILDMOVE", P(1), "0", "0", P(2, "0")));
                    return true;

                case "GROUPMAPMOVE":
                case "GROUPMOVE":
                    {
                        bool withXY = cmd == "GROUPMAPMOVE";
                        if (parts.Length < (withXY ? 4 : 2)) return GmpBad(line);
                        int next = withXY ? 4 : 2;
                        string minLevel = "0", label = string.Empty;
                        for (int i = next; i < parts.Length; i++)
                        {
                            if (parts[i].StartsWith("@")) label = parts[i];
                            else if (i == next) minLevel = parts[i];
                        }
                        acts.Add(new NPCActions(ActionType.GomMovePet, "GROUPMOVE", P(1), withXY ? P(2) : "0", withXY ? P(3) : "0", minLevel, label));
                        return true;
                    }

                case "CHANGEMAPDESC":
                    if (parts.Length < 2) return GmpBad(line);
                    acts.Add(new NPCActions(ActionType.GomMovePet, "MAPDESC", P(1), P(2, "0"), P(3)));
                    return true;

                //---------------- 地上物品 ----------------
                case "THROWITEM":
                    {
                        if (parts.Length < 6) return GmpBad(line);
                        string countTime = P(6, "1");
                        string count = countTime, seconds = "0";
                        int bar = countTime.IndexOf('|');
                        if (bar >= 0)
                        {
                            count = countTime.Substring(0, bar);
                            seconds = countTime.Substring(bar + 1);
                        }
                        acts.Add(new NPCActions(ActionType.GomMovePet, "THROWITEM", P(1), P(2), P(3), P(4), P(5),
                            count, seconds, P(7, "0"), P(8, "1"), P(9, "0"), P(10, "0")));
                        return true;
                    }
                case "CLEARITEMMAP":
                    if (parts.Length < 5) return GmpBad(line);
                    acts.Add(new NPCActions(ActionType.GomMovePet, "CLEARITEMMAP", P(1), P(2), P(3), P(4), P(5, "*")));
                    return true;

                //---------------- 技能 ----------------
                case "CLEARSKILLWAITTIME":
                    if (parts.Length < 2) return GmpBad(line);
                    acts.Add(new NPCActions(ActionType.GomMovePet, "CLEARCD", P(1), P(2, "0")));
                    return true;
                case "SETSKILLDECCD":
                    if (parts.Length < 4) return GmpBad(line);
                    acts.Add(new NPCActions(ActionType.GomMovePet, "SETDECCD", P(1), P(2), P(3)));
                    return true;
                case "GETSKILLDECCD":
                case "GETSKILLCD":
                    if (parts.Length < 3) return GmpBad(line);
                    acts.Add(new NPCActions(ActionType.GomMovePet, cmd == "GETSKILLCD" ? "GETCD" : "GETDECCD", P(1), GmpVarName(P(2))));
                    return true;
                case "SKILLLEVEL":
                    if (parts.Length is < 4 or > 5)
                    {
                        ScriptPoint.Reject("应写 SKILLLEVEL 技能名 +/-/= 数值 [0普通或1重数]");
                        acts.Add(new NPCActions(ActionType.GomMovePet, cmd, "", "", "", "?"));
                        return true;
                    }
                    acts.Add(new NPCActions(ActionType.GomMovePet, cmd, P(1), P(2), P(3), P(4, "0")));
                    return true;
                case "CHANGETRANPOINT":
                    //说明书格式行写的是 CHANGETRANPOINT 控制符 点数，例子里带了技能名；雄哥引擎要写技能名
                    if (parts.Length < 4 || GomMovePet.IsOp(parts[1])) return GmpBad(line, "CHANGETRANPOINT 要写技能名：CHANGETRANPOINT 技能名 +/-/= 点数");
                    acts.Add(new NPCActions(ActionType.GomMovePet, "TRANPOINT", P(1), P(2), P(3)));
                    return true;
                case "DELNOJOBSKILL":
                    if (parts.Length != 1) return GmpBad(line, "DELNOJOBSKILL 不带参数");
                    acts.Add(new NPCActions(ActionType.GomMovePet, "DELNOJOBSKILL"));
                    return true;
                case "CLEARSKILL":
                    if (parts.Length != 1) return GmpBad(line, "CLEARSKILL 不带参数");
                    acts.Add(new NPCActions(ActionType.GomMovePet, "CLEARSKILL"));
                    return true;

                //---------------- 宝宝 ----------------
                case "CHANGESLAVELEVEL":
                    if (parts.Length < 4) return GmpBad(line);
                    acts.Add(new NPCActions(ActionType.GomMovePet, "SLAVELEVEL", P(1), P(2), P(3), P(4, "0")));
                    return true;
                case "CHANGESLAVEABILITY":
                    if (parts.Length < 3) return GmpBad(line);
                    acts.Add(new NPCActions(ActionType.GomMovePet, "SLAVEABIL", P(1), P(2), P(3, "*")));
                    return true;
                case "GETSLAVEINFO":
                    if (parts.Length < 4 || parts.Length > 8) return GmpBad(line, "GetSlaveInfo 参数数量不正确");
                    acts.Add(new NPCActions(ActionType.GomMovePet, "GETSLAVEINFO", P(1), GmpVarName(P(2)), GmpVarName(P(3)),
                        P(4, "0"), GmpVarName(P(5)), GmpVarName(P(6)), GmpVarName(P(7))));
                    return true;
                case "GETSLAVEABILITY":
                    if (parts.Length < 3) return GmpBad(line);
                    acts.Add(new NPCActions(ActionType.GomMovePet, "GETSLAVEABIL", P(1), GmpVarName(P(2)), P(3, "*")));
                    return true;
                case "CHANGESLAVEPOWERRATE":
                    if (parts.Length < 4) return GmpBad(line);
                    acts.Add(new NPCActions(ActionType.GomMovePet, "SLAVEPOWER", P(1), P(2), P(3), P(4, "0")));
                    return true;
                case "MOVESLAVE":
                    if (parts.Length < 4) return GmpBad(line);
                    acts.Add(new NPCActions(ActionType.GomMovePet, "MOVESLAVE", P(1), P(2), P(3)));
                    return true;
                case "KILLCALLMOB":
                    if (parts.Length < 2) return GmpBad(line);
                    acts.Add(new NPCActions(ActionType.GomMovePet, "KILLCALLMOB", P(1), P(2, "0"), P(3, "0")));
                    return true;
            }
            return false;
        }

        private bool GmpBad(string line, string why = null)
        {
            MessageQueue.Enqueue("传送放物/技能宝宝脚本：" + (why ?? "参数不够") + "：" + line + "，页面 " + Key);
            return true; //吃掉这一行，免得落到原版解析里
        }

        /// <summary>变量参数：&lt;$STR(N1)&gt; 去掉外壳只留 N1，免得执行前被换成变量的值。</summary>
        private static string GmpVarName(string token)
        {
            token = (token ?? string.Empty).Trim();
            Match m = GmpStrVar.Match(token);
            return m.Success ? m.Groups[1].Value.Trim() : token;
        }

        private static long GmpNum(PlayerObject player, string text, long def = 0)
        {
            text = (text ?? string.Empty).Trim();
            if (player != null) text = ScriptVars.ResolveValue(player, text).Trim();
            return long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out long v) ? v : def;
        }

        private static int GmpInt(PlayerObject player, string text, int def = 0)
        {
            return (int)Math.Clamp(GmpNum(player, text, def), int.MinValue, int.MaxValue);
        }

        /// <summary>把结果写进变量：U/T/G/A 等持久变量走 ScriptVars，其它（原版临时变量）走 NPCVar，%名字 可取。</summary>
        private void GmpSetVar(PlayerObject player, string name, string value)
        {
            name = (name ?? string.Empty).Trim().TrimStart('%');
            if (player == null || name.Length == 0) return;
            if (NPCScript.TryFlowVariable(player, name, out ScriptVars.VarRef v))
            {
                ScriptVars.SetString(player, v, value);
                return;
            }
            AddVariable(player, name, value);
        }

        private void GmpLog(string text) => MessageQueue.Enqueue(text + "，页面 " + Key);

        /// <summary>有玩家时执行。</summary>
        private void RunGomMovePetAct(PlayerObject player, IList<string> p, ItemInstanceStore.Origin origin)
        {
            if (p.Count == 0) return;
            string Q(int i, string def = "") => p.Count > i ? p[i] : def;

            switch (p[0])
            {
                case "MOVEMAPPLAY":
                case "THROWITEM":
                case "CLEARITEMMAP":
                case "MAPDESC":
                    RunGomMovePetActGlobal(player, p, origin);
                    return;

                case "GUILDMOVE":
                    {
                        Map map = GomMovePet.FindMap(Q(1), player);
                        if (map == null) { GmpLog("GUILDMAPMOVE/GUILDMOVE：找不到地图 " + Q(1)); return; }
                        if (GmpInt(player, Q(2)) > 0 && GmpInt(player, Q(3)) > 0) ScriptPoint.TellMoveWall(map, GmpInt(player, Q(2)), GmpInt(player, Q(3)));
                        string err = GomMovePet.GuildMove(player, map, GmpInt(player, Q(2)), GmpInt(player, Q(3)), GmpInt(player, Q(4)), out _);
                        if (err != null) player.ReceiveChat(err, ChatType.System);
                        return;
                    }

                case "GROUPMOVE":
                    {
                        Map map = GomMovePet.FindMap(Q(1), player);
                        if (map == null) { GmpLog("GROUPMAPMOVE/GROUPMOVE：找不到地图 " + Q(1)); return; }
                        if (GmpInt(player, Q(2)) > 0 && GmpInt(player, Q(3)) > 0) ScriptPoint.TellMoveWall(map, GmpInt(player, Q(2)), GmpInt(player, Q(3)));
                        var moved = new List<PlayerObject>();
                        string err = GomMovePet.GroupMove(player, map, GmpInt(player, Q(2)), GmpInt(player, Q(3)), GmpInt(player, Q(4)), moved);
                        if (err != null) { player.ReceiveChat(err, ChatType.System); return; }

                        string label = Q(5).Trim();
                        if (label.Length > 0)
                        {
                            string page = "[" + label + "]";
                            foreach (PlayerObject m in moved)
                                ScriptRun.Queue(m, new DelayedAction(DelayedType.NPC, Envir.Time, player.NPCObjectID, player.NPCScriptID, page), Page);
                        }
                        return;
                    }

                case "CLEARCD":
                    {
                        long choice = GmpNum(player, Q(2), -1);
                        if (choice is < 0 or > 2) return;
                        string name = Q(1).Trim();
                        if (name == "*")
                        {
                            foreach (UserMagic m in player.Info.Magics.ToList()) GomMovePet.ClearCooldown(player, m, (int)choice);
                            return;
                        }
                        UserMagic magic = GomMovePet.FindMagic(player, name);
                        if (magic != null) GomMovePet.ClearCooldown(player, magic, (int)choice); //没学这个技能就不动，和 GOM 一样不报错
                        return;
                    }

                case "SETDECCD":
                    {
                        UserMagic magic = GomMovePet.FindMagic(player, Q(1));
                        if (magic == null) return;
                        long value = GmpNum(player, Q(3), -1);
                        if (!GomMovePet.IsOp(Q(2)) || value < 0) return;
                        GomMovePet.SetSkillDec(player, magic, Q(2).Trim(), value);
                        return;
                    }

                case "GETDECCD":
                case "GETCD":
                    {
                        UserMagic magic = GomMovePet.FindMagic(player, Q(1));
                        long value = 0;
                        if (magic != null)
                            value = p[0] == "GETCD" ? (magic.GetDelay() + 999) / 1000 : GomMovePet.GetSkillDecSeconds(magic);
                        GmpSetVar(player, Q(2), value.ToString(CultureInfo.InvariantCulture));
                        return;
                    }

                case "SKILLLEVEL":
                    {
                        UserMagic magic = GomMovePet.FindMagic(player, Q(1));
                        if (magic == null) return;
                        // 重数由 Act 按扣费前核对的结果写入。这里只处理普通等级。
                        long value = GmpNum(player, Q(3), -1);
                        if (!GomMovePet.IsOp(Q(2)) || value < 0) return;
                        GomMovePet.SetSkillLevel(player, magic, Q(2).Trim(), value);
                        return;
                    }

                case "TRANPOINT":
                    {
                        UserMagic magic = GomMovePet.FindMagic(player, Q(1));
                        if (magic == null) return;
                        long value = GmpNum(player, Q(3), -1);
                        if (!GomMovePet.IsOp(Q(2)) || value < 0) return;
                        GomMovePet.SetTrainPoint(player, magic, Q(2).Trim(), value);
                        return;
                    }

                case "DELNOJOBSKILL":
                    GomMovePet.RemoveSkills(player, true);
                    return;
                case "CLEARSKILL":
                    GomMovePet.RemoveSkills(player, false);
                    return;

                case "SLAVELEVEL":
                    {
                        string name = Q(1).Trim();
                        bool all = name == "*" || Q(4).Trim() == "1";
                        List<MonsterObject> pets = GomMovePet.LivePets(player, name);
                        if (!all && pets.Count > 1) pets = pets.Take(1).ToList();
                        long level = GmpNum(player, Q(3));
                        foreach (MonsterObject pet in pets) GomMovePet.SetPetLevel(pet, Q(2), level);
                        return;
                    }

                case "SLAVEABIL":
                    {
                        int type = GmpInt(player, Q(1));
                        if (!GomMovePet.IsSupportedAbility(type))
                        {
                            GmpLog("ChangeSlaveAbility：属性号 " + Q(1) + " 雄哥引擎暂不支持（支持 1-12、14、15）");
                            return;
                        }
                        int value = GmpInt(player, Q(2));
                        foreach (MonsterObject pet in GomMovePet.LivePets(player, Q(3))) GomMovePet.SetAbility(pet, type, value);
                        return;
                    }

                case "GETSLAVEINFO":
                    {
                        int petNumber = GmpInt(player, Q(1));
                        var pets = GomMovePet.LivePets(player, "*");
                        var pet = petNumber > 0 && petNumber <= pets.Count ? pets[petNumber - 1] : null;
                        string name = pet?.Info.GameName ?? "-1";
                        if (pet != null && GmpInt(player, Q(4)) == 1)
                            name += pet.PetLevel.ToString(CultureInfo.InvariantCulture);

                        GmpSetVar(player, Q(2), name);
                        GmpSetVar(player, Q(3), ((int?)pet?.PetLevel ?? -1).ToString(CultureInfo.InvariantCulture));
                        GmpSetVar(player, Q(5), (pet?.CurrentLocation.X ?? -1).ToString(CultureInfo.InvariantCulture));
                        GmpSetVar(player, Q(6), (pet?.CurrentLocation.Y ?? -1).ToString(CultureInfo.InvariantCulture));
                        long remaining = pet == null ? -1 : Math.Max(0, (pet.TameTime - Envir.Time + 999) / 1000);
                        GmpSetVar(player, Q(7), remaining.ToString(CultureInfo.InvariantCulture));
                        return;
                    }
                case "GETSLAVEABIL":
                    {
                        int type = GmpInt(player, Q(1));
                        MonsterObject pet = GomMovePet.LivePets(player, Q(3)).FirstOrDefault();
                        int value = pet == null ? 0 : GomMovePet.GetAbility(pet, type);
                        GmpSetVar(player, Q(2), value.ToString(CultureInfo.InvariantCulture));
                        return;
                    }

                case "SLAVEPOWER":
                    {
                        long rate = GmpNum(player, Q(3), 100);
                        long seconds = GmpNum(player, Q(4));
                        foreach (MonsterObject pet in GomMovePet.LivePets(player, Q(1))) GomMovePet.SetPowerRate(pet, Q(2), rate, seconds);
                        return;
                    }

                case "MOVESLAVE":
                    GomMovePet.MoveSlaves(player, GmpInt(player, Q(1)), GmpInt(player, Q(2)), GmpInt(player, Q(3)));
                    return;

                case "KILLCALLMOB":
                    // 数量省略或显式为 0 表示全部。参数无效时不能误撤全部。
                    if (Q(1).Trim().Trim('"').Length > 0 && TryScriptInt(player, Q(2), 0, int.MaxValue, out int count) &&
                        TryScriptInt(player, Q(3), 0, 1, out int vanish))
                        GomMovePet.KillPets(player, Q(1), count, vanish == 1);
                    return;
            }
        }

        /// <summary>没有玩家时（机器人、怪物脚本、全局页面）只能做和人无关的：整图传送、放物品、清物品、改地图名（要写地图）。</summary>
        private void RunGomMovePetActGlobal(PlayerObject player, IList<string> p, ItemInstanceStore.Origin origin)
        {
            if (p.Count == 0) return;
            string Q(int i, string def = "") => p.Count > i ? p[i] : def;

            switch (p[0])
            {
                case "MOVEMAPPLAY":
                    {
                        Map from = GomMovePet.FindMap(Q(1), player);
                        Map to = GomMovePet.FindMap(Q(2), player);
                        if (from == null || to == null) { GmpLog("MoveMapPlay：找不到地图 " + (from == null ? Q(1) : Q(2))); return; }
                        if (GmpInt(player, Q(3)) > 0 && GmpInt(player, Q(4)) > 0) ScriptPoint.TellMoveWall(to, GmpInt(player, Q(3)), GmpInt(player, Q(4)));
                        GomMovePet.MoveMapPlayers(from, to, GmpInt(player, Q(3)), GmpInt(player, Q(4)));
                        return;
                    }

                case "MAPDESC":
                    {
                        Map map = GomMovePet.FindMap(Q(3), player);
                        if (map == null)
                        {
                            GmpLog(Q(3).Length == 0 ? "ChangeMapDesc：没有玩家时要写第 3 个参数地图" : "ChangeMapDesc：找不到地图 " + Q(3));
                            return;
                        }
                        string err = GomMovePet.ChangeMapDesc(map, Q(1), Q(2).Trim() == "1");
                        if (err != null) GmpLog("ChangeMapDesc：" + err);
                        return;
                    }

                case "THROWITEM":
                    {
                        Map map = GomMovePet.FindMap(Q(1), player);
                        if (map == null) { GmpLog("THROWITEM：找不到地图 " + Q(1)); return; }
                        string err = GomMovePet.ThrowItem(map, GmpInt(player, Q(2)), GmpInt(player, Q(3)), GmpInt(player, Q(4)), Q(5),
                            GmpInt(player, Q(6), 1), GmpInt(player, Q(7)), Q(8).Trim() == "1", player,
                            Q(10).Trim() == "1", Q(11).Trim() == "1", out _, origin);
                        //参数 8（能不能立即捡）雄哥引擎没有对应：地上物品总是马上能捡，见说明
                        if (err != null) GmpLog("THROWITEM：" + err);
                        return;
                    }

                case "CLEARITEMMAP":
                    {
                        Map map = GomMovePet.FindMap(Q(1), player);
                        if (map == null) { GmpLog("CLEARITEMMAP：找不到地图 " + Q(1)); return; }
                        GomMovePet.ClearItems(map, GmpInt(player, Q(2)), GmpInt(player, Q(3)), GmpInt(player, Q(4)), Q(5));
                        return;
                    }
            }
        }
    }
}
