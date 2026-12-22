using System.Globalization;
using Server.MirEnvir;

namespace Server.MirObjects
{
    public partial class NPCSegment
    {
        private bool ParseHeroScript(string line, List<NPCActions> acts)
        {
            string[] parts = ParseArguments(ScriptLangTokens(line).ToArray());
            if (parts.Length == 0) return false;
            string name = parts[0].ToUpperInvariant();
            int minimum = name switch
            {
                "CHECKHAVEHERO" => -1,
                "CHECKHEROJOB" => -2,
                "CHECKHEROPKPOINT" or "CHECKHEROSUCKDAMAGE" => -3,
                "CHANGEHEROJOB" => 2,
                "CLEARHEROALLSKILL" => 1,
                "SETHEROSUCKDAMAGE" => 5,
                _ => 0,
            };
            if (minimum == 0) return false;
            bool condition = acts == null;
            if (condition != (minimum < 0) || parts.Length < Math.Abs(minimum))
            {
                GomWarn($"英雄脚本参数或用法无效：{line}（{Key}）");
                if (condition) CheckList.Add(new NPCChecks(CheckType.GomHero, "INVALID"));
                return true;
            }
            parts[0] = name;
            if (condition) CheckList.Add(new NPCChecks(CheckType.GomHero, parts));
            else acts.Add(new NPCActions(ActionType.GomHero, parts));
            return true;
        }

        private static bool CheckHeroScript(PlayerObject player, IList<string> p)
        {
            var hero = player?.CurrentHero;
            if (hero == null) return false;
            switch (p[0])
            {
                case "CHECKHAVEHERO":
                    return p.Count == 1 || SLValue(player, p[1]) switch
                    {
                        "0" => true,
                        "1" => player.HeroSpawned && !player.Hero.Dead,
                        _ => false,
                    };
                case "CHECKHEROJOB":
                    return TryHeroJob(SLValue(player, p[1]), out MirClass job) && hero.Class == job;
                case "CHECKHEROPKPOINT":
                    return HeroCompare(player, p, hero.PKPoints);
                case "CHECKHEROSUCKDAMAGE":
                    return HeroCompare(player, p, hero.ScriptAbsorbRemaining);
                default:
                    return false;
            }
        }

        private static void ActHeroScript(PlayerObject player, IList<string> p)
        {
            var hero = player?.CurrentHero;
            if (hero == null) return;
            switch (p[0])
            {
                case "CHANGEHEROJOB":
                    if (TryHeroJob(SLValue(player, p[1]), out MirClass job)) player.ChangeScriptHeroJob(job);
                    break;
                case "CLEARHEROALLSKILL":
                    hero.Magics.Clear();
                    player.Hero?.ResetScriptHeroSkills();
                    break;
                case "SETHEROSUCKDAMAGE":
                    if (!HeroNumber(player, p[2], 2000000, out int value) || !HeroNumber(player, p[3], 1000, out int rate) ||
                        !HeroNumber(player, p[4], 100, out int chance)) return;
                    string operation = SLValue(player, p[1]);
                    if (operation is not ("+" or "-" or "=")) return;
                    long total = operation switch
                    {
                        "+" => (long)hero.ScriptAbsorbRemaining + value,
                        "-" => (long)hero.ScriptAbsorbRemaining - value,
                        _ => value,
                    };
                    hero.ScriptAbsorbRemaining = (int)Math.Clamp(total, 0, 2000000);
                    hero.ScriptAbsorbPermille = rate;
                    hero.ScriptAbsorbChance = chance;
                    break;
            }
        }

        private static bool HeroNumber(PlayerObject player, string token, int max, out int value) =>
            int.TryParse(SLValue(player, token), NumberStyles.Integer, CultureInfo.InvariantCulture, out value) &&
            value >= 0 && value <= max;

        private static bool HeroCompare(PlayerObject player, IList<string> p, int actual)
        {
            if (!HeroNumber(player, p[2], int.MaxValue, out int expected)) return false;
            return SLValue(player, p[1]) switch
            {
                "=" or "==" => actual == expected,
                "!=" or "<>" => actual != expected,
                ">" => actual > expected,
                "<" => actual < expected,
                ">=" => actual >= expected,
                "<=" => actual <= expected,
                _ => false,
            };
        }

        private static bool TryHeroJob(string value, out MirClass job)
        {
            value = value.Trim(' ', '"') switch
            {
                "战士" => nameof(MirClass.Warrior),
                "法师" => nameof(MirClass.Wizard),
                "道士" => nameof(MirClass.Taoist),
                "刺客" => nameof(MirClass.Assassin),
                "弓箭手" => nameof(MirClass.Archer),
                var input => input,
            };
            return Enum.TryParse(value, true, out job) && Enum.IsDefined(job);
        }
    }
}
