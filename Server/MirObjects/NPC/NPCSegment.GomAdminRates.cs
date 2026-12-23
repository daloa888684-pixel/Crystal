using System.Globalization;
using Server.MirEnvir;

namespace Server.MirObjects
{
    /// <summary>
    /// 管人命令 + 个人/地图倍率的脚本解析和执行（claude/gom-admin-rates）。逻辑在 Server\MirEnvir\GomAdminRates.cs。
    /// 命令名照新 GOM：KICK KICKALLPLAY KICKOFFLINE KILL REALIVE LOGOUT DIABLESOFTCLOSE GOHOME
    ///                KILLMONEXPRATE POWERRATE KILLMONBURSTRATE MAPKILLMONEXPRATE
    /// 数字参数都可以写变量（U1、&lt;$STR(N1)&gt;）。
    /// </summary>
    public partial class NPCSegment
    {
        private bool ParseGomAdminAct(List<NPCActions> acts, string[] parts, string line)
        {
            string cmd = parts[0].ToUpper();
            if (ParseScriptPlayerVisualAct(acts, cmd, line)) return true;
            switch (cmd)
            {
                case "GIVEHUMITEM":
                case "MOVEHUMTO":
                    string[] arguments = ParseArguments(ScriptLangTokens(line).ToArray());
                    if (cmd == "GIVEHUMITEM" ? arguments.Length < 3 : arguments.Length != 5)
                        return BadGomAdminAct(line);
                    arguments[0] = cmd;
                    acts.Add(new NPCActions(ActionType.GomAdmin, arguments));
                    return true;
                case "KICK":
                    acts.Add(new NPCActions(ActionType.GomAdmin, "KICK", parts.Length >= 2 ? parts[1] : string.Empty));
                    return true;
                case "KICKALLPLAY":
                    acts.Add(new NPCActions(ActionType.GomAdmin, "KICKALL"));
                    return true;
                case "KICKOFFLINE":
                    acts.Add(new NPCActions(ActionType.GomAdmin, "KICKOFFLINE"));
                    return true;
                case "KILL":
                    acts.Add(new NPCActions(ActionType.GomAdmin, "KILL", parts.Length >= 2 ? parts[1] : "0"));
                    return true;
                case "REALIVE":
                    acts.Add(new NPCActions(ActionType.GomAdmin, "REALIVE"));
                    return true;
                case "LOGOUT":
                    acts.Add(new NPCActions(ActionType.GomAdmin, "LOGOUT"));
                    return true;
                case "DIABLESOFTCLOSE": //GOM 原拼写
                case "DISABLESOFTCLOSE":
                    acts.Add(new NPCActions(ActionType.GomAdmin, "NOSOFTCLOSE"));
                    return true;
                case "GOHOME":
                    acts.Add(new NPCActions(ActionType.GomAdmin, "GOHOME", parts.Length >= 2 ? parts[1] : "0"));
                    return true;

                case "KILLMONEXPRATE":
                case "POWERRATE":
                case "KILLMONBURSTRATE":
                    {
                        string rate, seconds, stack = "0";
                        if (cmd == "KILLMONBURSTRATE" && parts.Length >= 9)
                        {
                            //GOM 说明书长写法：KILLMONBURSTRATE x x 倍率 x x x x 时长 x x
                            rate = parts[3];
                            seconds = parts[8];
                        }
                        else
                        {
                            if (parts.Length < 3) return BadGomAdminAct(line);
                            rate = parts[1];
                            seconds = parts[2];
                            if (parts.Length >= 4) stack = parts[3];
                        }
                        acts.Add(new NPCActions(ActionType.GomAdmin, "RATE", cmd, rate, seconds, stack));
                        return true;
                    }

                case "MAPKILLMONEXPRATE":
                    if (parts.Length < 3) return BadGomAdminAct(line);
                    acts.Add(new NPCActions(ActionType.GomAdmin, "MAPRATE", parts[1], parts[2], parts.Length >= 4 ? parts[3] : "0"));
                    return true;
            }
            return false;
        }

        private bool BadGomAdminAct(string line)
        {
            MessageQueue.Enqueue("管人/倍率脚本：参数不够：" + line + "，页面 " + Key);
            return true; //吃掉这一行，免得落到原版解析里
        }

        private static bool TryGomInt(string text, out long value)
        {
            return long.TryParse((text ?? string.Empty).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
        }

        /// <summary>有玩家时执行。</summary>
        private void RunGomAdminAct(PlayerObject player, IList<string> p)
        {
            if (p.Count == 0) return;
            if (RunScriptPlayerVisualAct(player, p)) return;
            switch (p[0])
            {
                case "GIVEHUMITEM":
                case "MOVEHUMTO":
                    RunNamedPlayerAction(p);
                    return;
                case "KICK":
                    {
                        string name = p.Count >= 2 ? p[1].Trim() : string.Empty;
                        PlayerObject target = string.IsNullOrEmpty(name) ? player : Envir.GetPlayer(name);
                        if (target == null) { MessageQueue.Enqueue("KICK：找不到在线玩家 " + name + "，页面 " + Key); return; }
                        GomAdminRates.Kick(target);
                        return;
                    }
                case "KICKALL":
                    GomAdminRates.KickAll();
                    return;
                case "KICKOFFLINE":
                    return; //雄哥引擎没有脱机挂机人物，留着命令是为了 GOM 脚本搬过来不报错
                case "KILL":
                    {
                        if (player == null) return;
                        if (!TryGomInt(p.Count >= 2 ? p[1] : "0", out long mode) || mode < 0 || mode > 3) mode = 0;
                        GomAdminRates.Kill(player, (int)mode, GomNpcName(player));
                        return;
                    }
                case "REALIVE":
                    if (player != null) GomAdminRates.Realive(player);
                    return;
                case "LOGOUT":
                    if (player != null) GomAdminRates.Logout(player);
                    return;
                case "NOSOFTCLOSE":
                    if (player != null && !GomAdminRates.DisableSoftClose(player))
                        MessageQueue.Enqueue("DIABLESOFTCLOSE 只能在 [@SoftClose] 页面里用，页面 " + Key);
                    return;
                case "GOHOME":
                    {
                        if (player == null) return;
                        bool force = p.Count >= 2 && p[1].Trim() == "1";
                        GomAdminRates.GoHome(player, force); //回不去（麻痹、地图禁止回城）就不动，和 GOM 一样不报错
                        return;
                    }
                case "RATE":
                    {
                        if (player == null || p.Count < 5) return;
                        if (!GomAdminRates.TryParseKind(p[1], out GomAdminRates.RateKind kind)) return;
                        if (!TryGomInt(p[2], out long rate) || !TryGomInt(p[3], out long seconds))
                        {
                            MessageQueue.Enqueue(string.Format("{0}：倍率或秒数不是整数（{1} {2}），页面 {3}", p[1], p[2], p[3], Key));
                            return;
                        }
                        bool stack = p[4].Trim() == "1";
                        string err = GomAdminRates.SetRate(player, kind, (int)Math.Clamp(rate, 0, int.MaxValue), seconds, stack);
                        if (err != null) MessageQueue.Enqueue(p[1] + "：" + err + "，页面 " + Key);
                        return;
                    }
                case "MAPRATE":
                    RunGomMapRate(p);
                    return;
            }
        }

        /// <summary>没有玩家时（机器人、怪物脚本、全局页面）只能做全服的事。</summary>
        private void RunGomAdminActGlobal(IList<string> p)
        {
            if (p.Count == 0) return;
            switch (p[0])
            {
                case "KICK":
                    if (p.Count >= 2 && !string.IsNullOrWhiteSpace(p[1])) RunGomAdminAct(null, p);
                    return;
                case "KICKALL":
                    GomAdminRates.KickAll();
                    return;
                case "MAPRATE":
                    RunGomMapRate(p);
                    return;
            }
        }

        private void RunGomMapRate(IList<string> p)
        {
            if (p.Count < 4) return;
            if (!TryGomInt(p[2], out long rate) || !TryGomInt(p[3], out long seconds))
            {
                MessageQueue.Enqueue(string.Format("MAPKILLMONEXPRATE：倍率或秒数不是整数（{0} {1}），页面 {2}", p[2], p[3], Key));
                return;
            }
            string err = GomAdminRates.SetMapRate(p[1], (int)Math.Clamp(rate, 0, int.MaxValue), seconds);
            if (err != null) MessageQueue.Enqueue("MAPKILLMONEXPRATE：" + err + "，页面 " + Key);
        }

        private static string GomNpcName(PlayerObject player)
        {
            if (player?.CurrentMap == null) return "NPC";
            foreach (NPCObject ob in player.CurrentMap.NPCs)
                if (ob.ObjectID == player.NPCObjectID) return ob.Name.Replace("_", " ");
            return "NPC";
        }
    }
}
