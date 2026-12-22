using System.Drawing;
using System.Runtime.CompilerServices;
using Server.MirObjects;

namespace Server.MirEnvir
{
    internal static class GomSlaveRest
    {
        private sealed class PetModifiers
        {
            public int AttackMin, AttackMax, DefenceMin, DefenceMax;
            public Color? NameColour;
            public long ColourUntil;
            public int HumanRate = 100, MonsterRate = 100;
        }

        private static readonly ConditionalWeakTable<MonsterObject, PetModifiers> Modifiers = new();

        internal static List<MonsterObject> Pets(PlayerObject player, string name, bool exact = false)
        {
            name = (name ?? string.Empty).Trim().Trim('"');
            if (player == null || name.Length == 0) return new List<MonsterObject>();
            var pets = GomMovePet.LivePets(player, name).Where(p => p.Master == player && p.Race == ObjectType.Monster &&
                (!exact || name == "*" || string.Equals(p.Info.Name, name, StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(p.Info.GameName, name, StringComparison.OrdinalIgnoreCase))).ToList();
            if (pets.Count != 0) return pets;

            int digits = name.Length;
            while (digits > 0 && char.IsAsciiDigit(name[digits - 1])) digits--;
            if (digits == 0 || digits == name.Length || !int.TryParse(name.AsSpan(digits), out int number) || number < 1)
                return pets;
            return GomMovePet.LivePets(player, name[..digits]).Where(p => p.Master == player && p.Race == ObjectType.Monster)
                .OrderBy(p => p.ObjectID).Skip(number - 1).Take(1).ToList();
        }

        internal static void InheritStats(MonsterObject pet, PlayerObject player, bool defence, int percent, int source)
        {
            (Stat minimum, Stat maximum) = source switch
            {
                0 => (Stat.MinSC, Stat.MaxSC),
                1 => (Stat.MinMC, Stat.MaxMC),
                _ => (Stat.MinDC, Stat.MaxDC),
            };
            int min = (int)((long)player.Stats[minimum] * percent / 100);
            int max = (int)((long)player.Stats[maximum] * percent / 100);
            var mod = Modifiers.GetOrCreateValue(pet);
            if (defence)
            {
                mod.DefenceMin = min;
                mod.DefenceMax = max;
            }
            else
            {
                mod.AttackMin = min;
                mod.AttackMax = max;
            }
            pet.RefreshAll();
        }

        internal static void ApplyStats(MonsterObject pet)
        {
            if (pet.Master == null || !Modifiers.TryGetValue(pet, out var mod)) return;
            AddStat(pet, Stat.MinDC, mod.AttackMin);
            AddStat(pet, Stat.MaxDC, mod.AttackMax);
            AddStat(pet, Stat.MinAC, mod.DefenceMin);
            AddStat(pet, Stat.MaxAC, mod.DefenceMax);
        }

        private static void AddStat(MonsterObject pet, Stat stat, int bonus)
        {
            if (bonus != 0) pet.Stats[stat] = (int)Math.Clamp((long)pet.Stats[stat] + bonus, 0, int.MaxValue);
        }

        internal static void SetNameColour(MonsterObject pet, Color colour, int seconds)
        {
            var mod = Modifiers.GetOrCreateValue(pet);
            mod.NameColour = seconds == 0 ? null : colour;
            mod.ColourUntil = seconds > 0 ? Envir.Main.Time + seconds * 1000L : 0;
            pet.RefreshNameColour();
        }

        internal static Color? GetNameColour(MonsterObject pet) =>
            pet.Master != null && Modifiers.TryGetValue(pet, out var mod) &&
            (mod.ColourUntil == 0 || mod.ColourUntil > Envir.Main.Time) ? mod.NameColour : null;

        internal static void SetAttackRate(MonsterObject pet, int rate, int target)
        {
            var mod = Modifiers.GetOrCreateValue(pet);
            if (target != 1) mod.HumanRate = rate;
            if (target != 0) mod.MonsterRate = rate;
            if (rate == 0 && ((target != 1 && pet.Target is HumanObject) || (target != 0 && pet.Target is MonsterObject)))
                pet.Target = null;
        }

        internal static int GetAttackRate(MonsterObject pet, bool human) =>
            pet.Master != null && Modifiers.TryGetValue(pet, out var mod) ? (human ? mod.HumanRate : mod.MonsterRate) : 100;

        internal static int ScaleDamage(int damage, int rate) =>
            rate == 100 ? damage : (int)Math.Clamp((long)damage * rate / 100, int.MinValue, int.MaxValue);

        internal static void Clear(MonsterObject pet)
        {
            if (!Modifiers.Remove(pet)) return;
            pet.RefreshAll();
            pet.RefreshNameColour();
        }
    }
}
