using Server.MirEnvir;

namespace Server.MirObjects;

public partial class PlayerObject
{
    private ScriptVars.VarRef DailyMark() => ScriptVars.Named(this, ScriptVars.VarScope.Player, "每日触发日期", false);
    private static long DailyNumber() => Envir.Now.Year * 10000L + Envir.Now.Month * 100 + Envir.Now.Day;

    /// <summary>今天的 [@_Daily] 还没跑过。日期和脚本变量一起存，零点以后重开过服务端也不会漏。</summary>
    private bool DailyDue()
    {
        long last = ScriptVars.GetInt(this, DailyMark());
        if (last == 0 && !Info.NewDay) ScriptVars.SetInt(this, DailyMark(), DailyNumber()); // 第一次有记录，今天算已经跑过
        return Info.NewDay || last != 0 && last != DailyNumber();
    }
}
