using System.Globalization;
using Server.MirObjects;

namespace Server.MirEnvir
{
    public static partial class ScriptTriggers
    {
        internal static readonly string[] HeroPageNames = { "HeroLogin", "HeroLogon", "HeroLevelUp", "HeroGetExp" };

        internal static void OnHeroScript(HeroObject hero, string name, uint gain = 0)
        {
            if (hero.Owner?.Node == null) return;
            string[] keys = GomKeys(name, name, hero.Name);
            if (name == "HeroLogin")
            {
                string[] aliases = GomKeys("HeroLogon", "HeroLogon", hero.Name);
                if (aliases != null) keys = keys == null ? aliases : keys.Concat(aliases).ToArray();
            }
            if (keys == null) return;
            Enqueue(hero.Owner, keys, new()
            {
                ["HERONAME"] = hero.Name,
                ["HEROLEVEL"] = hero.Level.ToString(CultureInfo.InvariantCulture),
                ["HEROJOB"] = hero.Class.ToString(),
                ["HEROGETEXP"] = gain.ToString(CultureInfo.InvariantCulture),
            });
        }
    }
}
