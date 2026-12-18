using Server.MirEnvir;

namespace Server.MirObjects
{
    /// <summary>
    /// 主界面常驻按钮的脚本命令（feature: claude/main-buttons，实现在 Server/MirEnvir/MainButtons.cs）。英文命令和中文命令都认。
    /// 按钮名就是 MainButtons.ini 里的 Name；按钮名写 全部 或 * = 所有按钮。最后一个参数写 全服（或 ALL）= 改全服，不写 = 只改当前玩家。
    /// #IF：
    ///   CHECKMAINBUTTON 名字                    这个按钮现在对当前玩家显示着
    /// #ACT：
    ///   SHOWMAINBUTTON 名字 [全服]              显示
    ///   HIDEMAINBUTTON 名字 [全服]              隐藏
    ///   SETMAINBUTTONTEXT 名字 文字 [全服]      改按钮上的字（文字里可以有空格）
    ///   SETMAINBUTTONBADGE 名字 角标 [全服]     右上角角标（数字或短字，* = 只显示红点，0 或 - = 去掉）
    ///   SETMAINBUTTONFLASH 名字 1/0 [全服]      闪烁（亮起）/ 不闪
    ///   SETMAINBUTTONTIME 名字 秒数 [隐藏] [全服] 按钮上挂倒计时；写 隐藏 = 倒计时走完按钮自动藏起来；秒数 0 = 去掉倒计时
    ///   RESETMAINBUTTON 名字 [全服]             去掉脚本改过的东西，回到上一层（个人 → 全服 → 配置文件）
    /// </summary>
    public partial class NPCSegment
    {
        private bool ParseMainButtonCheck(string[] parts)
        {
            switch (parts[0].ToUpper())
            {
                case "CHECKMAINBUTTON":
                case "检查主界面按钮":
                    if (parts.Length < 2) return BadMainButton(parts, "CHECKMAINBUTTON 名字");
                    CheckList.Add(new NPCChecks(CheckType.MainButton, parts[1]));
                    return true;
            }
            return false;
        }

        private bool ParseMainButtonAct(List<NPCActions> acts, string[] parts)
        {
            string sub;
            int min;

            switch (parts[0].ToUpper())
            {
                case "SHOWMAINBUTTON": case "显示主界面按钮": sub = "SHOW"; min = 2; break;
                case "HIDEMAINBUTTON": case "隐藏主界面按钮": sub = "HIDE"; min = 2; break;
                case "SETMAINBUTTONTEXT": case "设置主界面按钮文字": sub = "TEXT"; min = 3; break;
                case "SETMAINBUTTONBADGE": case "设置主界面按钮角标": sub = "BADGE"; min = 3; break;
                case "SETMAINBUTTONFLASH": case "设置主界面按钮闪烁": sub = "FLASH"; min = 2; break;
                case "SETMAINBUTTONTIME": case "设置主界面按钮倒计时": sub = "TIME"; min = 3; break;
                case "RESETMAINBUTTON": case "还原主界面按钮": sub = "RESET"; min = 2; break;
                default: return false;
            }

            if (parts.Length < min) return BadMainButton(parts, parts[0] + " 名字" + (min > 2 ? " 参数" : string.Empty));

            acts.Add(new NPCActions(ActionType.MainButton, new[] { sub }.Concat(parts.Skip(1)).ToArray()));
            return true;
        }

        private static bool BadMainButton(string[] parts, string usage)
        {
            MessageQueue.Enqueue(string.Format("主界面按钮脚本命令参数不够：{0}（写法：{1}）", string.Join(" ", parts), usage));
            return true;
        }
    }
}
