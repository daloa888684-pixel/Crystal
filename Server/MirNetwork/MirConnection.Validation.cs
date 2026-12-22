using System.Drawing;
using Server.MirEnvir;
using C = ClientPackets;
using S = ServerPackets;

namespace Server.MirNetwork;

public partial class MirConnection
{
    private Packet bufferedPlayerMove;
    private Map bufferedMoveMap;
    private Point bufferedMoveStart;
    private long nextMoveCorrection;

    private bool CheckPlayerMovement(Packet movement, MirDirection direction)
    {
        if ((byte)direction > (byte)MirDirection.UpLeft || GameValidation.IsParalysed(Player))
        {
            bufferedPlayerMove = null;
            CorrectPlayerLocation();
            return true;
        }
        if (!GameValidation.CheckSpeed) return false;

        long wait = Player.ActionTime - Envir.Time;
        if (wait <= 0)
        {
            bufferedPlayerMove = null;
            return false;
        }

        if (wait <= GameValidation.MoveGraceMs)
        {
            bufferedPlayerMove = movement;
            bufferedMoveMap = Player.CurrentMap;
            bufferedMoveStart = Player.CurrentLocation;
        }
        else CorrectPlayerLocation();
        return true;
    }

    private void ProcessBufferedPlayerMove()
    {
        if (bufferedPlayerMove == null) return;
        if (bufferedMoveMap != Player.CurrentMap || bufferedMoveStart != Player.CurrentLocation ||
            Player.Dead || GameValidation.IsParalysed(Player))
        {
            bufferedPlayerMove = null;
            return;
        }
        if (Player.ActionTime > Envir.Time) return;

        Packet packet = bufferedPlayerMove;
        bufferedPlayerMove = null;
        if (packet is C.Walk walk) Walk(walk);
        else if (packet is C.Run run) Run(run);
    }

    private void CorrectPlayerLocation()
    {
        if (nextMoveCorrection > Envir.Time) return;
        nextMoveCorrection = Envir.Time + 150;
        Enqueue(new S.UserLocation { Direction = Player.Direction, Location = Player.CurrentLocation });
    }
}
