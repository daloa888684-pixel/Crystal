using S = ServerPackets;

namespace Server.MirObjects;

public partial class PlayerObject
{
    internal ScriptWalkThroughFlags ScriptWalkThrough { get; private set; }
    internal int ScriptBodyColourArgb { get; private set; }

    internal void SetScriptWalkThrough(ScriptWalkThroughFlags mask, bool enabled)
    {
        if (Connection?.SupportsScriptPlayerState != true) return;

        var next = enabled ? ScriptWalkThrough | mask : ScriptWalkThrough & ~mask;
        if (ScriptWalkThrough == next) return;

        ScriptWalkThrough = next;
        Enqueue(new S.ScriptWalkThrough { Flags = next });
    }

    internal void SetScriptBodyColour(int argb)
    {
        if (ScriptBodyColourArgb == argb) return;

        ScriptBodyColourArgb = argb;
        var packet = new S.ScriptBodyColour { ObjectID = ObjectID, ColourArgb = argb };
        Enqueue(packet);
        Broadcast(packet);
    }
}
