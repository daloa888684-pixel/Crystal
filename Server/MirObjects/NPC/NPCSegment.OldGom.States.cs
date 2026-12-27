using System.Globalization;
using Server.MirEnvir;

namespace Server.MirObjects
{
    //老 GOM 命令：ChangeModeEx、ChangeSP、AddMaxWeight（claude/gom-old-states）
    public partial class NPCSegment
    {
        private const int MaxStateSeconds = 65535;
        private const int MaxStateValue = 1_000_000_000;

        private static bool OldGomNumber(string[] p, int index, string what, int low, int high, out int value)
        {
            value = 0;
            if (index >= p.Length) return true;
            if (int.TryParse(p[index], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value) && value >= low && value <= high) return true;
            ScriptPoint.Reject($"{what}要写 {low} 到 {high} 的整数，现在是“{p[index]}”");
            return false;
        }

        [OldGomCommand("CHANGEMODEEX", 2, 4, "CHANGEMODEEX 模式(1到25) 秒数 [附加值] [附加值二]")]
        private void OldGomChangeMode(PlayerObject player, string[] p, string[] raw)
        {
            if (!OldGomNumber(p, 1, "模式", 1, 29, out int mode) || !OldGomNumber(p, 2, "秒数", 0, MaxStateSeconds, out int seconds) ||
                !OldGomNumber(p, 3, "附加值", 0, MaxStateValue, out int first) || !OldGomNumber(p, 4, "附加值二", 0, MaxStateValue, out int second)) return;
            if (player.ChangeScriptMode(mode, seconds, first, second) is { } problem) ScriptPoint.Reject(problem);
        }

        [OldGomCommand("CHANGESP", 2, 3, "CHANGESP 编号(1到25) 1开0关或机率 [秒数]")]
        private void OldGomChangeSpecial(PlayerObject player, string[] p, string[] raw)
        {
            if (!OldGomNumber(p, 1, "特殊属性编号", 0, 30, out int number) || !OldGomNumber(p, 2, "第二个参数", 0, 100, out int value) ||
                !OldGomNumber(p, 3, "秒数", 0, int.MaxValue, out int seconds)) return;
            if (player.ChangeScriptSpecial(number, value, seconds) is { } problem) ScriptPoint.Reject(problem);
        }

        [OldGomCommand("ADDMAXWEIGHT", 2, 2, "ADDMAXWEIGHT +|-|= 数值")]
        private void OldGomAddMaxWeight(PlayerObject player, string[] p, string[] raw)
        {
            if (p[1] is not ("+" or "-" or "="))
            {
                ScriptPoint.Reject($"操作符要写 + - =，现在是“{p[1]}”");
                return;
            }
            if (!OldGomNumber(p, 2, "负重", 0, MaxStateValue, out int value)) return;
            long next = p[1] switch { "+" => (long)player.ScriptBagWeight + value, "-" => (long)player.ScriptBagWeight - value, _ => value };
            player.ScriptBagWeight = (int)Math.Clamp(next, -MaxStateValue, MaxStateValue);
        }
    }
}
