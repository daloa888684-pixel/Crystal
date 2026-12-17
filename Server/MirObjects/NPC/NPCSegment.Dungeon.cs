using Server.MirEnvir;

namespace Server.MirObjects
{
    /// <summary>
    /// 副本计时和结算的脚本命令（见 DungeonSystem.cs）。英文命令和中文命令都认。
    /// #IF：
    ///   INDUNGEON [副本名]                  在副本里（写了名字就要是这个副本）
    ///   CANENTERDUNGEON 副本名              现在能进这个副本（等级、次数、组队都满足）
    ///   CHECKDUNGEONTIME > 60               副本剩余秒数（不限时的副本永远很大）
    ///   CHECKDUNGEONCOUNT 副本名 &lt; 3        今天已进入次数
    ///   CHECKDUNGEONKILLS >= 10             本次副本击杀数
    ///   CHECKDUNGEONRESULT 通关             结算结果（通关/超时/失败/放弃/进行中），可写多个
    ///   CHECKDUNGEONGRADE S A               结算评级，可写多个
    /// #ACT：
    ///   ENTERDUNGEON 副本名     进入副本（检查条件，组队时带队友）
    ///   LEAVEDUNGEON            离开副本（不结算）
    ///   DUNGEONCLEAR            马上按“通关”结算（通关=脚本 时用）
    ///   DUNGEONFAIL             马上按“失败”结算
    ///   DUNGEONADDTIME 60       加时（负数是减时）
    ///   SETDUNGEONCOUNT 副本名 0  改今天已进入次数
    /// </summary>
    public partial class NPCSegment
    {
        private bool ParseDungeonCheck(string[] parts)
        {
            string cmd = parts[0].ToUpper();
            string[] p;

            switch (cmd)
            {
                case "INDUNGEON": case "在副本中":
                    p = new[] { "IN", parts.Length > 1 ? parts[1] : string.Empty };
                    break;
                case "CANENTERDUNGEON": case "能进副本":
                    if (parts.Length < 2) return Bad(parts);
                    p = new[] { "CANENTER", parts[1] };
                    break;
                case "CHECKDUNGEONTIME": case "检查副本时间":
                    if (parts.Length < 3) return Bad(parts);
                    p = new[] { "TIME", parts[1], parts[2] };
                    break;
                case "CHECKDUNGEONCOUNT": case "检查副本次数":
                    if (parts.Length < 4) return Bad(parts);
                    p = new[] { "COUNT", parts[1], parts[2], parts[3] };
                    break;
                case "CHECKDUNGEONKILLS": case "检查副本击杀":
                    if (parts.Length < 3) return Bad(parts);
                    p = new[] { "KILLS", parts[1], parts[2] };
                    break;
                case "CHECKDUNGEONRESULT": case "检查副本结果":
                    if (parts.Length < 2) return Bad(parts);
                    p = new[] { "RESULT" }.Concat(parts.Skip(1)).ToArray();
                    break;
                case "CHECKDUNGEONGRADE": case "检查副本评级":
                    if (parts.Length < 2) return Bad(parts);
                    p = new[] { "GRADE" }.Concat(parts.Skip(1)).ToArray();
                    break;
                default:
                    return false;
            }

            CheckList.Add(new NPCChecks(CheckType.Dungeon, p));
            return true;
        }

        private bool ParseDungeonAct(List<NPCActions> acts, string[] parts)
        {
            string cmd = parts[0].ToUpper();
            string[] p;

            switch (cmd)
            {
                case "ENTERDUNGEON": case "进入副本":
                    if (parts.Length < 2) return Bad(parts);
                    p = new[] { "ENTER", parts[1] };
                    break;
                case "LEAVEDUNGEON": case "离开副本":
                    p = new[] { "LEAVE" };
                    break;
                case "DUNGEONCLEAR": case "完成副本":
                    p = new[] { "CLEAR" };
                    break;
                case "DUNGEONFAIL": case "副本失败":
                    p = new[] { "FAIL" };
                    break;
                case "DUNGEONADDTIME": case "副本加时":
                    if (parts.Length < 2) return Bad(parts);
                    p = new[] { "ADDTIME", parts[1] };
                    break;
                case "SETDUNGEONCOUNT": case "设置副本次数":
                    if (parts.Length < 3) return Bad(parts);
                    p = new[] { "SETCOUNT", parts[1], parts[2] };
                    break;
                default:
                    return false;
            }

            acts.Add(new NPCActions(ActionType.Dungeon, p));
            return true;
        }

        private static bool Bad(string[] parts)
        {
            MessageQueue.Enqueue(string.Format("副本脚本命令参数不够：{0}", string.Join(" ", parts)));
            return true;
        }
    }
}
