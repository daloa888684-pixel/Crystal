using Server.MirEnvir;

namespace Server.MirObjects;

public partial class NPCSegment
{
    private void RunDuelAction(PlayerObject player, IList<string> args)
    {
        bool result;
        if (args[0] == "DUELEND")
        {
            result = DuelArena.End(player);
        }
        else
        {
            string name = ReplaceValue(player, SLValue(player, args[1])).Trim();
            if (args[0] == "DUELINVITE")
                result = name.Length > 0 && DuelArena.Invite(player, Envir.GetPlayer(name));
            else
            {
                string reply = SLValue(player, args[2]).Trim();
                result = (reply is "0" or "1") && DuelArena.Reply(player, name, reply == "1");
            }
        }
        SLSet(player, args[^1], result ? 1 : 0);
    }
}
