using System.Drawing;
using Server.MirEnvir;

namespace Server.MirObjects
{
    public partial class PlayerObject
    {
        private bool GomTestStatus(string[] args)
        {
            if (Dead || CurrentMap == null || args.Length is < 2 or > 3 ||
                !int.TryParse(args[0], out int type) || !int.TryParse(args[1], out int seconds) ||
                seconds is < -1 or > 86400 || (args.Length == 3 && args[2] is not ("0" or "1")))
                return false;

            if (type is -1 or 0 || seconds == -1)
            {
                SetScriptBodyColour(Color.Empty, 0);
                if (args.Length == 3 && args[2] == "1") CommandFeedback("已清除身体颜色。");
                return true;
            }

            string status;
            switch (type)
            {
                case 1:
                    SetScriptBodyColour(Color.Red, seconds);
                    status = "红色";
                    break;
                case 2:
                    SetScriptBodyColour(Color.Blue, seconds);
                    status = "蓝色";
                    break;
                case 3:
                    SetScriptBodyColour(Color.Yellow, seconds);
                    status = "黄色";
                    break;
                case 4:
                    SetScriptBodyColour(Color.Purple, seconds);
                    status = "紫色";
                    break;
                case 5 when seconds > 0:
                    ApplyPoison(new Poison
                    {
                        PType = PoisonType.Paralysis,
                        Duration = seconds,
                        TickTime = Envir.Time + Settings.Second,
                        TickSpeed = Settings.Second,
                    });
                    status = "麻痹";
                    break;
                case 8 when seconds > 0:
                    if (!HasBuff(BuffType.Hiding, out _))
                        AddBuff(BuffType.Hiding, this, (long)seconds * Settings.Second, new Stats());
                    status = "隐身";
                    break;
                case 11 when seconds > 0:
                    if (!HasBuff(BuffType.MagicShield, out _))
                        AddBuff(BuffType.MagicShield, this, (long)seconds * Settings.Second,
                            new Stats { [Stat.DamageReductionPercent] = 20 });
                    status = "魔法盾";
                    break;
                default:
                    return false;
            }
            if (args.Length == 3 && args[2] == "1") CommandFeedback($"已设置人物状态：{status}。");
            return true;
        }
    }
}
