using Server.MirEnvir;

namespace Server.MirObjects
{
    /// <summary>
    /// BOSS 刷新倒计时的脚本命令（feature: claude/boss-timer，实现在 Server/MirEnvir/BossTimer.cs）。
    /// #IF   CHKBOSSTIME 名字 比较符 秒数 [地图]    例：CHKBOSSTIME 沃玛教主 <= 300
    ///       CHKBOSSALIVE 名字 [地图]               BOSS 活着才成立
    /// #ACT  OPENBOSSTIMER                          打开 BOSS 时间界面
    /// 文字  <$BOSSTIME(名字)> <$BOSSTIMESTR(名字)> <$BOSSKILLER(名字)> <$BOSSDIETIME(名字)>，名字后可加 ,地图
    /// </summary>
    public partial class NPCSegment
    {
        private bool ParseBossTimerCheck(string[] parts)
        {
            switch (parts[0].ToUpper())
            {
                case "CHKBOSSTIME":
                case "CHECKBOSSTIME":
                    if (parts.Length < 4)
                    {
                        MessageQueue.Enqueue("NPC 脚本 CHKBOSSTIME 写法是：CHKBOSSTIME 名字 比较符 秒数 [地图]");
                        return true;
                    }
                    CheckList.Add(new NPCChecks(CheckType.BossTimer, "TIME", parts[1], parts[2], parts[3], parts.Length >= 5 ? parts[4] : string.Empty));
                    return true;

                case "CHKBOSSALIVE":
                case "CHECKBOSSALIVE":
                    if (parts.Length < 2)
                    {
                        MessageQueue.Enqueue("NPC 脚本 CHKBOSSALIVE 写法是：CHKBOSSALIVE 名字 [地图]");
                        return true;
                    }
                    CheckList.Add(new NPCChecks(CheckType.BossTimer, "ALIVE", parts[1], "=", "0", parts.Length >= 3 ? parts[2] : string.Empty));
                    return true;
            }
            return false;
        }

        private bool ParseBossTimerAct(List<NPCActions> acts, string[] parts)
        {
            switch (parts[0].ToUpper())
            {
                case "OPENBOSSTIMER":
                    acts.Add(new NPCActions(ActionType.OpenBossTimer));
                    return true;
            }
            return false;
        }
    }
}
