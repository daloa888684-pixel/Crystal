using Server.MirEnvir;

namespace Server.MirObjects
{
    /// <summary>
    /// 战斗力的脚本检查（claude/combat-power，见 CombatPowerSystem.cs）。
    ///   #IF
    ///   CHECKCOMBATPOWER > 10000        自己的战斗力
    ///   CHECKHEROCOMBATPOWER >= 5000    英雄的战斗力（没有英雄或英雄没召唤按 0 算）
    /// 比较符：&lt; &gt; &lt;= &gt;= == !=（= 当作 ==）。数值可以写变量，比如 CHECKCOMBATPOWER > &lt;$STR(U1)&gt;。
    /// 变量：&lt;$COMBATPOWER&gt; / &lt;$战斗力&gt;、&lt;$HEROCOMBATPOWER&gt;，可以显示，也可以 MOV U1 &lt;$COMBATPOWER&gt; 存起来。
    /// </summary>
    public partial class NPCSegment
    {
        private bool ParseCombatPowerCheck(string[] parts, string line)
        {
            string cmd = parts[0].ToUpper();
            bool hero;

            switch (cmd)
            {
                case "CHECKCOMBATPOWER":
                case "CHECKPOWER":
                    hero = false;
                    break;
                case "CHECKHEROCOMBATPOWER":
                case "CHECKHEROPOWER":
                    hero = true;
                    break;
                default:
                    return false;
            }

            if (parts.Length < 3)
            {
                MessageQueue.Enqueue(string.Format("战斗力：写法是 {0} 比较符 数值（{1}）", cmd, line));
                return true;
            }

            string op = parts[1] == "=" ? "==" : parts[1];
            CheckList.Add(new NPCChecks(CheckType.CombatPower, hero ? "1" : "0", op, parts[2]));
            return true;
        }

        /// <summary>param：[0] 0 自己 / 1 英雄，[1] 比较符，[2] 数值。不成立返回 false；比较符写错抛 ArgumentException。</summary>
        private static bool CheckCombatPower(PlayerObject player, List<string> param)
        {
            if (param.Count < 3 || !long.TryParse(param[2], out long value)) return false;

            HumanObject who = param[0] == "1" ? (HumanObject)player.Hero : player;
            long power = who == null ? 0 : CombatPowerSystem.Get(who);

            return Compare(param[1], power, value);
        }
    }
}
