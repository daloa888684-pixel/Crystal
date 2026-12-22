using System.Drawing;
using System.Globalization;
using Server.MirEnvir;

namespace Server.MirObjects
{
    public partial class NPCSegment
    {
        private bool ParseSlaveRest(string line, List<NPCActions> actions)
        {
            string[] p = ParseArguments(ScriptLangTokens(line).ToArray());
            if (p.Length == 0) return false;
            p[0] = p[0].ToUpperInvariant();
            int minimum = p[0] switch
            {
                "CHECKSLAVEINRANGE" => -3,
                "CHANGESLAVEABIL" => 5,
                "CHANGESLAVENAMECOLOR" or "CHANGESLAVEATTACKHUMPOWERRATE" => 3,
                "MEBABYHP" => 4,
                "GETCALLMOB" or "CHANGEMAXTAMMINGSLAVECOUNT" => 2,
                _ => 0,
            };
            if (minimum == 0) return false;
            bool check = actions == null;
            if (check != (minimum < 0) || p.Length < Math.Abs(minimum))
            {
                GomWarn($"宝宝脚本参数或用法无效：{line}（{Key}）");
                if (check) CheckList.Add(new NPCChecks(CheckType.GomSlaveRest, "INVALID"));
                return true;
            }
            if (check) CheckList.Add(new NPCChecks(CheckType.GomSlaveRest, p));
            else actions.Add(new NPCActions(ActionType.GomSlaveRest, p));
            return true;
        }

        private static bool RunSlaveRestCheck(PlayerObject player, IList<string> p) =>
            p[0] == "CHECKSLAVEINRANGE" && player?.CurrentMap != null &&
            TrySlaveNumber(SLValue(player, p[2]), 0, 500, out int distance) &&
            GomSlaveRest.Pets(player, SLValue(player, p[1])).Any(pet => pet.CurrentMap == player.CurrentMap &&
                Functions.InRange(pet.CurrentLocation, player.CurrentLocation, distance));

        private static void RunSlaveRestAct(PlayerObject player, IList<string> p)
        {
            if (player == null) return;
            string Get(int i) => i < p.Count ? SLValue(player, p[i]) : string.Empty;

            if (p[0] == "CHANGEMAXTAMMINGSLAVECOUNT")
            {
                string op = p.Count == 2 ? "=" : Get(1);
                if (!TrySlaveNumber(Get(p.Count - 1), -1, 100, out int limit)) return;
                int current = player.ScriptTamingLimit ?? Globals.MaxPets;
                player.ScriptTamingLimit = op switch
                {
                    "=" => limit < 0 ? null : limit,
                    "+" when limit >= 0 => Math.Min(100, current + limit),
                    "-" when limit >= 0 => Math.Max(0, current - limit),
                    _ => player.ScriptTamingLimit,
                };
                return;
            }

            string name = Get(1);
            switch (p[0])
            {
                case "CHANGESLAVEABIL":
                    if (!TrySlaveNumber(Get(2), 0, 1, out int kind) ||
                        !TrySlaveNumber(Get(3), 0, 100, out int percent) ||
                        !TrySlaveNumber(Get(4), 0, 2, out int source)) return;
                    foreach (MonsterObject pet in GomSlaveRest.Pets(player, name))
                        GomSlaveRest.InheritStats(pet, player, kind == 1, percent, source);
                    break;
                case "CHANGESLAVENAMECOLOR":
                    int seconds = -1;
                    if (p.Count > 3 && !TrySlaveNumber(Get(3), -1, 86400, out seconds)) return;
                    if (!TrySlaveColour(Get(2), out Color colour)) return;
                    foreach (MonsterObject pet in GomSlaveRest.Pets(player, name))
                        GomSlaveRest.SetNameColour(pet, colour, seconds);
                    break;
                case "MEBABYHP":
                    if (!TrySlaveNumber(Get(3), 0, int.MaxValue, out int value)) return;
                    int exact = 0;
                    if (p.Count > 4 && !TrySlaveNumber(Get(4), 0, 1, out exact)) return;
                    foreach (MonsterObject pet in GomSlaveRest.Pets(player, name, exact == 1))
                    {
                        long hp = Get(2) switch
                        {
                            "+" => (long)pet.HP + value,
                            "-" => (long)pet.HP - value,
                            "=" => value,
                            _ => pet.HP,
                        };
                        if (hp <= 0) pet.Die();
                        else pet.SetHP((int)Math.Min(hp, pet.MaxHealth));
                    }
                    break;
                case "GETCALLMOB":
                    foreach (MonsterObject pet in GomSlaveRest.Pets(player, name)) pet.ReleaseTame();
                    break;
                case "CHANGESLAVEATTACKHUMPOWERRATE":
                    int target = 0;
                    if (!TrySlaveNumber(Get(2), 0, 100000, out int rate) ||
                        (p.Count > 3 && !TrySlaveNumber(Get(3), 0, 2, out target))) return;
                    foreach (MonsterObject pet in GomSlaveRest.Pets(player, name))
                        GomSlaveRest.SetAttackRate(pet, rate, target);
                    break;
            }
        }

        private static bool TrySlaveNumber(string text, int min, int max, out int number) =>
            int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out number) && number >= min && number <= max;

        private static bool TrySlaveColour(string text, out Color colour)
        {
            if (byte.TryParse(text, out byte shade))
            {
                colour = Color.FromArgb(shade, shade, shade);
                return true;
            }
            const int invalid = 1;
            int rgb = MainButtons.ParseColour(text, invalid);
            colour = Color.FromArgb(rgb);
            return rgb != invalid;
        }
    }
}
