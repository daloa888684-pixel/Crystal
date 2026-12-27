using System.Globalization;
using Server.MirObjects;

namespace Server.MirEnvir;

public static partial class ScriptTriggers
{
    internal const string EtDeathBeforeMark = "ETDEATHCHECK";

    internal static bool BeforeEtDeath(PlayerObject player, MapObject killer)
    {
        const string page = "[@ET死亡前触发]";
        if (!HasPage(page)) return true;

        var args = EtDeathArgs(player, killer);
        args[EtDeathBeforeMark] = "1";
        return RunIntercept(player, [page], args);
    }

    internal static void OnEtDeath(PlayerObject player, MapObject killer)
    {
        var pages = new[] { "[@PlayDie]", "[@ETPLAYDIE]" }.Where(HasPage).ToArray();
        if (pages.Length > 0) Enqueue(player, pages, EtDeathArgs(player, killer));
    }

    private static Dictionary<string, string> EtDeathArgs(PlayerObject player, MapObject killer)
    {
        var args = KillerArgs(player, killer, PKRules.IsRedForDrop(player.PKPoints));
        int type = killer switch { PlayerObject => 0, HeroObject => 1, MonsterObject => 2, _ => -1 };
        args["ETKILLERRACE"] = type.ToString(CultureInfo.InvariantCulture);
        args["ETKILLERAI"] = killer is MonsterObject monster && monster.Info != null
            ? monster.Info.AI.ToString(CultureInfo.InvariantCulture) : "-1";
        args["ETKILLERNAME"] = args["KILLERCODE"];
        args["ETKILLERNAMECLIENT"] = args["KILLERNAME"];
        args["CURRRTARGETNAME"] = args["KILLERNAME"];
        return WithCurrentTarget(args, killer); //<$C.USERNAME> 等（claude/gom-cmd3-combat）
    }
}
